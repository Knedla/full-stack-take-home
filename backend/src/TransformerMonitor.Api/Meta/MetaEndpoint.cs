using Microsoft.AspNetCore.Http.HttpResults;

namespace TransformerMonitor.Api.Meta;

// GET /api/meta: what the page needs for its controls: the regions for the filter, the time range of the
// readings for the chart's default range, and the request limits. The first two come from MetaQueries.
public static class MetaEndpoint
{
    public static IEndpointRouteBuilder MapMeta(this IEndpointRouteBuilder app)
    {
        app.MapGet("/meta", GetAsync)
            .WithName("GetMeta")
            .WithSummary("Regions, time range of the readings, and request limits.")
            .WithDescription("Regions are the distinct regions of the transformers, sorted. FirstReadingAt and " +
                "LastReadingAt are the first and last imported reading, null before any import. Limits are the " +
                "largest values /api/transformers and /api/voltage accept.");
        return app;
    }

    private static async Task<Ok<MetaResponse>> GetAsync(MetaQueries queries, LimitOptions limits, CancellationToken ct)
    {
        var regions = await queries.GetRegionsAsync(ct);
        var (first, last) = await queries.GetReadingRangeAsync(ct);

        return TypedResults.Ok(new MetaResponse(regions, first, last,
            new MetaLimits(limits.MaxPageSize, limits.DefaultPageSize, limits.MaxTransformers, limits.MaxPointsPerLine)));
    }
}
