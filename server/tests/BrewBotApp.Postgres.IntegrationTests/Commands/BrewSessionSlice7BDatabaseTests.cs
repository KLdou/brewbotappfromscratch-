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
    public async Task Slice7B_usage_example_e_package_swap_associate_forecast_and_timeline_work_in_postgres()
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

            // 1. BRE-04 Record 20g Magnum (two-phase FK, fulfills own reservation, deducts stock)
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
