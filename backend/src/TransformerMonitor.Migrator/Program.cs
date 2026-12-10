using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TransformerMonitor.Data;

// Applies the pending migrations and exits: in docker compose before the other services, and on every
// deploy. EF logs each migration it applies. Partitions are made by TransformerMonitor.PartitionMaintenance.
const string Usage = $"""
    Usage: TransformerMonitor.Migrator
      Applies the pending migrations to the database in ConnectionStrings__{AppDbContext.ConnectionStringName}.
      Takes no arguments.
    """;

// For docker compose and the deploy job. 2 is the usual exit code for a wrong command line.
const int Success = 0, Failure = 1, UsageError = 2;

// Any argument stops the run before the database is touched: --help must not migrate, and a migration
// name would not limit the run to that migration.
if (args is ["-h" or "--help"])
{
    Console.WriteLine(Usage);
    return Success;
}
if (args is not [])
{
    Console.Error.WriteLine(Usage);
    return UsageError;
}

try
{
    // appsettings*.json sit next to the program, so they are found from any working directory.
    var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
    {
        ContentRootPath = AppContext.BaseDirectory,
    });
    builder.Services.Configure<ConsoleLifetimeOptions>(options => options.SuppressStatusMessages = true);
    builder.Services.AddAppDbContext(builder.Configuration);
    using var host = builder.Build();

    var logger = host.Services.GetRequiredService<ILogger<Program>>();
    // Ctrl+C or docker stop cancels the statement that is running.
    var stopping = host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping;
    await host.StartAsync();

    try
    {
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.MigrateAsync(stopping);
        return Success;
    }
    catch (Exception e)
    {
        logger.LogError(e, "Migration failed.");
        return Failure;
    }
    finally
    {
        await host.StopAsync();
    }
}
catch (Exception e)
{
    // Whatever fails before the logger exists, e.g. a missing connection string or a broken appsettings
    // file, goes to stderr, so the caller still gets exit code 1.
    Console.Error.WriteLine(e);
    return Failure;
}
