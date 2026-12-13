using Microsoft.Extensions.Time.Testing;
using Npgsql;
using TransformerMonitor.Data;
using TransformerMonitor.Data.Partitions;

namespace TransformerMonitor.Tests.Data;

// VoltagePartitions.CloseMonthsAsync.
public class CloseMonthsTests(PostgresFixture postgres) : DatabaseTest(postgres)
{
    private readonly FakeTimeProvider time = new(Utc(2026, 10, 15));
    private readonly PartitionOptions options = new() { OldestMonth = new(2026, 8, 1), CloseAfterDays = 2 };

    // August 2026 to January 2027, and 10 transformers without data.
    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await using var db = NewContext();
        await new VoltagePartitions(db, options, time).CreateMissingAsync(Ct);
        await AddTransformersAsync(10);
    }

    [Fact]
    public async Task Closes_a_month_with_data_CloseAfterDays_after_it_ends_and_only_once()
    {
        await AddDaysAsync("2026-09-01", "2026-11-02");
        await AddDaysAsync("2026-12-01", "2026-12-01");
        await using var db = NewContext();
        var partitions = new VoltagePartitions(db, options, time);

        // October ended less than 2 days ago. August has no data, so it stays open.
        time.SetUtcNow(Utc(2026, 11, 2, 23, 59, 59));
        Assert.Equal(Months(2026, 9, 1), await partitions.CloseMonthsAsync(Ct));

        // November, the current month, and December, a month ahead, have data too, but have not ended.
        time.SetUtcNow(Utc(2026, 11, 3));
        Assert.Equal(Months(2026, 10, 1), await partitions.CloseMonthsAsync(Ct));
        Assert.Empty(await partitions.CloseMonthsAsync(Ct));

        // A late reading into August: the next run closes it.
        await AddDaysAsync("2026-08-31", "2026-08-31");
        Assert.Equal(Months(2026, 8, 1), await partitions.CloseMonthsAsync(Ct));
    }

    [Fact]
    public async Task The_charts_read_a_closed_month_from_its_indexes_alone()
    {
        await AddDaysAsync("2026-09-01", "2026-09-30");
        time.SetUtcNow(Utc(2026, 11, 3));
        await using (var db = NewContext())
            await new VoltagePartitions(db, options, time).CloseMonthsAsync(Ct);

        var dayChart = await ExplainAsync("""
            SELECT day, voltage_sum, voltage_min, voltage_max, reading_count FROM voltage_days
            WHERE transformer_id = 1 AND day >= '2026-09-01' AND day < '2026-10-01'
            """);
        Assert.Contains("Index Only Scan using ix_voltage_days_2026_09_day_values", dayChart);
        Assert.Contains("Heap Fetches: 0", dayChart);

        var hourChart = await ExplainAsync("""
            SELECT day, voltages FROM voltage_days
            WHERE transformer_id = 1 AND day >= '2026-09-01' AND day < '2026-10-01'
            """);
        Assert.Contains("Index Only Scan using ix_voltage_days_2026_09_voltages", hourChart);
        Assert.Contains("Heap Fetches: 0", hourChart);
    }

    [Fact]
    public async Task A_close_stopped_during_VACUUM_is_finished_by_the_next_run()
    {
        await AddDaysAsync("2026-09-01", "2026-09-30");
        time.SetUtcNow(Utc(2026, 11, 3));

        // VACUUM waits for this lock and an index build would not, so the run is stopped inside VACUUM,
        // as Ctrl+C or docker stop could stop it.
        await using (await HoldLockAsync("LOCK TABLE voltage_days_2026_09 IN SHARE MODE"))
        {
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
            await using var db = NewContext();
            var run = new VoltagePartitions(db, options, time).CloseMonthsAsync(stop.Token);

            await WaitForLockWaitsAsync("relation = 'voltage_days_2026_09'::regclass");
            await stop.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
        }

        await using var next = NewContext();
        Assert.Equal(Months(2026, 9, 1), await new VoltagePartitions(next, options, time).CloseMonthsAsync(Ct));
    }

    [Fact]
    public async Task A_close_that_waits_too_long_for_a_write_builds_no_index_and_the_next_run_closes_the_month()
    {
        options.LockTimeout = TimeSpan.FromMilliseconds(100);
        await AddDaysAsync("2026-09-01", "2026-09-30");
        time.SetUtcNow(Utc(2026, 11, 3));

        // An open write into September, such as a late reading: the index build waits for it, VACUUM does not.
        await using (await HoldLockAsync("LOCK TABLE voltage_days_2026_09 IN ROW EXCLUSIVE MODE"))
        {
            await using var db = NewContext();
            var e = await Assert.ThrowsAsync<PostgresException>(
                () => new VoltagePartitions(db, options, time).CloseMonthsAsync(Ct));
            Assert.Equal(PostgresErrorCodes.LockNotAvailable, e.SqlState);

            // Neither index was built, so September is still open.
            Assert.Empty(await SeptemberIndexesAsync());
        }

        await using var next = NewContext();
        Assert.Equal(Months(2026, 9, 1), await new VoltagePartitions(next, options, time).CloseMonthsAsync(Ct));
        Assert.Equal(SeptemberIndexes, await SeptemberIndexesAsync());
    }

    [Fact]
    public async Task Two_closes_at_once_build_each_index_once()
    {
        await AddDaysAsync("2026-09-01", "2026-09-30");
        time.SetUtcNow(Utc(2026, 11, 3));

        Task<IReadOnlyList<DateOnly>> first, second;
        await using var firstDb = NewContext();
        await using var secondDb = NewContext();

        // The test holds the closing lock, as a third run would. A lock on September instead would not line
        // the two runs up: a VACUUM queues behind an index build that waits for that lock.
        await using (await HoldLockAsync($"SELECT pg_advisory_xact_lock({AdvisoryLockKeys.ClosePartitions})"))
        {
            first = new VoltagePartitions(firstDb, options, time).CloseMonthsAsync(Ct);
            second = new VoltagePartitions(secondDb, options, time).CloseMonthsAsync(Ct);

            // Both runs found September open and vacuumed it, and wait to build its indexes.
            await WaitForLockWaitsAsync("locktype = 'advisory'", count: 2);
        }

        // One run builds the indexes, the other finds them built. Both report September.
        Assert.All(await Task.WhenAll(first, second), closed => Assert.Equal(Months(2026, 9, 1), closed));
        Assert.Equal(SeptemberIndexes, await SeptemberIndexesAsync());
    }

    // The indexes that closing builds on September, by name.
    private static readonly string[] SeptemberIndexes =
        ["ix_voltage_days_2026_09_day_values", "ix_voltage_days_2026_09_voltages"];

    private Task<List<string>> SeptemberIndexesAsync() => ListAsync<string>("""
        SELECT indexname FROM pg_indexes
        WHERE tablename = 'voltage_days_2026_09' AND indexname LIKE 'ix\_%'
        ORDER BY indexname
        """);

    // The plan as it ran. A test month is small, so the planner is kept from reading it whole.
    private async Task<string> ExplainAsync(string query)
    {
        await using var connection = await OpenConnectionAsync();
        await using var command = new NpgsqlCommand(
            $"SET enable_seqscan = off; SET enable_bitmapscan = off; EXPLAIN (ANALYZE, COSTS OFF, TIMING OFF, SUMMARY OFF) {query}",
            connection);
        await using var reader = await command.ExecuteReaderAsync(Ct);
        var plan = new List<string>();
        while (await reader.ReadAsync(Ct))
            plan.Add(reader.GetString(0));
        return string.Join('\n', plan);
    }
}
