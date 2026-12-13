namespace TransformerMonitor.Data.Entities;

// What the importer skipped or fixed in one reading (2xx): one row per reading and reason. The conflicts 206 and
// 207 are in import_conflicts.
public class ImportReadingIssue
{
    // The key. A reading can have two reasons, e.g. a time without zone (208) and an invalid voltage (204).
    public int ImportFileId { get; set; }
    public int ItemNo { get; set; }             // 1-based position of the transformer in the file
    public int ReadingNo { get; set; }          // 1-based position of the reading in voltageReadings
    public ImportIssueReason Reason { get; set; }

    public int AssetId { get; set; }            // readings are read only after a valid assetId
    public DateTime? At { get; set; }           // the reading's time in UTC; null if its timestamp cannot be read

    // What caused it, as raw JSON from the file (see ImportIssueReason). Null if the reading does not have the
    // property. The importer cuts long values.
    public string? Value { get; set; }

    // Class name of the resolver that handled it; kept because the rules can change.
    public required string Resolution { get; set; }
}
