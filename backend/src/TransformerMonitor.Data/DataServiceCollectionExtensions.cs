using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using TransformerMonitor.Data.Partitions;

namespace TransformerMonitor.Data;

public static class DataServiceCollectionExtensions
{
    // The database context, the same way in every app.
    public static IServiceCollection AddAppDbContext(
        this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(AppDbContext.ConnectionStringName)
            ?? throw new InvalidOperationException(
                $"Connection string '{AppDbContext.ConnectionStringName}' is not set " +
                $"(ConnectionStrings__{AppDbContext.ConnectionStringName}).");
        services.AddDbContext<AppDbContext>(options => options.UseNpgsql(connectionString));
        return services;
    }

    // The partition options and VoltagePartitions. VoltagePartitions needs AddAppDbContext.
    public static IServiceCollection AddVoltagePartitions(
        this IServiceCollection services, IConfiguration configuration)
    {
        // Invalid options stop the app when it starts, not at first use.
        services.AddOptions<PartitionOptions>()
            .Bind(configuration.GetSection(PartitionOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddSingleton(provider => provider.GetRequiredService<IOptions<PartitionOptions>>().Value);

        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<VoltagePartitions>();
        return services;
    }
}
