using TransformerMonitor.Data.Entities;

namespace TransformerMonitor.Importer.Issues;

// Which resolver handles each reason: the only place where the rules are set. Resolvers keep no state,
// so each is created once and shared.
public static class IssueResolverFactory
{
    private static readonly IIssueResolver SkipItem = new SkipItemResolver();
    private static readonly IIssueResolver SkipReading = new SkipReadingResolver();
    private static readonly IIssueResolver StoreWithoutValue = new StoreWithoutValueResolver();
    private static readonly IIssueResolver UseFixedValue = new UseFixedValueResolver();
    private static readonly IIssueResolver KeepItem = new KeepItemResolver();
    private static readonly IIssueResolver KeepFirst = new KeepFirstResolver();
    private static readonly IIssueResolver KeepDatabaseValue = new KeepDatabaseValueResolver();

    public static IIssueResolver For(ImportIssueReason reason) => reason switch
    {
        ImportIssueReason.MalformedItem => SkipItem,
        ImportIssueReason.InvalidAssetId => SkipItem,
        ImportIssueReason.InvalidName => StoreWithoutValue,
        ImportIssueReason.InvalidHealth => StoreWithoutValue,
        ImportIssueReason.HealthNormalized => UseFixedValue,
        ImportIssueReason.DuplicateTransformer => KeepItem,
        ImportIssueReason.InvalidRegion => StoreWithoutValue,
        ImportIssueReason.InvalidReadings => StoreWithoutValue,
        ImportIssueReason.RegionNormalized => UseFixedValue,
        ImportIssueReason.NameNormalized => UseFixedValue,
        ImportIssueReason.MalformedReading => SkipReading,
        ImportIssueReason.InvalidTimestamp => SkipReading,
        ImportIssueReason.TimestampNotOnHour => SkipReading,
        ImportIssueReason.TimestampOutOfRange => SkipReading,
        ImportIssueReason.InvalidVoltage => SkipReading,
        ImportIssueReason.DuplicateSameValue => KeepFirst,
        ImportIssueReason.DuplicateDifferentValue => KeepFirst,
        ImportIssueReason.DiffersFromDatabase => KeepDatabaseValue,
        ImportIssueReason.TimestampWithoutZone => UseFixedValue,
        ImportIssueReason.NegativeVoltage => SkipReading,
        ImportIssueReason.VoltageNormalized => UseFixedValue,
        _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, "No resolver handles this reason."),
    };
}
