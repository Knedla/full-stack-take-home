namespace TransformerMonitor.Importer.Issues;

// The item is imported like any other. A repeated transformer's readings meet the earlier item's in the
// database, where the first value of an hour stays.
public sealed class KeepItemResolver : IIssueResolver
{
    public void Resolve(IssueContext issue)
    {
    }
}
