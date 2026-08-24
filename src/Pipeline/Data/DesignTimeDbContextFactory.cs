using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Pipeline.Data;

/// <summary>
/// Lets <c>dotnet ef migrations</c> build the model without a live database. Migrations
/// are generated from the model — no connection is opened — so the placeholder string
/// below is never dialed. The real connection string comes from
/// <c>LVNEWS_DB_CONNECTION</c> at runtime (see <c>.env.example</c>); the database is
/// provisioned before Phase 1.
/// </summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        Config.DotEnv.Load();

        var connection = Environment.GetEnvironmentVariable("LVNEWS_DB_CONNECTION")
            ?? "Host=localhost;Port=5432;Database=lvnews;Username=lvnews;Password=placeholder";

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connection, o => o.UseVector())
            .Options;

        return new AppDbContext(options);
    }
}
