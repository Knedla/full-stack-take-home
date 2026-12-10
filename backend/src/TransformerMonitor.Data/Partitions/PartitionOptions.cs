using System.ComponentModel.DataAnnotations;

namespace TransformerMonitor.Data.Partitions;

// Monthly partitions of voltage_days, bound from the "Partitions" section.
public class PartitionOptions
{
    public const string SectionName = "Partitions";

    // First month with a partition; older readings are refused and reported.
    // The sample data starts here; production sets the start of its own history.
    public DateOnly OldestMonth { get; set; } = new(2026, 8, 1);

    // Months created ahead of the current one. The health check expects one fewer: a new month
    // begins before the daily run creates the month after it.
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

    // How long attaching a month waits for open writes into transformers (the foreign key), and indexing
    // an ended month for open writes into that month, before it gives up. Later writes queue behind it,
    // so the wait is short: the next run tries again, MonthsAhead months before the month is needed.
    // Not zero: PostgreSQL reads zero as no limit.
    [Range(typeof(TimeSpan), "00:00:00.1", "00:00:02", ParseLimitsInInvariantCulture = true)]
    public TimeSpan LockTimeout { get; set; } = TimeSpan.FromSeconds(1);
}
