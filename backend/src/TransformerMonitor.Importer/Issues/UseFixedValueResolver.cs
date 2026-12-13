namespace TransformerMonitor.Importer.Issues;

// The value is imported as the reader fixed it, because the fix leaves no doubt what was meant.
public sealed class UseFixedValueResolver : IIssueResolver
{
    public void Resolve(IssueContext issue) => issue.UseFixedValue();
}
