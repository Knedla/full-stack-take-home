using Microsoft.Extensions.Time.Testing;
using Npgsql;
using TransformerMonitor.Data.Partitions;

namespace TransformerMonitor.Tests.Data;

// VoltagePartitions.CreateMissingAsync and MissingMonthsAsync.
public class CreateMonthsTests(PostgresFixture postgres) : DatabaseTest(postgres)
{
    private readonly FakeTimeProvider time = new(Utc(2026, 12, 11));
    private readonly PartitionOptions options = new() { OldestMonth = new(2026, 8, 1), MonthsAhead = 3 };

    // August 2026 to March 2027: OldestMonth to December, the current month, plus 3 ahead.
    private static readonly DateOnly[] AugustToMarch = Months(2026, 8, 8);

    [Fact]
    public async Task Creates_each_month_from_OldestMonth_to_MonthsAhead_once()
    {
        await using var db = NewContext();
        var partitions = new VoltagePartitions(db, options, time);

        Assert.Equal(AugustToMarch, await partitions.CreateMissingAsync(Ct));
        Assert.Empty(await partitions.CreateMissingAsync(Ct));

        // Every month gets TableFillFactor: free space on its pages for the hourly updates.
        Assert.All(await MonthTableOptionsAsync(), o => Assert.Equal([$"fillfactor={options.TableFillFactor}"], o));
    }

    [Fact]
    public async Task A_month_holds_its_days_from_the_first_to_the_last()
    {
        await using (var db = NewContext())
            await new VoltagePartitions(db, options, time).CreateMissingAsync(Ct);
        await AddTransformersAsync(1);

        await AddDaysAsync("2026-08-31", "2026-08-31");
        await AddDaysAsync("2026-09-01", "2026-09-01");
        await AddDaysAsync("2026-09-30", "2026-09-30");
        await AddDaysAsync("2026-10-01", "2026-10-01");

        Assert.Equal(
            ["voltage_days_2026_08", "voltage_days_2026_09", "voltage_days_2026_09", "voltage_days_2026_10"],
            await ListAsync<string>("SELECT tableoid::regclass::text FROM voltage_days ORDER BY day"));
    }

    [Fact]
    public async Task A_new_month_in_UTC_adds_one_month_at_the_end()
    {
        await using var db = NewContext();
        var partitions = new VoltagePartitions(db, options, time);

        time.SetUtcNow(Utc(2026, 12, 31, 23, 59, 59));
        Assert.Equal(AugustToMarch, await partitions.CreateMissingAsync(Ct));

        time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(Months(2027, 4, 1), await partitions.CreateMissingAsync(Ct));
    }

    [Fact]
    public async Task MissingMonths_reports_what_a_daily_run_should_have_created()
    {
        await using var db = NewContext();
        var partitions = new VoltagePartitions(db, options, time);
        await partitions.CreateMissingAsync(Ct);
        Assert.Empty(await partitions.MissingMonthsAsync(Ct));

        // A past month is not checked: the readings have already been written.
        await ExecuteAsync("DROP TABLE voltage_days_2026_09");
        Assert.Empty(await partitions.MissingMonthsAsync(Ct));

        // On January 1, before the daily run, April is not due yet.
        time.SetUtcNow(Utc(2027, 1, 1));
        Assert.Empty(await partitions.MissingMonthsAsync(Ct));

        // Without a run for a month, April is missing.
        time.SetUtcNow(Utc(2027, 2, 1));
        Assert.Equal(Months(2027, 4, 1), await partitions.MissingMonthsAsync(Ct));
    }

    [Fact]
    public async Task A_run_that_waits_too_long_for_a_lock_leaves_nothing_behind_and_the_next_run_succeeds()
    {
        options.LockTimeout = TimeSpan.FromMilliseconds(100);

        // An open write into transformers: attaching a month waits for it because of the foreign key.
        await using (await HoldLockAsync("LOCK TABLE transformers IN ROW EXCLUSIVE MODE"))
        {
            await using var db = NewContext();
            var e = await Assert.ThrowsAsync<PostgresException>(
                () => new VoltagePartitions(db, options, time).CreateMissingAsync(Ct));
            Assert.Equal(PostgresErrorCodes.LockNotAvailable, e.SqlState);

            // No month's table is left: it was rolled back together with the attach.
            Assert.Empty(await MonthTableOptionsAsync());
        }

        await using var next = NewContext();
        Assert.Equal(AugustToMarch, await new VoltagePartitions(next, options, time).CreateMissingAsync(Ct));
    }

    [Fact]
    public async Task Two_runs_at_once_create_each_month_once()
    {
        // The largest valid value: the first run waits for the write below until the second one is waiting too.
        options.LockTimeout = TimeSpan.FromSeconds(2);

        Task<IReadOnlyList<DateOnly>> first, second;
        await using var firstDb = NewContext();
        await using var secondDb = NewContext();
        await using (await HoldLockAsync("LOCK TABLE transformers IN ROW EXCLUSIVE MODE"))
        {
            first = new VoltagePartitions(firstDb, options, time).CreateMissingAsync(Ct);
            second = new VoltagePartitions(secondDb, options, time).CreateMissingAsync(Ct);

            // One run holds the advisory lock and waits for the write, the other waits for the advisory lock.
            await WaitForLockWaitsAsync("relation = 'transformers'::regclass");
            await WaitForLockWaitsAsync("locktype = 'advisory'");
        }

        // Each month comes from one of the two runs, and none from both.
        var created = (await Task.WhenAll(first, second)).SelectMany(months => months).Order();
        Assert.Equal(AugustToMarch, created);
    }

    // The storage options of every month that exists as a table.
    private Task<List<string[]>> MonthTableOptionsAsync() => ListAsync<string[]>("""
        SELECT coalesce(reloptions, '{}') FROM pg_class
        WHERE relkind = 'r' AND relname LIKE 'voltage\_days\_%'
        """);
}
