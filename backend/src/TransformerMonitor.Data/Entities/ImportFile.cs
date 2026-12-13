namespace TransformerMonitor.Data.Entities;

// One row per imported file.
public class ImportFile
{
    public int Id { get; set; }
    public required string FileName { get; set; }
    public required byte[] Sha256 { get; set; } // of the content, so the same file is not imported twice
    public DateTime StartedAt { get; set; }     // UTC
    public DateTime? FinishedAt { get; set; }   // UTC; null while running or after a crash
    public string? Error { get; set; }          // why the import failed
    public string? ProcessedFileName { get; set; } // name in ProcessedFolder; null if the file was not moved

    // Written in the transaction of each batch, so a restart goes on after the last finished item.
    public int ItemsDone { get; set; }             // items finished, skipped ones included
    public long ReadingsAdded { get; set; }        // written into an empty hour
    public long ReadingsSame { get; set; }         // the hour already had the same value
    public long ReadingsConflicting { get; set; }  // the hour already had another value, which stayed (206, 207)

    // UTC range of the readings imported from the file; null if there were none.
    public DateTime? FirstReadingAt { get; set; }
    public DateTime? LastReadingAt { get; set; }
}
