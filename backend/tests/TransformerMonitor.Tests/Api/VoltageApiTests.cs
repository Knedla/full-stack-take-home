using Microsoft.Extensions.Time.Testing;
using TransformerMonitor.Api.Voltage;
using TransformerMonitor.Data;
using TransformerMonitor.Data.Entities;
using TransformerMonitor.Data.Partitions;
using TransformerMonitor.Tests.Data;

namespace TransformerMonitor.Tests.Api;

// GET /api/voltage. Hour points come from the day's array of readings, day points from the day values the
// database keeps next to it.
public class VoltageApiTests(PostgresFixture postgres, ApiFixture api) : ApiTest(postgres, api)
{
    [Fact]
    public async Task The_hour_chart_has_the_hours_with_a_reading_from_from_up_to_to_in_a_series_per_known_id()
    {
        // 22:00 to 02:00, across midnight. 999 is no transformer.
        var chart = await GetAsync<VoltageChart>(
            "/api/voltage?ids=22&ids=999&ids=21&from=2026-08-01T22:00:00Z&to=2026-08-02T02:00:00Z&bucket=Hour");

        // In the order of the request, without 999.
        Assert.Equal([22, 21], chart.Series.Select(series => series.TransformerId));
        Assert.Equal([new VoltagePoint(Utc(2026, 8, 1, 23), 35023, 35023, 35023, 1)], chart.Series[0].Points);
        // Not 21:00, which is before from, 23:00, which has no reading, or 02:00, which is to and left out.
        Assert.Equal(
            [
                new VoltagePoint(Utc(2026, 8, 1, 22), 34022, 34022, 34022, 1),
                new VoltagePoint(Utc(2026, 8, 2, 0), 34100, 34100, 34100, 1),
                new VoltagePoint(Utc(2026, 8, 2, 1), 34101, 34101, 34101, 1),
            ],
            chart.Series[1].Points);
    }

    [Fact]
    public async Task The_day_chart_ends_before_to_and_averages_the_readings_of_each_day()
    {
        var chart = await GetAsync<VoltageChart>(
            "/api/voltage?ids=31&from=2026-08-02T00:00:00Z&to=2026-08-04T00:00:00Z&bucket=Day");

        // August 2 and 3, not August 4, which is to. The day query has no time filter: only its last day keeps
        // August 4 out.
        var series = Assert.Single(chart.Series);
        Assert.Equal(
            [
                new VoltagePoint(Utc(2026, 8, 2), 34020, 33000, 35000, 23),
                new VoltagePoint(Utc(2026, 8, 3), 34500, 34000, 35000, 24),
            ],
            series.Points);
    }

    protected override async Task SeedAsync(AppDbContext db)
    {
        // The defaults create August to November 2026 on August 15.
        var august15 = new FakeTimeProvider(new DateTimeOffset(2026, 8, 15, 0, 0, 0, TimeSpan.Zero));
        await new VoltagePartitions(db, new PartitionOptions(), august15).CreateMissingAsync(Ct);

        db.Transformers.AddRange(
            new Transformer { Id = 21, Name = "Hours T21" },
            new Transformer { Id = 22, Name = "Hours T22" },
            new Transformer { Id = 31, Name = "Days T31" });
        await db.SaveChangesAsync(Ct);

        db.VoltageDays.AddRange(
            // T21: 21:00 and 22:00 on August 1, no reading at 23:00, then 00:00 to 02:00 on August 2. The voltage
            // tells the hour: 340hh on August 1, 341hh on August 2.
            Day(21, new(2026, 8, 1), Hours((21, 34021), (22, 34022))),
            Day(21, new(2026, 8, 2), Hours((0, 34100), (1, 34101), (2, 34102))),
            // T22: only 23:00 on August 1.
            Day(22, new(2026, 8, 1), Hours((23, 35023))),
            // T31: August 1 to 4; the chart asks for August 2 and 3.
            Day(31, new(2026, 8, 1), [.. Enumerable.Repeat<float?>(30000, 24)]),
            // 23 readings, none at 23:00: 33,000, 35,000 and 34,460, then 34,000 for 20 hours. Their sum is 782,460,
            // so the average is 34,020. Divided by 24 it would be 32,602.50, and halfway between the minimum and the
            // maximum is 34,000.
            Day(31, new(2026, 8, 2), [33000, 35000, 34460, .. Enumerable.Repeat<float?>(34000, 20), null]),
            // 24 readings: 34,000 and 35,000, then 34,500 for 22 hours. Their sum is 828,000, the average 34,500.
            Day(31, new(2026, 8, 3), [34000, 35000, .. Enumerable.Repeat<float?>(34500, 22)]),
            Day(31, new(2026, 8, 4), [.. Enumerable.Repeat<float?>(36000, 24)]));
        await db.SaveChangesAsync(Ct);
    }

    private static VoltageDay Day(int transformerId, DateOnly day, float?[] voltages) =>
        new() { TransformerId = transformerId, Day = day, Voltages = voltages };

    // A day's array with a reading at each of the given UTC hours and none at the others.
    private static float?[] Hours(params (int Hour, float Voltage)[] readings)
    {
        var voltages = new float?[24];
        foreach (var (hour, voltage) in readings)
            voltages[hour] = voltage;
        return voltages;
    }
}
