using System.Diagnostics;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.TestSupport.Postgres;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Postgres.IntegrationTests.Schema;

public sealed class PersistenceBehaviorTests
{
    [Fact]
    public async Task Unset_true_default_and_explicit_false_round_trip_through_postgresql()
    {
        var settings = TestDatabaseSettings.Load();
        var runId = RequireRunnerRunId();
        await using var lease = await OwnedDatabaseLease.CreateAsync(settings, runId);
        var options = CreateOptions(lease.MigrationDataSource);
        await MigrateUnderMaintenanceGateAsync(lease, options);

        var unsetId = Guid.NewGuid();
        var falseId = Guid.NewGuid();
        await using (var context = new BrewBotDbContext(options))
        {
            context.CanonicalIngredients.Add(
                NewIngredient(unsetId, "default.unset", "Unset default")
            );
            context.CanonicalIngredients.Add(
                NewIngredient(falseId, "default.false", "Explicit false", isActive: false)
            );
            await context.SaveChangesAsync();
        }

        await using var read = new BrewBotDbContext(options);
        Assert.True(
            await read
                .CanonicalIngredients.AsNoTracking()
                .Where(row => row.Id == unsetId)
                .Select(row => row.IsActive)
                .SingleAsync()
        );
        Assert.False(
            await read
                .CanonicalIngredients.AsNoTracking()
                .Where(row => row.Id == falseId)
                .Select(row => row.IsActive)
                .SingleAsync()
        );
    }

    [Fact]
    public async Task Modified_row_uses_injected_clock_and_keeps_created_at_and_original_version()
    {
        var settings = TestDatabaseSettings.Load();
        var runId = RequireRunnerRunId();
        await using var lease = await OwnedDatabaseLease.CreateAsync(settings, runId);
        var options = CreateOptions(lease.MigrationDataSource);
        await MigrateUnderMaintenanceGateAsync(lease, options);

        var id = Guid.NewGuid();
        await using (var insert = new BrewBotDbContext(options))
        {
            insert.CanonicalIngredients.Add(
                NewIngredient(id, "clock.update", "Before clock update")
            );
            await insert.SaveChangesAsync();
        }

        var timeProvider = new FixedTimeProvider(
            new DateTimeOffset(2040, 2, 3, 4, 5, 6, TimeSpan.Zero)
        );
        var constructor = typeof(BrewBotDbContext).GetConstructor([
            typeof(DbContextOptions<BrewBotDbContext>),
            typeof(TimeProvider),
        ]);
        Assert.NotNull(constructor);
        await using (var update = (BrewBotDbContext)constructor.Invoke([options, timeProvider]))
        {
            var row = await update.CanonicalIngredients.SingleAsync(candidate =>
                candidate.Id == id
            );
            var createdAt = row.CreatedAt;
            var originalVersion = row.ConcurrencyVersion;
            row.Name = "After clock update";
            await update.SaveChangesAsync(acceptAllChangesOnSuccess: false);
            Assert.Equal(timeProvider.GetUtcNow(), row.UpdatedAt);
            Assert.Equal(createdAt, row.CreatedAt);
            Assert.Equal(originalVersion + 1, row.ConcurrencyVersion);
            Assert.Equal(
                originalVersion,
                update.Entry(row).Property(candidate => candidate.ConcurrencyVersion).OriginalValue
            );
        }

        await using var verify = new BrewBotDbContext(options);
        var stored = await verify
            .CanonicalIngredients.AsNoTracking()
            .SingleAsync(candidate => candidate.Id == id);
        Assert.Equal(timeProvider.GetUtcNow(), stored.UpdatedAt);
    }

    private static CanonicalIngredientRow NewIngredient(
        Guid id,
        string key,
        string name,
        bool? isActive = null
    )
    {
        var row = new CanonicalIngredientRow
        {
            Id = id,
            CanonicalKey = key,
            Kind = "Malt",
            Name = name,
            Aliases = [],
            DefaultStockMode = "Tracked",
        };
        if (isActive.HasValue)
        {
            row.IsActive = isActive.Value;
        }

        return row;
    }

    private static string RequireRunnerRunId()
    {
        var runId = Environment.GetEnvironmentVariable("BREWBOT_TEST_RUN_ID");
        if (!Guid.TryParseExact(runId, "N", out _))
        {
            throw new InvalidOperationException(
                "BREWBOT_TEST_RUN_ID must be set by the owned-database runner."
            );
        }

        return runId!;
    }

    private static DbContextOptions<BrewBotDbContext> CreateOptions(
        Npgsql.NpgsqlDataSource dataSource
    ) =>
        new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(
                dataSource,
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")
            )
            .Options;

    private static async Task MigrateUnderMaintenanceGateAsync(
        OwnedDatabaseLease lease,
        DbContextOptions<BrewBotDbContext> options
    )
    {
        await using var maintenanceGate = await OwnedDatabaseMaintenanceGate.AcquireAsync(
            lease.ServerIdentity
        );
        var maintenanceTimer = Stopwatch.StartNew();
        try
        {
            await MigrateAsync(options);
            OwnedDatabaseDiagnostics.Record(
                "schema_test_maintenance",
                "migration",
                "succeeded",
                maintenanceTimer.Elapsed
            );
        }
        catch (Exception exception)
        {
            OwnedDatabaseDiagnostics.Record(
                "schema_test_maintenance",
                "migration",
                "failed",
                maintenanceTimer.Elapsed,
                exception
            );
            throw;
        }
    }

    private static async Task MigrateAsync(DbContextOptions<BrewBotDbContext> options)
    {
        await using var context = new BrewBotDbContext(options);
        await context.Database.MigrateAsync();
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
