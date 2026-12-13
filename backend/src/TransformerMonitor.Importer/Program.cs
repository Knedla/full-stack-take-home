using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TransformerMonitor.Data;
using TransformerMonitor.Importer;

// Imports the JSON files that arrived in Import:SourceFolder and exits: in docker compose once the partitions
// exist, later from an external schedule (cron, CronJob). A file imported before is recognized by its content
// and skipped, and a file an earlier run left unfinished goes on after its last written batch.
const string Usage = $"""
    Usage: TransformerMonitor.Importer
      Imports every *.json file in Import__SourceFolder, oldest first, into the database in
      ConnectionStrings__{AppDbContext.ConnectionStringName}, then moves it to Import__ProcessedFolder if that is set.
      Takes no arguments.
    Exit codes: 0 every file imported, or another import is running; 1 a file failed; 2 wrong command line.
      Problems in the data do not fail a file: they are fixed or skipped, and reported.
    """;

// For the scheduler. 2 is the usual exit code for a wrong command line.
const int Success = 0, Failure = 1, UsageError = 2;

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
    // appsettings*.json sit next to the program, so they are found from any working directory, e.g. under cron.
    var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
    {
        ContentRootPath = AppContext.BaseDirectory,
    });
    builder.Services.Configure<ConsoleLifetimeOptions>(options => options.SuppressStatusMessages = true);
    builder.Services.AddAppDbContext(builder.Configuration);
    // For Partitions:OldestMonth, before which a reading has no month to go to, and the TimeProvider.
    builder.Services.AddVoltagePartitions(builder.Configuration);
    // Invalid options stop the app when it starts, before any file is touched.
    builder.Services.AddOptions<ImportOptions>()
        .Bind(builder.Configuration.GetSection(ImportOptions.SectionName))
        .ValidateDataAnnotations()
        .Validate(options => !options.MovesFilesIntoSourceFolder(),
            "Import:ProcessedFolder must be another folder than Import:SourceFolder.")
        .ValidateOnStart();
    builder.Services.AddSingleton(provider => provider.GetRequiredService<IOptions<ImportOptions>>().Value);
    builder.Services.AddScoped<FolderImporter>();
    using var host = builder.Build();

    var logger = host.Services.GetRequiredService<ILogger<Program>>();
    // Ctrl+C or docker stop cancels the batch that is being written; the written ones stay.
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
        var importer = scope.ServiceProvider.GetRequiredService<FolderImporter>();
        return await importer.RunAsync(stopping) ? Success : Failure;
    }
    catch (OperationCanceledException) when (stopping.IsCancellationRequested)
    {
        logger.LogWarning("Import stopped. The next run goes on after the last written batch.");
        return Failure;
    }
    catch (Exception e)
    {
        logger.LogError(e, "Import failed.");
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
