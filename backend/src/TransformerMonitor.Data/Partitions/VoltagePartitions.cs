using System.Globalization;
using Microsoft.EntityFrameworkCore;
using TransformerMonitor.Data.Entities;

namespace TransformerMonitor.Data.Partitions;

// Creates and closes the monthly partitions of voltage_days for PartitionMaintenance, and tells the
// Api's health check which months are missing.
// A closed month has two INCLUDE indexes, so the day and hour charts read it with index-only scans.
public class VoltagePartitions(AppDbContext db, PartitionOptions options, TimeProvider time)
{
    // Keep two maintenance runs from creating, or from closing, the same month at once. Constants, not
    // configuration: processes with different keys would no longer keep each other out.
    // CloseLockKey is internal: a test holds it to line two closes up behind it.
    private const long CreateLockKey = 7001;
    internal const long CloseLockKey = 7002;

    // These names are already in the database, so they are not configuration either:
    // with other names this class would no longer find the existing partitions and indexes.
    public static string PartitionName(DateOnly month) =>
        string.Create(CultureInfo.InvariantCulture, $"{VoltageDay.TableName}_{month:yyyy_MM}");

    // The day chart reads only the day values.
    private static string DayValuesIndexName(string partition) => $"ix_{partition}_day_values";

    // The hour chart reads the array. This index also marks the month as closed.
    private static string VoltagesIndexName(string partition) => $"ix_{partition}_voltages";

    // Creates the missing months from OldestMonth to the current month + MonthsAhead
    // and returns them.
    public async Task<IReadOnlyList<DateOnly>> CreateMissingAsync(CancellationToken ct = default)
    {
        var partitions = await PartitionStatesAsync(ct);
        var created = new List<DateOnly>();

        foreach (var month in Months(options.OldestMonth, CurrentMonth().AddMonths(options.MonthsAhead)))
        {
            if (!partitions.ContainsKey(PartitionName(month)) && await CreateAsync(month, ct))
                created.Add(month);
        }
        return created;
    }

    // Months without a partition, from the current month to the last one a daily run must have created
    // even just before the month changed: the current month + MonthsAhead - 1.
    public async Task<IReadOnlyList<DateOnly>> MissingMonthsAsync(CancellationToken ct = default)
    {
        var partitions = await PartitionStatesAsync(ct);
        var current = CurrentMonth();
        return Months(current, current.AddMonths(options.MonthsAhead - 1))
            .Where(month => !partitions.ContainsKey(PartitionName(month)))
            .ToList();
    }

    // Closes every month that ended more than CloseAfterDays ago, has data and is not closed yet,
    // and returns them.
    public async Task<IReadOnlyList<DateOnly>> CloseMonthsAsync(CancellationToken ct = default)
    {
        var last = FirstDay(Today().AddDays(-options.CloseAfterDays)).AddMonths(-1);
        var partitions = await PartitionStatesAsync(ct);
        var closed = new List<DateOnly>();

        foreach (var month in Months(options.OldestMonth, last))
        {
            var name = PartitionName(month);
            if (!partitions.TryGetValue(name, out var state) || state.Closed || !state.HasData)
                continue;

            // Marks the pages all-visible, so index-only scans do not read the table. Before the indexes:
            // the voltages index marks the month as closed, so a run stopped earlier leaves it open and
            // the next run closes it again.
            await ExecuteAsync($"VACUUM (ANALYZE, INDEX_CLEANUP ON) {name}", ct);
            await CreateIndexesAsync(month, ct);
            closed.Add(month);
        }

        // Autovacuum analyzes only the partitions, never the partitioned table itself.
        if (closed.Count > 0)
            await ExecuteAsync($"ANALYZE {VoltageDay.TableName}", ct);

        return closed;
    }

    private DateOnly Today() => DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);

    private DateOnly CurrentMonth() => FirstDay(Today());

    private static DateOnly FirstDay(DateOnly day) => new(day.Year, day.Month, 1);

    private static IEnumerable<DateOnly> Months(DateOnly first, DateOnly last)
    {
        for (var month = FirstDay(first); month <= last; month = month.AddMonths(1))
            yield return month;
    }

    // Creates the month as a table of its own, then attaches it. ATTACH locks voltage_days only against
    // other DDL, so reads and writes go on; PARTITION OF would lock it even against reads. Both lock
    // transformers against writes until commit, because of the foreign key.
    // Returns false when another run attached the month first.
    private async Task<bool> CreateAsync(DateOnly month, CancellationToken ct)
    {
        var name = PartitionName(month);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await LockAsync(CreateLockKey, ct);

        // Again under the lock: another run may have attached the month in the meantime.
        if ((await PartitionStatesAsync(ct)).ContainsKey(name))
            return false;

        await ExecuteAsync($"""
            CREATE TABLE {name} (LIKE {VoltageDay.TableName} INCLUDING ALL)
                WITH (fillfactor = {options.TableFillFactor})
            """, ct);
        await ExecuteAsync($"""
            ALTER TABLE {VoltageDay.TableName} ATTACH PARTITION {name}
                FOR VALUES FROM ('{month:yyyy-MM-dd}') TO ('{month.AddMonths(1):yyyy-MM-dd}')
            """, ct);
        await tx.CommitAsync(ct);
        return true;
    }

    // A plain CREATE INDEX blocks only writes into this month, and after CloseAfterDays only late
    // readings come. Unlike CONCURRENTLY it runs in a transaction, so it never leaves an invalid index.
    private async Task CreateIndexesAsync(DateOnly month, CancellationToken ct)
    {
        var name = PartitionName(month);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await LockAsync(CloseLockKey, ct);
        await ExecuteAsync($"""
            CREATE INDEX IF NOT EXISTS {DayValuesIndexName(name)} ON {name} (transformer_id, day)
                INCLUDE (voltage_sum, voltage_min, voltage_max, reading_count)
                WITH (fillfactor = {options.IndexFillFactor})
            """, ct);
        await ExecuteAsync($"""
            CREATE INDEX IF NOT EXISTS {VoltagesIndexName(name)} ON {name} (transformer_id, day)
                INCLUDE (voltages) WITH (fillfactor = {options.IndexFillFactor})
            """, ct);
        await tx.CommitAsync(ct);
    }

    // Takes the advisory lock without a limit: only another maintenance run holds it, for seconds.
    // Then limits how long the rest of this transaction waits for the locks of tables the Importer
    // writes to. The end of the transaction releases both.
    private async Task LockAsync(long key, CancellationToken ct)
    {
        await ExecuteAsync($"SELECT pg_advisory_xact_lock({key})", ct);
        await ExecuteAsync($"SET LOCAL lock_timeout = '{(int)options.LockTimeout.TotalMilliseconds}ms'", ct);
    }

    // Every partition of voltage_days by name: whether it has data and whether it is closed.
    // The query returns the names of each partition's indexes, so the names are built only in C#.
    private async Task<Dictionary<string, (bool HasData, bool Closed)>> PartitionStatesAsync(CancellationToken ct)
    {
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            await using var command = db.Database.GetDbConnection().CreateCommand();
            command.CommandText = $"""
                SELECT c.relname,
                       pg_relation_size(c.oid) > 0,
                       ARRAY(SELECT ic.relname::text
                             FROM pg_index ix
                             JOIN pg_class ic ON ic.oid = ix.indexrelid
                             WHERE ix.indrelid = c.oid)
                FROM pg_inherits i
                JOIN pg_class c ON c.oid = i.inhrelid
                WHERE i.inhparent = '{VoltageDay.TableName}'::regclass
                """;
            var states = new Dictionary<string, (bool HasData, bool Closed)>();
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var name = reader.GetString(0);
                var indexes = reader.GetFieldValue<string[]>(2);
                states[name] = (reader.GetBoolean(1), indexes.Contains(VoltagesIndexName(name)));
            }
            return states;
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    // Runs SQL built from this class's names and dates and from the validated options, formatted with
    // the invariant culture. Names and DDL values cannot be parameters, so they go into the text.
    private Task<int> ExecuteAsync(FormattableString sql, CancellationToken ct) =>
        db.Database.ExecuteSqlRawAsync(FormattableString.Invariant(sql), ct);
}
