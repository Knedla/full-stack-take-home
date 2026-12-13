namespace TransformerMonitor.Importer.Issues;

// Decides what happens to the item or reading a problem was found in. Its class name is stored with every
// problem it handled, so the records still say which rule applied after the rules change.
public interface IIssueResolver
{
    void Resolve(IssueContext issue);
}
