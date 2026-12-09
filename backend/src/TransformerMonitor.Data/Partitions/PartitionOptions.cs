using System.ComponentModel.DataAnnotations;

namespace TransformerMonitor.Data.Partitions;

// Monthly partitions of voltage_days, bound from the "Partitions" section.
public class PartitionOptions
{
    public const string SectionName = "Partitions";

    // First month with a partition; older readings are refused and reported.
    // The sample data starts here; production sets the start of its own history.
    public DateOnly OldestMonth { get; set; } = new(2026, 8, 1);

    // Months created ahead of the current one.
    [Range(1, 24)]
    public int MonthsAhead { get; set; } = 3;

    // Days after a month ends before it is closed.
    [Range(0, 31)]
    public int CloseAfterDays { get; set; } = 2;

    // Percent of each page a new month fills. The free rest keeps the hourly updates HOT.
    [Range(10, 100)]
    public int TableFillFactor { get; set; } = 85;

    // Percent of each index page of a closed month. Full pages are fewer pages for the
    // charts to read, and a closed month gets only rare late readings.
    [Range(10, 100)]
    public int IndexFillFactor { get; set; } = 100;

    // Creating a month locks all of voltage_days, even against reads, so it waits for the lock
    // only this long and then tries again. Not zero: PostgreSQL reads zero as no limit.
    [Range(typeof(TimeSpan), "00:00:00.1", "00:01:00", ParseLimitsInInvariantCulture = true)]
    public TimeSpan LockTimeout { get; set; } = TimeSpan.FromSeconds(1);

    // Tries in all, the first one included.
    [Range(1, 10)]
    public int LockAttempts { get; set; } = 3;

    // Pause between two tries.
    [Range(typeof(TimeSpan), "00:00:00", "00:01:00", ParseLimitsInInvariantCulture = true)]
    public TimeSpan LockRetryDelay { get; set; } = TimeSpan.FromSeconds(1);
}
