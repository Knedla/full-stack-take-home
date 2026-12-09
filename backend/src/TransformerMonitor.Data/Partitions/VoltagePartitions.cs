using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TransformerMonitor.Data.Entities;

namespace TransformerMonitor.Data.Partitions;

// Creates and closes the monthly partitions of voltage_days. Used by the Migrator and the Importer.
// A closed month has two INCLUDE indexes, so the day and hour charts read it with index-only scans.
public class VoltagePartitions(AppDbContext db, PartitionOptions options, TimeProvider time)
{
    // Keeps the Migrator and the Importer from creating the same month at once. A constant, not
    // configuration: processes with different keys would no longer keep each other out.
    private const long CreateLockKey = 7001;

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
        var last = FirstDay(Today()).AddMonths(options.MonthsAhead);
        var partitions = await PartitionStatesAsync(ct);
        var created = new List<DateOnly>();

        for (var month = FirstDay(options.OldestMonth); month <= last; month = month.AddMonths(1))
        {
            if (partitions.ContainsKey(PartitionName(month)))
                continue;

            await CreateAsync(month, ct);
            created.Add(month);
        }
        return created;
    }

    // Closes every month that ended more than CloseAfterDays ago, has data and is not closed yet,
    // and returns them. Closed months in writtenMonths only get the VACUUM, for their late readings.
    public async Task<IReadOnlyList<DateOnly>> CloseMonthsAsync(
        IEnumerable<DateOnly> writtenMonths, CancellationToken ct = default)
    {
        var last = FirstDay(Today().AddDays(-options.CloseAfterDays)).AddMonths(-1);
        var written = writtenMonths.Select(FirstDay).ToHashSet();
        var partitions = await PartitionStatesAsync(ct);
        var closed = new List<DateOnly>();
        var vacuumed = false;

        for (var month = FirstDay(options.OldestMonth); month <= last; month = month.AddMonths(1))
        {
            if (!partitions.TryGetValue(PartitionName(month), out var state) || !state.HasData)
                continue;
            if (state.Closed && !written.Contains(month))
                continue;

            if (!state.Closed)
            {
                await CreateIndexesAsync(month, ct);
                closed.Add(month);
            }

            // Marks the pages all-visible, so index-only scans do not read the table.
            await ExecuteAsync($"VACUUM (ANALYZE) {PartitionName(month)}", ct);
            vacuumed = true;
        }

        // Autovacuum analyzes only the partitions, never the partitioned table itself.
        if (vacuumed)
            await ExecuteAsync($"ANALYZE {VoltageDay.TableName}", ct);

        return closed;
    }

    private DateOnly Today() => DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);

    private static DateOnly FirstDay(DateOnly day) => new(day.Year, day.Month, 1);

    // Creating a partition locks all of voltage_days, even against reads. So it waits for the lock
    // only for LockTimeout instead of holding up the queries queued behind it, and tries again.
    private async Task CreateAsync(DateOnly month, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await using var tx = await db.Database.BeginTransactionAsync(ct);
                await ExecuteAsync($"SET LOCAL lock_timeout = '{(int)options.LockTimeout.TotalMilliseconds}ms'", ct);
                await ExecuteAsync($"SELECT pg_advisory_xact_lock({CreateLockKey})", ct);
                await ExecuteAsync($"""
                    CREATE TABLE IF NOT EXISTS {PartitionName(month)} PARTITION OF {VoltageDay.TableName}
                        FOR VALUES FROM ('{month:yyyy-MM-dd}') TO ('{month.AddMonths(1):yyyy-MM-dd}')
                        WITH (fillfactor = {options.TableFillFactor})
                    """, ct);
                await tx.CommitAsync(ct);
                return;
            }
            catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.LockNotAvailable
                                              && attempt < options.LockAttempts)
            {
                await Task.Delay(options.LockRetryDelay, time, ct);
            }
        }
    }

    // A plain CREATE INDEX blocks only writes into this month, and only the Importer writes, before
    // it closes the month. Unlike CONCURRENTLY it runs in a transaction, so it never leaves an invalid index.
    private async Task CreateIndexesAsync(DateOnly month, CancellationToken ct)
    {
        var name = PartitionName(month);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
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
