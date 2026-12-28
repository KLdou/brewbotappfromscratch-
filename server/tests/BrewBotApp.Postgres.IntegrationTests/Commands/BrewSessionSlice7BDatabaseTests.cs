using BrewBotApp.Application.BrewSessions.Commands;
using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.BrewSessions.Queries;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Postgres.IntegrationTests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Postgres.IntegrationTests.Commands;

public sealed class BrewSessionSlice7BDatabaseTests(OwnedPersistenceFixture fixture)
    : IClassFixture<OwnedPersistenceFixture>
{
    private readonly OwnedPersistenceFixture fixture = fixture;

    [Fact]
    public async Task Slice7B_usage_example_e_amount_correction_associate_forecast_and_timeline_work_in_postgres()
    {
        var ownerId = Guid.NewGuid();
        var t0 = new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);
        var clock = new FixedTimeProvider(t0);
        var seeded = await this.SeedSessionAndStockAsync(ownerId, t0);

        Guid usageId;
        await using (var scope = this.fixture.CreateCommandTestSession(ownerId, clock))
        {
            var usageCommands =
                scope.ServiceProvider.GetRequiredService<IBrewSessionUsageCommands>();
            var analysisQueries =
                scope.ServiceProvider.GetRequiredService<IBrewSessionAnalysisQueries>();

            // 1. BRE-04 Record 20g Magnum on package A (two-phase FK, deducts stock; no reservation seeded here)
            var rec = await usageCommands.RecordIngredientUsageAsync(
                new RecordBrewIngredientUsageCommand(
                    "pg-7b-rec-1",
                    seeded.SessionId,
                    1L,
                    "Tracked",
                    seeded.PackageAId,
                    20m,
                    "g",
                    PlanIngredientId: seeded.PlanIngredientId
                )
            );
            Assert.True(rec.IsSuccess, $"Unexpected error: {rec.Error}");
            Assert.Equal(BrewIngredientUsageOperationStatus.Committed, rec.Value!.Status);
            Assert.Equal(80m, rec.Value.RemainingPackageAmount);
            usageId = rec.Value.Usage!.UsageId;

            // 2. BRE-05 Example E: 20g -> 15g returns 5g
            var corr = await usageCommands.CorrectIngredientUsageAsync(
                new CorrectBrewIngredientUsageCommand(
                    "pg-7b-corr-1",
                    seeded.SessionId,
                    usageId,
                    rec.Value.SessionConcurrencyVersion,
                    NewAmount: 15m,
                    Reason: "Actually 15g"
                )
            );
            Assert.True(corr.IsSuccess, $"Unexpected error: {corr.Error}");
            Assert.Equal(85m, corr.Value!.RemainingPackageAmount);

            // 3. BRE-06 Associate standalone waste transaction without double stock deduction
            var assoc = await usageCommands.AssociateStandaloneTransactionAsync(
                new AssociateBrewUsageTransactionCommand(
                    "pg-7b-assoc-1",
                    seeded.SessionId,
                    corr.Value.SessionConcurrencyVersion,
                    seeded.StandaloneTxId,
                    50m,
                    ConfirmAssociation: true
                )
            );
            Assert.True(assoc.IsSuccess, $"Unexpected error: {assoc.Error}");
            Assert.Equal(0m, assoc.Value!.StockDeltaAmount);

            // 4. BRE-12 & BRE-21
            var forecast = await analysisQueries.ForecastActualCompositionAsync(
                new BrewSessionActualForecastQuery(seeded.SessionId)
            );
            Assert.True(forecast.IsSuccess, $"Unexpected error: {forecast.Error}");
            Assert.Equal(2, forecast.Value!.ActualUsageCount);

            var timeline = await analysisQueries.ListSessionTimelineAsync(
                new BrewSessionTimelineQuery(seeded.SessionId)
            );
            Assert.True(timeline.IsSuccess, $"Unexpected error: {timeline.Error}");
            Assert.Equal(3, timeline.Value!.TotalEvents);
            Assert.Equal(2, timeline.Value.UsageHistory.Count);
        }
    }

    [Fact]
    public async Task Slice7B_active_reservation_fulfillment_and_package_a_to_b_swap_with_idempotent_replay_work_in_postgres()
    {
        var ownerId = Guid.NewGuid();
        var t0 = new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);
        var clock = new FixedTimeProvider(t0);
        var seeded = await this.SeedSessionAndStockAsync(ownerId, t0);

        var packageBId = Guid.NewGuid();
        var reservationId = Guid.NewGuid();
        await using (var setupDb = this.fixture.CreateRuntimeContext())
        {
            var planIng = await setupDb
                .Set<BrewPlanIngredientRow>()
                .AsNoTracking()
                .SingleAsync(row => row.Id == seeded.PlanIngredientId);
            setupDb
                .Set<InventoryItemRow>()
                .Add(
                    new InventoryItemRow
                    {
                        Id = packageBId,
                        UserId = ownerId,
                        CanonicalIngredientId = planIng.CanonicalIngredientId,
                        OriginalName = "Magnum Package B",
                        InitialAmount = 60m,
                        CurrentAmount = 60m,
                        InitialUnit = "g",
                        IngredientKind = "Hop",
                        AlphaAcidPercent = 13.5m,
                        PackageState = "Open",
                        CreatedAt = t0,
                        UpdatedAt = t0,
                        ConcurrencyVersion = 1L,
                    }
                );
            setupDb
                .Set<InventoryReservationRow>()
                .Add(
                    new InventoryReservationRow
                    {
                        Id = reservationId,
                        UserId = ownerId,
                        BrewPlanId = planIng.BrewPlanId,
                        PlanRevisionId = planIng.PlanRevisionId,
                        PlanIngredientId = planIng.Id,
                        CanonicalIngredientId = planIng.CanonicalIngredientId,
                        InventoryItemId = null,
                        RequiredAmount = 20m,
                        RequiredUnit = "g",
                        ReservedAmount = 20m,
                        FulfilledAmount = 0m,
                        Status = "Active",
                        CreatedAt = t0,
                        UpdatedAt = t0,
                        ConcurrencyVersion = 1L,
                    }
                );
            await setupDb.SaveChangesAsync();
        }

        Guid usageAId;
        Guid usageBId;
        Guid swapOperationId;
        await using (var scope = this.fixture.CreateCommandTestSession(ownerId, clock))
        {
            var usageCommands =
                scope.ServiceProvider.GetRequiredService<IBrewSessionUsageCommands>();

            // 1. Record 20g from Package A fulfilling the active reservation.
            var rec = await usageCommands.RecordIngredientUsageAsync(
                new RecordBrewIngredientUsageCommand(
                    "pg-7b-swap-rec-1",
                    seeded.SessionId,
                    1L,
                    "Tracked",
                    seeded.PackageAId,
                    20m,
                    "g",
                    PlanIngredientId: seeded.PlanIngredientId
                )
            );
            Assert.True(rec.IsSuccess, $"Unexpected record error: {rec.Error}");
            Assert.Equal(BrewIngredientUsageOperationStatus.Committed, rec.Value!.Status);
            Assert.Equal(80m, rec.Value.RemainingPackageAmount);
            usageAId = rec.Value.Usage!.UsageId;

            // 2. Swap Package A -> Package B via CorrectIngredientUsageAsync.
            var swapCmd = new CorrectBrewIngredientUsageCommand(
                "pg-7b-swap-corr-1",
                seeded.SessionId,
                usageAId,
                rec.Value.SessionConcurrencyVersion,
                ReplacementInventoryItemId: packageBId,
                Reason: "Swapped to package B"
            );
            var swap = await usageCommands.CorrectIngredientUsageAsync(swapCmd);
            Assert.True(swap.IsSuccess, $"Unexpected swap error: {swap.Error}");
            Assert.Equal(BrewIngredientUsageOperationStatus.Committed, swap.Value!.Status);
            Assert.Equal(usageAId, swap.Value.VoidedUsageId);
            Assert.NotNull(swap.Value.Usage);
            usageBId = swap.Value.Usage!.UsageId;
            Assert.NotEqual(usageAId, usageBId);
            Assert.Equal(packageBId, swap.Value.InventoryItemId);
            Assert.Equal(40m, swap.Value.RemainingPackageAmount);
            Assert.True(swap.Value.OperationId.HasValue);
            swapOperationId = swap.Value.OperationId!.Value;

            // 3. Replay exact same idempotency key — must return same result with zero duplicate rows.
            var replay = await usageCommands.CorrectIngredientUsageAsync(swapCmd);
            Assert.True(replay.IsSuccess, $"Unexpected replay error: {replay.Error}");
            Assert.Equal(swapOperationId, replay.Value!.OperationId);
            Assert.Equal(usageAId, replay.Value.VoidedUsageId);
            Assert.Equal(usageBId, replay.Value.Usage!.UsageId);
            Assert.Equal(packageBId, replay.Value.InventoryItemId);
            Assert.Equal(40m, replay.Value.RemainingPackageAmount);
        }

        // 4. Verify durable database state via a fresh DbContext.
        await using (var verifyDb = this.fixture.CreateRuntimeContext())
        {
            var pkgA = await verifyDb
                .Set<InventoryItemRow>()
                .AsNoTracking()
                .SingleAsync(i => i.Id == seeded.PackageAId);
            var pkgB = await verifyDb
                .Set<InventoryItemRow>()
                .AsNoTracking()
                .SingleAsync(i => i.Id == packageBId);
            Assert.Equal(100m, pkgA.CurrentAmount);
            Assert.Equal(40m, pkgB.CurrentAmount);

            var reservation = await verifyDb
                .Set<InventoryReservationRow>()
                .AsNoTracking()
                .SingleAsync(r => r.Id == reservationId);
            Assert.Equal(20m, reservation.FulfilledAmount);
            Assert.Equal("Fulfilled", reservation.Status);

            var usages = await verifyDb
                .Set<BrewIngredientUsageRow>()
                .AsNoTracking()
                .Where(u => u.UserId == ownerId && u.BrewSessionId == seeded.SessionId)
                .ToListAsync();
            Assert.Equal(2, usages.Count);
            var rowA = Assert.Single(usages, u => u.Id == usageAId);
            var rowB = Assert.Single(usages, u => u.Id == usageBId);
            Assert.Equal(seeded.PackageAId, rowA.InventoryItemId);
            Assert.Equal(packageBId, rowB.InventoryItemId);

            var revisions = await verifyDb
                .Set<BrewUsageRevisionRow>()
                .AsNoTracking()
                .Where(r => r.UserId == ownerId && r.BrewSessionId == seeded.SessionId)
                .ToListAsync();
            Assert.Equal(3, revisions.Count);
            var voidRevA = Assert.Single(revisions, r => r.UsageId == usageAId && r.IsVoid);
            var revB1 = Assert.Single(revisions, r => r.UsageId == usageBId && !r.IsVoid);
            Assert.Equal(voidRevA.Id, rowA.CurrentRevisionId);
            Assert.Equal(revB1.Id, rowB.CurrentRevisionId);
            Assert.Equal(swapOperationId, voidRevA.OperationId);
            Assert.Equal(swapOperationId, revB1.OperationId);

            var ledger = await verifyDb
                .Set<UsageLedgerAllocationRow>()
                .AsNoTracking()
                .Where(a => a.UserId == ownerId && (a.UsageId == usageAId || a.UsageId == usageBId))
                .ToListAsync();
            Assert.Equal(3, ledger.Count);
            Assert.Equal(0m, ledger.Where(a => a.UsageId == usageAId).Sum(a => a.ConsumedDelta));
            Assert.Equal(20m, ledger.Where(a => a.UsageId == usageBId).Sum(a => a.ConsumedDelta));

            var events = await verifyDb
                .Set<BrewEventRow>()
                .AsNoTracking()
                .Where(e => e.UserId == ownerId && e.BrewSessionId == seeded.SessionId)
                .ToListAsync();
            Assert.Equal(2, events.Count);
            var swapEvent = Assert.Single(events, e => e.Kind == "IngredientUsagePackageReplaced");
            Assert.Equal(usageBId, swapEvent.UsageId);
            Assert.Equal(swapOperationId, swapEvent.OperationId);
        }

        // 5. Verify typed timeline history via a fresh query scope.
        await using (var queryScope = this.fixture.CreateCommandTestSession(ownerId, clock))
        {
            var analysisQueries =
                queryScope.ServiceProvider.GetRequiredService<IBrewSessionAnalysisQueries>();
            var timeline = await analysisQueries.ListSessionTimelineAsync(
                new BrewSessionTimelineQuery(seeded.SessionId, IncludeVoidedUsages: true)
            );
            Assert.True(timeline.IsSuccess, $"Unexpected timeline error: {timeline.Error}");
            Assert.Equal(2, timeline.Value!.TotalEvents);
            Assert.Equal(2, timeline.Value.UsageHistory.Count);
            var histA = Assert.Single(timeline.Value.UsageHistory, u => u.UsageId == usageAId);
            var histB = Assert.Single(timeline.Value.UsageHistory, u => u.UsageId == usageBId);
            var corrA = Assert.Single(histA.Revisions, r => r.IsVoid).Correction;
            var corrB = Assert.Single(histB.Revisions).Correction;
            Assert.NotNull(corrA);
            Assert.NotNull(corrB);
            Assert.Equal("PackageSwap", corrA!.Action);
            Assert.Equal("PackageSwap", corrB!.Action);
            Assert.Equal(seeded.PackageAId, corrB.BeforeInventoryItemId);
            Assert.Equal(packageBId, corrB.AfterInventoryItemId);
            Assert.Equal(usageAId, corrB.BeforeUsageId);
            Assert.Equal(usageBId, corrB.AfterUsageId);
        }
    }

    private async Task<(
        Guid SessionId,
        Guid PackageAId,
        Guid PlanIngredientId,
        Guid StandaloneTxId
    )> SeedSessionAndStockAsync(Guid ownerId, DateTimeOffset t0)
    {
        await using var db = this.fixture.CreateRuntimeContext();
        var canonicalId = Guid.NewGuid();
        var recipeId = Guid.NewGuid();
        var recipeRevId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        var planRevId = Guid.NewGuid();
        var planIngId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var pkgId = Guid.NewGuid();
        var opId = Guid.NewGuid();
        var txId = Guid.NewGuid();

        db.AppUsers.Add(
            new AppUserRow
            {
                Id = ownerId,
                DisplayName = "Slice7B Tester",
                IsAdmin = false,
                CreatedAt = t0,
                UpdatedAt = t0,
                ConcurrencyVersion = 1L,
            }
        );
        db.Set<CanonicalIngredientRow>()
            .Add(
                new CanonicalIngredientRow
                {
                    Id = canonicalId,
                    CanonicalKey = $"hop:magnum-{canonicalId:N}",
                    Kind = "Hop",
                    Name = $"Magnum-{canonicalId:N}",
                    Aliases = [],
                    IsActive = true,
                    DefaultStockMode = "Tracked",
                    CreatedAt = t0,
                    UpdatedAt = t0,
                    ConcurrencyVersion = 1L,
                }
            );
        db.Set<DomainOperationRow>()
            .Add(
                new DomainOperationRow
                {
                    Id = opId,
                    UserId = ownerId,
                    Kind = "RecordInventoryWaste",
                    IdempotencyKey = $"seed-{opId:N}",
                    RequestHash = new string('c', 64),
                    Status = "Committed",
                    CommittedAt = t0,
                    CreatedAt = t0,
                    UpdatedAt = t0,
                    ConcurrencyVersion = 1L,
                }
            );
        db.Set<RecipeRow>()
            .Add(
                new RecipeRow
                {
                    Id = recipeId,
                    UserId = ownerId,
                    Name = "Test Recipe",
                    State = "Proposed",
                    Visibility = "Private",
                    CreatedAt = t0,
                    UpdatedAt = t0,
                    ConcurrencyVersion = 1L,
                }
            );
        db.Set<RecipeVersionRow>()
            .Add(
                new RecipeVersionRow
                {
                    Id = recipeRevId,
                    UserId = ownerId,
                    RecipeId = recipeId,
                    RevisionNumber = 1,
                    NameSnapshot = "Test Recipe v1",
                    SourceKind = "Manual",
                    ProposalOperationId = opId,
                    AcceptedAt = t0,
                    CreatedAt = t0,
                }
            );

        await using var seedTx = await db.Database.BeginTransactionAsync();
        var plan = new BrewPlanRow
        {
            Id = planId,
            UserId = ownerId,
            SourceRecipeVersionId = recipeRevId,
            SourceRecipeName = "Test Recipe",
            Name = "Test Plan",
            Status = "Started",
            SchedulePrecision = "Unscheduled",
            CurrentRevisionId = planRevId,
            FrozenRevisionId = null,
            FrozenAt = null,
            CreatedAt = t0,
            UpdatedAt = t0,
            ConcurrencyVersion = 1L,
        };
        db.Set<BrewPlanRow>().Add(plan);
        await db.SaveChangesAsync();
        db.Set<BrewPlanRevisionRow>()
            .Add(
                new BrewPlanRevisionRow
                {
                    Id = planRevId,
                    UserId = ownerId,
                    BrewPlanId = planId,
                    SourceRecipeVersionId = recipeRevId,
                    RevisionNumber = 1,
                    NameSnapshot = "Test Plan",
                    TargetVolumeMl = 20000m,
                    TargetVolumeBasis = "IntoFermenter",
                    OperationId = opId,
                    CreatedAt = t0,
                }
            );
        await db.SaveChangesAsync();
        plan.FrozenRevisionId = planRevId;
        plan.FrozenAt = t0;
        await db.SaveChangesAsync();
        await seedTx.CommitAsync();

        db.Set<BrewPlanIngredientRow>()
            .Add(
                new BrewPlanIngredientRow
                {
                    Id = planIngId,
                    UserId = ownerId,
                    BrewPlanId = planId,
                    PlanRevisionId = planRevId,
                    SourceRecipeVersionId = recipeRevId,
                    CanonicalIngredientId = canonicalId,
                    OriginalName = "Magnum",
                    Amount = 20m,
                    Unit = "g",
                    IngredientKind = "Hop",
                    PropertyBasis = "Explicit",
                    StockMode = "Tracked",
                    Position = 0,
                    Stage = "Boil",
                    CreatedAt = t0,
                }
            );
        db.Set<BrewSessionRow>()
            .Add(
                new BrewSessionRow
                {
                    Id = sessionId,
                    UserId = ownerId,
                    BrewPlanId = planId,
                    PlanRevisionId = planRevId,
                    Status = "Brewing",
                    StartedAt = t0,
                    CreatedAt = t0,
                    UpdatedAt = t0,
                    ConcurrencyVersion = 1L,
                }
            );
        db.Set<InventoryItemRow>()
            .Add(
                new InventoryItemRow
                {
                    Id = pkgId,
                    UserId = ownerId,
                    CanonicalIngredientId = canonicalId,
                    OriginalName = "Magnum",
                    InitialAmount = 150m,
                    CurrentAmount = 100m,
                    InitialUnit = "g",
                    IngredientKind = "Hop",
                    AlphaAcidPercent = 12m,
                    PackageState = "Open",
                    CreatedAt = t0,
                    UpdatedAt = t0,
                    ConcurrencyVersion = 1L,
                }
            );
        db.Set<InventoryTransactionRow>()
            .Add(
                new InventoryTransactionRow
                {
                    Id = txId,
                    UserId = ownerId,
                    InventoryItemId = pkgId,
                    OperationId = opId,
                    LineNumber = 0,
                    Kind = "Waste",
                    AmountDelta = -50m,
                    Reason = "Standalone outgoing",
                    OccurredAt = t0.AddMinutes(-30),
                    CreatedAt = t0.AddMinutes(-30),
                }
            );

        await db.SaveChangesAsync();

        await using var verify = this.fixture.CreateRuntimeContext();
        var seededPlan = await verify
            .Set<BrewPlanRow>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == planId);
        Assert.Equal(planRevId, seededPlan.CurrentRevisionId);
        Assert.Equal(planRevId, seededPlan.FrozenRevisionId);
        Assert.Equal(t0, seededPlan.FrozenAt);
        Assert.True(seededPlan.ConcurrencyVersion >= 1L);

        var seededSession = await verify
            .Set<BrewSessionRow>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == sessionId);
        Assert.Equal("Brewing", seededSession.Status);
        Assert.Equal(planRevId, seededSession.PlanRevisionId);
        Assert.Equal(1L, seededSession.ConcurrencyVersion);

        return (sessionId, pkgId, planIngId, txId);
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
