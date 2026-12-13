using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Npgsql;
using TransformerMonitor.Data.Entities;

namespace TransformerMonitor.Importer;

// Imports one file. A file is known by the SHA-256 of its content: one imported before is not imported again,
// and one an earlier run left unfinished goes on after its last written item. Readings older than oldestHour
// have no month to go to.
internal sealed class FileImporter(
    NpgsqlConnection connection,
    BatchWriter writer,
    ImportOptions options,
    string? processedFolder,
    DateTime oldestHour,
    TimeProvider time,
    ILogger logger)
{
    private const int BufferSize = 1 << 16;

    // True when the file is in the database and, with a ProcessedFolder, moved there.
    public async Task<bool> ImportAsync(FileInfo file, CancellationToken ct)
    {
        var started = time.GetTimestamp();
        ImportRecord? record = null;
        try
        {
            bool importNow;
            // The same handle for the hash and the import, so both see the same content.
            await using (var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.Read,
                             BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                var sha256 = await SHA256.HashDataAsync(stream, ct);
                record = await FindAsync(sha256, ct);
                importNow = record?.FinishedAt is null;
                if (importNow)
                {
                    record = record is null ? await CreateAsync(file, sha256, ct) : await GoOnAsync(file, record, ct);
                    stream.Position = 0;
                    await WriteItemsAsync(stream, record, ct);
                    record = await FinishAsync(file, record, ct);
                }
            }

            // The file is closed now, so it can be moved on Windows too.
            if (!importNow)
                return await MoveImportedBeforeAsync(file, record!, ct);
            await LogSummaryAsync(file, record!, time.GetElapsedTime(started), ct);
            return Move(file, record!.ProcessedFileName);
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.LogError(e, "{File}: import failed; the file stays in place.", file.Name);
            if (record is { FinishedAt: null })
                await connection.ExecuteAsync("UPDATE import_files SET error = $2 WHERE id = $1", ct, record.Id, e.Message);
            return false;
        }
    }

    private async Task<ImportRecord?> FindAsync(byte[] sha256, CancellationToken ct)
    {
        await using var command = NpgsqlConnectionExtensions.CreateCommand(connection,
            "SELECT id, finished_at, items_done, processed_file_name FROM import_files WHERE sha256 = $1", sha256);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
            return null;
        return new ImportRecord(
            reader.GetInt32(0),
            reader.IsDBNull(1) ? null : reader.GetDateTime(1),
            reader.GetInt32(2),
            reader.IsDBNull(3) ? null : reader.GetString(3));
    }

    private async Task<ImportRecord> CreateAsync(FileInfo file, byte[] sha256, CancellationToken ct)
    {
        var id = await connection.ScalarAsync<int>("""
            INSERT INTO import_files (file_name, sha256, started_at, items_done, readings_added, readings_same,
                                      readings_conflicting)
            VALUES ($1, $2, $3, 0, 0, 0, 0)
            RETURNING id
            """, ct, file.Name, sha256, time.GetUtcNow().UtcDateTime);
        logger.LogInformation("{File}: importing as import {Id}.", file.Name, id);
        return new ImportRecord(id, null, 0, null);
    }

    // An earlier run stopped or failed in this file. Its batches stay; the error of the last try is cleared.
    private async Task<ImportRecord> GoOnAsync(FileInfo file, ImportRecord record, CancellationToken ct)
    {
        await connection.ExecuteAsync("UPDATE import_files SET error = NULL WHERE id = $1", ct, record.Id);
        logger.LogInformation("{File}: going on with import {Id} after item {ItemsDone}.",
            file.Name, record.Id, record.ItemsDone);
        return record;
    }

    private async Task WriteItemsAsync(Stream stream, ImportRecord record, CancellationToken ct)
    {
        // A reading may be at most in the current UTC hour, taken once per file.
        var now = time.GetUtcNow().UtcDateTime;
        var reader = new ItemReader(oldestHour,
            new DateTime(now.Year, now.Month, now.Day, now.Hour, 0, 0, DateTimeKind.Utc));
        var batch = new List<ItemDraft>();
        var batchAssetIds = new HashSet<int>();
        var batchRows = 0;
        var itemNo = 0;

        try
        {
            // Item by item: the memory taken depends on the batch and the largest item, not on the file size.
            await foreach (var element in JsonSerializer.DeserializeAsyncEnumerable<JsonElement>(stream, cancellationToken: ct))
            {
                var item = reader.Read(element, ++itemNo);
                // Written by an earlier run. Read again only so that a later item with its assetId is still reported.
                if (itemNo <= record.ItemsDone)
                    continue;

                // The same transformer twice in one statement is an error, so a repeated assetId starts a new batch.
                if (item is { Skipped: false, AssetId: { } assetId } && !batchAssetIds.Add(assetId))
                {
                    await FlushAsync();
                    batchAssetIds.Add(assetId);
                }
                batch.Add(item);
                batchRows += item.Rows;
                if (batchRows >= options.BatchRows)
                    await FlushAsync();
            }
        }
        catch (JsonException) when (batch.Count > 0)
        {
            // The file breaks off or stops being JSON here. The whole items before that are written all the same.
            await FlushAsync();
            throw;
        }
        if (batch.Count > 0)
            await FlushAsync();

        async Task FlushAsync()
        {
            await writer.WriteAsync(record.Id, batch, ct);
            batch.Clear();
            batchAssetIds.Clear();
            batchRows = 0;
        }
    }

    // Marks the file imported together with its name in ProcessedFolder, before the move: a run that stops in
    // between leaves the file imported, and the next run moves it.
    private async Task<ImportRecord> FinishAsync(FileInfo file, ImportRecord record, CancellationToken ct)
    {
        var processedName = processedFolder is null ? null : ProcessedName(file, record.Id);
        var finishedAt = time.GetUtcNow().UtcDateTime;
        await connection.ExecuteAsync(
            "UPDATE import_files SET finished_at = $2, processed_file_name = $3, error = NULL WHERE id = $1", ct,
            record.Id, finishedAt, NpgsqlConnectionExtensions.Text(processedName));
        return record with { FinishedAt = finishedAt, ProcessedFileName = processedName };
    }

    // The file was imported before: a run could not move it, or the same content came again.
    private async Task<bool> MoveImportedBeforeAsync(FileInfo file, ImportRecord record, CancellationToken ct)
    {
        logger.LogInformation("{File}: already imported as import {Id}.", file.Name, record.Id);
        if (processedFolder is null)
            return true;

        // The name given at the import, unless a file of that name is there already: then this is another copy.
        var name = record.ProcessedFileName is { } recorded && !File.Exists(Path.Combine(processedFolder, recorded))
            ? recorded
            : ProcessedName(file, record.Id);
        if (record.ProcessedFileName is null)
        {
            await connection.ExecuteAsync("UPDATE import_files SET processed_file_name = $2 WHERE id = $1", ct,
                record.Id, name);
        }
        return Move(file, name);
    }

    // The modification time in front, so the folder lists the files in the order they came; the import id
    // as well when that name is taken.
    private string ProcessedName(FileInfo file, int importId)
    {
        var stamp = file.LastWriteTimeUtc.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        var name = $"{stamp}_{file.Name}";
        return File.Exists(Path.Combine(processedFolder!, name))
            ? string.Create(CultureInfo.InvariantCulture, $"{stamp}_{importId}_{file.Name}")
            : name;
    }

    // A move that fails leaves the file imported in place; the next run finds it imported and tries again.
    private bool Move(FileInfo file, string? processedName)
    {
        if (processedFolder is null || processedName is null)
            return true;

        var target = Path.Combine(processedFolder, processedName);
        try
        {
            File.Move(file.FullName, target);
            logger.LogInformation("{File}: moved to {Target}.", file.Name, target);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogError(e, "{File}: imported, but not moved to {Target}.", file.Name, target);
            return false;
        }
    }

    // The counts of the whole file, earlier runs included, and a line per reason with how it was resolved: the
    // problems of items, of readings and the conflicts.
    private async Task LogSummaryAsync(FileInfo file, ImportRecord record, TimeSpan elapsed, CancellationToken ct)
    {
        await using (var command = NpgsqlConnectionExtensions.CreateCommand(connection, """
            SELECT items_done, readings_added, readings_same, readings_conflicting FROM import_files WHERE id = $1
            """, record.Id))
        await using (var reader = await command.ExecuteReaderAsync(ct))
        {
            await reader.ReadAsync(ct);
            logger.LogInformation(
                "{File}: imported as import {Id} in {Seconds:0.0} s. Items: {Items}; readings added: {Added}, " +
                "same: {Same}, conflicting: {Conflicting}.",
                file.Name, record.Id, elapsed.TotalSeconds, reader.GetInt32(0), reader.GetInt64(1),
                reader.GetInt64(2), reader.GetInt64(3));
        }

        await using (var command = NpgsqlConnectionExtensions.CreateCommand(connection, """
            SELECT reason, resolution, count(DISTINCT item_no), count(*)
            FROM (
                SELECT item_no, reason, resolution FROM import_issues WHERE import_file_id = $1
                UNION ALL
                SELECT item_no, reason, resolution FROM import_reading_issues WHERE import_file_id = $1
                UNION ALL
                SELECT item_no, reason, resolution FROM import_conflicts WHERE import_file_id = $1
            ) AS problems
            GROUP BY reason, resolution
            ORDER BY reason
            """, record.Id))
        await using (var reader = await command.ExecuteReaderAsync(ct))
        {
            while (await reader.ReadAsync(ct))
            {
                var reason = (ImportIssueReason)reader.GetInt16(0);
                logger.LogWarning("{File}: {Reason} ({Code}). Occurrences: {Occurrences}, items: {Items}, resolver: {Resolution}.",
                    file.Name, reason, (short)reason, reader.GetInt64(3), reader.GetInt64(2), reader.GetString(1));
            }
        }
    }

    // The import_files row of a file, as far as the importer needs it.
    private sealed record ImportRecord(int Id, DateTime? FinishedAt, int ItemsDone, string? ProcessedFileName);
}
