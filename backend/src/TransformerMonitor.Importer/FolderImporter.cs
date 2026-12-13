using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using TransformerMonitor.Data;
using TransformerMonitor.Data.Partitions;

namespace TransformerMonitor.Importer;

// Imports the JSON files of SourceFolder one at a time, the oldest modification time first, on one connection.
public class FolderImporter(
    AppDbContext db,
    ImportOptions options,
    PartitionOptions partitions,
    TimeProvider time,
    ILogger<FolderImporter> logger)
{
    // False when a file failed; the other files are imported all the same.
    public async Task<bool> RunAsync(CancellationToken ct)
    {
        var source = Path.GetFullPath(options.SourceFolder);
        if (!CanReadFolder(source))
            return false;
        string? processed = null;
        if (!string.IsNullOrWhiteSpace(options.ProcessedFolder))
        {
            processed = Path.GetFullPath(options.ProcessedFolder);
            Directory.CreateDirectory(processed);
        }

        // Open for the whole run: the lock and the temporary tables belong to this connection.
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            var connection = (NpgsqlConnection)db.Database.GetDbConnection();

            // One import at a time. A second one has nothing to wait for: the running one imports the same files.
            // The lock belongs to the session, so it ends with the process even when the process is killed.
            if (!await connection.ScalarAsync<bool>($"SELECT pg_try_advisory_lock({AdvisoryLockKeys.Import})", ct))
            {
                logger.LogInformation("Another import is running; this one exits.");
                return true;
            }

            // The files come from another system, so only their modification time tells the order they came in.
            var files = new DirectoryInfo(source)
                .EnumerateFiles("*.json", new EnumerationOptions { MatchCasing = MatchCasing.CaseInsensitive })
                .OrderBy(file => file.LastWriteTimeUtc)
                .ThenBy(file => file.Name, StringComparer.Ordinal)
                .ToList();
            logger.LogInformation("Files to import in {Folder}: {Count}.", source, files.Count);

            var writer = await BatchWriter.CreateAsync(db, ct);
            var importer = new FileImporter(connection, writer, options, processed,
                partitions.OldestMonth.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc), time, logger);
            var succeeded = true;
            foreach (var file in files)
                succeeded &= await importer.ImportAsync(file, ct);

            // Back in the pool, the connection would keep the lock until it is used again.
            await connection.ExecuteAsync($"SELECT pg_advisory_unlock({AdvisoryLockKeys.Import})", ct);
            return succeeded;
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    // Opening the folder tells a missing folder from one the process may not read: Directory.Exists says false
    // to both, and true to a folder it may see but not list.
    private bool CanReadFolder(string folder)
    {
        try
        {
            using var entries = Directory.EnumerateFileSystemEntries(folder).GetEnumerator();
            entries.MoveNext();
            return true;
        }
        catch (DirectoryNotFoundException)
        {
            logger.LogError("The source folder {Folder} does not exist.", folder);
        }
        catch (UnauthorizedAccessException)
        {
            logger.LogError("The source folder {Folder} cannot be read: access is denied.", folder);
        }
        catch (IOException e)
        {
            // E.g. a network share that is not reachable.
            logger.LogError("The source folder {Folder} cannot be read: {Reason}", folder, e.Message);
        }
        return false;
    }
}
