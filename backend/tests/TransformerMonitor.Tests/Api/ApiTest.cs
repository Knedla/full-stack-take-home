using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using TransformerMonitor.Data;
using TransformerMonitor.Tests.Data;

namespace TransformerMonitor.Tests.Api;

// A class of Api tests. They send HTTP requests to the Api, which reads the rows that SeedAsync writes once for
// the class.
public abstract class ApiTest(PostgresFixture postgres, ApiFixture api) : IClassFixture<ApiFixture>
{
    // Enums by name, as the Api writes them.
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    // The rows the tests of the class read.
    protected abstract Task SeedAsync(AppDbContext db);

    protected async Task<HttpResponseMessage> GetAsync(string url)
    {
        var client = await api.ClientAsync(postgres, SeedAsync);
        return await client.GetAsync(url, Ct);
    }

    // The body of a response that must be 200.
    protected async Task<T> GetAsync<T>(string url)
    {
        var response = await GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<T>(Json, Ct))!;
    }

    protected static DateTime Utc(int year, int month, int day, int hour = 0) =>
        new(year, month, day, hour, 0, 0, DateTimeKind.Utc);
}
