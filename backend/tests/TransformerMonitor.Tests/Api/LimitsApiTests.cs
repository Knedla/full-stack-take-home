using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Http;
using TransformerMonitor.Data;
using TransformerMonitor.Tests.Data;

namespace TransformerMonitor.Tests.Api;

// The request limits, one step over each. The defaults: 100 rows per page, 10 transformers per chart and 1,500
// points per line.
public class LimitsApiTests(PostgresFixture postgres, ApiFixture api) : ApiTest(postgres, api)
{
    [Theory]
    [InlineData("/api/transformers?pageSize=101", "pageSize")]
    [InlineData("/api/voltage?ids=1&ids=2&ids=3&ids=4&ids=5&ids=6&ids=7&ids=8&ids=9&ids=10&ids=11" +
        "&from=2026-08-01T00:00:00Z&to=2026-08-01T01:00:00Z&bucket=Hour", "ids")]
    // 1,501 hours after from: 62 days and 13 hours.
    [InlineData("/api/voltage?ids=1&from=2026-08-01T00:00:00Z&to=2026-10-02T13:00:00Z&bucket=Hour", "to")]
    public async Task A_request_over_a_limit_gets_400_naming_the_parameter(string url, string parameter)
    {
        var response = await GetAsync(url);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>(Ct);
        Assert.Equal([parameter], problem!.Errors.Keys);
    }

    // The checks refuse the requests before any query, so the database stays empty.
    protected override Task SeedAsync(AppDbContext db) => Task.CompletedTask;
}
