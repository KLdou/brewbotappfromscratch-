using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace BrewBotApp.Infrastructure.Persistence;

public sealed class BrewBotDbContextFactory : IDesignTimeDbContextFactory<BrewBotDbContext>
{
    public BrewBotDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("BREWBOT_DESIGN_CONNECTION");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "BREWBOT_DESIGN_CONNECTION environment variable must be set to create design-time BrewBotDbContext."
            );
        }
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(
                connectionString,
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")
            )
            .Options;
        return new BrewBotDbContext(options);
    }
}
