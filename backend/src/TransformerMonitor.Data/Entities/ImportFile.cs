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

    // UTC range of the readings imported from the file; null if there were none.
    public DateTime? FirstReadingAt { get; set; }
    public DateTime? LastReadingAt { get; set; }
}
