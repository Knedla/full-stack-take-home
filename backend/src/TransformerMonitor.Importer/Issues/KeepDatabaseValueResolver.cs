namespace TransformerMonitor.Importer.Issues;

// The database keeps the value it had. The write only fills empty hours, so the problem is found after the
// write and nothing is left to do.
public sealed class KeepDatabaseValueResolver : IIssueResolver
{
    public void Resolve(IssueContext issue)
    {
    }
}
