using Microsoft.EntityFrameworkCore;
using TransformerMonitor.Data;

namespace TransformerMonitor.Api.Voltage;

// The database queries of the chart. Each query reads only the columns of one INCLUDE index, so a closed month
// is read from that index alone: the day values for day buckets, the array of readings for hour buckets.
public class VoltageQueries(AppDbContext db)
{
    // One series per requested transformer that exists, in the order of the request.
    public async Task<VoltageChart> GetChartAsync(VoltageRequest request, CancellationToken ct)
    {
        var transformerIds = request.TransformerIds;
        var bucket = request.Bucket;
        var start = request.Start;
        var end = request.End;

        // The days that hold the buckets: the last bucket starts one step before the end.
        var firstDay = DateOnly.FromDateTime(start);
        var lastDay = DateOnly.FromDateTime(end - request.Step);

        var names = await db.Transformers
            .Where(t => transformerIds.Contains(t.Id))
            .Select(t => new { t.Id, t.Name })
            .ToDictionaryAsync(t => t.Id, t => t.Name, ct);

        var points = bucket == VoltageBucket.Day
            ? await DayPointsAsync(transformerIds, firstDay, lastDay, ct)
            : await HourPointsAsync(transformerIds, firstDay, lastDay, start, end, ct);

        var series = transformerIds
            .Where(names.ContainsKey)
            .Select(id => new VoltageSeries(id, names[id], [.. points[id].OrderBy(point => point.Time)]))
            .ToList();
        return new VoltageChart(bucket, start, end, series);
    }

    // From the day values the database keeps next to each array. The average is rounded to real, the type of
    // the readings: 7 significant digits, about 0.004 V at 35 kV.
    private async Task<ILookup<int, VoltagePoint>> DayPointsAsync(
        int[] ids, DateOnly firstDay, DateOnly lastDay, CancellationToken ct)
    {
        var days = await db.VoltageDays
            .Where(d => ids.Contains(d.TransformerId) && d.Day >= firstDay && d.Day <= lastDay)
            .Select(d => new { d.TransformerId, d.Day, d.VoltageSum, d.VoltageMin, d.VoltageMax, d.ReadingCount })
            .ToListAsync(ct);

        return days.ToLookup(d => d.TransformerId, d => new VoltagePoint(
            StartOf(d.Day), (float)(d.VoltageSum / d.ReadingCount), d.VoltageMin, d.VoltageMax, d.ReadingCount));
    }

    // From the arrays: Voltages[h] is the reading at UTC hour h. Hours of the first and last day that fall
    // outside from and to are left out.
    private async Task<ILookup<int, VoltagePoint>> HourPointsAsync(
        int[] ids, DateOnly firstDay, DateOnly lastDay, DateTime start, DateTime end, CancellationToken ct)
    {
        var days = await db.VoltageDays
            .Where(d => ids.Contains(d.TransformerId) && d.Day >= firstDay && d.Day <= lastDay)
            .Select(d => new { d.TransformerId, d.Day, d.Voltages })
            .ToListAsync(ct);

        return days
            .SelectMany(d => d.Voltages.Select((voltage, hour) =>
                (d.TransformerId, Time: StartOf(d.Day).AddHours(hour), Voltage: voltage)))
            .Where(reading => reading.Voltage is not null && reading.Time >= start && reading.Time < end)
            .ToLookup(reading => reading.TransformerId, reading => new VoltagePoint(
                reading.Time, reading.Voltage!.Value, reading.Voltage.Value, reading.Voltage.Value, 1));
    }

    private static DateTime StartOf(DateOnly day) => day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
}
