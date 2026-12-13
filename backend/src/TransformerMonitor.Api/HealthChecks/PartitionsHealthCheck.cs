using System.Globalization;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using TransformerMonitor.Data.Partitions;

namespace TransformerMonitor.Api.HealthChecks;

// Reports months that should already have a partition, before an import fails on them.
// Degraded, not Unhealthy: the API still serves the data that is there, and a 503 would take it out of
// service or get it restarted, which creates no month. A database that cannot be reached throws, and
// that is reported as Unhealthy.
public class PartitionsHealthCheck(VoltagePartitions partitions) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var missing = await partitions.MissingMonthsAsync(cancellationToken);
        if (missing.Count == 0)
            return HealthCheckResult.Healthy();

        var months = string.Join(", ", missing.Select(month => month.ToString("yyyy-MM", CultureInfo.InvariantCulture)));
        return HealthCheckResult.Degraded($"No partition for {months}. Run TransformerMonitor.PartitionMaintenance.");
    }
}
