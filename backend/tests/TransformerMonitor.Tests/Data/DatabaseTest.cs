using System.Diagnostics;
using Npgsql;
using TransformerMonitor.Data;
using TransformerMonitor.Data.Entities;

namespace TransformerMonitor.Tests.Data;

// A test with a database of its own: migrated, without partitions and without data.
public abstract class DatabaseTest(PostgresFixture postgres) : IAsyncLifetime
{
    // How long a test waits for a run to reach a lock, and how long it may hold a lock against a run.
    // Well above the largest valid LockTimeout (2 s), so only a run that went wrong reaches it.
    private static readonly TimeSpan LockWaitLimit = TimeSpan.FromSeconds(10);

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected string ConnectionString { get; private set; } = "";

    public virtual async ValueTask InitializeAsync() => ConnectionString = await postgres.CreateDatabaseAsync();

    public ValueTask DisposeAsync()
    {
        // No database: InitializeAsync failed, and that error is the one to see.
        if (ConnectionString != "")
            PostgresFixture.ClearPool(ConnectionString);
        return ValueTask.CompletedTask;
    }

    protected AppDbContext NewContext() => PostgresFixture.CreateContext(ConnectionString);

    protected static DateTimeOffset Utc(int year, int month, int day, int hour = 0, int minute = 0, int second = 0) =>
        new(year, month, day, hour, minute, second, TimeSpan.Zero);

    // The first days of count months, starting with the given one.
    protected static DateOnly[] Months(int year, int month, int count) =>
        Enumerable.Range(0, count).Select(i => new DateOnly(year, month, 1).AddMonths(i)).ToArray();

    protected async Task AddTransformersAsync(int count)
    {
        await using var db = NewContext();
        for (var id = 1; id <= count; id++)
            db.Transformers.Add(new Transformer { Id = id, Name = $"T{id}", Health = Health.Good });
        await db.SaveChangesAsync(Ct);
    }

    // A full day of readings for every transformer on every day from first to last.
    protected Task AddDaysAsync(string first, string last) => ExecuteAsync($"""
        INSERT INTO voltage_days (transformer_id, day, voltages)
        SELECT t.id, d::date, ARRAY(SELECT 33000 + h FROM generate_series(0, 23) AS h)::real[]
        FROM transformers t, generate_series('{first}'::date, '{last}'::date, interval '1 day') AS d
        """);

    protected async Task<NpgsqlConnection> OpenConnectionAsync()
    {
        var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync(Ct);
        return connection;
    }

    protected async Task ExecuteAsync(string sql)
    {
        await using var connection = await OpenConnectionAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(Ct);
    }

    protected async Task<T> ScalarAsync<T>(string sql)
    {
        await using var connection = await OpenConnectionAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync(Ct))!;
    }

    protected async Task<List<T>> ListAsync<T>(string sql)
    {
        await using var connection = await OpenConnectionAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(Ct);
        var values = new List<T>();
        while (await reader.ReadAsync(Ct))
            values.Add(reader.GetFieldValue<T>(0));
        return values;
    }

    // Opens a transaction, takes a lock in it with the statement and holds the lock until it is disposed,
    // as a write, a long query or another run would.
    // PostgreSQL ends the transaction's session after LockWaitLimit, so a run that would wait for the lock
    // without a limit gets it, and the test fails on what it expected instead of waiting forever.
    protected async Task<IAsyncDisposable> HoldLockAsync(string lockStatement)
    {
        var connection = await OpenConnectionAsync();
        var transaction = await connection.BeginTransactionAsync(Ct);
        await using var command = new NpgsqlCommand(
            $"SET LOCAL idle_in_transaction_session_timeout = {(int)LockWaitLimit.TotalMilliseconds}; {lockStatement}",
            connection, transaction);
        await command.ExecuteNonQueryAsync(Ct);
        return new HeldLock(connection);
    }

    // Waits until count sessions of this test's database wait for a lock that matches the condition on
    // pg_locks, for example until a run waits for a lock that the test holds. Gives up after LockWaitLimit.
    protected async Task WaitForLockWaitsAsync(string condition, int count = 1)
    {
        var waited = Stopwatch.StartNew();
        while (await ScalarAsync<long>($"SELECT count(*) FROM ({LockWaitsQuery}) AS w WHERE {condition}") < count)
        {
            if (waited.Elapsed > LockWaitLimit)
            {
                var waits = await ListAsync<string>($"SELECT concat_ws(' ', locktype, mode, relation::regclass) FROM ({LockWaitsQuery}) AS w");
                throw new TimeoutException(
                    $"Waited {LockWaitLimit} for {count} lock waits where {condition}; the waits now: [{string.Join(", ", waits)}]");
            }
            await Task.Delay(10, Ct);
        }
    }

    // The locks that sessions of this test's database wait for.
    private const string LockWaitsQuery = """
        SELECT * FROM pg_locks
        WHERE NOT granted AND database = (SELECT oid FROM pg_database WHERE datname = current_database())
        """;

    // Ends the transaction and with it the lock. When PostgreSQL has already ended the session, disposing
    // fails with that error, which would hide why the test failed.
    private sealed class HeldLock(NpgsqlConnection connection) : IAsyncDisposable
    {
        // SQLSTATE idle_in_transaction_session_timeout. PostgresErrorCodes has no name for it.
        private const string IdleInTransactionSessionTimeout = "25P03";

        public async ValueTask DisposeAsync()
        {
            try
            {
                await connection.DisposeAsync();
            }
            catch (PostgresException e) when (e.SqlState == IdleInTransactionSessionTimeout)
            {
            }
        }
    }
}
