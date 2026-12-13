namespace TransformerMonitor.Importer.Issues;

// The item is not imported, e.g. without an assetId there is no transformer to write it to.
public sealed class SkipItemResolver : IIssueResolver
{
    public void Resolve(IssueContext issue) => issue.SkipItem();
}
