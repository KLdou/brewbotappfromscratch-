using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BrewBotApp.Infrastructure.Tests.Mapping;

public sealed class BrewBotDbContextUpdateTests
{
    [Fact]
    public void Modified_mutable_rows_use_injected_clock_and_preserve_original_version_and_creation_time()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=model_only;Username=unused;Password=unused")
            .AddInterceptors(new StopBeforeDatabaseInterceptor())
            .Options;
        var clockNow = new DateTimeOffset(2040, 2, 3, 4, 5, 6, TimeSpan.Zero);
        var clock = new FixedTimeProvider(clockNow);
        var constructor = typeof(BrewBotDbContext).GetConstructor([
            typeof(DbContextOptions<BrewBotDbContext>),
            typeof(TimeProvider),
        ]);
        Assert.NotNull(constructor);

        using var context = (BrewBotDbContext)constructor.Invoke([options, clock]);
        var createdAt = new DateTimeOffset(2020, 1, 2, 3, 4, 5, TimeSpan.Zero);
        var row = new CanonicalIngredientRow
        {
            Id = Guid.NewGuid(),
            CanonicalKey = "test.clock",
            Kind = "Malt",
            Name = "Clock target",
            Aliases = [],
            IsActive = true,
            CreatedAt = createdAt,
            UpdatedAt = createdAt,
            ConcurrencyVersion = 7,
            DefaultStockMode = "Tracked",
        };
        context.Attach(row);
        context.Entry(row).Property(entity => entity.Name).IsModified = true;

        Assert.Throws<StopBeforeDatabaseException>(() => context.SaveChanges());

        var entry = context.Entry(row);
        Assert.Equal(clockNow, row.UpdatedAt);
        Assert.Equal(createdAt, row.CreatedAt);
        Assert.Equal(8, row.ConcurrencyVersion);
        Assert.Equal(7, entry.Property(entity => entity.ConcurrencyVersion).OriginalValue);
    }

    [Fact]
    public void Explicitly_modified_updated_at_is_preserved_while_concurrency_version_advances()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=model_only;Username=unused;Password=unused")
            .AddInterceptors(new StopBeforeDatabaseInterceptor())
            .Options;
        var contextClock = new FixedTimeProvider(
            new DateTimeOffset(2040, 2, 3, 4, 5, 6, TimeSpan.Zero)
        );
        var explicitUpdatedAt = new DateTimeOffset(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);

        using var context = new BrewBotDbContext(options, contextClock);
        var createdAt = new DateTimeOffset(2020, 1, 2, 3, 4, 5, TimeSpan.Zero);
        var row = new CanonicalIngredientRow
        {
            Id = Guid.NewGuid(),
            CanonicalKey = "test.explicit-clock",
            Kind = "Malt",
            Name = "Clock target",
            Aliases = [],
            IsActive = true,
            CreatedAt = createdAt,
            UpdatedAt = createdAt,
            ConcurrencyVersion = 7,
            DefaultStockMode = "Tracked",
        };
        context.Attach(row);
        row.UpdatedAt = explicitUpdatedAt;
        context.Entry(row).Property(entity => entity.UpdatedAt).IsModified = true;

        Assert.Throws<StopBeforeDatabaseException>(() => context.SaveChanges());

        var entry = context.Entry(row);
        Assert.Equal(explicitUpdatedAt, row.UpdatedAt);
        Assert.Equal(createdAt, row.CreatedAt);
        Assert.Equal(8, row.ConcurrencyVersion);
        Assert.Equal(7, entry.Property(entity => entity.ConcurrencyVersion).OriginalValue);
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class StopBeforeDatabaseInterceptor : SaveChangesInterceptor
    {
        public override InterceptionResult<int> SavingChanges(
            DbContextEventData eventData,
            InterceptionResult<int> result
        ) => throw new StopBeforeDatabaseException();
    }

    private sealed class StopBeforeDatabaseException : Exception { }
}
