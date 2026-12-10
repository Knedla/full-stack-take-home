using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TransformerMonitor.Data;
using TransformerMonitor.Data.Partitions;

// Creates the monthly partitions of voltage_days ahead of time and closes the months that ended.
// Runs once and exits: at startup after the Migrator, again after the import, then daily from an
// external schedule (cron, CronJob). Both steps can run any number of times.
const string Usage = """
    Usage: TransformerMonitor.PartitionMaintenance [create | close]
      (none)  create the missing months, then close the ended ones
      create  only create the missing months
      close   only close the ended months
    """;

// For the scheduler. 2 is the usual exit code for a wrong command line.
const int Success = 0, Failure = 1, UsageError = 2;

if (args is ["-h" or "--help"])
{
    Console.WriteLine(Usage);
    return Success;
}
if (args is not ([] or ["create"] or ["close"]))
{
    Console.Error.WriteLine(Usage);
    return UsageError;
}
var create = args is [] or ["create"];
var close = args is [] or ["close"];

try
{
    // appsettings*.json sit next to the program, so they are found from any working directory, e.g. under cron.
    var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
    {
        ContentRootPath = AppContext.BaseDirectory,
    });
    builder.Services.Configure<ConsoleLifetimeOptions>(options => options.SuppressStatusMessages = true);
    builder.Services.AddAppDbContext(builder.Configuration);
    builder.Services.AddVoltagePartitions(builder.Configuration);
    using var host = builder.Build();

    var logger = host.Services.GetRequiredService<ILogger<Program>>();
    // Ctrl+C or docker stop cancels the statement that is running.
    var stopping = host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping;

    try
    {
        // Starting the host validates the options. When that fails, the host has already logged why.
        await host.StartAsync();
    }
    catch (Exception)
    {
        return Failure;
    }

    try
    {
        await using var scope = host.Services.CreateAsyncScope();
        var partitions = scope.ServiceProvider.GetRequiredService<VoltagePartitions>();

        if (create)
            logger.LogInformation("Created months: {Months}", Format(await partitions.CreateMissingAsync(stopping)));
        if (close)
            logger.LogInformation("Closed months: {Months}", Format(await partitions.CloseMonthsAsync(stopping)));
        return Success;
    }
    catch (Exception e)
    {
        logger.LogError(e, "Partition maintenance failed.");
        return Failure;
    }
    finally
    {
        await host.StopAsync();
    }
}
catch (Exception e)
{
    // Whatever fails before the logger exists, e.g. a missing connection string, a broken appsettings
    // file or an unknown log level, goes to stderr, so the scheduler still gets exit code 1.
    Console.Error.WriteLine(e);
    return Failure;
}

static string Format(IReadOnlyList<DateOnly> months) => months.Count == 0
    ? "none"
    : string.Join(", ", months.Select(month => month.ToString("yyyy-MM", CultureInfo.InvariantCulture)));
