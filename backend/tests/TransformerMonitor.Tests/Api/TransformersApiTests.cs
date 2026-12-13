using TransformerMonitor.Api.Transformers;
using TransformerMonitor.Data;
using TransformerMonitor.Data.Entities;
using TransformerMonitor.Tests.Data;

namespace TransformerMonitor.Tests.Api;

// GET /api/transformers. Search, filters, sorting and paging all run in PostgreSQL, so the tests read their
// results through HTTP, from rows written for each case.
public class TransformersApiTests(PostgresFixture postgres, ApiFixture api) : ApiTest(postgres, api)
{
    [Fact]
    public async Task Search_ignores_case_takes_an_underscore_literally_and_the_filters_narrow_it()
    {
        var page = await GetAsync<TransformerPage>(
            "/api/transformers?search=OAK&region=York&region=Leeds&health=Good&health=Critical&includeTotal=true");

        // "OAK" in three spellings, sorted by name, the default. Oakwood is in Kent, Oakley is Fair.
        Assert.Equal([(2, "BROOKHAM OAK T2"), (3, "Little oaks T3"), (1, "Oakham Grid T1")], Names(page));
        Assert.Equal(3, page.Total);

        // Not Ashford TX1 or Paging T11: an underscore that matched any one character would find them too.
        var underscore = await GetAsync<TransformerPage>("/api/transformers?search=T_1");
        Assert.Equal([(7, "Ashford T_1")], Names(underscore));
    }

    [Fact]
    public async Task Rows_with_the_same_region_are_ordered_by_id_so_each_is_on_exactly_one_page()
    {
        // The five Paging rows: Kent 11, 12, 13 and York 14, 15, stored from 15 down to 11. Without the id in the
        // ORDER BY, PostgreSQL may return equal regions in any order, and a different one for each LIMIT and
        // OFFSET (PostgreSQL docs, 7.6), so a row could show on two pages or on none.
        const string Url = "/api/transformers?search=Paging&sort=Region&pageSize=2";

        Assert.Equal([(11, "Kent"), (12, "Kent")], Regions(await GetAsync<TransformerPage>($"{Url}&page=1")));
        Assert.Equal([(13, "Kent"), (14, "York")], Regions(await GetAsync<TransformerPage>($"{Url}&page=2")));
        Assert.Equal([(15, "York")], Regions(await GetAsync<TransformerPage>($"{Url}&page=3")));
    }

    // Each row is here for one case. One SaveChanges per row, so the rows are stored in the order of the list.
    protected override async Task SeedAsync(AppDbContext db)
    {
        Transformer[] transformers =
        [
            // Found by "OAK" with regions York and Leeds and health Good and Critical.
            new() { Id = 1, Name = "Oakham Grid T1", Region = "York", Health = Health.Good },
            new() { Id = 2, Name = "BROOKHAM OAK T2", Region = "Leeds", Health = Health.Critical },
            new() { Id = 3, Name = "Little oaks T3", Region = "York", Health = Health.Good },
            // Left out by one of them each: the region, the health, the search.
            new() { Id = 4, Name = "Oakwood T4", Region = "Kent", Health = Health.Good },
            new() { Id = 5, Name = "Oakley T5", Region = "York", Health = Health.Fair },
            new() { Id = 6, Name = "Ashford T6", Region = "York", Health = Health.Good },
            // "T_1" in the name, and in its place a character the underscore would stand for.
            new() { Id = 7, Name = "Ashford T_1", Region = "Kent", Health = Health.Fair },
            new() { Id = 8, Name = "Ashford TX1", Region = "Kent", Health = Health.Fair },
            // Equal regions stored against the order of their ids.
            new() { Id = 15, Name = "Paging T15", Region = "York", Health = Health.Good },
            new() { Id = 14, Name = "Paging T14", Region = "York", Health = Health.Good },
            new() { Id = 13, Name = "Paging T13", Region = "Kent", Health = Health.Good },
            new() { Id = 12, Name = "Paging T12", Region = "Kent", Health = Health.Good },
            new() { Id = 11, Name = "Paging T11", Region = "Kent", Health = Health.Good },
        ];
        foreach (var transformer in transformers)
        {
            db.Transformers.Add(transformer);
            await db.SaveChangesAsync(Ct);
        }
    }

    private static IEnumerable<(int, string?)> Names(TransformerPage page) =>
        page.Items.Select(row => (row.Id, row.Name));

    private static IEnumerable<(int, string?)> Regions(TransformerPage page) =>
        page.Items.Select(row => (row.Id, row.Region));
}
