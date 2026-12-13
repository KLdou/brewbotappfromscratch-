using System.Data.Common;
using System.Text;
using BrewBotApp.Application.Account;
using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewPlans;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.Canonical;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Equipment;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Balances;
using BrewBotApp.Application.Inventory.Mapping;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Inventory.Packages;
using BrewBotApp.Application.Inventory.Queries;
using BrewBotApp.Application.Inventory.Receipts;
using BrewBotApp.Application.Inventory.Waste;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Application.Recipes;
using BrewBotApp.Application.WaterChemistry;
using BrewBotApp.Infrastructure;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.Postgres.IntegrationTests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Postgres.IntegrationTests.Commands;

public sealed class InventoryPackageMappingDatabaseTests(OwnedPersistenceFixture fixture)
    : IClassFixture<OwnedPersistenceFixture>
{
    private readonly OwnedPersistenceFixture fixture = fixture;

    [Fact]
    public async Task Initial_and_remap_update_usages_keep_revisions_and_reservations_and_replay_immutably()
    {
        await AssertOwnedDatabaseIdentityAsync();

        var ownerId = Guid.NewGuid();
        var canonicalA = Guid.NewGuid();
        var canonicalB = Guid.NewGuid();
        var inactiveCanonical = Guid.NewGuid();

        var seed = await SeedOwnerCanonicalsAndRecipeAsync(
            ownerId,
            [
                (canonicalA, "Hop", "Cascade", true),
                (canonicalB, "Hop", "Centennial", true),
                (inactiveCanonical, "Other", "Archived Kind", false),
            ]
        );

        var packageId = await SeedUnmappedPackageAsync(
            ownerId,
            "House Citrus Hop",
            "Other",
            100m,
            "g",
            alphaAcidPercent: 9.8m
        );
        var (usageId, revisionId) = await SeedUsageWithRevisionAsync(
            seed,
            packageId,
            initialUsageCanonicalId: null,
            canonicalAtUseId: null
        );
        var reservationId = await SeedPinnedReservationAsync(
            seed,
            packageId,
            canonicalId: null,
            reservedAmount: 40m,
            unit: "g"
        );

        // 1. Initial map null -> canonicalA
        MapInventoryPackageCanonicalResult map1;
        await using (var scope = this.CreateScopedSession(ownerId))
        {
            var res = await scope
                .ServiceProvider.GetRequiredService<IInventoryMappingCommands>()
                .MapPackageToCanonicalAsync(
                    new MapInventoryPackageCanonicalCommand("map-1", packageId, canonicalA, 1L)
                );
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            map1 = res.Value!;
        }

        Assert.False(map1.WasReplayed);
        Assert.Null(map1.PreviousCanonicalIngredientId);
        Assert.Null(map1.PreviousCanonicalName);
        Assert.Equal(canonicalA, map1.NewCanonicalIngredientId);
        Assert.Equal("Cascade", map1.NewCanonicalName);
        Assert.Equal("Other", map1.PreviousIngredientKind);
        Assert.Equal("Hop", map1.ResolvedIngredientKind);
        Assert.Equal(1, map1.UpdatedUsageCount);
        Assert.Equal(2L, map1.PackageConcurrencyVersion);
        var affected1 = Assert.Single(map1.AffectedReservations);
        Assert.Equal(reservationId, affected1.ReservationId);
        Assert.Null(affected1.CanonicalIngredientId);

        // Verify relational rows after initial map
        await using (var verify = this.fixture.CreateRuntimeContext())
        {
            var item = await verify
                .InventoryItems.AsNoTracking()
                .SingleAsync(x => x.Id == packageId);
            Assert.Equal(canonicalA, item.CanonicalIngredientId);
            Assert.Equal("Hop", item.IngredientKind);
            Assert.Equal("House Citrus Hop", item.OriginalName);
            Assert.Equal(9.8m, item.AlphaAcidPercent);
            Assert.Equal(2L, item.ConcurrencyVersion);

            var usage = await verify
                .Set<BrewIngredientUsageRow>()
                .AsNoTracking()
                .SingleAsync(x => x.Id == usageId);
            Assert.Equal(canonicalA, usage.CanonicalIngredientId);
            Assert.Equal(3L, usage.ConcurrencyVersion);

            var rev = await verify
                .Set<BrewUsageRevisionRow>()
                .AsNoTracking()
                .SingleAsync(x => x.Id == revisionId);
            Assert.Null(rev.CanonicalAtUseId);
            Assert.Equal("House Citrus Hop", rev.OriginalName);
            Assert.Equal("Other", rev.IngredientKind);

            var reservation = await verify
                .Set<InventoryReservationRow>()
                .AsNoTracking()
                .SingleAsync(x => x.Id == reservationId);
            Assert.Null(reservation.CanonicalIngredientId);
            Assert.Equal("Active", reservation.Status);
            Assert.Equal(40m, reservation.ReservedAmount);

            var ev = await verify
                .Set<InventoryMappingEventRow>()
                .AsNoTracking()
                .SingleAsync(x => x.Id == map1.MappingEventId);
            Assert.Null(ev.OldCanonicalId);
            Assert.Equal(canonicalA, ev.NewCanonicalId);
            Assert.Equal(map1.OperationId, ev.OperationId);
        }

        // 2. Inactive target canonical fails; same canonical fails
        await using (var scope = this.CreateScopedSession(ownerId))
        {
            var cmds = scope.ServiceProvider.GetRequiredService<IInventoryMappingCommands>();
            Assert.Equal(
                new CommandError(CommandFailureKind.NotFound, "CanonicalIngredientId"),
                (
                    await cmds.MapPackageToCanonicalAsync(
                        new MapInventoryPackageCanonicalCommand(
                            "map-inactive",
                            packageId,
                            inactiveCanonical,
                            2L
                        )
                    )
                ).Error
            );
        }

        await using (var scope = this.CreateScopedSession(ownerId))
        {
            var cmds = scope.ServiceProvider.GetRequiredService<IInventoryMappingCommands>();
            Assert.Equal(
                new CommandError(CommandFailureKind.Conflict, "CanonicalIngredientId"),
                (
                    await cmds.MapPackageToCanonicalAsync(
                        new MapInventoryPackageCanonicalCommand(
                            "map-same",
                            packageId,
                            canonicalA,
                            2L
                        )
                    )
                ).Error
            );
        }

        // 3. Re-map canonicalA -> canonicalB even after canonicalA becomes inactive
        await using (var mutateCtx = this.fixture.CreateRuntimeContext())
        {
            var cA = await mutateCtx.CanonicalIngredients.SingleAsync(c => c.Id == canonicalA);
            cA.IsActive = false;
            await mutateCtx.SaveChangesAsync();
        }

        await using (var scope = this.CreateScopedSession(ownerId))
        {
            var map2 = await scope
                .ServiceProvider.GetRequiredService<IInventoryMappingCommands>()
                .MapPackageToCanonicalAsync(
                    new MapInventoryPackageCanonicalCommand("map-2", packageId, canonicalB, 2L)
                );
            Assert.True(map2.IsSuccess, $"Unexpected error: {map2.Error}");
            Assert.Equal(canonicalA, map2.Value!.PreviousCanonicalIngredientId);
            Assert.Equal("Cascade", map2.Value.PreviousCanonicalName);
            Assert.Equal(canonicalB, map2.Value.NewCanonicalIngredientId);
            Assert.Equal("Centennial", map2.Value.NewCanonicalName);
            Assert.Equal(1, map2.Value.UpdatedUsageCount);
            Assert.Equal(3L, map2.Value.PackageConcurrencyVersion);
        }

        // 4. Replay of map-1 still returns historical null -> canonicalA snapshot
        await using (var scope = this.CreateScopedSession(ownerId))
        {
            var replay = await scope
                .ServiceProvider.GetRequiredService<IInventoryMappingCommands>()
                .MapPackageToCanonicalAsync(
                    new MapInventoryPackageCanonicalCommand("map-1", packageId, canonicalA, 1L)
                );
            Assert.True(replay.IsSuccess);
            Assert.True(replay.Value!.WasReplayed);
            Assert.Equal(map1.OperationId, replay.Value.OperationId);
            Assert.Equal(map1.MappingEventId, replay.Value.MappingEventId);
            Assert.Null(replay.Value.PreviousCanonicalIngredientId);
            Assert.Equal(canonicalA, replay.Value.NewCanonicalIngredientId);
            Assert.Equal(1, replay.Value.UpdatedUsageCount);
            Assert.Equal(2L, replay.Value.PackageConcurrencyVersion);
        }
    }

    [Fact]
    public async Task Rollback_on_commit_drop_and_concurrent_same_key_serialize_cleanly()
    {
        var ownerId = Guid.NewGuid();
        var canonicalId = Guid.NewGuid();
        await SeedOwnerCanonicalsAndRecipeAsync(ownerId, [(canonicalId, "Hop", "Mosaic", true)]);
        var pkg = await SeedUnmappedPackageAsync(ownerId, "Unknown Bag", null, 100m, "g");

        await using (
            var failScope = this.CreateScopedSession(
                ownerId,
                interceptor: new ThrowBeforeCommitInterceptor()
            )
        )
        {
            await Assert.ThrowsAsync<CommitOutcomeUnknownException>(() =>
                failScope
                    .ServiceProvider.GetRequiredService<IInventoryMappingCommands>()
                    .MapPackageToCanonicalAsync(
                        new MapInventoryPackageCanonicalCommand("map-retry", pkg, canonicalId, 1L)
                    )
            );
        }

        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));

        var first = Task.Run(
            async () =>
            {
                await using var scope = this.CreateScopedSession(
                    ownerId,
                    interceptor: new CommitBarrierInterceptor(ready, release.Task)
                );
                return await scope
                    .ServiceProvider.GetRequiredService<IInventoryMappingCommands>()
                    .MapPackageToCanonicalAsync(
                        new MapInventoryPackageCanonicalCommand("map-retry", pkg, canonicalId, 1L),
                        cts.Token
                    );
            },
            cts.Token
        );

        await ready.Task.WaitAsync(cts.Token);

        var second = Task.Run(
            async () =>
            {
                await using var scope = this.CreateScopedSession(
                    ownerId,
                    interceptor: new LockAttemptObserverInterceptor(waiting)
                );
                return await scope
                    .ServiceProvider.GetRequiredService<IInventoryMappingCommands>()
                    .MapPackageToCanonicalAsync(
                        new MapInventoryPackageCanonicalCommand("map-retry", pkg, canonicalId, 1L),
                        cts.Token
                    );
            },
            cts.Token
        );

        await waiting.Task.WaitAsync(cts.Token);
        release.TrySetResult();
        var results = await Task.WhenAll(first, second);
        Assert.True(results[0].IsSuccess);
        Assert.True(results[1].IsSuccess);
        Assert.False(results[0].Value!.WasReplayed);
        Assert.True(results[1].Value!.WasReplayed);
        Assert.Equal(results[0].Value!.OperationId, results[1].Value!.OperationId);
    }

    private async Task AssertOwnedDatabaseIdentityAsync()
    {
        Assert.True(Encoding.UTF8.GetByteCount(this.fixture.Lease.DatabaseName) <= 63);
        await using var context = this.fixture.CreateRuntimeContext();
        await using var conn = context.Database.GetDbConnection();
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT current_database(), current_user";
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(this.fixture.Lease.DatabaseName, reader.GetString(0));
        Assert.Equal(this.fixture.Lease.RoleName, reader.GetString(1));
    }

    private async Task<(
        Guid OwnerId,
        Guid RecipeVersionId,
        Guid OperationId
    )> SeedOwnerCanonicalsAndRecipeAsync(
        Guid ownerId,
        IReadOnlyList<(Guid Id, string Kind, string Name, bool IsActive)> canonicals
    )
    {
        var now = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var operationId = Guid.NewGuid();
        var recipeId = Guid.NewGuid();
        var recipeVersionId = Guid.NewGuid();

        await using var context = this.fixture.CreateRuntimeContext();
        context.AppUsers.Add(
            new AppUserRow
            {
                Id = ownerId,
                DisplayName = $"User {ownerId:N}",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            }
        );
        foreach (var (id, kind, name, isActive) in canonicals)
        {
            context.CanonicalIngredients.Add(
                new CanonicalIngredientRow
                {
                    Id = id,
                    CanonicalKey = $"canon.{id:N}",
                    Kind = kind,
                    Name = name,
                    Aliases = [],
                    IsActive = isActive,
                    DefaultStockMode = "Tracked",
                    CreatedAt = now,
                    UpdatedAt = now,
                    ConcurrencyVersion = 1L,
                }
            );
        }

        context
            .Set<DomainOperationRow>()
            .Add(
                new DomainOperationRow
                {
                    Id = operationId,
                    UserId = ownerId,
                    Kind = "SeedMappingInfra",
                    IdempotencyKey = $"seed-{operationId:N}",
                    RequestHash = new string('a', 64),
                    Status = "Committed",
                    CommittedAt = now,
                    CreatedAt = now,
                    UpdatedAt = now,
                    ConcurrencyVersion = 1L,
                }
            );
        context
            .Set<RecipeRow>()
            .Add(
                new RecipeRow
                {
                    Id = recipeId,
                    UserId = ownerId,
                    Name = "Seed Recipe",
                    State = "Proposed",
                    Visibility = "Private",
                    CreatedAt = now,
                    UpdatedAt = now,
                    ConcurrencyVersion = 1L,
                }
            );
        context
            .Set<RecipeVersionRow>()
            .Add(
                new RecipeVersionRow
                {
                    Id = recipeVersionId,
                    UserId = ownerId,
                    RecipeId = recipeId,
                    RevisionNumber = 1,
                    NameSnapshot = "Seed Recipe v1",
                    TargetVolumeMl = 20_000m,
                    TargetVolumeBasis = "IntoFermenter",
                    TargetOgBrix = 12m,
                    SourceKind = "Manual",
                    ProposalOperationId = operationId,
                    AcceptedAt = now,
                    CreatedAt = now,
                }
            );
        await context.SaveChangesAsync();
        return (ownerId, recipeVersionId, operationId);
    }

    private async Task<Guid> SeedUnmappedPackageAsync(
        Guid ownerId,
        string originalName,
        string? ingredientKind,
        decimal amount,
        string unit,
        decimal? alphaAcidPercent = null
    )
    {
        var now = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var packageId = Guid.NewGuid();
        await using var context = this.fixture.CreateRuntimeContext();
        context.InventoryItems.Add(
            new InventoryItemRow
            {
                Id = packageId,
                UserId = ownerId,
                CanonicalIngredientId = null,
                OriginalName = originalName,
                InitialAmount = amount,
                InitialUnit = unit,
                CurrentAmount = amount,
                IngredientKind = ingredientKind,
                AlphaAcidPercent = alphaAcidPercent,
                PackageState = "Open",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            }
        );
        await context.SaveChangesAsync();
        return packageId;
    }

    private async Task<(Guid UsageId, Guid RevisionId)> SeedUsageWithRevisionAsync(
        (Guid OwnerId, Guid RecipeVersionId, Guid OperationId) seed,
        Guid packageId,
        Guid? initialUsageCanonicalId,
        Guid? canonicalAtUseId
    )
    {
        var now = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var planId = Guid.NewGuid();
        var planRevisionId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var usageId = Guid.NewGuid();
        var revisionId = Guid.NewGuid();

        await using var context = this.fixture.CreateRuntimeContext();
        await using var tx = await context.Database.BeginTransactionAsync();
        var plan = new BrewPlanRow
        {
            Id = planId,
            UserId = seed.OwnerId,
            SourceRecipeVersionId = seed.RecipeVersionId,
            SourceRecipeName = "Seed Recipe",
            Name = $"Plan {planId:N}",
            Status = "Planned",
            ScheduledOn = new DateOnly(2026, 12, 10),
            ScheduleTimeZone = "UTC",
            SchedulePrecision = "Date",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1L,
        };
        context.BrewPlans.Add(plan);
        await context.SaveChangesAsync();

        context
            .Set<BrewPlanRevisionRow>()
            .Add(
                new BrewPlanRevisionRow
                {
                    Id = planRevisionId,
                    UserId = seed.OwnerId,
                    BrewPlanId = planId,
                    SourceRecipeVersionId = seed.RecipeVersionId,
                    RevisionNumber = 1,
                    NameSnapshot = "Plan v1",
                    TargetVolumeMl = 20_000m,
                    TargetVolumeBasis = "IntoFermenter",
                    TargetOgBrix = 12m,
                    OperationId = seed.OperationId,
                    CreatedAt = now,
                }
            );
        await context.SaveChangesAsync();

        plan.CurrentRevisionId = planRevisionId;
        plan.FrozenRevisionId = planRevisionId;
        plan.FrozenAt = now;
        await context.SaveChangesAsync();

        context.BrewSessions.Add(
            new BrewSessionRow
            {
                Id = sessionId,
                UserId = seed.OwnerId,
                BrewPlanId = planId,
                Name = "Session 1",
                Status = "Brewing",
                StartedAt = now,
                RemindersEnabled = false,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
                PlanRevisionId = planRevisionId,
            }
        );
        await context.SaveChangesAsync();

        var usage = new BrewIngredientUsageRow
        {
            Id = usageId,
            UserId = seed.OwnerId,
            BrewSessionId = sessionId,
            BrewPlanId = planId,
            InventoryItemId = packageId,
            CanonicalIngredientId = initialUsageCanonicalId,
            StockMode = "Tracked",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1L,
            PlanRevisionId = planRevisionId,
        };
        context.Set<BrewIngredientUsageRow>().Add(usage);
        await context.SaveChangesAsync();

        context
            .Set<BrewUsageRevisionRow>()
            .Add(
                new BrewUsageRevisionRow
                {
                    Id = revisionId,
                    UserId = seed.OwnerId,
                    UsageId = usageId,
                    BrewSessionId = sessionId,
                    RevisionNumber = 1,
                    OperationId = seed.OperationId,
                    OriginalName = "House Citrus Hop",
                    CanonicalAtUseId = canonicalAtUseId,
                    Amount = 25m,
                    Unit = "g",
                    IngredientKind = "Other",
                    IsVoid = false,
                    CreatedAt = now,
                }
            );
        await context.SaveChangesAsync();

        usage.CurrentRevisionId = revisionId;
        await context.SaveChangesAsync();
        await tx.CommitAsync();
        return (usageId, revisionId);
    }

    private async Task<Guid> SeedPinnedReservationAsync(
        (Guid OwnerId, Guid RecipeVersionId, Guid OperationId) seed,
        Guid packageId,
        Guid? canonicalId,
        decimal reservedAmount,
        string unit
    )
    {
        var now = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var planId = Guid.NewGuid();
        var revisionId = Guid.NewGuid();
        var planIngredientId = Guid.NewGuid();
        var reservationId = Guid.NewGuid();

        await using var context = this.fixture.CreateRuntimeContext();
        await using var tx = await context.Database.BeginTransactionAsync();
        var plan = new BrewPlanRow
        {
            Id = planId,
            UserId = seed.OwnerId,
            SourceRecipeVersionId = seed.RecipeVersionId,
            SourceRecipeName = "Seed Recipe",
            Name = $"Plan {planId:N}",
            Status = "Planned",
            ScheduledOn = new DateOnly(2026, 12, 15),
            ScheduleTimeZone = "UTC",
            SchedulePrecision = "Date",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1L,
        };
        context.BrewPlans.Add(plan);
        await context.SaveChangesAsync();

        context
            .Set<BrewPlanRevisionRow>()
            .Add(
                new BrewPlanRevisionRow
                {
                    Id = revisionId,
                    UserId = seed.OwnerId,
                    BrewPlanId = planId,
                    SourceRecipeVersionId = seed.RecipeVersionId,
                    RevisionNumber = 1,
                    NameSnapshot = "Plan v1",
                    TargetVolumeMl = 20_000m,
                    TargetVolumeBasis = "IntoFermenter",
                    TargetOgBrix = 12m,
                    OperationId = seed.OperationId,
                    CreatedAt = now,
                }
            );
        await context.SaveChangesAsync();

        plan.CurrentRevisionId = revisionId;
        context
            .Set<BrewPlanIngredientRow>()
            .Add(
                new BrewPlanIngredientRow
                {
                    Id = planIngredientId,
                    UserId = seed.OwnerId,
                    BrewPlanId = planId,
                    SourceRecipeVersionId = seed.RecipeVersionId,
                    CanonicalIngredientId = canonicalId,
                    UnmappedPackageId = packageId,
                    OriginalName = "House Citrus Hop",
                    Amount = reservedAmount,
                    Unit = unit,
                    IngredientKind = "Other",
                    PropertyBasis = "Package",
                    StockMode = "Tracked",
                    Position = 0,
                    Stage = "Boil",
                    CreatedAt = now,
                    PlanRevisionId = revisionId,
                }
            );
        context
            .Set<InventoryReservationRow>()
            .Add(
                new InventoryReservationRow
                {
                    Id = reservationId,
                    UserId = seed.OwnerId,
                    BrewPlanId = planId,
                    PlanIngredientId = planIngredientId,
                    CanonicalIngredientId = canonicalId,
                    InventoryItemId = packageId,
                    RequiredAmount = reservedAmount,
                    RequiredUnit = unit,
                    FulfilledAmount = 0m,
                    ReservedAmount = reservedAmount,
                    Status = "Active",
                    CreatedAt = now,
                    UpdatedAt = now,
                    ConcurrencyVersion = 1L,
                    PlanRevisionId = revisionId,
                }
            );
        await context.SaveChangesAsync();
        await tx.CommitAsync();
        return reservationId;
    }

    private ScopedSession CreateScopedSession(
        Guid ownerId,
        TimeProvider? timeProvider = null,
        IInterceptor? interceptor = null
    )
    {
        var optionsBuilder = new DbContextOptionsBuilder<BrewBotDbContext>().UseNpgsql(
            this.fixture.Lease.RuntimeDataSource
        );
        if (interceptor is not null)
        {
            optionsBuilder.AddInterceptors(interceptor);
        }

        var context = new BrewBotDbContext(optionsBuilder.Options, timeProvider);
        var services = new ServiceCollection();
        services.AddBrewBotApplication();
        services.AddSingleton(timeProvider ?? TimeProvider.System);
        services.AddScoped<BrewBotDbContext>(_ => context);
        services.AddScoped<IUnitOfWork, EfUnitOfWork>();
        services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
        services.AddScoped<IAccountReadRepository, AccountReadRepository>();
        services.AddScoped<IAccountWriteRepository, AccountWriteRepository>();
        services.AddScoped<IInventoryRepository, InventoryRepository>();
        services.AddScoped<IInventoryFreshnessRepository, InventoryFreshnessRepository>();
        services.AddScoped<IInventoryMatchingRepository, InventoryMatchingRepository>();
        services.AddScoped<ICanonicalHierarchyRepository, CanonicalHierarchyRepository>();
        services.AddScoped<
            ICanonicalIngredientSearchRepository,
            CanonicalIngredientSearchRepository
        >();
        services.AddScoped<
            ICanonicalIngredientCatalogRepository,
            CanonicalIngredientCatalogRepository
        >();
        services.AddScoped<IBeerStyleReadRepository, BeerStyleReadRepository>();
        services.AddScoped<IInventoryReceiptRepository, InventoryReceiptRepository>();
        services.AddScoped<IInventoryBalanceRepository, InventoryBalanceRepository>();
        services.AddScoped<IInventoryWasteRepository, InventoryWasteRepository>();
        services.AddScoped<IInventoryPackageWriteRepository, InventoryPackageWriteRepository>();
        services.AddScoped<IInventoryMappingRepository, InventoryMappingRepository>();
        services.AddScoped<IRecipeRepository, RecipeRepository>();
        services.AddScoped<IEquipmentRepository, EquipmentRepository>();
        services.AddScoped<IEquipmentWriteRepository, EquipmentWriteRepository>();
        services.AddScoped<IEquipmentOccupancyRepository, EquipmentOccupancyRepository>();
        services.AddScoped<IEquipmentMatchingRepository, EquipmentMatchingRepository>();
        services.AddScoped<IMeasurementDeviceReadRepository, MeasurementDeviceReadRepository>();
        services.AddScoped<IMeasurementDeviceWriteRepository, MeasurementDeviceWriteRepository>();
        services.AddScoped<IBrewPlanRepository, BrewPlanRepository>();
        services.AddScoped<IBrewPlanResourcesRepository, BrewPlanResourcesRepository>();
        services.AddScoped<IBrewPlanAdaptationReadRepository, BrewPlanAdaptationReadRepository>();
        services.AddScoped<IBrewPlanWriteRepository, BrewPlanWriteRepository>();
        services.AddScoped<IBrewPlanReservationReadRepository, BrewPlanReservationReadRepository>();
        services.AddScoped<IBrewPlanLifecycleWriteRepository, BrewPlanLifecycleWriteRepository>();
        services.AddScoped<IBrewSessionRepository, BrewSessionRepository>();
        services.AddScoped<IBrewSessionProgressReadRepository, BrewSessionProgressReadRepository>();
        services.AddScoped<IBrewSessionWriteRepository, BrewSessionWriteRepository>();
        services.AddScoped<IBrewMeasurementRepository, BrewMeasurementRepository>();
        services.AddScoped<IWaterProfileReadRepository, WaterProfileReadRepository>();
        services.AddScoped<IWaterProfileWriteRepository, WaterProfileWriteRepository>();
        services.AddScoped<IWaterCalculationReadRepository, WaterCalculationReadRepository>();
        services.AddScoped<IRecipePreviewReadRepository, RecipePreviewReadRepository>();
        services.AddScoped<IRecipeWriteRepository, RecipeWriteRepository>();
        services.AddScoped<IApplicationActorContext>(_ => new TestActor(ownerId));

        var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
        var scope = provider.CreateAsyncScope();
        return new ScopedSession(provider, scope, context);
    }

    private sealed class TestActor(Guid userId) : IApplicationActorContext
    {
        public Guid UserId { get; } = userId;

        public bool CanMutateDomain => true;
    }

    private sealed class ScopedSession(
        ServiceProvider provider,
        AsyncServiceScope scope,
        BrewBotDbContext context
    ) : IAsyncDisposable
    {
        public IServiceProvider ServiceProvider => scope.ServiceProvider;

        public async ValueTask DisposeAsync()
        {
            await scope.DisposeAsync();
            await context.DisposeAsync();
            await provider.DisposeAsync();
        }
    }

    private sealed class ThrowBeforeCommitInterceptor : DbTransactionInterceptor
    {
        public override ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction,
            TransactionEventData eventData,
            InterceptionResult result,
            CancellationToken cancellationToken = default
        ) => throw new InvalidOperationException("Simulated commit drop.");
    }

    private sealed class CommitBarrierInterceptor(
        TaskCompletionSource readyToCommit,
        Task releaseCommit
    ) : DbTransactionInterceptor
    {
        public override async ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction,
            TransactionEventData eventData,
            InterceptionResult result,
            CancellationToken cancellationToken = default
        )
        {
            readyToCommit.TrySetResult();
            await releaseCommit.WaitAsync(cancellationToken);
            return await base.TransactionCommittingAsync(
                transaction,
                eventData,
                result,
                cancellationToken
            );
        }
    }

    private sealed class LockAttemptObserverInterceptor(TaskCompletionSource lockIssued)
        : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            Observe(command.CommandText);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default
        )
        {
            Observe(command.CommandText);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        private void Observe(string commandText)
        {
            if (commandText.Contains("pg_advisory_xact_lock", StringComparison.OrdinalIgnoreCase))
            {
                lockIssued.TrySetResult();
            }
        }
    }
}
