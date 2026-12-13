using TransformerMonitor.Data.Entities;
using static TransformerMonitor.Api.Transformers.TransformersRequest;

namespace TransformerMonitor.Api.Transformers;

// The checks of GET /api/transformers, by query parameter.
public class TransformersRequestValidator(LimitOptions limits)
{
    // The problems of the request by query parameter; empty when it is valid.
    public Dictionary<string, string[]> Validate(TransformersRequest request)
    {
        var size = request.Size(limits);
        var errors = new Dictionary<string, string[]>();
        if (request.Page < 1)
            errors[Names.Page] = ["Must be 1 or more."];
        if (size < 1 || size > limits.MaxPageSize)
            errors[Names.PageSize] = [$"Must be from 1 to {limits.MaxPageSize}."];
        if (request.Health?.Any(value => !Enum.IsDefined(value)) == true)
            errors[Names.Health] = [Validation.OneOf<Health>()];
        if (!Enum.IsDefined(request.Sort))
            errors[Names.Sort] = [Validation.OneOf<TransformerSort>()];
        if (!Enum.IsDefined(request.Direction))
            errors[Names.Direction] = [Validation.OneOf<SortDirection>()];
        return errors;
    }
}
