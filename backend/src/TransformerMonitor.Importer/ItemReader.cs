using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using TransformerMonitor.Data.Entities;
using TransformerMonitor.Importer.Issues;

namespace TransformerMonitor.Importer;

// Reads the transformer items of one file. Every problem goes to the resolver of its reason and is recorded with
// the value that caused it (IssueValue); what the resolvers leave is what gets written. Readings are accepted
// from oldestHour to latestHour, both UTC.
internal sealed partial class ItemReader(DateTime oldestHour, DateTime latestHour)
{
    // The file format.
    private const string AssetIdProperty = "assetId";
    private const string NameProperty = "name";
    private const string RegionProperty = "region";
    private const string HealthProperty = "health";
    private const string ReadingsProperty = "voltageReadings";
    private const string TimestampProperty = "timestamp";
    private const string VoltageProperty = "voltage";

    private const int HoursPerDay = 24;

    // ISO 8601 with Z or a UTC offset. A time without either is read as UTC and reported (208).
    private static readonly string[] ZonedFormats =
    [
        "yyyy-MM-dd'T'HH:mm:ss'Z'", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'", "yyyy-MM-dd'T'HH:mm'Z'",
        "yyyy-MM-dd'T'HH:mm:sszzz", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz", "yyyy-MM-dd'T'HH:mmzzz",
    ];
    private static readonly string[] ZonelessFormats =
    [
        "yyyy-MM-dd'T'HH:mm:ss", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF", "yyyy-MM-dd'T'HH:mm",
    ];

    private static readonly Dictionary<string, Health> HealthByName =
        Enum.GetValues<Health>().ToDictionary(health => health.ToString());
    private static readonly Dictionary<string, Health> HealthByNameIgnoringCase =
        new(HealthByName, StringComparer.OrdinalIgnoreCase);

    // The number of the first imported item of each assetId, to report a later one (105).
    private readonly Dictionary<int, int> firstItems = [];

    public ItemDraft Read(JsonElement element, int itemNo)
    {
        var item = new ItemDraft(itemNo);
        if (element.ValueKind != JsonValueKind.Object)
        {
            ReportItem(item, ImportIssueReason.MalformedItem, IssueValue.Of(element));
            item.Skip();    // nothing in it can be read
            return item;
        }

        if (!element.TryGetProperty(AssetIdProperty, out var assetId)
            || assetId.ValueKind != JsonValueKind.Number || !assetId.TryGetInt32(out var id))
        {
            ReportItem(item, ImportIssueReason.InvalidAssetId, IssueValue.Of(element, AssetIdProperty));
            item.Skip();    // a transformer is known by its assetId only
            return item;
        }
        item.AssetId = id;

        if (firstItems.TryGetValue(id, out var firstItem))
            ReportItem(item, ImportIssueReason.DuplicateTransformer, firstItem.ToString(CultureInfo.InvariantCulture));

        // Each step runs only while no resolver has skipped the item.
        if (!item.Skipped)
            ReadText(element, item, NameProperty, ImportIssueReason.InvalidName, ImportIssueReason.NameNormalized,
                name => item.Name = name);
        if (!item.Skipped)
            ReadText(element, item, RegionProperty, ImportIssueReason.InvalidRegion, ImportIssueReason.RegionNormalized,
                region => item.Region = region);
        if (!item.Skipped)
            ReadHealth(element, item);
        if (!item.Skipped)
            ReadReadings(element, item);

        if (!item.Skipped)
            firstItems.TryAdd(id, itemNo);
        return item;
    }

    // Name and region: stored when valid, otherwise reported (102, 106). A text that TextNormalizer changes is
    // fixed and reported (109, 108). Compared by value: the normalizer may return a new string with the same text.
    private static void ReadText(JsonElement element, ItemDraft item, string property, ImportIssueReason invalid,
        ImportIssueReason normalized, Action<string?> store)
    {
        if (!TryGetText(element, property, out var text))
        {
            ReportItem(item, invalid, IssueValue.Of(element, property), storeWithoutValue: () => store(null));
            return;
        }
        var fixedText = TextNormalizer.Normalize(text);
        if (fixedText == text)
            store(text);
        else
            ReportItem(item, normalized, IssueValue.Of(element, property),
                storeWithoutValue: () => store(null), useFixedValue: () => store(fixedText));
    }

    // Health: one of the five names. A text that TextNormalizer changes or another letter case is fixed and
    // reported (104).
    private static void ReadHealth(JsonElement element, ItemDraft item)
    {
        if (!element.TryGetProperty(HealthProperty, out var value) || !TryGetString(value, out var text))
            ReportItem(item, ImportIssueReason.InvalidHealth, IssueValue.Of(element, HealthProperty),
                storeWithoutValue: () => item.Health = null);
        else if (HealthByName.TryGetValue(text, out var health))
            item.Health = health;
        else if (HealthByNameIgnoringCase.TryGetValue(TextNormalizer.Normalize(text), out var fixedHealth))
            ReportItem(item, ImportIssueReason.HealthNormalized, IssueValue.Of(value),
                storeWithoutValue: () => item.Health = null, useFixedValue: () => item.Health = fixedHealth);
        else
            ReportItem(item, ImportIssueReason.InvalidHealth, IssueValue.Of(value),
                storeWithoutValue: () => item.Health = null);
    }

    private void ReadReadings(JsonElement element, ItemDraft item)
    {
        if (!element.TryGetProperty(ReadingsProperty, out var readings) || readings.ValueKind != JsonValueKind.Array)
        {
            // Without readings there is nothing more to leave out.
            ReportItem(item, ImportIssueReason.InvalidReadings, IssueValue.Of(element, ReadingsProperty),
                storeWithoutValue: static () => { });
            return;
        }

        // The first voltage of each UTC hour; a later reading of the same hour is a duplicate (205, 206).
        var hours = new Dictionary<DateTime, float>();
        var reading = new ReadingState();
        foreach (var value in readings.EnumerateArray())
        {
            reading.Next();
            var read = ReadReading(value, item, reading);
            if (item.Skipped)
                return;
            if (read is not { } hour)
                continue;

            if (hours.TryGetValue(hour.At, out var first))
            {
                ReportDuplicate(value, item, reading, hour.At, first, hour.Voltage);
                if (item.Skipped)
                    return;
            }
            else
            {
                hours.Add(hour.At, hour.Voltage);
            }
        }
        AddDays(item, hours);
    }

    // The UTC hour and voltage of one reading, or null when the reading is not imported.
    private (DateTime At, float Voltage)? ReadReading(JsonElement value, ItemDraft item, ReadingState reading)
    {
        if (value.ValueKind != JsonValueKind.Object)
        {
            ReportReading(item, reading, ImportIssueReason.MalformedReading, IssueValue.Of(value));
            return null;
        }

        if (ReadTimestamp(value, item, reading) is not { } at)
            return null;

        if (!value.TryGetProperty(VoltageProperty, out var voltageValue)
            || !TryGetVoltage(voltageValue, out var voltage, out var plain))
        {
            ReportReading(item, reading, ImportIssueReason.InvalidVoltage, IssueValue.Of(value, VoltageProperty));
            return null;
        }
        if (!plain)
        {
            if (ReadNormalizedVoltage(voltageValue, item, reading, voltage) is not { } fixedVoltage)
                return null;
            voltage = fixedVoltage;
        }
        if (voltage < 0)
        {
            ReportReading(item, reading, ImportIssueReason.NegativeVoltage, IssueValue.Of(voltageValue));
            return null;
        }
        return (at, voltage == 0 ? 0 : voltage);    // -0 is stored as 0
    }

    // The reading's UTC hour, or null when the reading is not imported. Once the time is read it is kept in
    // reading.At, so that the problems found after that are recorded with it.
    private DateTime? ReadTimestamp(JsonElement value, ItemDraft item, ReadingState reading)
    {
        DateTime at;
        if (!value.TryGetProperty(TimestampProperty, out var timestamp) || !TryGetString(timestamp, out var text))
        {
            ReportReading(item, reading, ImportIssueReason.InvalidTimestamp, IssueValue.Of(value, TimestampProperty));
            return null;
        }
        if (TryParseUtc(text, ZonedFormats, out var utc))
        {
            at = utc;
        }
        else if (TryParseUtc(text, ZonelessFormats, out var assumedUtc))
        {
            if (ReadWithoutZone(timestamp, item, reading, assumedUtc) is not { } fixedAt)
                return null;
            at = fixedAt;
        }
        else
        {
            ReportReading(item, reading, ImportIssueReason.InvalidTimestamp, IssueValue.Of(timestamp));
            return null;
        }
        reading.At = at;

        if (at.Ticks % TimeSpan.TicksPerHour != 0)
        {
            ReportReading(item, reading, ImportIssueReason.TimestampNotOnHour, IssueValue.Of(timestamp));
            return null;
        }
        // Before the oldest partition there is no month to write it to; after the current UTC hour it has not
        // happened yet.
        if (at < oldestHour || at > latestHour)
        {
            ReportReading(item, reading, ImportIssueReason.TimestampOutOfRange, IssueValue.Of(timestamp));
            return null;
        }
        return at;
    }

    // A time without zone (208), used as UTC if the resolver takes the fix. In a method of its own, so that
    // only this case pays for the closure.
    private static DateTime? ReadWithoutZone(JsonElement timestamp, ItemDraft item, ReadingState reading,
        DateTime assumedUtc)
    {
        reading.At = assumedUtc;
        ReportReading(item, reading, ImportIssueReason.TimestampWithoutZone, IssueValue.Of(timestamp),
            useFixedValue: () => reading.FixedAt = assumedUtc);
        return reading.Skipped ? null : reading.FixedAt;
    }

    // A voltage not written as a plain number (210), used as read if the resolver takes the fix. In a method of its
    // own, so that only this case pays for the closure.
    private static float? ReadNormalizedVoltage(JsonElement voltageValue, ItemDraft item, ReadingState reading,
        float voltage)
    {
        ReportReading(item, reading, ImportIssueReason.VoltageNormalized, IssueValue.Of(voltageValue),
            useFixedValue: () => reading.FixedVoltage = voltage);
        return reading.Skipped ? null : reading.FixedVoltage;
    }

    // A second reading of an hour. With the same voltage (205) it is a problem of the reading; with another one
    // (206) a conflict, recorded with both voltages. A conflict is recorded even if its resolver skips the item,
    // as every other problem is.
    private static void ReportDuplicate(JsonElement value, ItemDraft item, ReadingState reading, DateTime at,
        float first, float voltage)
    {
        if (voltage == first)
        {
            ReportReading(item, reading, ImportIssueReason.DuplicateSameValue, IssueValue.Of(value, TimestampProperty));
            return;
        }
        var resolution = Resolve(item, reading, ImportIssueReason.DuplicateDifferentValue);
        item.Conflicts.Add(new ConflictDraft(at, first, voltage, resolution));
    }

    // One row per UTC day, each array cut after its last reading.
    private static void AddDays(ItemDraft item, Dictionary<DateTime, float> hours)
    {
        if (hours.Count == 0)
            return;

        var days = new SortedDictionary<DateOnly, float?[]>();
        foreach (var (at, voltage) in hours)
        {
            var day = DateOnly.FromDateTime(at);
            if (!days.TryGetValue(day, out var voltages))
                days.Add(day, voltages = new float?[HoursPerDay]);
            voltages[at.Hour] = voltage;
        }
        foreach (var (day, voltages) in days)
        {
            var length = Array.FindLastIndex(voltages, voltage => voltage.HasValue) + 1;
            item.Days.Add(new DayDraft(day, length == HoursPerDay ? voltages : voltages[..length]));
        }

        item.Readings = hours.Count;
        item.FirstReadingAt = hours.Keys.Min();
        item.LastReadingAt = hours.Keys.Max();
    }

    // A problem of the item itself (1xx), recorded with the value that caused it.
    private static void ReportItem(ItemDraft item, ImportIssueReason reason, string? value,
        Action? storeWithoutValue = null, Action? useFixedValue = null)
    {
        var resolution = Resolve(item, null, reason, storeWithoutValue, useFixedValue);
        item.Issues.Add(new IssueDraft(reason, value, resolution));
    }

    // A problem of the reading being read (2xx), recorded with the value that caused it, its position and its time.
    private static void ReportReading(ItemDraft item, ReadingState reading, ImportIssueReason reason, string? value,
        Action? useFixedValue = null)
    {
        var resolution = Resolve(item, reading, reason, useFixedValue: useFixedValue);
        item.ReadingIssues.Add(new ReadingIssueDraft(reading.No, reason, reading.At, value, resolution));
    }

    // Hands a problem to the resolver of its reason and returns the resolver's class name, recorded with the problem.
    private static string Resolve(ItemDraft item, ReadingState? reading, ImportIssueReason reason,
        Action? storeWithoutValue = null, Action? useFixedValue = null)
    {
        var resolver = IssueResolverFactory.For(reason);
        resolver.Resolve(new IssueContext(reason, item.Skip, reading is null ? null : reading.Skip,
            storeWithoutValue, useFixedValue));
        return resolver.GetType().Name;
    }

    // A string PostgreSQL can store as text: at least one visible character, and no NUL.
    private static bool TryGetText(JsonElement element, string property, [NotNullWhen(true)] out string? text)
    {
        text = null;
        if (!element.TryGetProperty(property, out var value) || !TryGetString(value, out var candidate)
            || string.IsNullOrWhiteSpace(candidate) || candidate.Contains('\0'))
            return false;
        text = candidate;
        return true;
    }

    // False when the value is not a string, or holds a lone surrogate (e.g. "\uD800"), which .NET cannot read.
    private static bool TryGetString(JsonElement value, [NotNullWhen(true)] out string? text)
    {
        text = null;
        if (value.ValueKind != JsonValueKind.String)
            return false;
        try
        {
            text = value.GetString()!;
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    // A finite number, as a JSON number or as a string such as "34764". A string is plain when it is written like
    // "-34108.6"; white space around it, a plus sign, an exponent or a point without digits on both sides are read
    // too, but not plain (210).
    private static bool TryGetVoltage(JsonElement value, out float voltage, out bool plain)
    {
        voltage = 0;
        plain = true;
        if (value.ValueKind == JsonValueKind.Number)
            return value.TryGetSingle(out voltage) && float.IsFinite(voltage);
        if (!TryGetString(value, out var text)
            || !float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out voltage)
            || !float.IsFinite(voltage))
            return false;
        plain = PlainNumber().IsMatch(text);
        return true;
    }

    // \z and not $, which would also match before a line break at the end.
    [GeneratedRegex(@"\A-?[0-9]+(\.[0-9]+)?\z")]
    private static partial Regex PlainNumber();

    private static bool TryParseUtc(string text, string[] formats, out DateTime utc)
    {
        var parsed = DateTimeOffset.TryParseExact(text, formats, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal, out var value);
        utc = value.UtcDateTime;
        return parsed;
    }

    // The reading being read: where it is, its time once read, and what the resolvers' actions did to it.
    private sealed class ReadingState
    {
        public int No { get; private set; }         // 1-based position in voltageReadings
        public DateTime? At { get; set; }           // UTC; null until the timestamp is read
        public bool Skipped { get; private set; }
        public DateTime? FixedAt { get; set; }
        public float? FixedVoltage { get; set; }

        public void Skip() => Skipped = true;

        // Starts the next reading of the array.
        public void Next()
        {
            No++;
            At = null;
            Skipped = false;
            FixedAt = null;
            FixedVoltage = null;
        }
    }
}
