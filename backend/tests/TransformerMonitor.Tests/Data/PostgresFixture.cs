using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;
using TransformerMonitor.Data;
using TransformerMonitor.Tests.Data;

[assembly: AssemblyFixture(typeof(PostgresFixture))]

namespace TransformerMonitor.Tests.Data;

// One PostgreSQL container for the whole test run. The migrations run once, into a template database,
// and every test gets a copy of its own: the tests run in parallel, and advisory locks are per database.
public sealed class PostgresFixture : IAsyncLifetime
{
    // The image docker-compose.yml runs.
    private const string Image = "postgres:18";
    private const string TemplateDatabase = "template_transformers";

    // Testcontainers turns synchronous_commit off for speed. VACUUM does not mark a page all-visible
    // while the commit of its rows may still be unwritten, so closing a month right after its rows
    // were written would leave its pages unmarked. Production keeps the default, on.
    private readonly PostgreSqlContainer container = new PostgreSqlBuilder(Image)
        .WithCommand("-c", "synchronous_commit=on")
        .Build();

    public async ValueTask InitializeAsync()
    {
        await container.StartAsync();
        await ExecuteAsync($"CREATE DATABASE {TemplateDatabase}");

        // Without a pool: CREATE DATABASE refuses a template that still has connections open.
        await using var db = CreateContext(ConnectionString(TemplateDatabase, pooling: false));
        await db.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => container.DisposeAsync();

    // A new database without the migrations.
    public async Task<string> CreateEmptyDatabaseAsync()
    {
        var name = NewDatabaseName();
        await ExecuteAsync($"CREATE DATABASE {name}");
        return ConnectionString(name);
    }

    // A new database with the migrations applied and no data.
    public async Task<string> CreateDatabaseAsync()
    {
        var name = NewDatabaseName();
        await ExecuteAsync($"CREATE DATABASE {name} TEMPLATE {TemplateDatabase}");
        return ConnectionString(name);
    }

    public static AppDbContext CreateContext(string connectionString) =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connectionString).Options);

    // Closes the pooled connections to a test's database. The pool keeps them open after the test ends;
    // without this they add up across the run, and the server's max_connections counts them all.
    public static void ClearPool(string connectionString)
    {
        using var connection = new NpgsqlConnection(connectionString);
        NpgsqlConnection.ClearPool(connection);
    }

    private static string NewDatabaseName() => $"test_{Guid.NewGuid():N}";

    private string ConnectionString(string database, bool pooling = true) =>
        new NpgsqlConnectionStringBuilder(container.GetConnectionString()) { Database = database, Pooling = pooling }
            .ConnectionString;

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(container.GetConnectionString());
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
