using Microsoft.EntityFrameworkCore;
using TransformerMonitor.Data;

namespace TransformerMonitor.Api.Meta;

// The database queries of /api/meta.
public class MetaQueries(AppDbContext db)
{
    // The distinct regions of the transformers, sorted.
    public async Task<List<string>> GetRegionsAsync(CancellationToken ct) =>
        await db.Transformers
            .Where(t => t.Region != null)
            .Select(t => t.Region!)
            .Distinct()
            .OrderBy(region => region)
            .ToListAsync(ct);

    // The first and last imported reading (UTC), both null before any import. From the import log, which has a
    // row per file. Every index of voltage_days starts with the transformer, so its first and last day would
    // mean reading all of it.
    public async Task<(DateTime? First, DateTime? Last)> GetReadingRangeAsync(CancellationToken ct)
    {
        var range = await db.ImportFiles
            .GroupBy(_ => 1)
            .Select(files => new { First = files.Min(f => f.FirstReadingAt), Last = files.Max(f => f.LastReadingAt) })
            .SingleOrDefaultAsync(ct);
        return (range?.First, range?.Last);
    }
}
