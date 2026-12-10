using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace TransformerMonitor.Data;

// Used only by the dotnet ef tool, which needs a context outside of any app.
public class AppDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        // Same variable as in the apps; the default is the database from docker-compose.yml.
        var connectionString = Environment.GetEnvironmentVariable($"ConnectionStrings__{AppDbContext.ConnectionStringName}")
            ?? "Host=localhost;Port=5432;Database=transformers;Username=postgres;Password=postgres";

        return new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connectionString).Options);
    }
}
