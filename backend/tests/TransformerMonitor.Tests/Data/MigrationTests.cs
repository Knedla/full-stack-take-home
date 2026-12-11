using Microsoft.EntityFrameworkCore;
using TransformerMonitor.Data.Entities;

namespace TransformerMonitor.Tests.Data;

public class MigrationTests(PostgresFixture postgres) : IDisposable
{
    // The test's database. xUnit makes a new instance for each test.
    private string connectionString = "";

    public void Dispose()
    {
        // No database: creating it failed, and that error is the one to see.
        if (connectionString != "")
            PostgresFixture.ClearPool(connectionString);
    }

    [Fact]
    public async Task The_migrations_build_the_whole_schema_on_an_empty_database()
    {
        var ct = TestContext.Current.CancellationToken;
        connectionString = await postgres.CreateEmptyDatabaseAsync();
        await using var db = PostgresFixture.CreateContext(connectionString);

        // EF 10 would also refuse to migrate if the model had changes that no migration holds.
        Assert.False(db.Database.HasPendingModelChanges());
        await db.Database.MigrateAsync(ct);

        Assert.Equal(db.Database.GetMigrations(), await db.Database.GetAppliedMigrationsAsync(ct));
        // voltage_days is written in SQL, outside the model, as a table partitioned by month.
        var kind = await db.Database
            .SqlQuery<string>($"SELECT relkind::text AS \"Value\" FROM pg_class WHERE relname = {VoltageDay.TableName}")
            .SingleAsync(ct);
        Assert.Equal("p", kind);
    }

    [Fact]
    public async Task Migrating_a_migrated_database_again_applies_nothing()
    {
        var ct = TestContext.Current.CancellationToken;
        // A copy of the template, which MigrateAsync built: the database as the Migrator finds it on a deploy
        // without new migrations.
        connectionString = await postgres.CreateDatabaseAsync();
        await using var db = PostgresFixture.CreateContext(connectionString);
        var migrations = db.Database.GetMigrations().ToList();
        Assert.Equal(migrations, await db.Database.GetAppliedMigrationsAsync(ct));

        await db.Database.MigrateAsync(ct);

        Assert.Equal(migrations, await db.Database.GetAppliedMigrationsAsync(ct));
    }
}
