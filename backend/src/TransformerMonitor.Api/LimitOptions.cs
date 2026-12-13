using System.ComponentModel.DataAnnotations;

namespace TransformerMonitor.Api;

// Request limits, bound from the "Limits" section. /api/meta returns them, so the frontend's controls stay
// within what the API accepts.
public class LimitOptions
{
    public const string SectionName = "Limits";

    // Rows in one page of the transformer table.
    [Range(1, 1000)]
    public int MaxPageSize { get; set; } = 100;

    // Rows per page when the request gives no page size. At most MaxPageSize.
    [Range(1, 1000)]
    public int DefaultPageSize { get; set; } = 25;

    // Transformers in one chart request, one line each.
    [Range(1, 100)]
    public int MaxTransformers { get; set; } = 10;

    // Buckets in one line: 1,500 hours is about 62 days, 1,500 days about 4 years.
    [Range(1, 10_000)]
    public int MaxPointsPerLine { get; set; } = 1500;
}
