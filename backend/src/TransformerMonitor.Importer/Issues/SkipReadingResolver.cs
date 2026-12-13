namespace TransformerMonitor.Importer.Issues;

// The reading is not imported; the rest of the item is.
public sealed class SkipReadingResolver : IIssueResolver
{
    public void Resolve(IssueContext issue) => issue.SkipReading();
}
