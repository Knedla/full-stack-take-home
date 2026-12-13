using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using TransformerMonitor.Data.Partitions;
using TransformerMonitor.Importer;
using TransformerMonitor.Tests.Data;

namespace TransformerMonitor.Tests.Importer;

// The import as the task asks for it: run again it creates no duplicates, bad records are skipped or fixed and
// reported, and each reading lands at its UTC hour. Each test runs FolderImporter over a folder of its own, as one
// run of the importer does.
public class ImportTests(PostgresFixture postgres) : DatabaseTest(postgres)
{
    // Mid-August 2026, after every reading in the files: a reading after the current hour is refused.
    private readonly FakeTimeProvider time = new(Utc(2026, 8, 15));

    // The defaults: months from August 2026, three ahead of the current one.
    private readonly PartitionOptions partitions = new();

    // The day of the readings in the files.
    private static readonly DateOnly August1 = new(2026, 8, 1);

    // August to November 2026.
    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await using var db = NewContext();
        await new VoltagePartitions(db, partitions, time).CreateMissingAsync(Ct);
    }

    [Fact]
    public async Task Importing_again_creates_no_duplicates()
    {
        using var source = new SourceFolder();
        source.Write("readings.json", """
            [
              {
                "assetId": 1, "name": "T1", "region": "York", "health": "Good",
                "voltageReadings": [
                  { "timestamp": "2026-08-01T00:00:00Z", "voltage": "34000" },
                  { "timestamp": "2026-08-01T01:00:00Z", "voltage": "34100" }
                ]
              }
            ]
            """);
        await ImportAsync(source);
        // The same file again: known by its content, so skipped.
        await ImportAsync(source);

        Assert.Equal([(2, 0, 0)], await FileCountsAsync());
        Assert.Equal([(0, 34000), (1, 34100)], await HoursAsync(1, August1));

        // The file comes again, changed: 00:00 the same, another voltage at 01:00, and a new hour 02:00.
        source.Write("readings.json", """
            [
              {
                "assetId": 1, "name": "T1", "region": "York", "health": "Good",
                "voltageReadings": [
                  { "timestamp": "2026-08-01T00:00:00Z", "voltage": "34000" },
                  { "timestamp": "2026-08-01T01:00:00Z", "voltage": "34999" },
                  { "timestamp": "2026-08-01T02:00:00Z", "voltage": "34200" }
                ]
              }
            ]
            """);
        await ImportAsync(source);

        // Only 02:00 is added. 01:00 keeps the voltage it had, and the other one is recorded as a conflict.
        Assert.Equal([(0, 34000), (1, 34100), (2, 34200)], await HoursAsync(1, August1));
        Assert.Equal([(1, 207, Utc(2026, 8, 1, 1), 34100, 34999, "KeepDatabaseValueResolver")], await ConflictsAsync());
        // The changed content is a file of its own: one reading added, one the same, one conflicting.
        Assert.Equal([(2, 0, 0), (1, 1, 1)], await FileCountsAsync());
    }

    [Fact]
    public async Task Bad_records_are_skipped_or_fixed_and_reported()
    {
        // The problems found in sampledata.json, one of each (DESIGN.md, Data problems): a voltage that is not a
        // number, an hour twice with the same voltage and with another one, health with spaces, region null, and a
        // transformer twice, identical (223 in the sample, 2 here). Not in the sample: a name with spaces around it
        // and a region with two spaces inside (3).
        using var source = new SourceFolder();
        source.Write("problems.json", """
            [
              {
                "assetId": 1, "name": "T1", "region": null, "health": " Excellent ",
                "voltageReadings": [
                  { "timestamp": "2026-08-01T00:00:00Z", "voltage": "34000" },
                  { "timestamp": "2026-08-01T01:00:00Z", "voltage": "N/A" },
                  { "timestamp": "2026-08-01T02:00:00Z", "voltage": "34200" },
                  { "timestamp": "2026-08-01T02:00:00Z", "voltage": "34200" },
                  { "timestamp": "2026-08-01T03:00:00Z", "voltage": "34300" },
                  { "timestamp": "2026-08-01T03:00:00Z", "voltage": "34399" }
                ]
              },
              {
                "assetId": 2, "name": "T2", "region": "New York", "health": "Good",
                "voltageReadings": [{ "timestamp": "2026-08-01T00:00:00Z", "voltage": "33000" }]
              },
              {
                "assetId": 2, "name": "T2", "region": "New York", "health": "Good",
                "voltageReadings": [{ "timestamp": "2026-08-01T00:00:00Z", "voltage": "33000" }]
              },
              {
                "assetId": 3, "name": " T3 ", "region": " North  York ", "health": "Good",
                "voltageReadings": []
              }
            ]
            """);
        await ImportAsync(source);

        // Stored. Health 5 is Excellent, without the spaces, and 4 is Good. Name and region of 3 without the spaces
        // around them, and with one space inside. New York already has one space: stored as it is and not reported,
        // even though the normalizer returns a new string for it.
        Assert.Equal([(1, "T1", null, 5), (2, "T2", "New York", 4), (3, "T3", "North York", 4)],
            await TransformersAsync());
        // 01:00 has no number, 02:00 is stored once, and 03:00 keeps the first of its two voltages.
        Assert.Equal([(0, 34000), (2, 34200), (3, 34300)], await HoursAsync(1, August1));
        Assert.Equal([(0, 33000)], await HoursAsync(2, August1));

        // Reported, each with the value from the file and the resolver that handled it.
        Assert.Equal(
        [
            (1, 104, "\" Excellent \"", "UseFixedValueResolver"),
            (1, 106, "null", "StoreWithoutValueResolver"),
            (3, 105, "2", "KeepItemResolver"),     // the value is the item that had transformer 2 first
            (4, 108, "\" North  York \"", "UseFixedValueResolver"),
            (4, 109, "\" T3 \"", "UseFixedValueResolver"),
        ], await IssuesAsync());
        Assert.Equal(
        [
            (1, 2, 204, Utc(2026, 8, 1, 1), "\"N/A\"", "SkipReadingResolver"),
            (1, 4, 205, Utc(2026, 8, 1, 2), "\"2026-08-01T02:00:00Z\"", "KeepFirstResolver"),
        ], await ReadingIssuesAsync());
        Assert.Equal([(1, 206, Utc(2026, 8, 1, 3), 34300, 34399, "KeepFirstResolver")], await ConflictsAsync());

        // Added: 00:00, 02:00 and 03:00 of transformer 1, and 00:00 of transformer 2. The same: the second 02:00 and
        // the hour of transformer 2 again. Conflicting: the second 03:00.
        Assert.Equal([(4, 2, 1)], await FileCountsAsync());
    }

    [Fact]
    public async Task Readings_are_stored_at_their_UTC_hour()
    {
        using var source = new SourceFolder();
        source.Write("readings.json", """
            [
              {
                "assetId": 1, "name": "T1", "region": "York", "health": "Good",
                "voltageReadings": [
                  { "timestamp": "2026-08-01T00:00:00Z", "voltage": "34000" },
                  { "timestamp": "2026-08-01T23:00:00Z", "voltage": "34023" },
                  { "timestamp": "2026-08-02T02:00:00+02:00", "voltage": "34100" }
                ]
              }
            ]
            """);
        await ImportAsync(source);

        // A day is a UTC day, and hour 0 is midnight UTC: 02:00 at +02:00 is midnight on August 2. A reading placed
        // by the machine's local time shows only on a machine outside UTC, e.g. in Belgrade (+02:00 in August).
        Assert.Equal([(0, 34000), (23, 34023)], await HoursAsync(1, August1));
        Assert.Equal([(0, 34100)], await HoursAsync(1, new DateOnly(2026, 8, 2)));
    }

    // Imports the folder as one run of the importer does. A file that fails fails the test.
    private async Task ImportAsync(SourceFolder source)
    {
        await using var db = NewContext();
        var importer = new FolderImporter(db, new ImportOptions { SourceFolder = source.Path }, partitions, time,
            new TestOutputLogger<FolderImporter>());
        Assert.True(await importer.RunAsync(Ct), "The import failed; the importer's log is in the test output.");
    }

    // The hours of a stored day that have a reading, with their voltages. Hour 0 is midnight UTC.
    private async Task<List<(int Hour, float Voltage)>> HoursAsync(int transformerId, DateOnly day)
    {
        await using var db = NewContext();
        var voltages = await db.VoltageDays
            .Where(d => d.TransformerId == transformerId && d.Day == day)
            .Select(d => d.Voltages)
            .SingleOrDefaultAsync(Ct) ?? [];
        return voltages.Index().Where(h => h.Item is not null).Select(h => (h.Index, h.Item!.Value)).ToList();
    }

    private async Task<List<(int Id, string? Name, string? Region, int? Health)>> TransformersAsync()
    {
        await using var db = NewContext();
        return (await db.Transformers.OrderBy(t => t.Id).ToListAsync(Ct))
            .Select(t => (t.Id, t.Name, t.Region, (int?)t.Health))
            .ToList();
    }

    // Per file, in the order imported: readings that went into an empty hour, that met the same voltage, and
    // that met another one.
    private async Task<List<(long Added, long Same, long Conflicting)>> FileCountsAsync()
    {
        await using var db = NewContext();
        return (await db.ImportFiles.OrderBy(f => f.Id).ToListAsync(Ct))
            .Select(f => (f.ReadingsAdded, f.ReadingsSame, f.ReadingsConflicting))
            .ToList();
    }

    private async Task<List<(int ItemNo, int Reason, string? Value, string Resolution)>> IssuesAsync()
    {
        await using var db = NewContext();
        return (await db.ImportIssues.OrderBy(i => i.ItemNo).ThenBy(i => i.Reason).ToListAsync(Ct))
            .Select(i => (i.ItemNo, (int)i.Reason, i.Value, i.Resolution))
            .ToList();
    }

    private async Task<List<(int ItemNo, int ReadingNo, int Reason, DateTimeOffset? At, string? Value, string Resolution)>>
        ReadingIssuesAsync()
    {
        await using var db = NewContext();
        return (await db.ImportReadingIssues.OrderBy(i => i.ItemNo).ThenBy(i => i.ReadingNo).ThenBy(i => i.Reason)
                .ToListAsync(Ct))
            .Select(i => (i.ItemNo, i.ReadingNo, (int)i.Reason, i.At is { } at ? new DateTimeOffset(at) : (DateTimeOffset?)null,
                i.Value, i.Resolution))
            .ToList();
    }

    // Kept is the voltage the hour has, rejected the other one.
    private async Task<List<(int ItemNo, int Reason, DateTimeOffset At, float Kept, float Rejected, string Resolution)>>
        ConflictsAsync()
    {
        await using var db = NewContext();
        return (await db.ImportConflicts.OrderBy(c => c.ItemNo).ThenBy(c => c.At).ToListAsync(Ct))
            .Select(c => (c.ItemNo, (int)c.Reason, new DateTimeOffset(c.At), c.KeptVoltage, c.RejectedVoltage,
                c.Resolution))
            .ToList();
    }

    // The folder a test's files arrive in, deleted with them when the test ends.
    private sealed class SourceFolder : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("transformer-import-").FullName;

        public void Write(string fileName, string json) => File.WriteAllText(System.IO.Path.Combine(Path, fileName), json);

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }

    // Writes the importer's log into the test output, which the runner shows when the test fails: the importer
    // catches the error of a file, logs it and goes on, so the log is where the reason is.
    private sealed class TestOutputLogger<T> : ILogger<T>
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            TestContext.Current.TestOutputHelper?.WriteLine(exception is null
                ? $"{logLevel}: {formatter(state, null)}"
                : $"{logLevel}: {formatter(state, exception)}{Environment.NewLine}{exception}");
    }
}
