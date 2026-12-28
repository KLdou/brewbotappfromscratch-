using BrewBotApp.Application.BrewPlans.Models.Queries;
using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewPlanReservationReadRepositoryTests
{
    private static readonly Guid ownerId = Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly Guid otherOwnerId = Guid.Parse("10000000-0000-0000-0000-000000000002");
    private static readonly Guid planId = Guid.Parse("20000000-0000-0000-0000-000000000001");
    private static readonly Guid otherPlanId = Guid.Parse("20000000-0000-0000-0000-000000000002");
    private static readonly Guid revId = Guid.Parse("20000000-0000-0000-0000-000000000010");
    private static readonly Guid oldRevId = Guid.Parse("20000000-0000-0000-0000-000000000011");
    private static readonly Guid recipeVerId = Guid.Parse("20000000-0000-0000-0000-000000000020");
    private static readonly Guid canonicalHopId = Guid.Parse(
        "30000000-0000-0000-0000-000000000001"
    );
    private static readonly Guid canonicalMaltId = Guid.Parse(
        "30000000-0000-0000-0000-000000000002"
    );
    private static readonly Guid unmappedPkgId = Guid.Parse("40000000-0000-0000-0000-000000000001");
    private static readonly Guid archivedPkgId = Guid.Parse("40000000-0000-0000-0000-000000000002");
    private static readonly DateTimeOffset fixedNow = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Boundary_guards_reject_null_uow_empty_ids_and_cancellation()
    {
        Assert.Throws<ArgumentNullException>(() => new BrewPlanReservationReadRepository(null!));

        var repo = new BrewPlanReservationReadRepository(new RepositoryTestUnitOfWork());
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.GetPlanCoverageAsync(ownerId, new BrewPlanCoverageQuery(planId), cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.GetPlanReservationsAsync(ownerId, new BrewPlanReservationsQuery(planId), cts.Token)
        );

        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.GetPlanCoverageAsync(Guid.Empty, new BrewPlanCoverageQuery(planId))
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repo.GetPlanCoverageAsync(ownerId, null!)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.GetPlanCoverageAsync(ownerId, new BrewPlanCoverageQuery(Guid.Empty))
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.GetPlanCoverageAsync(ownerId, new BrewPlanCoverageQuery(planId, Guid.Empty))
        );

        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.GetPlanReservationsAsync(Guid.Empty, new BrewPlanReservationsQuery(planId))
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repo.GetPlanReservationsAsync(ownerId, null!)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.GetPlanReservationsAsync(ownerId, new BrewPlanReservationsQuery(Guid.Empty))
        );
    }

    [Fact]
    public async Task GetPlanCoverageAsync_computes_sequential_draft_coverage_unmapped_and_assumed()
    {
        var uow = new RepositoryTestUnitOfWork();
        var hopCanon = new CanonicalIngredientRow
        {
            Id = canonicalHopId,
            CanonicalKey = "hop.saaz",
            Kind = "Hop",
            Name = "Saaz",
            IsActive = true,
        };
        var ing1Id = Guid.NewGuid();
        var ing2Id = Guid.NewGuid();
        var ing3Id = Guid.NewGuid();
        var ing4Id = Guid.NewGuid();
        var ing5Id = Guid.NewGuid();

        uow.RegisterTable([
            new BrewPlanRow
            {
                Id = planId,
                UserId = ownerId,
                Name = "Draft Pilsner",
                Status = "Draft",
                CurrentRevisionId = revId,
                SourceRecipeVersionId = recipeVerId,
                SourceRecipeName = "Pilsner",
                SchedulePrecision = "Unscheduled",
            },
        ]);
        uow.RegisterTable([
            new BrewPlanRevisionRow
            {
                Id = revId,
                UserId = ownerId,
                BrewPlanId = planId,
                RevisionNumber = 1,
                SourceRecipeVersionId = recipeVerId,
                NameSnapshot = "v1",
            },
        ]);
        uow.RegisterTable([
            new BrewPlanIngredientRow
            {
                Id = ing1Id,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Position = 0,
                OriginalName = "Saaz 60m",
                CanonicalIngredientId = canonicalHopId,
                CanonicalIngredient = hopCanon,
                Amount = 60m,
                Unit = "g",
                Stage = "Boil",
                StockMode = "Tracked",
                PropertyBasis = "Recipe",
            },
            new BrewPlanIngredientRow
            {
                Id = ing2Id,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Position = 1,
                OriginalName = "Saaz 5m",
                CanonicalIngredientId = canonicalHopId,
                CanonicalIngredient = hopCanon,
                Amount = 50m,
                Unit = "g",
                Stage = "Boil",
                StockMode = "Tracked",
                PropertyBasis = "Recipe",
            },
            new BrewPlanIngredientRow
            {
                Id = ing3Id,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Position = 2,
                OriginalName = "Local Honey",
                UnmappedPackageId = unmappedPkgId,
                IngredientKind = "Adjunct",
                Amount = 200m,
                Unit = "g",
                Stage = "Boil",
                StockMode = "Tracked",
                PropertyBasis = "Package",
            },
            new BrewPlanIngredientRow
            {
                Id = ing4Id,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Position = 3,
                OriginalName = "Old Spice",
                UnmappedPackageId = archivedPkgId,
                IngredientKind = "Other",
                Amount = 10m,
                Unit = "g",
                Stage = "Boil",
                StockMode = "Tracked",
                PropertyBasis = "Package",
            },
            new BrewPlanIngredientRow
            {
                Id = ing5Id,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Position = 4,
                OriginalName = "Table Salt",
                IngredientKind = "WaterAddition",
                Amount = 3m,
                Unit = "g",
                Stage = "WaterTreatment",
                StockMode = "AssumedAvailable",
                PropertyBasis = "Explicit",
            },
        ]);

        uow.RegisterTable([
            new InventoryItemRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                CanonicalIngredientId = canonicalHopId,
                OriginalName = "Saaz Bag",
                InitialUnit = "g",
                CurrentAmount = 100m,
            },
            new InventoryItemRow
            {
                Id = unmappedPkgId,
                UserId = ownerId,
                CanonicalIngredientId = null,
                OriginalName = "Local Honey Jar",
                InitialUnit = "g",
                CurrentAmount = 300m,
            },
            new InventoryItemRow
            {
                Id = archivedPkgId,
                UserId = ownerId,
                CanonicalIngredientId = null,
                OriginalName = "Archived Spice",
                InitialUnit = "g",
                CurrentAmount = 50m,
                ArchivedAt = fixedNow.AddDays(-1),
            },
            new InventoryItemRow
            {
                Id = Guid.NewGuid(),
                UserId = otherOwnerId,
                CanonicalIngredientId = canonicalHopId,
                OriginalName = "Foreign Saaz",
                InitialUnit = "g",
                CurrentAmount = 9999m,
            },
        ]);

        uow.RegisterTable([
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = otherPlanId,
                PlanRevisionId = Guid.NewGuid(),
                PlanIngredientId = Guid.NewGuid(),
                CanonicalIngredientId = canonicalHopId,
                RequiredAmount = 20m,
                ReservedAmount = 20m,
                FulfilledAmount = 0m,
                RequiredUnit = "g",
                Status = "Active",
            },
        ]);

        var repo = new BrewPlanReservationReadRepository(uow);
        var result = await repo.GetPlanCoverageAsync(ownerId, new BrewPlanCoverageQuery(planId));

        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        var cov = result.Value!;
        Assert.Equal(5, cov.Lines.Count);
        Assert.Equal(2, cov.SufficientLineCount);
        Assert.Equal(2, cov.ShortfallLineCount);
        Assert.Equal(1, cov.AssumedAvailableLineCount);
        Assert.Equal(2, cov.UnmappedLineCount);

        Assert.Equal("Sufficient", cov.Lines[0].CoverageStatus);
        Assert.Equal(0m, cov.Lines[0].ShortfallAmount);
        Assert.Equal(100m, cov.Lines[0].TotalPhysicalAmount);
        Assert.Equal(20m, cov.Lines[0].ReservedByOtherPlansAmount);
        Assert.Equal(80m, cov.Lines[0].FreeStockAmount);

        Assert.Equal("PartialShortfall", cov.Lines[1].CoverageStatus);
        Assert.Equal(30m, cov.Lines[1].ShortfallAmount);

        Assert.Equal("Sufficient", cov.Lines[2].CoverageStatus);
        Assert.Equal(0m, cov.Lines[2].ShortfallAmount);

        Assert.Equal("PackageMissingOrArchived", cov.Lines[3].CoverageStatus);
        Assert.Equal(10m, cov.Lines[3].ShortfallAmount);

        Assert.Equal("AssumedAvailable", cov.Lines[4].CoverageStatus);
        Assert.Equal(0m, cov.Lines[4].ShortfallAmount);
    }

    [Fact]
    public async Task GetPlanCoverageAsync_surfaces_planned_shortfall_physical_backing_erosion_fulfilled_and_explicit_old_revision()
    {
        var uow = new RepositoryTestUnitOfWork();
        var hopCanon = new CanonicalIngredientRow
        {
            Id = canonicalHopId,
            CanonicalKey = "hop.saaz",
            Kind = "Hop",
            Name = "Saaz",
            IsActive = true,
        };
        var maltCanon = new CanonicalIngredientRow
        {
            Id = canonicalMaltId,
            CanonicalKey = "malt.pilsner",
            Kind = "Malt",
            Name = "Pilsner",
            IsActive = true,
        };
        var ing1Id = Guid.NewGuid();
        var ing2Id = Guid.NewGuid();
        var oldIngId = Guid.NewGuid();

        uow.RegisterTable([
            new BrewPlanRow
            {
                Id = planId,
                UserId = ownerId,
                Name = "Planned Brew",
                Status = "Planned",
                CurrentRevisionId = revId,
                SourceRecipeVersionId = recipeVerId,
                SourceRecipeName = "Pilsner",
                SchedulePrecision = "Unscheduled",
            },
        ]);
        uow.RegisterTable([
            new BrewPlanRevisionRow
            {
                Id = oldRevId,
                UserId = ownerId,
                BrewPlanId = planId,
                RevisionNumber = 1,
                SourceRecipeVersionId = recipeVerId,
                NameSnapshot = "v1",
            },
            new BrewPlanRevisionRow
            {
                Id = revId,
                UserId = ownerId,
                BrewPlanId = planId,
                RevisionNumber = 2,
                SourceRecipeVersionId = recipeVerId,
                NameSnapshot = "v2",
            },
        ]);
        uow.RegisterTable([
            new BrewPlanIngredientRow
            {
                Id = oldIngId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = oldRevId,
                Position = 0,
                OriginalName = "Old Pilsner",
                CanonicalIngredientId = canonicalMaltId,
                CanonicalIngredient = maltCanon,
                Amount = 4000m,
                Unit = "g",
                Stage = "Mash",
                StockMode = "Tracked",
                PropertyBasis = "Recipe",
            },
            new BrewPlanIngredientRow
            {
                Id = ing1Id,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Position = 0,
                OriginalName = "Saaz",
                CanonicalIngredientId = canonicalHopId,
                CanonicalIngredient = hopCanon,
                Amount = 100m,
                Unit = "g",
                Stage = "Boil",
                StockMode = "Tracked",
                PropertyBasis = "Recipe",
            },
            new BrewPlanIngredientRow
            {
                Id = ing2Id,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Position = 1,
                OriginalName = "Pilsner",
                CanonicalIngredientId = canonicalMaltId,
                CanonicalIngredient = maltCanon,
                Amount = 2000m,
                Unit = "g",
                Stage = "Mash",
                StockMode = "Tracked",
                PropertyBasis = "Recipe",
            },
        ]);
        uow.RegisterTable([
            new InventoryItemRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                CanonicalIngredientId = canonicalHopId,
                OriginalName = "Saaz",
                InitialUnit = "g",
                CurrentAmount = 50m, // Physical stock eroded below 80g reserved!
            },
            new InventoryItemRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                CanonicalIngredientId = canonicalMaltId,
                OriginalName = "Pilsner",
                InitialUnit = "g",
                CurrentAmount = 5000m,
            },
        ]);
        uow.RegisterTable([
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                PlanIngredientId = ing1Id,
                CanonicalIngredientId = canonicalHopId,
                RequiredAmount = 100m,
                FulfilledAmount = 0m,
                ReservedAmount = 80m,
                RequiredUnit = "g",
                Status = "Active",
            },
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                PlanIngredientId = ing2Id,
                CanonicalIngredientId = canonicalMaltId,
                RequiredAmount = 2000m,
                FulfilledAmount = 2000m,
                ReservedAmount = 0m,
                RequiredUnit = "g",
                Status = "Fulfilled",
            },
        ]);

        var repo = new BrewPlanReservationReadRepository(uow);

        var currentRes = await repo.GetPlanCoverageAsync(
            ownerId,
            new BrewPlanCoverageQuery(planId)
        );
        Assert.True(currentRes.IsSuccess);
        var current = currentRes.Value!;
        Assert.True(current.IsCurrentRevision);
        Assert.Equal(2, current.SelectedRevisionNumber);
        Assert.Equal(20m, current.Lines[0].ShortfallAmount); // 100 - 0 - 80
        Assert.Equal(30m, current.Lines[0].PhysicalBackingShortfallAmount); // 80 - 50
        Assert.Equal("PartialShortfall", current.Lines[0].CoverageStatus);
        Assert.Equal("Fulfilled", current.Lines[1].CoverageStatus);
        Assert.Equal(0m, current.Lines[1].ShortfallAmount);

        var oldRes = await repo.GetPlanCoverageAsync(
            ownerId,
            new BrewPlanCoverageQuery(planId, oldRevId)
        );
        Assert.True(oldRes.IsSuccess);
        Assert.False(oldRes.Value!.IsCurrentRevision);
        Assert.Equal(1, oldRes.Value.SelectedRevisionNumber);
        Assert.Single(oldRes.Value.Lines);
        Assert.Equal(oldIngId, oldRes.Value.Lines[0].PlanIngredientId);

        var foreign = await repo.GetPlanCoverageAsync(
            otherOwnerId,
            new BrewPlanCoverageQuery(planId)
        );
        Assert.False(foreign.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, foreign.Error!.Kind);
    }

    [Fact]
    public async Task GetPlanReservationsAsync_includes_events_when_requested_and_respects_include_inactive()
    {
        var uow = new RepositoryTestUnitOfWork();
        var ing1 = new BrewPlanIngredientRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = revId,
            OriginalName = "Saaz",
            IngredientKind = "Hop",
        };
        var activeResId = Guid.NewGuid();
        var cancelledResId = Guid.NewGuid();
        var opId = Guid.NewGuid();

        uow.RegisterTable([
            new BrewPlanRow
            {
                Id = planId,
                UserId = ownerId,
                Name = "Planned Brew",
                Status = "Planned",
                CurrentRevisionId = revId,
                SourceRecipeVersionId = recipeVerId,
                SourceRecipeName = "Pilsner",
                SchedulePrecision = "Unscheduled",
            },
        ]);
        uow.RegisterTable([
            new BrewPlanRevisionRow
            {
                Id = revId,
                UserId = ownerId,
                BrewPlanId = planId,
                RevisionNumber = 1,
                SourceRecipeVersionId = recipeVerId,
                NameSnapshot = "v1",
            },
        ]);
        uow.RegisterTable([
            new InventoryReservationRow
            {
                Id = activeResId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                PlanIngredientId = ing1.Id,
                BrewPlanIngredient = ing1,
                CanonicalIngredientId = canonicalHopId,
                RequiredAmount = 100m,
                FulfilledAmount = 20m,
                ReservedAmount = 50m,
                RequiredUnit = "g",
                Status = "Active",
                CreatedAt = fixedNow,
                UpdatedAt = fixedNow,
                ConcurrencyVersion = 1L,
            },
            new InventoryReservationRow
            {
                Id = cancelledResId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                PlanIngredientId = Guid.NewGuid(),
                BrewPlanIngredient = ing1,
                CanonicalIngredientId = canonicalHopId,
                RequiredAmount = 40m,
                FulfilledAmount = 0m,
                ReservedAmount = 0m,
                RequiredUnit = "g",
                Status = "Cancelled",
                CreatedAt = fixedNow.AddMinutes(1),
                UpdatedAt = fixedNow.AddMinutes(2),
                ConcurrencyVersion = 2L,
            },
        ]);
        uow.RegisterTable([
            new ReservationEventRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                ReservationId = activeResId,
                OperationId = opId,
                ReservedDelta = 50m,
                FulfilledDelta = 0m,
                Reason = "PlanConfirmed",
                CreatedAt = fixedNow,
            },
        ]);

        var repo = new BrewPlanReservationReadRepository(uow);

        var activeOnly = await repo.GetPlanReservationsAsync(
            ownerId,
            new BrewPlanReservationsQuery(planId, IncludeInactive: false, IncludeEvents: true)
        );
        Assert.True(activeOnly.IsSuccess);
        var single = Assert.Single(activeOnly.Value!.Items);
        Assert.Equal(activeResId, single.ReservationId);
        Assert.Equal(30m, single.DeficitAmount);
        Assert.Single(single.Events);
        Assert.Equal("PlanConfirmed", single.Events[0].Reason);

        var allWithoutEvents = await repo.GetPlanReservationsAsync(
            ownerId,
            new BrewPlanReservationsQuery(planId, IncludeInactive: true, IncludeEvents: false)
        );
        Assert.True(allWithoutEvents.IsSuccess);
        Assert.Equal(2, allWithoutEvents.Value!.Items.Count);
        Assert.All(allWithoutEvents.Value.Items, i => Assert.Empty(i.Events));

        var foreign = await repo.GetPlanReservationsAsync(
            otherOwnerId,
            new BrewPlanReservationsQuery(planId)
        );
        Assert.False(foreign.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, foreign.Error!.Kind);
    }

    [Fact]
    public void All_queryables_translate_cleanly_to_Npgsql_SQL()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=unused;Password=synthetic")
            .Options;
        using var db = new BrewBotDbContext(options);

        Assert.Contains(
            "brew_plan",
            BrewPlanReservationReadRepository
                .BuildPlanRootQueryable(
                    db.Set<BrewPlanRow>(),
                    db.Set<BrewPlanRevisionRow>(),
                    ownerId,
                    planId,
                    false
                )
                .ToQueryString(),
            StringComparison.Ordinal
        );

        Assert.Contains(
            "brew_plan_revision",
            BrewPlanReservationReadRepository
                .BuildRevisionContextQueryable(
                    db.Set<BrewPlanRevisionRow>(),
                    ownerId,
                    planId,
                    revId
                )
                .ToQueryString(),
            StringComparison.Ordinal
        );

        Assert.Contains(
            "brew_plan_ingredient",
            BrewPlanReservationReadRepository
                .BuildRevisionIngredientsQueryable(
                    db.Set<BrewPlanIngredientRow>(),
                    ownerId,
                    planId,
                    revId
                )
                .ToQueryString(),
            StringComparison.Ordinal
        );

        Assert.Contains(
            "inventory_reservation",
            BrewPlanReservationReadRepository
                .BuildPlanRevisionReservationsQueryable(
                    db.Set<InventoryReservationRow>(),
                    ownerId,
                    planId,
                    revId
                )
                .ToQueryString(),
            StringComparison.Ordinal
        );

        Assert.Contains(
            "inventory_item",
            BrewPlanReservationReadRepository
                .BuildPoolPackagesQueryable(
                    db.Set<InventoryItemRow>(),
                    ownerId,
                    [canonicalHopId],
                    [unmappedPkgId]
                )
                .ToQueryString(),
            StringComparison.Ordinal
        );

        Assert.Contains(
            "inventory_reservation",
            BrewPlanReservationReadRepository
                .BuildPoolActiveReservationsQueryable(
                    db.Set<InventoryReservationRow>(),
                    ownerId,
                    [canonicalHopId],
                    [unmappedPkgId]
                )
                .ToQueryString(),
            StringComparison.Ordinal
        );

        Assert.Contains(
            "inventory_reservation",
            BrewPlanReservationReadRepository
                .BuildPlanReservationsDetailsQueryable(
                    db.Set<InventoryReservationRow>(),
                    ownerId,
                    planId,
                    includeInactive: false
                )
                .ToQueryString(),
            StringComparison.Ordinal
        );

        Assert.Contains(
            "reservation_event",
            BrewPlanReservationReadRepository
                .BuildReservationEventsQueryable(
                    db.Set<ReservationEventRow>(),
                    ownerId,
                    [Guid.NewGuid()]
                )
                .ToQueryString(),
            StringComparison.Ordinal
        );

        // Edge cases with empty canonicalIds or empty unmappedPackageIds
        Assert.Contains(
            "inventory_item",
            BrewPlanReservationReadRepository
                .BuildPoolPackagesQueryable(
                    db.Set<InventoryItemRow>(),
                    ownerId,
                    [],
                    [unmappedPkgId]
                )
                .ToQueryString(),
            StringComparison.Ordinal
        );
        Assert.Contains(
            "inventory_item",
            BrewPlanReservationReadRepository
                .BuildPoolPackagesQueryable(
                    db.Set<InventoryItemRow>(),
                    ownerId,
                    [canonicalHopId],
                    []
                )
                .ToQueryString(),
            StringComparison.Ordinal
        );
        Assert.Contains(
            "inventory_reservation",
            BrewPlanReservationReadRepository
                .BuildPoolActiveReservationsQueryable(
                    db.Set<InventoryReservationRow>(),
                    ownerId,
                    [],
                    [unmappedPkgId]
                )
                .ToQueryString(),
            StringComparison.Ordinal
        );
        Assert.Contains(
            "inventory_reservation",
            BrewPlanReservationReadRepository
                .BuildPoolActiveReservationsQueryable(
                    db.Set<InventoryReservationRow>(),
                    ownerId,
                    [canonicalHopId],
                    []
                )
                .ToQueryString(),
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task GetPlanCoverageAsync_handles_INV13_coupling_multiline_backing_fulfilled_partial_and_archived_guards()
    {
        var uow = new RepositoryTestUnitOfWork();
        var hopCanon = new CanonicalIngredientRow
        {
            Id = canonicalHopId,
            CanonicalKey = "hop.saaz",
            Kind = "Hop",
            Name = "Saaz",
            IsActive = true,
        };
        var maltCanon = new CanonicalIngredientRow
        {
            Id = canonicalMaltId,
            CanonicalKey = "malt.pilsner",
            Kind = "Malt",
            Name = "Pilsner",
            IsActive = true,
        };
        var unmappedMappedHopPkgId = Guid.NewGuid();
        var siblingHopPkgId = Guid.NewGuid();
        var ingCanonHopId = Guid.NewGuid();
        var ingUnmappedMappedHopId = Guid.NewGuid();

        // Draft plan mixing canonical Saaz (80g) and unmapped package mapped via INV-13 to Saaz (50g)
        // Physical: unmappedMappedHopPkg = 100g (Saaz), siblingHopPkg = 50g (Saaz) => total canonical pool = 150g
        // Another plan holds 70g unbound canonical reservation on Saaz => pool free = 80g
        // Line 0 (canonical Saaz 80g): freeStock = 80g, consumes 80g -> 0g left
        // Line 1 (unmappedMappedHopPkg 50g): pkg physical = 100g, pool remaining after otherPlan = 80g,
        //   so otherPlansReserved = 0 + (100 - 80) = 20g, freeStock = 0g (after Line 0 took 80g),
        //   shortfall = 50g (OutOfStock) instead of double-counting pkg's 100g!
        uow.RegisterTable([
            new BrewPlanRow
            {
                Id = planId,
                UserId = ownerId,
                Name = "INV-13 Draft",
                Status = "Draft",
                CurrentRevisionId = revId,
                SourceRecipeVersionId = recipeVerId,
                SourceRecipeName = "Pilsner",
                SchedulePrecision = "Unscheduled",
            },
        ]);
        uow.RegisterTable([
            new BrewPlanRevisionRow
            {
                Id = revId,
                UserId = ownerId,
                BrewPlanId = planId,
                RevisionNumber = 1,
                SourceRecipeVersionId = recipeVerId,
                NameSnapshot = "v1",
            },
        ]);
        uow.RegisterTable([
            new BrewPlanIngredientRow
            {
                Id = ingCanonHopId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Position = 0,
                OriginalName = "Saaz Canonical",
                CanonicalIngredientId = canonicalHopId,
                CanonicalIngredient = hopCanon,
                Amount = 80m,
                Unit = "g",
                Stage = "Boil",
                StockMode = "Tracked",
                PropertyBasis = "Recipe",
            },
            new BrewPlanIngredientRow
            {
                Id = ingUnmappedMappedHopId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Position = 1,
                OriginalName = "Legacy Special Saaz",
                CanonicalIngredientId = null,
                UnmappedPackageId = unmappedMappedHopPkgId,
                IngredientKind = "Hop",
                Amount = 50m,
                Unit = "g",
                Stage = "Boil",
                StockMode = "Tracked",
                PropertyBasis = "Package",
            },
        ]);
        uow.RegisterTable([
            new InventoryItemRow
            {
                Id = unmappedMappedHopPkgId,
                UserId = ownerId,
                CanonicalIngredientId = canonicalHopId, // Mapped via INV-13
                OriginalName = "Special Saaz",
                InitialUnit = "g",
                CurrentAmount = 100m,
            },
            new InventoryItemRow
            {
                Id = siblingHopPkgId,
                UserId = ownerId,
                CanonicalIngredientId = canonicalHopId,
                OriginalName = "Sibling Saaz",
                InitialUnit = "g",
                CurrentAmount = 50m,
            },
        ]);
        uow.RegisterTable([
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = otherPlanId,
                PlanRevisionId = Guid.NewGuid(),
                PlanIngredientId = Guid.NewGuid(),
                CanonicalIngredientId = canonicalHopId,
                InventoryItemId = null,
                RequiredAmount = 70m,
                ReservedAmount = 70m,
                FulfilledAmount = 0m,
                RequiredUnit = "g",
                Status = "Active",
            },
        ]);

        var repo = new BrewPlanReservationReadRepository(uow);
        var draftCov = await repo.GetPlanCoverageAsync(ownerId, new BrewPlanCoverageQuery(planId));
        Assert.True(draftCov.IsSuccess);
        Assert.Equal(80m, draftCov.Value!.Lines[0].FreeStockAmount);
        Assert.Equal(0m, draftCov.Value.Lines[0].ShortfallAmount);
        Assert.Equal("Sufficient", draftCov.Value.Lines[0].CoverageStatus);

        Assert.Equal(100m, draftCov.Value.Lines[1].TotalPhysicalAmount);
        Assert.Equal(20m, draftCov.Value.Lines[1].ReservedByOtherPlansAmount);
        Assert.Equal(80m, draftCov.Value.Lines[1].FreeStockAmount);
        Assert.Equal(50m, draftCov.Value.Lines[1].ShortfallAmount);
        Assert.Equal("OutOfStock", draftCov.Value.Lines[1].CoverageStatus);

        // Standalone INV-13 unmapped-mapped Draft plan (only unmappedMappedHopId, without canonical line)
        var standalonePlanId = Guid.NewGuid();
        var standaloneRevId = Guid.NewGuid();
        uow.RegisterTable([
            new BrewPlanRow
            {
                Id = planId,
                UserId = ownerId,
                Name = "INV-13 Draft",
                Status = "Draft",
                CurrentRevisionId = revId,
                SourceRecipeVersionId = recipeVerId,
                SourceRecipeName = "Pilsner",
                SchedulePrecision = "Unscheduled",
            },
            new BrewPlanRow
            {
                Id = standalonePlanId,
                UserId = ownerId,
                Name = "Standalone INV-13",
                Status = "Draft",
                CurrentRevisionId = standaloneRevId,
                SourceRecipeVersionId = recipeVerId,
                SourceRecipeName = "Pilsner",
                SchedulePrecision = "Unscheduled",
            },
        ]);
        uow.RegisterTable([
            new BrewPlanRevisionRow
            {
                Id = revId,
                UserId = ownerId,
                BrewPlanId = planId,
                RevisionNumber = 1,
                SourceRecipeVersionId = recipeVerId,
                NameSnapshot = "v1",
            },
            new BrewPlanRevisionRow
            {
                Id = standaloneRevId,
                UserId = ownerId,
                BrewPlanId = standalonePlanId,
                RevisionNumber = 1,
                SourceRecipeVersionId = recipeVerId,
                NameSnapshot = "v1",
            },
        ]);
        uow.RegisterTable([
            new BrewPlanIngredientRow
            {
                Id = ingCanonHopId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Position = 0,
                OriginalName = "Saaz Canonical",
                CanonicalIngredientId = canonicalHopId,
                CanonicalIngredient = hopCanon,
                Amount = 80m,
                Unit = "g",
                Stage = "Boil",
                StockMode = "Tracked",
                PropertyBasis = "Recipe",
            },
            new BrewPlanIngredientRow
            {
                Id = ingUnmappedMappedHopId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Position = 1,
                OriginalName = "Legacy Special Saaz",
                CanonicalIngredientId = null,
                UnmappedPackageId = unmappedMappedHopPkgId,
                IngredientKind = "Hop",
                Amount = 50m,
                Unit = "g",
                Stage = "Boil",
                StockMode = "Tracked",
                PropertyBasis = "Package",
            },
            new BrewPlanIngredientRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = standalonePlanId,
                PlanRevisionId = standaloneRevId,
                Position = 0,
                OriginalName = "Legacy Special Saaz",
                CanonicalIngredientId = null,
                UnmappedPackageId = unmappedMappedHopPkgId,
                IngredientKind = "Hop",
                Amount = 90m,
                Unit = "g",
                Stage = "Boil",
                StockMode = "Tracked",
                PropertyBasis = "Package",
            },
        ]);

        var standaloneCov = await repo.GetPlanCoverageAsync(
            ownerId,
            new BrewPlanCoverageQuery(standalonePlanId)
        );
        Assert.True(standaloneCov.IsSuccess);
        // 150g pool - 70g other unbound = 80g free -> 10g shortfall on 90g!
        Assert.Equal(20m, standaloneCov.Value!.Lines[0].ReservedByOtherPlansAmount);
        Assert.Equal(80m, standaloneCov.Value.Lines[0].FreeStockAmount);
        Assert.Equal(10m, standaloneCov.Value.Lines[0].ShortfallAmount);
        Assert.Equal("PartialShortfall", standaloneCov.Value.Lines[0].CoverageStatus);
    }

    [Fact]
    public async Task GetPlanCoverageAsync_computes_cumulative_backing_shortfall_partial_fulfilled_and_archive_revision_guards()
    {
        var uow = new RepositoryTestUnitOfWork();
        var maltCanon = new CanonicalIngredientRow
        {
            Id = canonicalMaltId,
            CanonicalKey = "malt.pilsner",
            Kind = "Malt",
            Name = "Pilsner",
            IsActive = true,
        };
        var archivedPlanId = Guid.NewGuid();
        var archivedRevId = Guid.NewGuid();
        var ing1Id = Guid.NewGuid();
        var ing2Id = Guid.NewGuid();
        var ing3Id = Guid.NewGuid();
        var ing4Id = Guid.NewGuid();

        uow.RegisterTable([
            new BrewPlanRow
            {
                Id = planId,
                UserId = ownerId,
                Name = "Multi-line Planned",
                Status = "Planned",
                CurrentRevisionId = revId,
                SourceRecipeVersionId = recipeVerId,
                SourceRecipeName = "Pilsner",
                SchedulePrecision = "Unscheduled",
            },
            new BrewPlanRow
            {
                Id = archivedPlanId,
                UserId = ownerId,
                Name = "Archived Plan",
                Status = "Cancelled",
                CurrentRevisionId = archivedRevId,
                SourceRecipeVersionId = recipeVerId,
                SourceRecipeName = "Pilsner",
                SchedulePrecision = "Unscheduled",
                ArchivedAt = fixedNow.AddDays(-1),
            },
        ]);
        uow.RegisterTable([
            new BrewPlanRevisionRow
            {
                Id = revId,
                UserId = ownerId,
                BrewPlanId = planId,
                RevisionNumber = 1,
                SourceRecipeVersionId = recipeVerId,
                NameSnapshot = "v1",
            },
            new BrewPlanRevisionRow
            {
                Id = archivedRevId,
                UserId = ownerId,
                BrewPlanId = archivedPlanId,
                RevisionNumber = 1,
                SourceRecipeVersionId = recipeVerId,
                NameSnapshot = "v1",
            },
        ]);
        uow.RegisterTable([
            // Line 0: Fulfilled at 40g out of 50g required (closed out with partial fulfillment) -> 0 shortfall, must NOT deduct Draft stock!
            new BrewPlanIngredientRow
            {
                Id = ing1Id,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Position = 0,
                OriginalName = "Pilsner Fulfilled Partial",
                CanonicalIngredientId = canonicalMaltId,
                CanonicalIngredient = maltCanon,
                Amount = 50m,
                Unit = "g",
                Stage = "Mash",
                StockMode = "Tracked",
                PropertyBasis = "Recipe",
            },
            // Line 1: Active 60g reserved on canonicalMaltId
            new BrewPlanIngredientRow
            {
                Id = ing2Id,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Position = 1,
                OriginalName = "Pilsner Active 1",
                CanonicalIngredientId = canonicalMaltId,
                CanonicalIngredient = maltCanon,
                Amount = 60m,
                Unit = "g",
                Stage = "Mash",
                StockMode = "Tracked",
                PropertyBasis = "Recipe",
            },
            // Line 2: Active 50g reserved on same canonicalMaltId (total active reserved = 110g vs physical 70g => 40g cumulative backing shortfall on Line 2!)
            new BrewPlanIngredientRow
            {
                Id = ing3Id,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Position = 2,
                OriginalName = "Pilsner Active 2",
                CanonicalIngredientId = canonicalMaltId,
                CanonicalIngredient = maltCanon,
                Amount = 50m,
                Unit = "g",
                Stage = "Mash",
                StockMode = "Tracked",
                PropertyBasis = "Recipe",
            },
            // Line 3: Unreserved Draft-like line on canonicalMaltId (free = 0 because 70 - 110 < 0, NOT further eroded by Line 0)
            new BrewPlanIngredientRow
            {
                Id = ing4Id,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Position = 3,
                OriginalName = "Pilsner Extra",
                CanonicalIngredientId = canonicalMaltId,
                CanonicalIngredient = maltCanon,
                Amount = 10m,
                Unit = "g",
                Stage = "Mash",
                StockMode = "Tracked",
                PropertyBasis = "Recipe",
            },
        ]);
        uow.RegisterTable([
            new InventoryItemRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                CanonicalIngredientId = canonicalMaltId,
                OriginalName = "Pilsner",
                InitialUnit = "g",
                CurrentAmount = 70m,
            },
        ]);
        uow.RegisterTable([
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                PlanIngredientId = ing1Id,
                CanonicalIngredientId = canonicalMaltId,
                RequiredAmount = 50m,
                FulfilledAmount = 40m,
                ReservedAmount = 0m,
                RequiredUnit = "g",
                Status = "Fulfilled",
            },
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                PlanIngredientId = ing2Id,
                CanonicalIngredientId = canonicalMaltId,
                RequiredAmount = 60m,
                FulfilledAmount = 0m,
                ReservedAmount = 60m,
                RequiredUnit = "g",
                Status = "Active",
            },
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                PlanIngredientId = ing3Id,
                CanonicalIngredientId = canonicalMaltId,
                RequiredAmount = 50m,
                FulfilledAmount = 0m,
                ReservedAmount = 50m,
                RequiredUnit = "g",
                Status = "Active",
            },
        ]);

        var repo = new BrewPlanReservationReadRepository(uow);
        var covRes = await repo.GetPlanCoverageAsync(ownerId, new BrewPlanCoverageQuery(planId));
        Assert.True(covRes.IsSuccess);
        var lines = covRes.Value!.Lines;

        Assert.Equal("Fulfilled", lines[0].CoverageStatus);
        Assert.Equal(0m, lines[0].ShortfallAmount);
        Assert.Equal(0m, lines[0].PhysicalBackingShortfallAmount);

        Assert.Equal(0m, lines[1].PhysicalBackingShortfallAmount);
        Assert.Equal(40m, lines[2].PhysicalBackingShortfallAmount); // 70g physical - 60g on Line 1 = 10g left for Line 2 (50g reserved -> 40g eroded!)
        Assert.Equal(10m, lines[3].ShortfallAmount);

        // Missing/cross-plan explicit RevisionId -> NotFound
        var missingRev = await repo.GetPlanCoverageAsync(
            ownerId,
            new BrewPlanCoverageQuery(planId, archivedRevId)
        );
        Assert.False(missingRev.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, missingRev.Error!.Kind);

        // IncludeArchived / IncludeArchivedPlan false vs true
        Assert.Equal(
            QueryFailureKind.NotFound,
            (
                await repo.GetPlanCoverageAsync(
                    ownerId,
                    new BrewPlanCoverageQuery(archivedPlanId, IncludeArchived: false)
                )
            )
                .Error!
                .Kind
        );
        Assert.True(
            (
                await repo.GetPlanCoverageAsync(
                    ownerId,
                    new BrewPlanCoverageQuery(archivedPlanId, IncludeArchived: true)
                )
            ).IsSuccess
        );

        Assert.Equal(
            QueryFailureKind.NotFound,
            (
                await repo.GetPlanReservationsAsync(
                    ownerId,
                    new BrewPlanReservationsQuery(archivedPlanId, IncludeArchivedPlan: false)
                )
            )
                .Error!
                .Kind
        );
        Assert.True(
            (
                await repo.GetPlanReservationsAsync(
                    ownerId,
                    new BrewPlanReservationsQuery(archivedPlanId, IncludeArchivedPlan: true)
                )
            ).IsSuccess
        );
    }

    [Fact]
    public async Task Coverage_follows_unified_50g_pool_and_20g_with_unbound_for_draft_plan()
    {
        var ownerId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        var otherPlanId = Guid.NewGuid();
        var revId = Guid.NewGuid();
        var canonicalId = Guid.NewGuid();
        var otherCanonicalId = Guid.NewGuid();
        var pkgA = Guid.NewGuid();
        var pkgB = Guid.NewGuid();
        var archivedPkgC = Guid.NewGuid();
        var remappedPkgD = Guid.NewGuid();
        var zeroNonArchivedPkg = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);

        var uow = new RepositoryTestUnitOfWork();
        uow.RegisterTable([
            new BrewPlanRow
            {
                Id = planId,
                UserId = ownerId,
                Name = "Draft Plan",
                Status = "Draft",
                SourceRecipeVersionId = Guid.NewGuid(),
                CurrentRevisionId = revId,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
        ]);
        uow.RegisterTable([
            new BrewPlanRevisionRow
            {
                Id = revId,
                UserId = ownerId,
                BrewPlanId = planId,
                RevisionNumber = 1,
                CreatedAt = now,
            },
        ]);
        uow.RegisterTable([
            new BrewPlanIngredientRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                SourceRecipeVersionId = Guid.NewGuid(),
                CanonicalIngredientId = canonicalId,
                IngredientKind = "Hop",
                OriginalName = "Cascade 1",
                Amount = 40m,
                Unit = "g",
                Position = 0,
                Stage = "Boil",
                PropertyBasis = "Unknown",
                StockMode = "Tracked",
                CreatedAt = now,
            },
            new BrewPlanIngredientRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                SourceRecipeVersionId = Guid.NewGuid(),
                CanonicalIngredientId = canonicalId,
                IngredientKind = "Hop",
                OriginalName = "Cascade 2",
                Amount = 40m,
                Unit = "g",
                Position = 1,
                Stage = "Boil",
                PropertyBasis = "Unknown",
                StockMode = "Tracked",
                CreatedAt = now,
            },
        ]);
        uow.RegisterTable([
            new InventoryItemRow
            {
                Id = pkgA,
                UserId = ownerId,
                CanonicalIngredientId = canonicalId,
                OriginalName = "Cascade A",
                InitialAmount = 100m,
                CurrentAmount = 50m,
                InitialUnit = "g",
                PackageState = "Open",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
            new InventoryItemRow
            {
                Id = pkgB,
                UserId = ownerId,
                CanonicalIngredientId = canonicalId,
                OriginalName = "Cascade B",
                InitialAmount = 100m,
                CurrentAmount = 100m,
                InitialUnit = "g",
                PackageState = "Sealed",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
            new InventoryItemRow
            {
                Id = archivedPkgC,
                UserId = ownerId,
                CanonicalIngredientId = canonicalId,
                OriginalName = "Cascade Archived C",
                InitialAmount = 100m,
                CurrentAmount = 0m,
                InitialUnit = "g",
                PackageState = "Empty",
                ArchivedAt = now,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
            new InventoryItemRow
            {
                Id = remappedPkgD,
                UserId = ownerId,
                CanonicalIngredientId = otherCanonicalId,
                OriginalName = "Remapped Other Hop",
                InitialAmount = 100m,
                CurrentAmount = 100m,
                InitialUnit = "g",
                PackageState = "Sealed",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
            new InventoryItemRow
            {
                Id = zeroNonArchivedPkg,
                UserId = ownerId,
                CanonicalIngredientId = canonicalId,
                OriginalName = "Cascade Zero Non-Archived",
                InitialAmount = 50m,
                CurrentAmount = 0m,
                InitialUnit = "g",
                PackageState = "Empty",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
        ]);
        var reservations = new List<InventoryReservationRow>
        {
            new()
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = otherPlanId,
                PlanRevisionId = Guid.NewGuid(),
                PlanIngredientId = Guid.NewGuid(),
                InventoryItemId = pkgA,
                CanonicalIngredientId = canonicalId,
                RequiredAmount = 100m,
                ReservedAmount = 100m,
                RequiredUnit = "g",
                Status = "Active",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
            // Archived package C with BOTH IDs set -> must NOT reduce canonical pool
            new()
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = otherPlanId,
                PlanRevisionId = Guid.NewGuid(),
                PlanIngredientId = Guid.NewGuid(),
                InventoryItemId = archivedPkgC,
                CanonicalIngredientId = canonicalId,
                RequiredAmount = 75m,
                ReservedAmount = 75m,
                RequiredUnit = "g",
                Status = "Active",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
            // Pinned to remappedPkgD (actual canonical = otherCanonicalId) with stale CanonicalIngredientId = canonicalId -> must NOT reduce canonicalId pool
            new()
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = otherPlanId,
                PlanRevisionId = Guid.NewGuid(),
                PlanIngredientId = Guid.NewGuid(),
                InventoryItemId = remappedPkgD,
                CanonicalIngredientId = canonicalId,
                RequiredAmount = 25m,
                ReservedAmount = 25m,
                RequiredUnit = "g",
                Status = "Active",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
        };
        uow.RegisterTable(reservations);

        var repo = new BrewPlanReservationReadRepository(uow);
        var res50 = await repo.GetPlanCoverageAsync(ownerId, new BrewPlanCoverageQuery(planId));
        Assert.True(res50.IsSuccess, $"Unexpected error: {res50.Error}");
        Assert.Equal(2, res50.Value!.Lines.Count);
        Assert.Equal(50m, res50.Value.Lines[0].FreeStockAmount);
        Assert.Equal(0m, res50.Value.Lines[0].ShortfallAmount);
        Assert.Equal(50m, res50.Value.Lines[1].FreeStockAmount);
        Assert.Equal(30m, res50.Value.Lines[1].ShortfallAmount);

        // Add 30g unbound reservation -> 20g free pool => shortfalls 20 / 40.
        reservations.Add(
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = otherPlanId,
                PlanRevisionId = Guid.NewGuid(),
                PlanIngredientId = Guid.NewGuid(),
                InventoryItemId = null,
                CanonicalIngredientId = canonicalId,
                RequiredAmount = 30m,
                ReservedAmount = 30m,
                RequiredUnit = "g",
                Status = "Active",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            }
        );
        uow.RegisterTable(reservations);
        var res20 = await repo.GetPlanCoverageAsync(ownerId, new BrewPlanCoverageQuery(planId));
        Assert.True(res20.IsSuccess);
        Assert.Equal(20m, res20.Value!.Lines[0].FreeStockAmount);
        Assert.Equal(20m, res20.Value.Lines[0].ShortfallAmount);
        Assert.Equal(20m, res20.Value.Lines[1].FreeStockAmount);
        Assert.Equal(40m, res20.Value.Lines[1].ShortfallAmount);

        // Zero-stock non-archived package with active pinned reservation (package ID only) MUST still reduce pool: 20 - 10 = 10g free -> shortfalls 30 / 40.
        reservations.Add(
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = otherPlanId,
                PlanRevisionId = Guid.NewGuid(),
                PlanIngredientId = Guid.NewGuid(),
                InventoryItemId = zeroNonArchivedPkg,
                CanonicalIngredientId = null,
                RequiredAmount = 10m,
                ReservedAmount = 10m,
                RequiredUnit = "g",
                Status = "Active",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            }
        );
        uow.RegisterTable(reservations);
        var res10 = await repo.GetPlanCoverageAsync(ownerId, new BrewPlanCoverageQuery(planId));
        Assert.True(res10.IsSuccess);
        Assert.Equal(10m, res10.Value!.Lines[0].FreeStockAmount);
        Assert.Equal(30m, res10.Value.Lines[0].ShortfallAmount);
        Assert.Equal(10m, res10.Value.Lines[1].FreeStockAmount);
        Assert.Equal(40m, res10.Value.Lines[1].ShortfallAmount);
    }

    [Fact]
    public async Task GetPlanCoverageAsync_pinned_archived_package_attributes_backing_shortfall_to_pinned_line_without_draining_canonical_pool()
    {
        var now = new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
        var ownerId = Guid.NewGuid();
        var canonicalK = Guid.NewGuid();
        var planId = Guid.NewGuid();
        var revId = Guid.NewGuid();
        var line1PinnedId = Guid.NewGuid();
        var line2UnpinnedId = Guid.NewGuid();
        var archivedPkgA = Guid.NewGuid();
        var livePkgB = Guid.NewGuid();

        var uow = new RepositoryTestUnitOfWork();
        uow.RegisterTable([
            new BrewPlanRow
            {
                Id = planId,
                UserId = ownerId,
                Name = "Pinned Archived Plan",
                Status = "Planned",
                CurrentRevisionId = revId,
                CreatedAt = now,
                UpdatedAt = now,
            },
        ]);
        uow.RegisterTable([
            new BrewPlanRevisionRow
            {
                Id = revId,
                UserId = ownerId,
                BrewPlanId = planId,
                RevisionNumber = 1,
                CreatedAt = now,
            },
        ]);
        var canonicalRow = new CanonicalIngredientRow
        {
            Id = canonicalK,
            Name = "Cascade",
            Kind = "Hop",
        };
        uow.RegisterTable([
            new BrewPlanIngredientRow
            {
                Id = line1PinnedId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Position = 1,
                OriginalName = "Cascade Pinned",
                CanonicalIngredientId = canonicalK,
                CanonicalIngredient = canonicalRow,
                Stage = "Boil",
                StockMode = "Tracked",
                Amount = 60m,
                Unit = "g",
            },
            new BrewPlanIngredientRow
            {
                Id = line2UnpinnedId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                Position = 2,
                OriginalName = "Cascade Unpinned",
                CanonicalIngredientId = canonicalK,
                CanonicalIngredient = canonicalRow,
                Stage = "Whirlpool",
                StockMode = "Tracked",
                Amount = 100m,
                Unit = "g",
            },
        ]);
        uow.RegisterTable([
            new InventoryItemRow
            {
                Id = archivedPkgA,
                UserId = ownerId,
                OriginalName = "Archived A",
                CanonicalIngredientId = canonicalK,
                InitialUnit = "g",
                CurrentAmount = 60m,
                ArchivedAt = now.AddDays(-1),
                CreatedAt = now.AddDays(-10),
                UpdatedAt = now.AddDays(-1),
            },
            new InventoryItemRow
            {
                Id = livePkgB,
                UserId = ownerId,
                OriginalName = "Live B",
                CanonicalIngredientId = canonicalK,
                InitialUnit = "g",
                CurrentAmount = 100m,
                ArchivedAt = null,
                CreatedAt = now.AddDays(-5),
                UpdatedAt = now,
            },
        ]);
        uow.RegisterTable([
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                PlanIngredientId = line1PinnedId,
                CanonicalIngredientId = canonicalK,
                InventoryItemId = archivedPkgA,
                RequiredAmount = 60m,
                FulfilledAmount = 0m,
                ReservedAmount = 60m,
                RequiredUnit = "g",
                Status = "Active",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                PlanIngredientId = line2UnpinnedId,
                CanonicalIngredientId = canonicalK,
                InventoryItemId = null,
                RequiredAmount = 100m,
                FulfilledAmount = 0m,
                ReservedAmount = 100m,
                RequiredUnit = "g",
                Status = "Active",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
        ]);

        var repo = new BrewPlanReservationReadRepository(uow);
        var result = await repo.GetPlanCoverageAsync(ownerId, new BrewPlanCoverageQuery(planId));
        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");

        var line1 = Assert.Single(result.Value!.Lines, l => l.PlanIngredientId == line1PinnedId);
        var line2 = Assert.Single(result.Value.Lines, l => l.PlanIngredientId == line2UnpinnedId);

        // Backing shortfalls must be 60 / 0 (NOT 0 / 60), with unchanged aggregate free stock & reservation amounts
        Assert.Equal(60m, line1.ReservedByThisPlanAmount);
        Assert.Equal(0m, line1.FreeStockAmount);
        Assert.Equal(0m, line1.ShortfallAmount);
        Assert.Equal(60m, line1.PhysicalBackingShortfallAmount);

        Assert.Equal(100m, line2.ReservedByThisPlanAmount);
        Assert.Equal(0m, line2.FreeStockAmount);
        Assert.Equal(0m, line2.ShortfallAmount);
        Assert.Equal(0m, line2.PhysicalBackingShortfallAmount);
    }

    [Fact]
    public async Task GetPlanCoverageAsync_live_pinned_canonical_line_respects_package_cap_ordering_no_double_count_and_mismatched_pins()
    {
        var now = new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
        var ownerId = Guid.NewGuid();
        var otherOwnerId = Guid.NewGuid();
        var canonicalK = Guid.NewGuid();
        var canonicalM = Guid.NewGuid();
        var canonicalKRow = new CanonicalIngredientRow
        {
            Id = canonicalK,
            Name = "Citra",
            Kind = "Hop",
        };

        async Task<BrewPlanCoverage> RunScenario(
            List<BrewPlanIngredientRow> ings,
            List<InventoryItemRow> pkgs,
            List<InventoryReservationRow> resRows
        )
        {
            var pId = ings[0].BrewPlanId;
            var rId = ings[0].PlanRevisionId;
            var uow = new RepositoryTestUnitOfWork();
            uow.RegisterTable([
                new BrewPlanRow
                {
                    Id = pId,
                    UserId = ownerId,
                    Name = "Scenario Plan",
                    Status = "Planned",
                    CurrentRevisionId = rId,
                    CreatedAt = now,
                    UpdatedAt = now,
                },
            ]);
            uow.RegisterTable([
                new BrewPlanRevisionRow
                {
                    Id = rId,
                    UserId = ownerId,
                    BrewPlanId = pId,
                    RevisionNumber = 1,
                    CreatedAt = now,
                },
            ]);
            uow.RegisterTable(ings);
            uow.RegisterTable(pkgs);
            uow.RegisterTable(resRows);
            var repo = new BrewPlanReservationReadRepository(uow);
            var res = await repo.GetPlanCoverageAsync(ownerId, new BrewPlanCoverageQuery(pId));
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            return res.Value!;
        }

        // 1. Live pin with limited stock (A=30g) cannot borrow from B (100g): shortfalls 30 / 0
        {
            var planId = Guid.NewGuid();
            var revId = Guid.NewGuid();
            var l1 = Guid.NewGuid();
            var l2 = Guid.NewGuid();
            var pkgA = Guid.NewGuid();
            var pkgB = Guid.NewGuid();
            var cov = await RunScenario(
                [
                    new()
                    {
                        Id = l1,
                        UserId = ownerId,
                        BrewPlanId = planId,
                        PlanRevisionId = revId,
                        Position = 1,
                        OriginalName = "Citra Pinned A",
                        CanonicalIngredientId = canonicalK,
                        CanonicalIngredient = canonicalKRow,
                        Stage = "Boil",
                        StockMode = "Tracked",
                        Amount = 60m,
                        Unit = "g",
                    },
                    new()
                    {
                        Id = l2,
                        UserId = ownerId,
                        BrewPlanId = planId,
                        PlanRevisionId = revId,
                        Position = 2,
                        OriginalName = "Citra Unpinned",
                        CanonicalIngredientId = canonicalK,
                        CanonicalIngredient = canonicalKRow,
                        Stage = "DryHop",
                        StockMode = "Tracked",
                        Amount = 100m,
                        Unit = "g",
                    },
                ],
                [
                    new()
                    {
                        Id = pkgA,
                        UserId = ownerId,
                        OriginalName = "A",
                        CanonicalIngredientId = canonicalK,
                        InitialUnit = "g",
                        CurrentAmount = 30m,
                        CreatedAt = now,
                        UpdatedAt = now,
                    },
                    new()
                    {
                        Id = pkgB,
                        UserId = ownerId,
                        OriginalName = "B",
                        CanonicalIngredientId = canonicalK,
                        InitialUnit = "g",
                        CurrentAmount = 100m,
                        CreatedAt = now,
                        UpdatedAt = now,
                    },
                ],
                [
                    new()
                    {
                        Id = Guid.NewGuid(),
                        UserId = ownerId,
                        BrewPlanId = planId,
                        PlanRevisionId = revId,
                        PlanIngredientId = l1,
                        CanonicalIngredientId = canonicalK,
                        InventoryItemId = pkgA,
                        RequiredAmount = 60m,
                        ReservedAmount = 60m,
                        RequiredUnit = "g",
                        Status = "Active",
                        CreatedAt = now,
                        UpdatedAt = now,
                        ConcurrencyVersion = 1L,
                    },
                    new()
                    {
                        Id = Guid.NewGuid(),
                        UserId = ownerId,
                        BrewPlanId = planId,
                        PlanRevisionId = revId,
                        PlanIngredientId = l2,
                        CanonicalIngredientId = canonicalK,
                        InventoryItemId = null,
                        RequiredAmount = 100m,
                        ReservedAmount = 100m,
                        RequiredUnit = "g",
                        Status = "Active",
                        CreatedAt = now,
                        UpdatedAt = now,
                        ConcurrencyVersion = 1L,
                    },
                ]
            );
            Assert.Equal(
                30m,
                Assert
                    .Single(cov.Lines, l => l.PlanIngredientId == l1)
                    .PhysicalBackingShortfallAmount
            );
            Assert.Equal(
                0m,
                Assert
                    .Single(cov.Lines, l => l.PlanIngredientId == l2)
                    .PhysicalBackingShortfallAmount
            );
        }

        // 2. Ordering & no double-counting: unpinned 120g first, pinned 60g on A(30g) second (pool=130g -> 0 / 50)
        {
            var planId = Guid.NewGuid();
            var revId = Guid.NewGuid();
            var l1 = Guid.NewGuid();
            var l2 = Guid.NewGuid();
            var pkgA = Guid.NewGuid();
            var pkgB = Guid.NewGuid();
            var cov = await RunScenario(
                [
                    new()
                    {
                        Id = l1,
                        UserId = ownerId,
                        BrewPlanId = planId,
                        PlanRevisionId = revId,
                        Position = 1,
                        OriginalName = "Citra Unpinned 120",
                        CanonicalIngredientId = canonicalK,
                        CanonicalIngredient = canonicalKRow,
                        Stage = "Boil",
                        StockMode = "Tracked",
                        Amount = 120m,
                        Unit = "g",
                    },
                    new()
                    {
                        Id = l2,
                        UserId = ownerId,
                        BrewPlanId = planId,
                        PlanRevisionId = revId,
                        Position = 2,
                        OriginalName = "Citra Pinned A 60",
                        CanonicalIngredientId = canonicalK,
                        CanonicalIngredient = canonicalKRow,
                        Stage = "DryHop",
                        StockMode = "Tracked",
                        Amount = 60m,
                        Unit = "g",
                    },
                ],
                [
                    new()
                    {
                        Id = pkgA,
                        UserId = ownerId,
                        OriginalName = "A",
                        CanonicalIngredientId = canonicalK,
                        InitialUnit = "g",
                        CurrentAmount = 30m,
                        CreatedAt = now,
                        UpdatedAt = now,
                    },
                    new()
                    {
                        Id = pkgB,
                        UserId = ownerId,
                        OriginalName = "B",
                        CanonicalIngredientId = canonicalK,
                        InitialUnit = "g",
                        CurrentAmount = 100m,
                        CreatedAt = now,
                        UpdatedAt = now,
                    },
                ],
                [
                    new()
                    {
                        Id = Guid.NewGuid(),
                        UserId = ownerId,
                        BrewPlanId = planId,
                        PlanRevisionId = revId,
                        PlanIngredientId = l1,
                        CanonicalIngredientId = canonicalK,
                        InventoryItemId = null,
                        RequiredAmount = 120m,
                        ReservedAmount = 120m,
                        RequiredUnit = "g",
                        Status = "Active",
                        CreatedAt = now,
                        UpdatedAt = now,
                        ConcurrencyVersion = 1L,
                    },
                    new()
                    {
                        Id = Guid.NewGuid(),
                        UserId = ownerId,
                        BrewPlanId = planId,
                        PlanRevisionId = revId,
                        PlanIngredientId = l2,
                        CanonicalIngredientId = canonicalK,
                        InventoryItemId = pkgA,
                        RequiredAmount = 60m,
                        ReservedAmount = 60m,
                        RequiredUnit = "g",
                        Status = "Active",
                        CreatedAt = now,
                        UpdatedAt = now,
                        ConcurrencyVersion = 1L,
                    },
                ]
            );
            Assert.Equal(
                0m,
                Assert
                    .Single(cov.Lines, l => l.PlanIngredientId == l1)
                    .PhysicalBackingShortfallAmount
            );
            Assert.Equal(
                50m,
                Assert
                    .Single(cov.Lines, l => l.PlanIngredientId == l2)
                    .PhysicalBackingShortfallAmount
            );
        }

        // 3. Missing pin, foreign-owner pin, unit-mismatched pin, and reclassified-canonical pin
        {
            var planId = Guid.NewGuid();
            var revId = Guid.NewGuid();
            var lMissing = Guid.NewGuid();
            var lForeign = Guid.NewGuid();
            var lUnitMismatch = Guid.NewGuid();
            var lRemapped = Guid.NewGuid();
            var lUnpinned = Guid.NewGuid();
            var foreignPkg = Guid.NewGuid();
            var mlPkg = Guid.NewGuid();
            var remappedPkg = Guid.NewGuid();
            var pkgB = Guid.NewGuid();

            var cov = await RunScenario(
                [
                    new()
                    {
                        Id = lMissing,
                        UserId = ownerId,
                        BrewPlanId = planId,
                        PlanRevisionId = revId,
                        Position = 1,
                        OriginalName = "Missing Pin",
                        CanonicalIngredientId = canonicalK,
                        CanonicalIngredient = canonicalKRow,
                        Stage = "Boil",
                        StockMode = "Tracked",
                        Amount = 40m,
                        Unit = "g",
                    },
                    new()
                    {
                        Id = lForeign,
                        UserId = ownerId,
                        BrewPlanId = planId,
                        PlanRevisionId = revId,
                        Position = 2,
                        OriginalName = "Foreign Pin",
                        CanonicalIngredientId = canonicalK,
                        CanonicalIngredient = canonicalKRow,
                        Stage = "Boil",
                        StockMode = "Tracked",
                        Amount = 40m,
                        Unit = "g",
                    },
                    new()
                    {
                        Id = lUnitMismatch,
                        UserId = ownerId,
                        BrewPlanId = planId,
                        PlanRevisionId = revId,
                        Position = 3,
                        OriginalName = "Unit Mismatch Pin",
                        CanonicalIngredientId = canonicalK,
                        CanonicalIngredient = canonicalKRow,
                        Stage = "Boil",
                        StockMode = "Tracked",
                        Amount = 40m,
                        Unit = "g",
                    },
                    new()
                    {
                        Id = lRemapped,
                        UserId = ownerId,
                        BrewPlanId = planId,
                        PlanRevisionId = revId,
                        Position = 4,
                        OriginalName = "Remapped Pin",
                        CanonicalIngredientId = canonicalK,
                        CanonicalIngredient = canonicalKRow,
                        Stage = "Boil",
                        StockMode = "Tracked",
                        Amount = 40m,
                        Unit = "g",
                    },
                    new()
                    {
                        Id = lUnpinned,
                        UserId = ownerId,
                        BrewPlanId = planId,
                        PlanRevisionId = revId,
                        Position = 5,
                        OriginalName = "Unpinned B",
                        CanonicalIngredientId = canonicalK,
                        CanonicalIngredient = canonicalKRow,
                        Stage = "DryHop",
                        StockMode = "Tracked",
                        Amount = 100m,
                        Unit = "g",
                    },
                ],
                [
                    new()
                    {
                        Id = foreignPkg,
                        UserId = otherOwnerId,
                        OriginalName = "Foreign",
                        CanonicalIngredientId = canonicalK,
                        InitialUnit = "g",
                        CurrentAmount = 50m,
                        CreatedAt = now,
                        UpdatedAt = now,
                    },
                    new()
                    {
                        Id = mlPkg,
                        UserId = ownerId,
                        OriginalName = "ML Pack",
                        CanonicalIngredientId = canonicalK,
                        InitialUnit = "ml",
                        CurrentAmount = 50m,
                        CreatedAt = now,
                        UpdatedAt = now,
                    },
                    new()
                    {
                        Id = remappedPkg,
                        UserId = ownerId,
                        OriginalName = "Remapped M",
                        CanonicalIngredientId = canonicalM,
                        InitialUnit = "g",
                        CurrentAmount = 25m,
                        CreatedAt = now,
                        UpdatedAt = now,
                    },
                    new()
                    {
                        Id = pkgB,
                        UserId = ownerId,
                        OriginalName = "B",
                        CanonicalIngredientId = canonicalK,
                        InitialUnit = "g",
                        CurrentAmount = 100m,
                        CreatedAt = now,
                        UpdatedAt = now,
                    },
                ],
                [
                    new()
                    {
                        Id = Guid.NewGuid(),
                        UserId = ownerId,
                        BrewPlanId = planId,
                        PlanRevisionId = revId,
                        PlanIngredientId = lMissing,
                        CanonicalIngredientId = canonicalK,
                        InventoryItemId = Guid.NewGuid(),
                        RequiredAmount = 40m,
                        ReservedAmount = 40m,
                        RequiredUnit = "g",
                        Status = "Active",
                        CreatedAt = now,
                        UpdatedAt = now,
                        ConcurrencyVersion = 1L,
                    },
                    new()
                    {
                        Id = Guid.NewGuid(),
                        UserId = ownerId,
                        BrewPlanId = planId,
                        PlanRevisionId = revId,
                        PlanIngredientId = lForeign,
                        CanonicalIngredientId = canonicalK,
                        InventoryItemId = foreignPkg,
                        RequiredAmount = 40m,
                        ReservedAmount = 40m,
                        RequiredUnit = "g",
                        Status = "Active",
                        CreatedAt = now,
                        UpdatedAt = now,
                        ConcurrencyVersion = 1L,
                    },
                    new()
                    {
                        Id = Guid.NewGuid(),
                        UserId = ownerId,
                        BrewPlanId = planId,
                        PlanRevisionId = revId,
                        PlanIngredientId = lUnitMismatch,
                        CanonicalIngredientId = canonicalK,
                        InventoryItemId = mlPkg,
                        RequiredAmount = 40m,
                        ReservedAmount = 40m,
                        RequiredUnit = "g",
                        Status = "Active",
                        CreatedAt = now,
                        UpdatedAt = now,
                        ConcurrencyVersion = 1L,
                    },
                    new()
                    {
                        Id = Guid.NewGuid(),
                        UserId = ownerId,
                        BrewPlanId = planId,
                        PlanRevisionId = revId,
                        PlanIngredientId = lRemapped,
                        CanonicalIngredientId = canonicalK,
                        InventoryItemId = remappedPkg,
                        RequiredAmount = 40m,
                        ReservedAmount = 40m,
                        RequiredUnit = "g",
                        Status = "Active",
                        CreatedAt = now,
                        UpdatedAt = now,
                        ConcurrencyVersion = 1L,
                    },
                    new()
                    {
                        Id = Guid.NewGuid(),
                        UserId = ownerId,
                        BrewPlanId = planId,
                        PlanRevisionId = revId,
                        PlanIngredientId = lUnpinned,
                        CanonicalIngredientId = canonicalK,
                        InventoryItemId = null,
                        RequiredAmount = 100m,
                        ReservedAmount = 100m,
                        RequiredUnit = "g",
                        Status = "Active",
                        CreatedAt = now,
                        UpdatedAt = now,
                        ConcurrencyVersion = 1L,
                    },
                ]
            );

            Assert.Equal(
                40m,
                Assert
                    .Single(cov.Lines, l => l.PlanIngredientId == lMissing)
                    .PhysicalBackingShortfallAmount
            );
            Assert.Equal(
                40m,
                Assert
                    .Single(cov.Lines, l => l.PlanIngredientId == lForeign)
                    .PhysicalBackingShortfallAmount
            );
            Assert.Equal(
                40m,
                Assert
                    .Single(cov.Lines, l => l.PlanIngredientId == lUnitMismatch)
                    .PhysicalBackingShortfallAmount
            );
            Assert.Equal(
                15m,
                Assert
                    .Single(cov.Lines, l => l.PlanIngredientId == lRemapped)
                    .PhysicalBackingShortfallAmount
            );
            Assert.Equal(
                0m,
                Assert
                    .Single(cov.Lines, l => l.PlanIngredientId == lUnpinned)
                    .PhysicalBackingShortfallAmount
            );
        }
    }
}
