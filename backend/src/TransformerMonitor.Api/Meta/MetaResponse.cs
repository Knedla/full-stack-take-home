namespace TransformerMonitor.Api.Meta;

// FirstReadingAt and LastReadingAt (UTC) are null until a reading is imported.
public record MetaResponse(
    IReadOnlyList<string> Regions, DateTime? FirstReadingAt, DateTime? LastReadingAt, MetaLimits Limits);

public record MetaLimits(int MaxPageSize, int DefaultPageSize, int MaxTransformers, int MaxPointsPerLine);
