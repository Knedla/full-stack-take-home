namespace TransformerMonitor.Data.Entities;

// What the importer skipped or fixed in a transformer item (1xx): one row per file, item and reason.
public class ImportIssue
{
    public long Id { get; set; }                // long: a bad file can add a row per transformer
    public int ImportFileId { get; set; }
    public int ItemNo { get; set; }             // 1-based position of the transformer in the file
    public int? AssetId { get; set; }           // null if missing or invalid
    public ImportIssueReason Reason { get; set; }

    // What caused it, as raw JSON from the file (see ImportIssueReason), so the type and an empty or blank text
    // show: "17" against 17, "" against "  ". Null if the item does not have the property. The importer cuts
    // long values.
    public string? Value { get; set; }

    // Class name of the resolver that handled it; kept because the rules can change.
    public required string Resolution { get; set; }
}
