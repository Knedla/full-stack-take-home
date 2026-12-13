using TransformerMonitor.Data.Entities;

namespace TransformerMonitor.Importer;

// What is written for one transformer item of the file, and the problems found in it.
internal sealed class ItemDraft(int itemNo)
{
    public int ItemNo { get; } = itemNo;        // 1-based position in the file
    public bool Skipped { get; private set; }

    // Null when the item has no valid value; a known transformer then keeps its own.
    public int? AssetId { get; set; }
    public string? Name { get; set; }
    public string? Region { get; set; }
    public Health? Health { get; set; }

    // One row per UTC day, ordered by day. Voltages[h] is hour h, cut after the last reading of the day.
    public List<DayDraft> Days { get; } = [];
    public int Readings { get; set; }           // hours with a reading, over all days
    public DateTime? FirstReadingAt { get; set; }
    public DateTime? LastReadingAt { get; set; }

    // Problems of the item itself (import_issues), each reason at most once.
    public List<IssueDraft> Issues { get; } = [];

    // Problems of its readings (import_reading_issues), one per reading and reason.
    public List<ReadingIssueDraft> ReadingIssues { get; } = [];

    // Hours the item has twice with different voltages (import_conflicts).
    public List<ConflictDraft> Conflicts { get; } = [];

    // Rows the item adds to its batch: days, problems and conflicts. One that adds none of them still writes its
    // transformer, so it counts as one row.
    public int Rows => Math.Max(1, Days.Count + Issues.Count + ReadingIssues.Count + Conflicts.Count);

    public void Skip() => Skipped = true;
}

internal sealed record DayDraft(DateOnly Day, float?[] Voltages);

internal sealed record IssueDraft(ImportIssueReason Reason, string? Value, string Resolution);

// ReadingNo is the 1-based position in voltageReadings; At is null when the timestamp could not be read.
internal sealed record ReadingIssueDraft(int ReadingNo, ImportIssueReason Reason, DateTime? At, string? Value,
    string Resolution);

internal sealed record ConflictDraft(DateTime At, float KeptVoltage, float RejectedVoltage, string Resolution);
