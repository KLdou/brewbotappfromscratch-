using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.KnowledgeSharing;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Persistence.Models.Stores;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;

namespace BrewBotApp.Infrastructure.Persistence;

public sealed class BrewBotDbContext(
    DbContextOptions<BrewBotDbContext> options,
    TimeProvider? timeProvider = null
) : DbContext(options)
{
    private readonly TimeProvider timeProvider = timeProvider ?? TimeProvider.System;
    private int suppressConcurrencyVersionAdvanceDepth;
    private CommitCleanup? deferredCommitCleanup;
    private int contextDisposeRequested;
    internal QueryFaultState QueryFaultState { get; } = new();

    public DbSet<AppUserRow> AppUsers => Set<AppUserRow>();
    public DbSet<CanonicalIngredientRow> CanonicalIngredients => Set<CanonicalIngredientRow>();
    public DbSet<BrewPlanRow> BrewPlans => Set<BrewPlanRow>();
    public DbSet<BrewPlanRevisionRow> BrewPlanRevisions => Set<BrewPlanRevisionRow>();
    public DbSet<BrewSessionRow> BrewSessions => Set<BrewSessionRow>();
    public DbSet<InventoryItemRow> InventoryItems => Set<InventoryItemRow>();

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        base.OnConfiguring(optionsBuilder);
        optionsBuilder.AddInterceptors(new QueryFaultCommandInterceptor(QueryFaultState));

        var coreExt =
            optionsBuilder.Options.FindExtension<CoreOptionsExtension>()
            ?? new CoreOptionsExtension();
        var previousLogger = coreExt.DbContextLogger;
        var composingLogger = new QueryFaultDbContextLogger(QueryFaultState, previousLogger);
        var updatedExt = coreExt.WithDbContextLogger(composingLogger);
        ((IDbContextOptionsBuilderInfrastructure)optionsBuilder).AddOrUpdateExtension(updatedExt);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Conventions.Remove<ForeignKeyIndexConvention>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("brew");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(BrewBotDbContext).Assembly);

        // EF's relationship convention adds an index for every FK. The physical catalog
        // declares the exact index set, so generated mappings own all index declarations.
        foreach (var entity in modelBuilder.Model.GetEntityTypes())
        {
            foreach (
                var index in entity
                    .GetIndexes()
                    .Where(index =>
                        index.GetDatabaseName() is null
                        || index.GetDatabaseName()!.StartsWith("IX_", StringComparison.Ordinal)
                    )
                    .ToArray()
            )
            {
                entity.RemoveIndex(index);
            }
        }
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        AdvanceConcurrencyVersions();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default
    )
    {
        AdvanceConcurrencyVersions();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    internal IDisposable SuppressConcurrencyVersionAdvance()
    {
        this.suppressConcurrencyVersionAdvanceDepth++;
        return new ConcurrencyVersionSuppressionScope(this);
    }

    internal CommitCleanup? DeferredCommitCleanup => Volatile.Read(ref this.deferredCommitCleanup);

    internal void AttachDeferredCommitCleanup(CommitCleanup cleanup)
    {
        ArgumentNullException.ThrowIfNull(cleanup);
        Volatile.Write(ref this.deferredCommitCleanup, cleanup);
    }

    public override void Dispose()
    {
        if (Volatile.Read(ref this.deferredCommitCleanup) is { } cleanup)
        {
            if (Interlocked.Exchange(ref this.contextDisposeRequested, 1) != 0)
            {
                return;
            }

            cleanup.DisposeContextOrDefer(DisposeBase, DisposeBaseAsync);
            return;
        }

        base.Dispose();
    }

    public override ValueTask DisposeAsync()
    {
        if (Volatile.Read(ref this.deferredCommitCleanup) is { } cleanup)
        {
            if (Interlocked.Exchange(ref this.contextDisposeRequested, 1) != 0)
            {
                return ValueTask.CompletedTask;
            }

            return cleanup.DisposeContextOrDeferAsync(DisposeBaseAsync);
        }

        return base.DisposeAsync();
    }

    private void DisposeBase() => base.Dispose();

    private ValueTask DisposeBaseAsync() => base.DisposeAsync();

    private void AdvanceConcurrencyVersions()
    {
        if (this.suppressConcurrencyVersionAdvanceDepth > 0)
        {
            return;
        }

        foreach (
            var entry in ChangeTracker.Entries().Where(entry => entry.State == EntityState.Modified)
        )
        {
            var version = entry.Metadata.FindProperty("ConcurrencyVersion");
            if (version is null)
            {
                continue;
            }

            var property = entry.Property("ConcurrencyVersion");
            property.CurrentValue =
                Convert.ToInt64(
                    property.OriginalValue,
                    System.Globalization.CultureInfo.InvariantCulture
                ) + 1;
            var updatedAt = entry.Metadata.FindProperty("UpdatedAt");
            if (updatedAt is not null && !entry.Property(updatedAt.Name).IsModified)
            {
                entry.Property(updatedAt.Name).CurrentValue = this
                    .timeProvider.GetUtcNow()
                    .ToUniversalTime();
            }
        }
    }

    private sealed class ConcurrencyVersionSuppressionScope(BrewBotDbContext owner) : IDisposable
    {
        private bool disposed;

        public void Dispose()
        {
            if (this.disposed)
            {
                return;
            }

            this.disposed = true;
            if (owner.suppressConcurrencyVersionAdvanceDepth > 0)
            {
                owner.suppressConcurrencyVersionAdvanceDepth--;
            }
        }
    }
}
