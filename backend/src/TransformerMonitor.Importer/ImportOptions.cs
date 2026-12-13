using System.ComponentModel.DataAnnotations;

namespace TransformerMonitor.Importer;

// Bound from the "Import" section, e.g. Import__SourceFolder in the environment.
public class ImportOptions
{
    public const string SectionName = "Import";

    // Folder the JSON files arrive in. Every *.json file in it is imported, the oldest modification time first.
    // A relative path starts from the working directory.
    [Required]
    public string SourceFolder { get; set; } = "";

    // Folder the imported files are moved to, with their modification time in front of the name. Empty leaves
    // them in SourceFolder: the next run recognizes them by their content and skips them.
    public string? ProcessedFolder { get; set; }

    // Rows written per transaction: days, problems and conflicts; an item with none of them counts as one row. An
    // item is never split, so a batch ends with the item that reaches the limit. Larger batches import a little
    // faster but hold their locks longer: 5,000 rows took about 0.2 s per transaction.
    [Range(100, 10_000)]
    public int BatchRows { get; set; } = 5_000;

    // Refused at start: a file moved into SourceFolder itself would be found by every run and renamed once
    // more each time. An empty ProcessedFolder is fine: the files stay as they are, and runs skip them.
    public bool MovesFilesIntoSourceFolder()
    {
        if (string.IsNullOrWhiteSpace(SourceFolder) || string.IsNullOrWhiteSpace(ProcessedFolder))
            return false;
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return string.Equals(FullPath(SourceFolder), FullPath(ProcessedFolder), comparison);
    }

    private static string FullPath(string folder) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
}
