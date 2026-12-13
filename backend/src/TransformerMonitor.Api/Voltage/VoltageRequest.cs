using System.ComponentModel;
using Microsoft.AspNetCore.Mvc;

namespace TransformerMonitor.Api.Voltage;

// The query parameters of GET /api/voltage; VoltageRequestValidator checks them. The attributes go on the
// properties: on the constructor parameters, [Description] makes /openapi/v1.json fail with an
// InvalidCastException.
public record VoltageRequest(
    [property: FromQuery(Name = VoltageRequest.Names.Ids)]
    [property: Description("Transformer ids, one line each, up to Limits.MaxTransformers from /api/meta. " +
        "Repeat the parameter for more than one.")]
    int[] Ids,
    [property: FromQuery(Name = VoltageRequest.Names.From)]
    [property: Description("Start of the first bucket, inclusive: a whole hour, or a whole day for day buckets, " +
        "in UTC.")]
    DateTimeOffset From,
    [property: FromQuery(Name = VoltageRequest.Names.To)]
    [property: Description("End of the last bucket, exclusive: a whole hour or day like from, " +
        "at most Limits.MaxPointsPerLine buckets after it.")]
    DateTimeOffset To,
    [property: FromQuery(Name = VoltageRequest.Names.Bucket)]
    [property: Description("Bucket size.")]
    VoltageBucket Bucket)
{
    // The names in the query string, also the keys of the validation errors. Without FromQuery a parameter
    // would take its property's name (Ids, From), unlike the camelCase JSON.
    public static class Names
    {
        public const string Ids = "ids";
        public const string From = "from";
        public const string To = "to";
        public const string Bucket = "bucket";
    }

    // Each id once, in the order of the request: one series each.
    public int[] TransformerIds { get; } = [.. Ids.Distinct()];

    public DateTime Start => From.UtcDateTime;
    public DateTime End => To.UtcDateTime;
    public TimeSpan Step => Bucket == VoltageBucket.Day ? TimeSpan.FromDays(1) : TimeSpan.FromHours(1);
}
