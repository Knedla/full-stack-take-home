namespace TransformerMonitor.Api.Voltage;

// The chart: one series per requested transformer that exists, in the order of the request.
public record VoltageChart(VoltageBucket Bucket, DateTime From, DateTime To, IReadOnlyList<VoltageSeries> Series);

// Points only for buckets with readings, in time order. A missing bucket is a gap in the line.
public record VoltageSeries(int TransformerId, string? Name, IReadOnlyList<VoltagePoint> Points);

// Time is the start of the bucket (UTC). Count is the number of hourly readings in it.
public record VoltagePoint(DateTime Time, float Avg, float Min, float Max, int Count);
