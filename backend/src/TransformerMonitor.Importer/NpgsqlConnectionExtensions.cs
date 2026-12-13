using Npgsql;
using NpgsqlTypes;

namespace TransformerMonitor.Importer;

// Short forms for the importer's statements. Parameters are positional: $1 is the first value.
internal static class NpgsqlConnectionExtensions
{
    public static async Task<int> ExecuteAsync(this NpgsqlConnection connection, string sql, CancellationToken ct,
        params object[] values)
    {
        await using var command = CreateCommand(connection, sql, values);
        return await command.ExecuteNonQueryAsync(ct);
    }

    public static async Task<T> ScalarAsync<T>(this NpgsqlConnection connection, string sql, CancellationToken ct,
        params object[] values)
    {
        await using var command = CreateCommand(connection, sql, values);
        return (T)(await command.ExecuteScalarAsync(ct))!;
    }

    // A timestamptz parameter that may be NULL, which a plain value cannot express with its type.
    public static NpgsqlParameter Timestamp(DateTime? utc) =>
        new() { NpgsqlDbType = NpgsqlDbType.TimestampTz, Value = utc is { } value ? value : DBNull.Value };

    // A text parameter that may be NULL.
    public static NpgsqlParameter Text(string? text) =>
        new() { NpgsqlDbType = NpgsqlDbType.Text, Value = text is null ? DBNull.Value : text };

    public static NpgsqlCommand CreateCommand(NpgsqlConnection connection, string sql, params object[] values)
    {
        var command = new NpgsqlCommand(sql, connection);
        foreach (var value in values)
            command.Parameters.Add(value as NpgsqlParameter ?? new NpgsqlParameter { Value = value });
        return command;
    }
}
