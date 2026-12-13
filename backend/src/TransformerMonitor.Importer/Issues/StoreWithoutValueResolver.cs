namespace TransformerMonitor.Importer.Issues;

// The transformer is imported without the value: only the assetId is required.
public sealed class StoreWithoutValueResolver : IIssueResolver
{
    public void Resolve(IssueContext issue) => issue.StoreWithoutValue();
}
