namespace TransformerMonitor.Data.Entities;

// What the importer skipped or fixed: one row per file, transformer item and reason.
public class ImportIssue
{
    public long Id { get; set; }                // long: a bad file can add a row per transformer
    public int ImportFileId { get; set; }
    public int ItemNo { get; set; }             // 1-based position of the transformer in the file
    public int? AssetId { get; set; }           // null if missing or invalid
    public ImportIssueReason Reason { get; set; }

    // How many times the reason occurs in the item, and one case as it appears in the file.
    public int Occurrences { get; set; }
    public required string Example { get; set; }
}
