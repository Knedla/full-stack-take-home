using Microsoft.AspNetCore.Http.HttpResults;

namespace TransformerMonitor.Api.Voltage;

// GET /api/voltage: the chart. VoltageRequestValidator checks the request and VoltageQueries reads the chart.
public static class VoltageEndpoint
{
    public static IEndpointRouteBuilder MapVoltage(this IEndpointRouteBuilder app)
    {
        app.MapGet("/voltage", GetAsync)
            .WithName("GetVoltage")
            .WithSummary("Voltage per time bucket, one series per transformer.")
            .WithDescription("Buckets are whole UTC hours or days, from inclusive, to exclusive. Each point has " +
                "the average, minimum and maximum of the hourly readings in its bucket, and their count. A bucket " +
                "without readings has no point, so the line has a gap there. An id that matches no transformer " +
                "gets no series.");
        return app;
    }

    private static async Task<Results<Ok<VoltageChart>, ValidationProblem>> GetAsync(
        [AsParameters] VoltageRequest request, VoltageRequestValidator validator, VoltageQueries queries,
        CancellationToken ct)
    {
        var errors = validator.Validate(request);
        if (errors.Count > 0)
            return TypedResults.ValidationProblem(errors);

        return TypedResults.Ok(await queries.GetChartAsync(request, ct));
    }
}
