using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using TransformerMonitor.Data;
using TransformerMonitor.Data.Entities;
using TransformerMonitor.Importer.Issues;

namespace TransformerMonitor.Importer;

// Writes a batch of whole items in one transaction: transformers, readings, problems and the file's progress.
// A run that stops loses only the batch it was writing, and the next run goes on after the last item written.
internal sealed class BatchWriter
{
    // Temporary tables of this connection: COPY fills them, and every commit empties them.
    private const string TransformersTable = "import_batch_transformers";
    private const string DaysTable = "import_batch_days";

    // The first column of the merge result: one summary row, then one row per hour that differs.
    private const int SummaryRow = 0;

    // Writes the days. A new day is inserted; a known day only gets its empty hours filled, so the first value
    // of an hour stays. RETURNING old gives a day as it was (PostgreSQL 18), so only the days the upsert changed
    // are compared with the batch for hours where the database has another value (207). A day whose only
    // change is such an hour is written again with the same content; an identical day is not written at all.
    // The summary row adds up the readings that went into empty hours.
    private const string MergeSql = $"""
        WITH b AS MATERIALIZED (SELECT item_no, transformer_id, day, voltages FROM {DaysTable}),
        upsert AS (
            INSERT INTO voltage_days AS d (transformer_id, day, voltages)
            SELECT transformer_id, day, voltages FROM b
            ON CONFLICT (transformer_id, day) DO UPDATE
            SET voltages = ARRAY(
                SELECT coalesce(d.voltages[h], excluded.voltages[h])
                FROM generate_series(1, greatest(cardinality(d.voltages), cardinality(excluded.voltages))) AS h
                ORDER BY h)
            WHERE EXISTS (
                SELECT FROM generate_series(1, cardinality(excluded.voltages)) AS h
                WHERE excluded.voltages[h] IS NOT NULL
                  AND (d.voltages[h] IS NULL OR d.voltages[h] <> excluded.voltages[h]))
            RETURNING d.transformer_id, d.day, d.reading_count - coalesce(old.reading_count, 0) AS added,
                      old.voltages AS old_voltages
        )
        SELECT 0 AS kind, coalesce(sum(added), 0)::bigint AS added, NULL::integer AS item_no,
               NULL::integer AS transformer_id, NULL::date AS day, NULL::integer AS hour,
               NULL::real AS database_voltage, NULL::real AS file_voltage
        FROM upsert
        UNION ALL
        SELECT 1, NULL, b.item_no, u.transformer_id, u.day, h - 1, u.old_voltages[h], b.voltages[h]
        FROM upsert u
        JOIN b ON b.transformer_id = u.transformer_id AND b.day = u.day
        CROSS JOIN LATERAL generate_series(1, least(cardinality(b.voltages), cardinality(u.old_voltages))) AS h
        WHERE u.old_voltages IS NOT NULL AND b.voltages[h] <> u.old_voltages[h]
        """;

    // Inserts the new transformers and gives the known ones the values this file has. A transformer that would
    // not change is left out before the upsert, so it is neither locked nor written again. old is NULL for an
    // inserted row (PostgreSQL 18), which counts the new ones.
    private const string UpsertTransformersSql = $"""
        WITH upsert AS (
            INSERT INTO transformers AS t (id, name, region, health)
            SELECT b.id, b.name, b.region, b.health
            FROM {TransformersTable} b
            WHERE NOT EXISTS (
                SELECT FROM transformers x
                WHERE x.id = b.id
                  AND (coalesce(b.name, x.name), coalesce(b.region, x.region), coalesce(b.health, x.health))
                      IS NOT DISTINCT FROM (x.name, x.region, x.health))
            ON CONFLICT (id) DO UPDATE
            SET name = coalesce(excluded.name, t.name),
                region = coalesce(excluded.region, t.region),
                health = coalesce(excluded.health, t.health)
            RETURNING old.id IS NULL AS inserted
        )
        SELECT count(*) FILTER (WHERE inserted) FROM upsert
        """;

    private readonly AppDbContext db;
    private readonly NpgsqlConnection connection;

    // The foreign key check from voltage_days keeps its plan for the session. Planned while transformers was
    // nearly empty, it would read the whole table for each day it checks, so the table is analyzed again each
    // time it has doubled: transformers at the last ANALYZE (or at the start), and inserted since.
    private long knownTransformers;
    private long insertedSinceAnalyze;

    private BatchWriter(AppDbContext db, NpgsqlConnection connection, long knownTransformers)
    {
        this.db = db;
        this.connection = connection;
        this.knownTransformers = knownTransformers;
    }

    // Needs the context's connection open for the whole run: the temporary tables belong to it.
    public static async Task<BatchWriter> CreateAsync(AppDbContext db, CancellationToken ct)
    {
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        await connection.ExecuteAsync($"""
            CREATE TEMP TABLE IF NOT EXISTS {TransformersTable} (
                id integer NOT NULL, name text, region text, health smallint
            ) ON COMMIT DELETE ROWS;
            CREATE TEMP TABLE IF NOT EXISTS {DaysTable} (
                item_no integer NOT NULL, transformer_id integer NOT NULL, day date NOT NULL, voltages real[] NOT NULL
            ) ON COMMIT DELETE ROWS
            """, ct);
        var known = await connection.ScalarAsync<long>("SELECT count(*) FROM transformers", ct);
        return new BatchWriter(db, connection, known);
    }

    // The batch holds whole items, at most one per assetId, in file order.
    public async Task WriteAsync(int importFileId, IReadOnlyList<ItemDraft> batch, CancellationToken ct)
    {
        var items = batch.Where(item => !item.Skipped).ToList();
        long inserted = 0, added = 0;
        List<DatabaseConflict> conflicts = [];

        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            if (items.Count > 0)
                inserted = await UpsertTransformersAsync(items, ct);
            if (items.Any(item => item.Days.Count > 0))
                (added, conflicts) = await MergeDaysAsync(items, ct);
            ResolveDatabaseConflicts(conflicts);

            await CopyIssuesAsync(importFileId, batch, ct);
            await CopyReadingIssuesAsync(importFileId, batch, ct);
            await CopyConflictsAsync(importFileId, batch, conflicts, ct);
            await UpdateFileAsync(importFileId, batch, items, added, conflicts.Count, ct);
            await transaction.CommitAsync(ct);
        }

        await AnalyzeWhenDoubledAsync(inserted, ct);
    }

    private async Task<long> UpsertTransformersAsync(List<ItemDraft> items, CancellationToken ct)
    {
        await using (var copy = await connection.BeginBinaryImportAsync(
            $"COPY {TransformersTable} (id, name, region, health) FROM STDIN (FORMAT BINARY)", ct))
        {
            foreach (var item in items)
            {
                await copy.StartRowAsync(ct);
                await copy.WriteAsync(item.AssetId!.Value, NpgsqlDbType.Integer, ct);
                await WriteTextAsync(copy, item.Name, ct);
                await WriteTextAsync(copy, item.Region, ct);
                if (item.Health is { } health)
                    await copy.WriteAsync((short)health, NpgsqlDbType.Smallint, ct);
                else
                    await copy.WriteNullAsync(ct);
            }
            await copy.CompleteAsync(ct);
        }
        return await connection.ScalarAsync<long>(UpsertTransformersSql, ct);
    }

    // Returns how many readings went into empty hours, and the hours where the database had another value.
    private async Task<(long Added, List<DatabaseConflict> Conflicts)> MergeDaysAsync(List<ItemDraft> items,
        CancellationToken ct)
    {
        await using (var copy = await connection.BeginBinaryImportAsync(
            $"COPY {DaysTable} (item_no, transformer_id, day, voltages) FROM STDIN (FORMAT BINARY)", ct))
        {
            foreach (var item in items)
            {
                foreach (var day in item.Days)
                {
                    await copy.StartRowAsync(ct);
                    await copy.WriteAsync(item.ItemNo, NpgsqlDbType.Integer, ct);
                    await copy.WriteAsync(item.AssetId!.Value, NpgsqlDbType.Integer, ct);
                    await copy.WriteAsync(day.Day, NpgsqlDbType.Date, ct);
                    await copy.WriteAsync(day.Voltages, NpgsqlDbType.Array | NpgsqlDbType.Real, ct);
                }
            }
            await copy.CompleteAsync(ct);
        }

        long added = 0;
        var conflicts = new List<DatabaseConflict>();
        await using var command = new NpgsqlCommand(MergeSql, connection);
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            if (reader.GetInt32(0) == SummaryRow)
            {
                added = reader.GetInt64(1);
                continue;
            }
            var day = reader.GetFieldValue<DateOnly>(4);
            conflicts.Add(new DatabaseConflict(
                ItemNo: reader.GetInt32(2),
                TransformerId: reader.GetInt32(3),
                At: day.ToDateTime(new TimeOnly(reader.GetInt32(5), 0), DateTimeKind.Utc),
                DatabaseVoltage: reader.GetFloat(6),
                FileVoltage: reader.GetFloat(7)));
        }
        return (added, conflicts);
    }

    // The hours that differ from the database (207) are found only by the write, so their resolver runs now. The
    // value is already kept, so it gets no action to take. Sorted, so that the rows follow the file.
    private static void ResolveDatabaseConflicts(List<DatabaseConflict> conflicts)
    {
        conflicts.Sort((a, b) => a.ItemNo != b.ItemNo ? a.ItemNo.CompareTo(b.ItemNo) : a.At.CompareTo(b.At));
        foreach (var conflict in conflicts)
        {
            var resolver = IssueResolverFactory.For(ImportIssueReason.DiffersFromDatabase);
            resolver.Resolve(new IssueContext(ImportIssueReason.DiffersFromDatabase));
            conflict.Resolution = resolver.GetType().Name;
        }
    }

    // One row per item and reason, skipped items included.
    private async Task CopyIssuesAsync(int importFileId, IReadOnlyList<ItemDraft> batch, CancellationToken ct)
    {
        if (batch.All(item => item.Issues.Count == 0))
            return;

        await using var copy = await connection.BeginBinaryImportAsync(
            "COPY import_issues (import_file_id, item_no, asset_id, reason, value, resolution) " +
            "FROM STDIN (FORMAT BINARY)", ct);
        foreach (var item in batch)
        {
            foreach (var issue in item.Issues)
            {
                await copy.StartRowAsync(ct);
                await copy.WriteAsync(importFileId, NpgsqlDbType.Integer, ct);
                await copy.WriteAsync(item.ItemNo, NpgsqlDbType.Integer, ct);
                if (item.AssetId is { } assetId)
                    await copy.WriteAsync(assetId, NpgsqlDbType.Integer, ct);
                else
                    await copy.WriteNullAsync(ct);
                await copy.WriteAsync((short)issue.Reason, NpgsqlDbType.Smallint, ct);
                await WriteTextAsync(copy, issue.Value, ct);
                await copy.WriteAsync(issue.Resolution, NpgsqlDbType.Text, ct);
            }
        }
        await copy.CompleteAsync(ct);
    }

    // One row per reading and reason, skipped items included. A reading is read only after a valid assetId.
    private async Task CopyReadingIssuesAsync(int importFileId, IReadOnlyList<ItemDraft> batch, CancellationToken ct)
    {
        if (batch.All(item => item.ReadingIssues.Count == 0))
            return;

        await using var copy = await connection.BeginBinaryImportAsync(
            "COPY import_reading_issues (import_file_id, item_no, reading_no, reason, asset_id, at, value, " +
            "resolution) FROM STDIN (FORMAT BINARY)", ct);
        foreach (var item in batch)
        {
            foreach (var issue in item.ReadingIssues)
            {
                await copy.StartRowAsync(ct);
                await copy.WriteAsync(importFileId, NpgsqlDbType.Integer, ct);
                await copy.WriteAsync(item.ItemNo, NpgsqlDbType.Integer, ct);
                await copy.WriteAsync(issue.ReadingNo, NpgsqlDbType.Integer, ct);
                await copy.WriteAsync((short)issue.Reason, NpgsqlDbType.Smallint, ct);
                await copy.WriteAsync(item.AssetId!.Value, NpgsqlDbType.Integer, ct);
                if (issue.At is { } at)
                    await copy.WriteAsync(at, NpgsqlDbType.TimestampTz, ct);
                else
                    await copy.WriteNullAsync(ct);
                await WriteTextAsync(copy, issue.Value, ct);
                await copy.WriteAsync(issue.Resolution, NpgsqlDbType.Text, ct);
            }
        }
        await copy.CompleteAsync(ct);
    }

    // Every hour where two valid voltages met, with the one kept and the one left out (206, 207). Skipped items
    // included, as with the other problems.
    private async Task CopyConflictsAsync(int importFileId, IReadOnlyList<ItemDraft> batch,
        List<DatabaseConflict> conflicts, CancellationToken ct)
    {
        if (conflicts.Count == 0 && batch.All(item => item.Conflicts.Count == 0))
            return;

        await using var copy = await connection.BeginBinaryImportAsync(
            "COPY import_conflicts (import_file_id, item_no, transformer_id, at, reason, resolution, kept_voltage, " +
            "rejected_voltage) FROM STDIN (FORMAT BINARY)", ct);
        foreach (var item in batch)
        {
            foreach (var conflict in item.Conflicts)
            {
                await WriteConflictAsync(copy, importFileId, item.ItemNo, item.AssetId!.Value, conflict.At,
                    ImportIssueReason.DuplicateDifferentValue, conflict.Resolution, conflict.KeptVoltage,
                    conflict.RejectedVoltage, ct);
            }
        }
        foreach (var conflict in conflicts)
        {
            await WriteConflictAsync(copy, importFileId, conflict.ItemNo, conflict.TransformerId, conflict.At,
                ImportIssueReason.DiffersFromDatabase, conflict.Resolution!, conflict.DatabaseVoltage,
                conflict.FileVoltage, ct);
        }
        await copy.CompleteAsync(ct);
    }

    private static async Task WriteConflictAsync(NpgsqlBinaryImporter copy, int importFileId, int itemNo,
        int transformerId, DateTime at, ImportIssueReason reason, string resolution, float kept, float rejected,
        CancellationToken ct)
    {
        await copy.StartRowAsync(ct);
        await copy.WriteAsync(importFileId, NpgsqlDbType.Integer, ct);
        await copy.WriteAsync(itemNo, NpgsqlDbType.Integer, ct);
        await copy.WriteAsync(transformerId, NpgsqlDbType.Integer, ct);
        await copy.WriteAsync(at, NpgsqlDbType.TimestampTz, ct);
        await copy.WriteAsync((short)reason, NpgsqlDbType.Smallint, ct);
        await copy.WriteAsync(resolution, NpgsqlDbType.Text, ct);
        await copy.WriteAsync(kept, NpgsqlDbType.Real, ct);
        await copy.WriteAsync(rejected, NpgsqlDbType.Real, ct);
    }

    // The file's progress, in the batch's own transaction.
    private async Task UpdateFileAsync(int importFileId, IReadOnlyList<ItemDraft> batch, List<ItemDraft> items,
        long added, int differing, CancellationToken ct)
    {
        // Each reading sent to the database went into an empty hour, met the same value or met another one.
        // The repeated hours of an item never got there: the same value counts as same, another one as conflicting.
        var sent = items.Sum(item => (long)item.Readings);
        var same = sent - added - differing + items.Sum(item =>
            (long)item.ReadingIssues.Count(issue => issue.Reason == ImportIssueReason.DuplicateSameValue));
        var conflicting = differing + items.Sum(item => (long)item.Conflicts.Count);

        await connection.ExecuteAsync("""
            UPDATE import_files
            SET items_done = $2,
                readings_added = readings_added + $3,
                readings_same = readings_same + $4,
                readings_conflicting = readings_conflicting + $5,
                first_reading_at = least(first_reading_at, $6),
                last_reading_at = greatest(last_reading_at, $7)
            WHERE id = $1
            """, ct,
            importFileId, batch[^1].ItemNo, added, same, conflicting,
            NpgsqlConnectionExtensions.Timestamp(items.Min(item => item.FirstReadingAt)),
            NpgsqlConnectionExtensions.Timestamp(items.Max(item => item.LastReadingAt)));
    }

    private async Task AnalyzeWhenDoubledAsync(long inserted, CancellationToken ct)
    {
        insertedSinceAnalyze += inserted;
        if (insertedSinceAnalyze == 0 || insertedSinceAnalyze < Math.Max(knownTransformers, 1))
            return;
        await connection.ExecuteAsync("ANALYZE transformers", ct);
        knownTransformers += insertedSinceAnalyze;
        insertedSinceAnalyze = 0;
    }

    private static Task WriteTextAsync(NpgsqlBinaryImporter copy, string? text, CancellationToken ct) =>
        text is null ? copy.WriteNullAsync(ct) : copy.WriteAsync(text, NpgsqlDbType.Text, ct);

    // An hour where the database already had another voltage than the file (207).
    private sealed record DatabaseConflict(int ItemNo, int TransformerId, DateTime At, float DatabaseVoltage,
        float FileVoltage)
    {
        public string? Resolution { get; set; }
    }
}
