using Microsoft.AspNetCore.Mvc.Testing;
using TransformerMonitor.Data;
using TransformerMonitor.Tests.Data;

namespace TransformerMonitor.Tests.Api;

// The Api of one test class, on a database of its own. The database is filled when the first test starts and the
// tests only read it, so it is filled once (EF Core docs, "Testing against your production database system").
// WebApplicationFactory runs the Api's own Program in memory, with the connection string of that database.
public sealed class ApiFixture : IAsyncDisposable
{
    private WebApplicationFactory<Program>? factory;
    private HttpClient? client;
    private string connectionString = "";

    // xUnit gives a fixture no other fixture, so each test passes in the container and the data of its class.
    // The tests of one class run one after another, so only the first call creates anything.
    public async Task<HttpClient> ClientAsync(PostgresFixture postgres, Func<AppDbContext, Task> seed)
    {
        if (client is not null)
            return client;

        connectionString = await postgres.CreateDatabaseAsync();
        await using (var db = PostgresFixture.CreateContext(connectionString))
            await seed(db);

        factory = new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
            host.UseSetting($"ConnectionStrings:{AppDbContext.ConnectionStringName}", connectionString));
        return client = factory.CreateClient();
    }

    public async ValueTask DisposeAsync()
    {
        client?.Dispose();
        if (factory is not null)
            await factory.DisposeAsync();
        // The connections the Api and the seed left in the pool, as DatabaseTest closes them after each test.
        if (connectionString != "")
            PostgresFixture.ClearPool(connectionString);
    }
}
