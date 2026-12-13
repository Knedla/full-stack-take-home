using System.Runtime.CompilerServices;
using TransformerMonitor.Data.Entities;

namespace TransformerMonitor.Importer.Issues;

// One problem as its resolver sees it. The reader offers the actions that fit where the problem was found;
// calling one it did not offer is a mistake in IssueResolverFactory and stops the import.
public sealed class IssueContext(
    ImportIssueReason reason,
    Action? skipItem = null,
    Action? skipReading = null,
    Action? storeWithoutValue = null,
    Action? useFixedValue = null)
{
    public ImportIssueReason Reason { get; } = reason;

    // The whole item is left out.
    public void SkipItem() => Run(skipItem);

    // Only this reading is left out.
    public void SkipReading() => Run(skipReading);

    // The transformer is stored without this value: a new one gets none, a known one keeps its own.
    public void StoreWithoutValue() => Run(storeWithoutValue);

    // The value as the reader fixed it is stored, e.g. health in its exact case or a time without zone as UTC.
    public void UseFixedValue() => Run(useFixedValue);

    private void Run(Action? action, [CallerMemberName] string name = "") =>
        (action ?? throw new InvalidOperationException($"{name} is not possible for {Reason}."))();
}
