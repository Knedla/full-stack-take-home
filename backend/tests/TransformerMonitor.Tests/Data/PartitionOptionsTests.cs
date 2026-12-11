using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using TransformerMonitor.Data;
using TransformerMonitor.Data.Partitions;

namespace TransformerMonitor.Tests.Data;

public class PartitionOptionsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(nameof(PartitionOptions.MonthsAhead), "0")]
    [InlineData(nameof(PartitionOptions.CloseAfterDays), "32")]
    [InlineData(nameof(PartitionOptions.TableFillFactor), "9")]
    [InlineData(nameof(PartitionOptions.IndexFillFactor), "101")]
    [InlineData(nameof(PartitionOptions.LockTimeout), "00:00:00")]
    [InlineData(nameof(PartitionOptions.LockTimeout), "00:00:03")]
    public async Task An_invalid_value_stops_the_app_when_it_starts(string name, string value)
    {
        using var host = BuildHost(new() { [$"{PartitionOptions.SectionName}:{name}"] = value });

        var e = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync(Ct));
        Assert.Contains(name, e.Message);
    }

    [Fact]
    public async Task The_defaults_are_valid()
    {
        using var host = BuildHost([]);

        await host.StartAsync(Ct);
        await host.StopAsync(Ct);
    }

    // The partition options as the apps register them. Nothing connects to the database.
    private static IHost BuildHost(Dictionary<string, string?> settings)
    {
        var builder = Host.CreateEmptyApplicationBuilder(new());
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Services.AddVoltagePartitions(builder.Configuration);
        return builder.Build();
    }
}
