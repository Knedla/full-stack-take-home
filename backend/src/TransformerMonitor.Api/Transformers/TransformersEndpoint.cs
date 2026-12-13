using Microsoft.AspNetCore.Http.HttpResults;

namespace TransformerMonitor.Api.Transformers;

// GET /api/transformers: the transformer table. TransformersRequestValidator checks the request and
// TransformerQueries reads the page.
public static class TransformersEndpoint
{
    public static IEndpointRouteBuilder MapTransformers(this IEndpointRouteBuilder app)
    {
        app.MapGet("/transformers", GetAsync)
            .WithName("GetTransformers")
            .WithSummary("One page of transformers.")
            .WithDescription("Search, filters and sorting apply before paging. With includeTotal=true, Total " +
                "counts the matching rows on all pages; otherwise it is null. Equal values are ordered by id, so " +
                "a row stays on the same page. " +
                "Missing values sort after all others in ascending order and before them in descending order.");
        return app;
    }

    private static async Task<Results<Ok<TransformerPage>, ValidationProblem>> GetAsync(
        [AsParameters] TransformersRequest request, TransformersRequestValidator validator,
        TransformerQueries queries, LimitOptions limits, CancellationToken ct)
    {
        var errors = validator.Validate(request);
        if (errors.Count > 0)
            return TypedResults.ValidationProblem(errors);

        return TypedResults.Ok(await queries.GetPageAsync(request, request.Size(limits), ct));
    }
}
