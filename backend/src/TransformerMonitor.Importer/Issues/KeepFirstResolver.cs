namespace TransformerMonitor.Importer.Issues;

// The first reading of the hour in the item stays; this later one is not imported.
public sealed class KeepFirstResolver : IIssueResolver
{
    public void Resolve(IssueContext issue) => issue.SkipReading();
}
