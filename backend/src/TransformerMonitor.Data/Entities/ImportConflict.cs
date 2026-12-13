namespace TransformerMonitor.Data.Entities;

// An hour where two different valid voltages met (206, 207). Both are kept,
// so that another rule can be applied later without the old files.
public class ImportConflict
{
    public long Id { get; set; }
    public int ImportFileId { get; set; }
    public int ItemNo { get; set; }             // 1-based position of the transformer in the file
    public int TransformerId { get; set; }
    public DateTime At { get; set; }            // UTC hour
    public ImportIssueReason Reason { get; set; }

    // Class name of the resolver that chose the kept value; kept because the rules can change.
    public required string Resolution { get; set; }
    public float KeptVoltage { get; set; }
    public float RejectedVoltage { get; set; }
}
