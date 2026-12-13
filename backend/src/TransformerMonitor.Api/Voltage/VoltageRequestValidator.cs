using static TransformerMonitor.Api.Voltage.VoltageRequest;

namespace TransformerMonitor.Api.Voltage;

// The checks of GET /api/voltage, by query parameter.
public class VoltageRequestValidator(LimitOptions limits)
{
    // The problems of the request by query parameter; empty when it is valid.
    public Dictionary<string, string[]> Validate(VoltageRequest request)
    {
        var ids = request.TransformerIds;
        var start = request.Start;
        var end = request.End;
        var step = request.Step;
        var unit = request.Bucket == VoltageBucket.Day ? "day" : "hour";

        // Ticks count from 0001-01-01 00:00, so a whole hour or day divides by the step.
        var errors = new Dictionary<string, string[]>();
        if (ids.Length == 0 || ids.Length > limits.MaxTransformers)
            errors[Names.Ids] = [$"Give from 1 to {limits.MaxTransformers} transformer ids."];
        if (!Enum.IsDefined(request.Bucket))
            errors[Names.Bucket] = [Validation.OneOf<VoltageBucket>()];
        if (start.Ticks % step.Ticks != 0)
            errors[Names.From] = [$"Must be a whole {unit} in UTC."];
        if (end.Ticks % step.Ticks != 0)
            errors[Names.To] = [$"Must be a whole {unit} in UTC."];
        else if (end <= start)
            errors[Names.To] = ["Must be later than from."];
        else if ((end - start).Ticks / step.Ticks > limits.MaxPointsPerLine)
            errors[Names.To] = [$"Must be at most {limits.MaxPointsPerLine} {unit}s after from."];
        return errors;
    }
}
