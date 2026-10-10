using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace BrewBotApp.Infrastructure.Persistence;

public sealed class BrewBotDbContextFactory : IDesignTimeDbContextFactory<BrewBotDbContext>
{
    public BrewBotDbContext CreateDbContext(string[] args)
    {
        var connectionString =
            Environment.GetEnvironmentVariable("BREWBOT_DESIGN_CONNECTION")
            ?? "Host=localhost;Database=design_only;Username=design_only;Password=design_only";
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(
                connectionString,
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")
            )
            .Options;
        return new BrewBotDbContext(options);
    }
}
