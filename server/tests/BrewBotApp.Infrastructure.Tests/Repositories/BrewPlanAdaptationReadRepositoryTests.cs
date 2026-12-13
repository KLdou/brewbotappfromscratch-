using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewPlanAdaptationReadRepositoryTests
{
    private static readonly Guid ownerId = Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly Guid otherOwnerId = Guid.Parse("10000000-0000-0000-0000-000000000002");
    private static readonly Guid recipeId = Guid.Parse("20000000-0000-0000-0000-000000000001");
    private static readonly Guid versionId = Guid.Parse("20000000-0000-0000-0000-000000000002");
    private static readonly Guid policyId = Guid.Parse("30000000-0000-0000-0000-000000000001");
    private static readonly Guid equipmentId = Guid.Parse("40000000-0000-0000-0000-000000000001");
    private static readonly Guid waterProfileId = Guid.Parse(
        "50000000-0000-0000-0000-000000000001"
    );
    private static readonly Guid canonicalHopId = Guid.Parse(
        "60000000-0000-0000-0000-000000000001"
    );
    private static readonly Guid planId = Guid.Parse("70000000-0000-0000-0000-000000000001");
    private static readonly Guid revisionId = Guid.Parse("70000000-0000-0000-0000-000000000002");
    private static readonly Guid planIngredientId = Guid.Parse(
        "70000000-0000-0000-0000-000000000003"
    );
    private static readonly Guid packageId = Guid.Parse("80000000-0000-0000-0000-000000000001");

    [Fact]
    public async Task Boundary_guards_reject_null_uow_empty_ids_null_collections_and_cancellation()
    {
        Assert.Throws<ArgumentNullException>(() => new BrewPlanAdaptationReadRepository(null!));

        var repo = new BrewPlanAdaptationReadRepository(new RepositoryTestUnitOfWork());
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.GetCalculationPolicyAsync(policyId, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.GetSourceRecipeVersionAsync(ownerId, versionId, false, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.GetEquipmentCandidatesAsync(ownerId, [equipmentId], cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.GetWaterProfilesAsync(ownerId, [waterProfileId], cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.GetStockAvailabilityForCanonicalsAsync(ownerId, [canonicalHopId], cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.GetPlanIngredientForSubstitutionAsync(
                ownerId,
                planId,
                planIngredientId,
                null,
                cts.Token
            )
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.GetReplacementPackageAsync(ownerId, packageId, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.GetCanonicalWithLatestReferenceAsync(canonicalHopId, cts.Token)
        );

        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.GetCalculationPolicyAsync(Guid.Empty)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.GetSourceRecipeVersionAsync(Guid.Empty, versionId, false)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.GetSourceRecipeVersionAsync(ownerId, Guid.Empty, false)
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repo.GetEquipmentCandidatesAsync(ownerId, null!)
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repo.GetWaterProfilesAsync(ownerId, null!)
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repo.GetStockAvailabilityForCanonicalsAsync(ownerId, null!)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.GetPlanIngredientForSubstitutionAsync(ownerId, Guid.Empty, planIngredientId, null)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.GetPlanIngredientForSubstitutionAsync(ownerId, planId, Guid.Empty, null)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.GetReplacementPackageAsync(ownerId, Guid.Empty)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.GetCanonicalWithLatestReferenceAsync(Guid.Empty)
        );
    }

    [Fact]
    public async Task Stock_availability_sums_non_archived_packages_and_only_active_reservations_for_owner()
    {
        var now = new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);
        var pkg1 = Guid.NewGuid();
        var pkg2 = Guid.NewGuid();
        var archivedPkg = Guid.NewGuid();
        var foreignPkg = Guid.NewGuid();

        var uow = new RepositoryTestUnitOfWork();
        uow.RegisterTable([
            new InventoryItemRow
            {
                Id = pkg1,
                UserId = ownerId,
                CanonicalIngredientId = canonicalHopId,
                OriginalName = "Magnum A",
                InitialAmount = 200m,
                InitialUnit = "g",
                CurrentAmount = 150m,
                PackageState = "Open",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
            new InventoryItemRow
            {
                Id = pkg2,
                UserId = ownerId,
                CanonicalIngredientId = canonicalHopId,
                OriginalName = "Magnum B",
                InitialAmount = 100m,
                InitialUnit = "g",
                CurrentAmount = 100m,
                PackageState = "Sealed",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
            new InventoryItemRow
            {
                Id = archivedPkg,
                UserId = ownerId,
                CanonicalIngredientId = canonicalHopId,
                OriginalName = "Archived Magnum",
                InitialAmount = 500m,
                InitialUnit = "g",
                CurrentAmount = 500m,
                PackageState = "Sealed",
                CreatedAt = now,
                UpdatedAt = now,
                ArchivedAt = now,
                ConcurrencyVersion = 1L,
            },
            new InventoryItemRow
            {
                Id = foreignPkg,
                UserId = otherOwnerId,
                CanonicalIngredientId = canonicalHopId,
                OriginalName = "Foreign Magnum",
                InitialAmount = 900m,
                InitialUnit = "g",
                CurrentAmount = 900m,
                PackageState = "Sealed",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
        ]);

        uow.RegisterTable([
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                CanonicalIngredientId = canonicalHopId,
                InventoryItemId = null,
                RequiredUnit = "g",
                RequiredAmount = 40m,
                ReservedAmount = 40m,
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
                CanonicalIngredientId = null,
                InventoryItemId = pkg1,
                RequiredUnit = "g",
                RequiredAmount = 25m,
                ReservedAmount = 25m,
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
                CanonicalIngredientId = canonicalHopId,
                RequiredUnit = "g",
                RequiredAmount = 99m,
                ReservedAmount = 99m,
                Status = "Released",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = otherOwnerId,
                BrewPlanId = planId,
                CanonicalIngredientId = canonicalHopId,
                RequiredUnit = "g",
                RequiredAmount = 500m,
                ReservedAmount = 500m,
                Status = "Active",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
        ]);

        var repo = new BrewPlanAdaptationReadRepository(uow);
        Assert.Empty(await repo.GetStockAvailabilityForCanonicalsAsync(ownerId, []));

        var pools = await repo.GetStockAvailabilityForCanonicalsAsync(ownerId, [canonicalHopId]);
        var pool = Assert.Single(pools);
        Assert.Equal(canonicalHopId, pool.CanonicalIngredientId);
        Assert.Equal("g", pool.Unit);
        Assert.Equal(250m, pool.TotalPhysicalAmount);
        Assert.Equal(65m, pool.ReservedAmount);
    }

    [Fact]
    public async Task Equipment_candidates_include_powers_and_only_open_occupancies()
    {
        var now = new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);
        var powerId = Guid.NewGuid();
        var activeSessionId = Guid.NewGuid();
        var endedSessionId = Guid.NewGuid();

        var uow = new RepositoryTestUnitOfWork();
        uow.RegisterTable([
            new EquipmentRow
            {
                Id = equipmentId,
                UserId = ownerId,
                Kind = "Kettle",
                Name = "Brew Kettle 35L",
                OperationalStatus = "Available",
                CapacityMl = 35000m,
                WorkingMinMl = 10000m,
                WorkingRecommendedMl = 25000m,
                WorkingMaxMl = 30000m,
                BoilOffMlPerHour = 3500m,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
                EquipmentPowerItems =
                [
                    new EquipmentPowerRow
                    {
                        Id = powerId,
                        UserId = ownerId,
                        EquipmentId = equipmentId,
                        Watts = 3500,
                        CreatedAt = now,
                        UpdatedAt = now,
                        ConcurrencyVersion = 1L,
                    },
                ],
            },
            new EquipmentRow
            {
                Id = Guid.NewGuid(),
                UserId = otherOwnerId,
                Kind = "Kettle",
                Name = "Other Owner Kettle",
                OperationalStatus = "Available",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
        ]);

        uow.RegisterTable([
            new BrewSessionRow
            {
                Id = activeSessionId,
                UserId = ownerId,
                BrewPlanId = planId,
                Name = null,
                Status = "Started",
                StartedAt = now.AddHours(-1),
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
                PlanRevisionId = revisionId,
            },
            new BrewSessionRow
            {
                Id = endedSessionId,
                UserId = ownerId,
                BrewPlanId = planId,
                Name = "Old Ended Session",
                Status = "Completed",
                StartedAt = now.AddDays(-2),
                CompletedAt = now.AddDays(-1),
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
                PlanRevisionId = revisionId,
            },
        ]);

        uow.RegisterTable([
            new BrewEquipmentUseRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                BrewSessionId = activeSessionId,
                EquipmentId = equipmentId,
                Role = "Boil",
                StartedAt = now.AddHours(-1),
                EndedAt = null,
                CreatedAt = now,
            },
            new BrewEquipmentUseRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                BrewSessionId = endedSessionId,
                EquipmentId = equipmentId,
                Role = "Boil",
                StartedAt = now.AddDays(-2),
                EndedAt = now.AddDays(-1),
                CreatedAt = now,
            },
        ]);

        var repo = new BrewPlanAdaptationReadRepository(uow);
        Assert.Empty(await repo.GetEquipmentCandidatesAsync(ownerId, []));

        var candidates = await repo.GetEquipmentCandidatesAsync(ownerId, [equipmentId]);
        var candidate = Assert.Single(candidates).Value;
        Assert.Equal("Brew Kettle 35L", candidate.Name);
        var power = Assert.Single(candidate.Powers);
        Assert.Equal(powerId, power.PowerId);
        Assert.Equal(3500, power.Watts);
        Assert.Null(power.HeatingCPerSecond);

        var occ = Assert.Single(candidate.ActiveOccupancies);
        Assert.Equal(activeSessionId, occ.BrewSessionId);
        Assert.Null(occ.BrewSessionName);
    }

    [Fact]
    public async Task Substitution_target_resolves_parent_mash_boil_step_duration_and_latest_reference()
    {
        var now = new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);
        var boilStepId = Guid.NewGuid();
        var additionStepId = Guid.NewGuid();
        var latestRefId = Guid.NewGuid();

        var canonical = new CanonicalIngredientRow
        {
            Id = canonicalHopId,
            CanonicalKey = "saaz",
            Kind = "Hop",
            Name = "Saaz",
            Aliases = [],
            IsActive = true,
            DefaultStockMode = "Strict",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1L,
        };

        var uow = new RepositoryTestUnitOfWork();
        uow.RegisterTable([
            new BrewPlanRow
            {
                Id = planId,
                UserId = ownerId,
                SourceRecipeVersionId = versionId,
                SourceRecipeName = "Bohemian Pilsner",
                Name = "Saturday Pils",
                Status = "Draft",
                SchedulePrecision = "Unscheduled",
                CurrentRevisionId = revisionId,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
        ]);
        uow.RegisterTable([
            new BrewPlanRevisionRow
            {
                Id = revisionId,
                UserId = ownerId,
                BrewPlanId = planId,
                SourceRecipeVersionId = versionId,
                RevisionNumber = 1,
                NameSnapshot = "Rev 1",
                TargetVolumeMl = 20000m,
                TargetVolumeBasis = "IntoFermenter",
                TargetOgBrix = 12.5m,
                EfficiencyPercent = 75m,
                OperationId = Guid.NewGuid(),
                CreatedAt = now,
            },
        ]);
        uow.RegisterTable([
            new BrewPlanIngredientRow
            {
                Id = planIngredientId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                SourceRecipeVersionId = versionId,
                CanonicalIngredientId = canonicalHopId,
                CanonicalIngredient = canonical,
                OriginalName = "Saaz Hop",
                Amount = 40m,
                Unit = "g",
                IngredientKind = "Hop",
                AlphaAcidPercent = 3.5m,
                PropertyBasis = "Recipe",
                StockMode = "Tracked",
                Position = 0,
                Stage = "Boil",
                CreatedAt = now,
            },
        ]);
        uow.RegisterTable([
            new BrewPlanStepRow
            {
                Id = boilStepId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                SourceRecipeVersionId = versionId,
                Kind = "Timed",
                Position = 0,
                Name = "60m Boil",
                DurationSeconds = 3600,
                CreatedAt = now,
            },
            new BrewPlanStepRow
            {
                Id = additionStepId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                SourceRecipeVersionId = versionId,
                ParentStepId = boilStepId,
                IngredientId = planIngredientId,
                Kind = "Action",
                Position = 1,
                Name = "Bittering Saaz",
                DurationSeconds = null,
                RelativeOffsetSeconds = 0,
                BrewPlanStep = new BrewPlanStepRow
                {
                    Id = boilStepId,
                    UserId = ownerId,
                    BrewPlanId = planId,
                    PlanRevisionId = revisionId,
                    SourceRecipeVersionId = versionId,
                    Kind = "Timed",
                    Position = 0,
                    Name = "60m Boil",
                    DurationSeconds = 3600,
                    CreatedAt = now,
                },
                CreatedAt = now,
            },
        ]);
        uow.RegisterTable([canonical]);
        uow.RegisterTable([
            new IngredientReferenceRow
            {
                Id = Guid.NewGuid(),
                CanonicalIngredientId = canonicalHopId,
                RevisionNumber = 1,
                SourceDocumentVersionId = Guid.NewGuid(),
                IngredientKind = "Hop",
                Form = "Pellet",
                AlphaAcidPercent = 3.0m,
                EffectiveFrom = now.AddDays(-5),
                CreatedAt = now.AddDays(-5),
            },
            new IngredientReferenceRow
            {
                Id = latestRefId,
                CanonicalIngredientId = canonicalHopId,
                RevisionNumber = 2,
                SourceDocumentVersionId = Guid.NewGuid(),
                IngredientKind = "Hop",
                Form = "Pellet",
                AlphaAcidPercent = 3.8m,
                EffectiveFrom = now,
                CreatedAt = now,
            },
        ]);

        var repo = new BrewPlanAdaptationReadRepository(uow);
        var targetRes = await repo.GetPlanIngredientForSubstitutionAsync(
            ownerId,
            planId,
            planIngredientId,
            revisionId: null
        );
        Assert.True(targetRes.IsSuccess, $"Unexpected error: {targetRes.Error}");
        Assert.Equal(3600, targetRes.Value!.LinkedBoilTimeSeconds);
        Assert.Equal("Saaz", targetRes.Value.Ingredient.CanonicalName);

        var canRef = await repo.GetCanonicalWithLatestReferenceAsync(canonicalHopId);
        Assert.NotNull(canRef);
        Assert.Equal(latestRefId, canRef!.LatestReferenceId);
        Assert.Equal(3.8m, canRef.AlphaAcidPercent);
    }

    [Fact]
    public async Task GetSourceRecipeVersionAsync_water_profiles_and_replacement_package_enforce_state_and_ownership()
    {
        var now = new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);
        var activeVerId = Guid.NewGuid();
        var unacceptedVerId = Guid.NewGuid();
        var archivedRecipeVerId = Guid.NewGuid();
        var foreignVerId = Guid.NewGuid();
        var archivedWaterId = Guid.NewGuid();
        var archivedPkgId = Guid.NewGuid();

        var activeRecipe = new RecipeRow
        {
            Id = recipeId,
            UserId = ownerId,
            Name = "Active Pilsner",
            State = "Saved",
            Visibility = "Private",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1L,
        };
        var archivedRecipe = new RecipeRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            Name = "Archived Pilsner",
            State = "Saved",
            Visibility = "Private",
            CreatedAt = now,
            UpdatedAt = now,
            ArchivedAt = now,
            ConcurrencyVersion = 1L,
        };
        var foreignRecipe = new RecipeRow
        {
            Id = Guid.NewGuid(),
            UserId = otherOwnerId,
            Name = "Foreign Recipe",
            State = "Saved",
            Visibility = "Private",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1L,
        };

        var uow = new RepositoryTestUnitOfWork();
        uow.RegisterTable([
            new RecipeVersionRow
            {
                Id = activeVerId,
                UserId = ownerId,
                RecipeId = activeRecipe.Id,
                RevisionNumber = 1,
                NameSnapshot = "v1",
                SourceKind = "Manual",
                AcceptedAt = now,
                CreatedAt = now,
                Recipe = activeRecipe,
            },
            new RecipeVersionRow
            {
                Id = unacceptedVerId,
                UserId = ownerId,
                RecipeId = activeRecipe.Id,
                RevisionNumber = 2,
                NameSnapshot = "proposed",
                SourceKind = "Manual",
                AcceptedAt = null,
                CreatedAt = now,
                Recipe = activeRecipe,
            },
            new RecipeVersionRow
            {
                Id = archivedRecipeVerId,
                UserId = ownerId,
                RecipeId = archivedRecipe.Id,
                RevisionNumber = 1,
                NameSnapshot = "archived-v1",
                SourceKind = "Manual",
                AcceptedAt = now,
                CreatedAt = now,
                Recipe = archivedRecipe,
            },
            new RecipeVersionRow
            {
                Id = foreignVerId,
                UserId = otherOwnerId,
                RecipeId = foreignRecipe.Id,
                RevisionNumber = 1,
                NameSnapshot = "foreign-v1",
                SourceKind = "Manual",
                AcceptedAt = now,
                CreatedAt = now,
                Recipe = foreignRecipe,
            },
        ]);
        uow.RegisterTable<RecipeIngredientRow>([]);
        uow.RegisterTable<RecipeStepRow>([]);
        uow.RegisterTable([
            new WaterProfileRow
            {
                Id = waterProfileId,
                UserId = ownerId,
                Name = "RO",
                CaPpm = 2m,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
            new WaterProfileRow
            {
                Id = archivedWaterId,
                UserId = ownerId,
                Name = "Old Source",
                ArchivedAt = now,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
            new WaterProfileRow
            {
                Id = Guid.NewGuid(),
                UserId = otherOwnerId,
                Name = "Foreign Water",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
        ]);
        uow.RegisterTable([
            new InventoryItemRow
            {
                Id = packageId,
                UserId = ownerId,
                OriginalName = "Owned Magnum",
                InitialAmount = 100m,
                InitialUnit = "g",
                CurrentAmount = 80m,
                PackageState = "Open",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
            new InventoryItemRow
            {
                Id = archivedPkgId,
                UserId = ownerId,
                OriginalName = "Archived Magnum",
                InitialAmount = 100m,
                InitialUnit = "g",
                CurrentAmount = 50m,
                PackageState = "Sealed",
                ArchivedAt = now,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
            new InventoryItemRow
            {
                Id = Guid.NewGuid(),
                UserId = otherOwnerId,
                OriginalName = "Foreign Magnum",
                InitialAmount = 100m,
                InitialUnit = "g",
                CurrentAmount = 90m,
                PackageState = "Sealed",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
        ]);
        uow.RegisterTable([
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                InventoryItemId = packageId,
                RequiredUnit = "g",
                RequiredAmount = 15m,
                ReservedAmount = 15m,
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
                InventoryItemId = packageId,
                RequiredUnit = "g",
                RequiredAmount = 30m,
                ReservedAmount = 30m,
                Status = "Released",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
        ]);

        var repo = new BrewPlanAdaptationReadRepository(uow);

        var okVer = await repo.GetSourceRecipeVersionAsync(ownerId, activeVerId, false);
        Assert.True(okVer.IsSuccess);
        Assert.False(okVer.Value!.IsRecipeArchived);

        var unacceptedVer = await repo.GetSourceRecipeVersionAsync(ownerId, unacceptedVerId, true);
        Assert.False(unacceptedVer.IsSuccess);

        var archivedHidden = await repo.GetSourceRecipeVersionAsync(
            ownerId,
            archivedRecipeVerId,
            false
        );
        Assert.False(archivedHidden.IsSuccess);

        var archivedAllowed = await repo.GetSourceRecipeVersionAsync(
            ownerId,
            archivedRecipeVerId,
            true
        );
        Assert.True(archivedAllowed.IsSuccess);
        Assert.True(archivedAllowed.Value!.IsRecipeArchived);

        var foreignVer = await repo.GetSourceRecipeVersionAsync(ownerId, foreignVerId, true);
        Assert.False(foreignVer.IsSuccess);

        var waters = await repo.GetWaterProfilesAsync(ownerId, [waterProfileId, archivedWaterId]);
        Assert.Equal(2, waters.Count);
        Assert.False(waters[waterProfileId].IsArchived);
        Assert.True(waters[archivedWaterId].IsArchived);

        var pkg = await repo.GetReplacementPackageAsync(ownerId, packageId);
        Assert.NotNull(pkg);
        Assert.True(pkg!.IsOpened);
        Assert.Equal(80m, pkg.CurrentAmount);
        Assert.Equal(15m, pkg.ReservedByOtherPlansAmount);

        Assert.Null(await repo.GetReplacementPackageAsync(ownerId, archivedPkgId));
        Assert.Null(await repo.GetReplacementPackageAsync(otherOwnerId, packageId));
    }

    [Fact]
    public async Task GetReplacementPackageAsync_accounts_for_unit_and_canonical_pool_reservations_without_sibling_over_reserve_leak()
    {
        var now = new DateTimeOffset(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);
        var ownerId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        var canonicalSoloId = Guid.NewGuid();
        var canonicalSharedId = Guid.NewGuid();
        var canonicalOverId = Guid.NewGuid();

        var soloPkgId = Guid.NewGuid();
        var sharedPkgId = Guid.NewGuid();
        var sharedSiblingPkgId = Guid.NewGuid();
        var overProtectedPkgId = Guid.NewGuid();
        var overSiblingPkgId = Guid.NewGuid();

        var uow = new RepositoryTestUnitOfWork();
        uow.RegisterTable([
            new InventoryItemRow
            {
                Id = soloPkgId,
                UserId = ownerId,
                CanonicalIngredientId = canonicalSoloId,
                OriginalName = "Solo Unbound",
                InitialAmount = 100m,
                InitialUnit = "g",
                CurrentAmount = 100m,
                PackageState = "Sealed",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
            new InventoryItemRow
            {
                Id = sharedPkgId,
                UserId = ownerId,
                CanonicalIngredientId = canonicalSharedId,
                OriginalName = "Shared Target",
                InitialAmount = 100m,
                InitialUnit = "g",
                CurrentAmount = 100m,
                PackageState = "Sealed",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
            new InventoryItemRow
            {
                Id = sharedSiblingPkgId,
                UserId = ownerId,
                CanonicalIngredientId = canonicalSharedId,
                OriginalName = "Shared Sibling",
                InitialAmount = 100m,
                InitialUnit = "g",
                CurrentAmount = 100m,
                PackageState = "Sealed",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
            new InventoryItemRow
            {
                Id = overProtectedPkgId,
                UserId = ownerId,
                CanonicalIngredientId = canonicalOverId,
                OriginalName = "Over-Reserved Protected Sibling",
                InitialAmount = 100m,
                InitialUnit = "g",
                CurrentAmount = 100m,
                PackageState = "Sealed",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
            new InventoryItemRow
            {
                Id = overSiblingPkgId,
                UserId = ownerId,
                CanonicalIngredientId = canonicalOverId,
                OriginalName = "Over-Reserved Sibling",
                InitialAmount = 100m,
                InitialUnit = "g",
                CurrentAmount = 50m,
                PackageState = "Open",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
        ]);
        uow.RegisterTable([
            // Unbound canonical reserve 40g + mismatched ml reserve 25ml on solo canonical
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                CanonicalIngredientId = canonicalSoloId,
                RequiredUnit = "g",
                RequiredAmount = 40m,
                ReservedAmount = 40m,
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
                CanonicalIngredientId = canonicalSoloId,
                InventoryItemId = soloPkgId,
                RequiredUnit = "ml",
                RequiredAmount = 25m,
                ReservedAmount = 25m,
                Status = "Active",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
            // Unbound 40g on shared canonical (total 200g -> sibling absorbs unbound, pkg has 100g free -> reserved = 0g)
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                CanonicalIngredientId = canonicalSharedId,
                RequiredUnit = "g",
                RequiredAmount = 40m,
                ReservedAmount = 40m,
                Status = "Active",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
            // Over-reserved 100g pinned on 50g sibling -> must not leak onto overProtectedPkgId
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                CanonicalIngredientId = canonicalOverId,
                InventoryItemId = overSiblingPkgId,
                RequiredUnit = "g",
                RequiredAmount = 100m,
                ReservedAmount = 100m,
                Status = "Active",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
        ]);

        var repo = new BrewPlanAdaptationReadRepository(uow);

        var solo = await repo.GetReplacementPackageAsync(ownerId, soloPkgId);
        Assert.NotNull(solo);
        Assert.Equal(40m, solo!.ReservedByOtherPlansAmount);

        var shared = await repo.GetReplacementPackageAsync(ownerId, sharedPkgId);
        Assert.NotNull(shared);
        Assert.Equal(0m, shared!.ReservedByOtherPlansAmount);

        var protectedPkg = await repo.GetReplacementPackageAsync(ownerId, overProtectedPkgId);
        Assert.NotNull(protectedPkg);
        Assert.Equal(0m, protectedPkg!.ReservedByOtherPlansAmount);
    }

    [Fact]
    public void EfCore_npgsql_translates_all_adaptation_and_substitution_queries()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=unused;Password=synthetic")
            .Options;
        using var dbContext = new BrewBotDbContext(options);

        Assert.Contains(
            "recipe_version",
            BrewPlanAdaptationReadRepository
                .BuildSourceVersionQueryable(
                    dbContext.Set<RecipeVersionRow>(),
                    ownerId,
                    versionId,
                    includeArchivedRecipe: false
                )
                .ToQueryString(),
            StringComparison.Ordinal
        );

        Assert.Contains(
            "recipe_ingredient",
            BrewPlanAdaptationReadRepository
                .BuildSourceIngredientsQueryable(
                    dbContext.Set<RecipeIngredientRow>(),
                    ownerId,
                    versionId
                )
                .ToQueryString(),
            StringComparison.Ordinal
        );

        Assert.Contains(
            "recipe_step",
            BrewPlanAdaptationReadRepository
                .BuildSourceStepsQueryable(dbContext.Set<RecipeStepRow>(), ownerId, versionId)
                .ToQueryString(),
            StringComparison.Ordinal
        );

        Assert.Contains(
            "calculation_policy",
            BrewPlanAdaptationReadRepository
                .BuildCalculationPolicyQueryable(dbContext.Set<CalculationPolicyRow>(), policyId)
                .ToQueryString(),
            StringComparison.Ordinal
        );

        Assert.Contains(
            "equipment",
            BrewPlanAdaptationReadRepository
                .BuildEquipmentCandidatesQueryable(
                    dbContext.Set<EquipmentRow>(),
                    ownerId,
                    [equipmentId]
                )
                .ToQueryString(),
            StringComparison.Ordinal
        );

        Assert.Contains(
            "brew_equipment_use",
            BrewPlanAdaptationReadRepository
                .BuildOpenEquipmentOccupanciesQueryable(
                    dbContext.Set<BrewEquipmentUseRow>(),
                    dbContext.Set<BrewSessionRow>(),
                    ownerId,
                    [equipmentId]
                )
                .ToQueryString(),
            StringComparison.Ordinal
        );

        Assert.Contains(
            "water_profile",
            BrewPlanAdaptationReadRepository
                .BuildWaterProfilesQueryable(
                    dbContext.Set<WaterProfileRow>(),
                    ownerId,
                    [waterProfileId]
                )
                .ToQueryString(),
            StringComparison.Ordinal
        );

        Assert.Contains(
            "inventory_item",
            BrewPlanAdaptationReadRepository
                .BuildCanonicalPackagesQueryable(
                    dbContext.Set<InventoryItemRow>(),
                    ownerId,
                    [canonicalHopId]
                )
                .ToQueryString(),
            StringComparison.Ordinal
        );

        Assert.Contains(
            "inventory_reservation",
            BrewPlanAdaptationReadRepository
                .BuildActiveReservationsForCanonicalsQueryable(
                    dbContext.Set<InventoryReservationRow>(),
                    ownerId,
                    [canonicalHopId],
                    [packageId]
                )
                .ToQueryString(),
            StringComparison.Ordinal
        );

        Assert.Contains(
            "brew_plan",
            BrewPlanAdaptationReadRepository
                .BuildPlanHeaderQueryable(dbContext.Set<BrewPlanRow>(), ownerId, planId)
                .ToQueryString(),
            StringComparison.Ordinal
        );

        Assert.Contains(
            "brew_plan_ingredient",
            BrewPlanAdaptationReadRepository
                .BuildPlanIngredientTargetQueryable(
                    dbContext.Set<BrewPlanIngredientRow>(),
                    dbContext.Set<BrewPlanRevisionRow>(),
                    ownerId,
                    planId,
                    revisionId,
                    planIngredientId
                )
                .ToQueryString(),
            StringComparison.Ordinal
        );

        Assert.Contains(
            "brew_plan_step",
            BrewPlanAdaptationReadRepository
                .BuildPlanStepBoilTimingQueryable(
                    dbContext.Set<BrewPlanStepRow>(),
                    ownerId,
                    planId,
                    revisionId,
                    planIngredientId
                )
                .ToQueryString(),
            StringComparison.Ordinal
        );

        Assert.Contains(
            "inventory_item",
            BrewPlanAdaptationReadRepository
                .BuildReplacementPackageQueryable(
                    dbContext.Set<InventoryItemRow>(),
                    ownerId,
                    packageId
                )
                .ToQueryString(),
            StringComparison.Ordinal
        );

        Assert.Contains(
            "inventory_reservation",
            BrewPlanAdaptationReadRepository
                .BuildPackageReservedAmountQueryable(
                    dbContext.Set<InventoryReservationRow>(),
                    ownerId,
                    packageId,
                    "g"
                )
                .ToQueryString(),
            StringComparison.Ordinal
        );

        Assert.Contains(
            "inventory_item",
            BrewPlanAdaptationReadRepository
                .BuildCanonicalPackagesQueryable(
                    dbContext.Set<InventoryItemRow>(),
                    ownerId,
                    [canonicalHopId]
                )
                .Where(p => p.Unit == "g")
                .ToQueryString(),
            StringComparison.Ordinal
        );

        Assert.Contains(
            "inventory_reservation",
            BrewPlanAdaptationReadRepository
                .BuildActiveReservationsForCanonicalsQueryable(
                    dbContext.Set<InventoryReservationRow>(),
                    ownerId,
                    [canonicalHopId],
                    [packageId]
                )
                .Where(r => r.RequiredUnit == "g")
                .ToQueryString(),
            StringComparison.Ordinal
        );

        Assert.Contains(
            "canonical_ingredient",
            BrewPlanAdaptationReadRepository
                .BuildCanonicalQueryable(dbContext.Set<CanonicalIngredientRow>(), canonicalHopId)
                .ToQueryString(),
            StringComparison.Ordinal
        );

        Assert.Contains(
            "ingredient_reference",
            BrewPlanAdaptationReadRepository
                .BuildLatestReferenceQueryable(
                    dbContext.Set<IngredientReferenceRow>(),
                    canonicalHopId
                )
                .ToQueryString(),
            StringComparison.Ordinal
        );
    }
}
