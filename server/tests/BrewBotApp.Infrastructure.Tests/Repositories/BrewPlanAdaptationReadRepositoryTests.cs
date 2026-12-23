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
            repo.GetReplacementPackageAsync(ownerId, packageId, cancellationToken: cts.Token)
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
    public async Task GetReplacementPackageAsync_accounts_for_unit_and_canonical_pool_reservations_under_unified_pool_rule()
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
            // Over-reserved 100g pinned on 50g sibling -> under unified canonical pool rule (2026-12-23),
            // pool free = max(0, 150 - 100) = 50g, so overProtectedPkgId has 50g reserved impact.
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
        // Per user decision (2026-12-23), unified canonical pool rule replaces sibling deficit isolation:
        // 50g in sibling A with 100g pinned + 100g in B => pool free = max(0, 150 - 100) = 50g,
        // so package B has 50g reserved impact from other plans.
        Assert.Equal(50m, protectedPkg!.ReservedByOtherPlansAmount);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Substitution_never_counts_own_reservations_as_other_plans_and_releases_only_target_line(
        bool mappedPackage
    )
    {
        var now = new DateTimeOffset(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);
        var ownerId = Guid.NewGuid();
        var otherOwnerId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        var draftPlanId = Guid.NewGuid();
        var otherPlanId = Guid.NewGuid();
        var revisionId = Guid.NewGuid();
        var draftRevisionId = Guid.NewGuid();
        var targetLineId = Guid.NewGuid();
        var otherLineInSamePlanId = Guid.NewGuid();
        var draftLineId = Guid.NewGuid();
        var canonicalId = Guid.NewGuid();
        var pkgId = Guid.NewGuid();
        var recipeVersionId = Guid.NewGuid();

        var uow = new RepositoryTestUnitOfWork();
        uow.RegisterTable([
            new BrewPlanRow
            {
                Id = planId,
                UserId = ownerId,
                Name = "Planned Plan",
                Status = "Planned",
                SourceRecipeVersionId = recipeVersionId,
                CurrentRevisionId = revisionId,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
            new BrewPlanRow
            {
                Id = draftPlanId,
                UserId = ownerId,
                Name = "Draft Plan",
                Status = "Draft",
                SourceRecipeVersionId = recipeVersionId,
                CurrentRevisionId = draftRevisionId,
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
                RevisionNumber = 1,
                TargetVolumeMl = 20000m,
                TargetVolumeBasis = "IntoFermenter",
                CreatedAt = now,
            },
            new BrewPlanRevisionRow
            {
                Id = draftRevisionId,
                UserId = ownerId,
                BrewPlanId = draftPlanId,
                RevisionNumber = 1,
                TargetVolumeMl = 20000m,
                TargetVolumeBasis = "IntoFermenter",
                CreatedAt = now,
            },
        ]);
        uow.RegisterTable([
            new BrewPlanIngredientRow
            {
                Id = targetLineId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                SourceRecipeVersionId = recipeVersionId,
                CanonicalIngredientId = mappedPackage ? canonicalId : null,
                UnmappedPackageId = mappedPackage ? null : pkgId,
                IngredientKind = "Hop",
                OriginalName = "Cascade",
                Amount = 60m,
                Unit = "g",
                Position = 0,
                Stage = "Boil",
                PropertyBasis = "Package",
                StockMode = "Tracked",
                AlphaAcidPercent = 6.0m,
                CreatedAt = now,
            },
            new BrewPlanIngredientRow
            {
                Id = draftLineId,
                UserId = ownerId,
                BrewPlanId = draftPlanId,
                PlanRevisionId = draftRevisionId,
                SourceRecipeVersionId = recipeVersionId,
                CanonicalIngredientId = mappedPackage ? canonicalId : null,
                UnmappedPackageId = mappedPackage ? null : pkgId,
                IngredientKind = "Hop",
                OriginalName = "Cascade",
                Amount = 60m,
                Unit = "g",
                Position = 0,
                Stage = "Boil",
                PropertyBasis = "Package",
                StockMode = "Tracked",
                AlphaAcidPercent = 6.0m,
                CreatedAt = now,
            },
        ]);
        uow.RegisterTable([
            new InventoryItemRow
            {
                Id = pkgId,
                UserId = ownerId,
                CanonicalIngredientId = mappedPackage ? canonicalId : null,
                OriginalName = "Cascade 100g",
                IngredientKind = "Hop",
                InitialAmount = 100m,
                InitialUnit = "g",
                CurrentAmount = 100m,
                PackageState = "Open",
                AlphaAcidPercent = 6.0m,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
        ]);

        var reservations = new List<InventoryReservationRow>
        {
            // 1. Own target line reservation: 60g (pinned with both IDs when mapped)
            new()
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                PlanIngredientId = targetLineId,
                InventoryItemId = pkgId,
                CanonicalIngredientId = mappedPackage ? canonicalId : null,
                RequiredAmount = 60m,
                ReservedAmount = 60m,
                RequiredUnit = "g",
                Status = "Active",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
            // Noise: foreign owner & wrong unit -> must be ignored
            new()
            {
                Id = Guid.NewGuid(),
                UserId = otherOwnerId,
                BrewPlanId = otherPlanId,
                PlanRevisionId = Guid.NewGuid(),
                PlanIngredientId = Guid.NewGuid(),
                InventoryItemId = pkgId,
                CanonicalIngredientId = mappedPackage ? canonicalId : null,
                RequiredAmount = 99m,
                ReservedAmount = 99m,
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
                BrewPlanId = otherPlanId,
                PlanRevisionId = Guid.NewGuid(),
                PlanIngredientId = Guid.NewGuid(),
                InventoryItemId = pkgId,
                CanonicalIngredientId = mappedPackage ? canonicalId : null,
                RequiredAmount = 50m,
                ReservedAmount = 50m,
                RequiredUnit = "ml",
                Status = "Active",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
        };
        uow.RegisterTable(reservations);

        var repo = new BrewPlanAdaptationReadRepository(uow);
        var queries = new BrewBotApp.Application.BrewPlans.Queries.BrewPlanAdaptationQueries(
            repo,
            new StubBeerStyleReadRepository(),
            new BrewBotApp.BrewingCalculations.Recipes.BrewRecipeAndBatchCalculator(),
            new BrewBotApp.BrewingCalculations.Volumes.BrewVolumeAndEquipmentCalculator(),
            new BrewBotApp.Application.Common.Identity.QueryAccessService(
                new FixedActorContext(ownerId)
            ),
            TimeProvider.System
        );

        // Scenario 1: 100g & own target line 60g => ReservedByOtherPlans=0, Free=100
        var r1 = await queries.CalculateIngredientSubstitutionAsync(
            new BrewBotApp.Application.BrewPlans.Models.Queries.BrewPlanSubstitutionQuery(
                planId,
                targetLineId,
                ReplacementPackageId: pkgId
            )
        );
        Assert.True(r1.IsSuccess, $"Unexpected error: {r1.Error}");
        Assert.Equal(0m, r1.Value!.PackageAvailability!.ReservedByOtherPlansAmount);
        Assert.Equal(100m, r1.Value.PackageAvailability.FreeAmount);

        // Scenario 2: + other plan 15g (pinned with packageId only, null canonicalId) => 15 / 85
        reservations.Add(
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = otherPlanId,
                PlanRevisionId = Guid.NewGuid(),
                PlanIngredientId = Guid.NewGuid(),
                InventoryItemId = pkgId,
                CanonicalIngredientId = null,
                RequiredAmount = 15m,
                ReservedAmount = 15m,
                RequiredUnit = "g",
                Status = "Active",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            }
        );
        uow.RegisterTable(reservations);
        var r2 = await queries.CalculateIngredientSubstitutionAsync(
            new BrewBotApp.Application.BrewPlans.Models.Queries.BrewPlanSubstitutionQuery(
                planId,
                targetLineId,
                ReplacementPackageId: pkgId
            )
        );
        Assert.True(r2.IsSuccess);
        Assert.Equal(15m, r2.Value!.PackageAvailability!.ReservedByOtherPlansAmount);
        Assert.Equal(85m, r2.Value.PackageAvailability.FreeAmount);

        // Scenario 3: + own OTHER line 20g in the SAME plan => ReservedByOtherPlans=15, Free=65
        reservations.Add(
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                PlanIngredientId = otherLineInSamePlanId,
                InventoryItemId = pkgId,
                CanonicalIngredientId = mappedPackage ? canonicalId : null,
                RequiredAmount = 20m,
                ReservedAmount = 20m,
                RequiredUnit = "g",
                Status = "Active",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            }
        );
        uow.RegisterTable(reservations);
        var r3 = await queries.CalculateIngredientSubstitutionAsync(
            new BrewBotApp.Application.BrewPlans.Models.Queries.BrewPlanSubstitutionQuery(
                planId,
                targetLineId,
                ReplacementPackageId: pkgId
            )
        );
        Assert.True(r3.IsSuccess);
        Assert.Equal(15m, r3.Value!.PackageAvailability!.ReservedByOtherPlansAmount);
        Assert.Equal(65m, r3.Value.PackageAvailability.FreeAmount);

        // Scenario 4: Draft plan (no own reservations) sees other plans' 60g => 60 / 40
        uow.RegisterTable([
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = otherPlanId,
                PlanRevisionId = Guid.NewGuid(),
                PlanIngredientId = Guid.NewGuid(),
                InventoryItemId = mappedPackage ? null : pkgId,
                CanonicalIngredientId = mappedPackage ? canonicalId : null,
                RequiredAmount = 60m,
                ReservedAmount = 60m,
                RequiredUnit = "g",
                Status = "Active",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
        ]);
        var r4 = await queries.CalculateIngredientSubstitutionAsync(
            new BrewBotApp.Application.BrewPlans.Models.Queries.BrewPlanSubstitutionQuery(
                draftPlanId,
                draftLineId,
                ReplacementPackageId: pkgId
            )
        );
        Assert.True(r4.IsSuccess);
        Assert.Equal(60m, r4.Value!.PackageAvailability!.ReservedByOtherPlansAmount);
        Assert.Equal(40m, r4.Value.PackageAvailability.FreeAmount);

        // Foreign owner targeting ownerId's plan -> NotFound("BrewPlanId")
        var foreignQueries = new BrewBotApp.Application.BrewPlans.Queries.BrewPlanAdaptationQueries(
            repo,
            new StubBeerStyleReadRepository(),
            new BrewBotApp.BrewingCalculations.Recipes.BrewRecipeAndBatchCalculator(),
            new BrewBotApp.BrewingCalculations.Volumes.BrewVolumeAndEquipmentCalculator(),
            new BrewBotApp.Application.Common.Identity.QueryAccessService(
                new FixedActorContext(otherOwnerId)
            ),
            TimeProvider.System
        );
        var foreignRes = await foreignQueries.CalculateIngredientSubstitutionAsync(
            new BrewBotApp.Application.BrewPlans.Models.Queries.BrewPlanSubstitutionQuery(
                planId,
                targetLineId,
                ReplacementPackageId: pkgId
            )
        );
        Assert.False(foreignRes.IsSuccess);
        Assert.Equal(
            BrewBotApp.Application.Common.Queries.QueryFailureKind.NotFound,
            foreignRes.Error!.Kind
        );
    }

    [Fact]
    public async Task PreviewAdaptationAsync_with_real_repository_allocates_two_40g_lines_sequentially_and_excludes_archived_pinned_reservations()
    {
        var now = new DateTimeOffset(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);
        var ownerId = Guid.NewGuid();
        var recipeId = Guid.NewGuid();
        var recipeVersionId = Guid.NewGuid();
        var canonicalId = Guid.NewGuid();
        var pkgA = Guid.NewGuid();
        var pkgB = Guid.NewGuid();
        var archivedPkgC = Guid.NewGuid();
        var otherPlanId = Guid.NewGuid();

        var uow = new RepositoryTestUnitOfWork();
        var canonical = new CanonicalIngredientRow
        {
            Id = canonicalId,
            CanonicalKey = "hop.cascade.adaptation",
            Kind = "Hop",
            Name = "Cascade",
            Aliases = [],
            IsActive = true,
            DefaultStockMode = "Tracked",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1L,
        };
        var recipe = new RecipeRow
        {
            Id = recipeId,
            UserId = ownerId,
            Name = "Cascade Pale Ale",
            CurrentVersionId = recipeVersionId,
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1L,
        };
        uow.RegisterTable([canonical]);
        uow.RegisterTable([recipe]);
        uow.RegisterTable([
            new RecipeVersionRow
            {
                Id = recipeVersionId,
                UserId = ownerId,
                RecipeId = recipeId,
                Recipe = recipe,
                RevisionNumber = 1,
                NameSnapshot = "Cascade Pale Ale v1",
                TargetVolumeMl = 20000m,
                TargetVolumeBasis = "IntoFermenter",
                EfficiencyPercent = 75m,
                EfficiencyBasis = "IntoFermenter",
                AcceptedAt = now,
                CreatedAt = now,
            },
        ]);
        uow.RegisterTable([
            new RecipeIngredientRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                RecipeVersionId = recipeVersionId,
                CanonicalIngredientId = canonicalId,
                CanonicalIngredient = canonical,
                IngredientKind = "Hop",
                OriginalName = "Cascade Boil",
                Amount = 40m,
                Unit = "g",
                Position = 0,
                Stage = "Boil",
                AlphaAcidPercent = 6.0m,
                Form = "Pellet",
                CreatedAt = now,
            },
            new RecipeIngredientRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                RecipeVersionId = recipeVersionId,
                CanonicalIngredientId = canonicalId,
                CanonicalIngredient = canonical,
                IngredientKind = "Hop",
                OriginalName = "Cascade Dry Hop",
                Amount = 40m,
                Unit = "g",
                Position = 1,
                Stage = "Fermentation",
                AlphaAcidPercent = 6.0m,
                Form = "Pellet",
                CreatedAt = now,
            },
        ]);
        uow.RegisterTable<RecipeStepRow>([]);
        uow.RegisterTable([
            new InventoryItemRow
            {
                Id = pkgA,
                UserId = ownerId,
                CanonicalIngredientId = canonicalId,
                OriginalName = "Cascade A",
                InitialAmount = 100m,
                InitialUnit = "g",
                CurrentAmount = 50m,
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
                InitialUnit = "g",
                CurrentAmount = 100m,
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
                InitialUnit = "g",
                CurrentAmount = 0m,
                PackageState = "Empty",
                ArchivedAt = now,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
        ]);

        var reservations = new List<InventoryReservationRow>
        {
            // 100g active pinned reservation on A (50g physical)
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
            // 75g active pinned reservation on ARCHIVED package C with BOTH IDs set -> must be excluded from pool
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
        };
        uow.RegisterTable(reservations);

        var repo = new BrewPlanAdaptationReadRepository(uow);
        var queries = new BrewBotApp.Application.BrewPlans.Queries.BrewPlanAdaptationQueries(
            repo,
            new StubBeerStyleReadRepository(),
            new BrewBotApp.BrewingCalculations.Recipes.BrewRecipeAndBatchCalculator(),
            new BrewBotApp.BrewingCalculations.Volumes.BrewVolumeAndEquipmentCalculator(),
            new BrewBotApp.Application.Common.Identity.QueryAccessService(
                new FixedActorContext(ownerId)
            ),
            TimeProvider.System
        );

        // Example 1: 50g in A (100g pinned) + 100g in B = 150g total, 100g reserved (archived 75g ignored) => 50g free.
        // Two 40g lines => 40/10 covered, 0/30 shortfall.
        var pools1 = await repo.GetStockAvailabilityForCanonicalsAsync(ownerId, [canonicalId]);
        var pool1 = Assert.Single(pools1);
        Assert.Equal(150m, pool1.TotalPhysicalAmount);
        Assert.Equal(100m, pool1.ReservedAmount);

        var preview1 = await queries.PreviewAdaptationAsync(
            new BrewBotApp.Application.BrewPlans.Models.Queries.BrewPlanAdaptationPreviewQuery(
                recipeVersionId
            )
        );
        Assert.True(preview1.IsSuccess, $"Unexpected error: {preview1.Error}");
        Assert.Equal(2, preview1.Value!.Availability.Count);
        Assert.Equal(50m, preview1.Value.Availability[0].FreeAmount);
        Assert.Equal(0m, preview1.Value.Availability[0].ShortfallAmount);
        Assert.Equal("Sufficient", preview1.Value.Availability[0].AvailabilityStatus);
        Assert.Equal(10m, preview1.Value.Availability[1].FreeAmount);
        Assert.Equal(30m, preview1.Value.Availability[1].ShortfallAmount);
        Assert.Equal("Shortfall", preview1.Value.Availability[1].AvailabilityStatus);

        // Example 2: +30g unbound reservation => 130g reserved, 20g free.
        // Two 40g lines => 20/0 covered, 20/40 shortfall.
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

        var pools2 = await repo.GetStockAvailabilityForCanonicalsAsync(ownerId, [canonicalId]);
        var pool2 = Assert.Single(pools2);
        Assert.Equal(150m, pool2.TotalPhysicalAmount);
        Assert.Equal(130m, pool2.ReservedAmount);

        var preview2 = await queries.PreviewAdaptationAsync(
            new BrewBotApp.Application.BrewPlans.Models.Queries.BrewPlanAdaptationPreviewQuery(
                recipeVersionId
            )
        );
        Assert.True(preview2.IsSuccess, $"Unexpected error: {preview2.Error}");
        Assert.Equal(20m, preview2.Value!.Availability[0].FreeAmount);
        Assert.Equal(20m, preview2.Value.Availability[0].ShortfallAmount);
        Assert.Equal("Shortfall", preview2.Value.Availability[0].AvailabilityStatus);
        Assert.Equal(0m, preview2.Value.Availability[1].FreeAmount);
        Assert.Equal(40m, preview2.Value.Availability[1].ShortfallAmount);
        Assert.Equal("Shortfall", preview2.Value.Availability[1].AvailabilityStatus);
    }

    [Fact]
    public async Task GetStockAvailabilityForCanonicalsAsync_ignores_pinned_reservation_with_mismatched_package_unit()
    {
        var now = new DateTimeOffset(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);
        var ownerId = Guid.NewGuid();
        var canonicalId = Guid.NewGuid();
        var pkgAGrams = Guid.NewGuid();
        var pkgBMl = Guid.NewGuid();
        var otherPlanId = Guid.NewGuid();

        var uow = new RepositoryTestUnitOfWork();
        uow.RegisterTable([
            new InventoryItemRow
            {
                Id = pkgAGrams,
                UserId = ownerId,
                CanonicalIngredientId = canonicalId,
                OriginalName = "Extract Grams",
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
                Id = pkgBMl,
                UserId = ownerId,
                CanonicalIngredientId = canonicalId,
                OriginalName = "Extract Ml",
                InitialAmount = 100m,
                InitialUnit = "ml",
                CurrentAmount = 100m,
                PackageState = "Sealed",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
        ]);
        uow.RegisterTable([
            // Mismatched unit: 60g pinned to ml package B -> must NOT reduce gram pool A
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = otherPlanId,
                PlanRevisionId = Guid.NewGuid(),
                PlanIngredientId = Guid.NewGuid(),
                InventoryItemId = pkgBMl,
                CanonicalIngredientId = canonicalId,
                RequiredAmount = 60m,
                ReservedAmount = 60m,
                RequiredUnit = "g",
                Status = "Active",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
            // Matching unit: 25ml pinned to ml package B -> counted ONLY in ml pool
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = otherPlanId,
                PlanRevisionId = Guid.NewGuid(),
                PlanIngredientId = Guid.NewGuid(),
                InventoryItemId = pkgBMl,
                CanonicalIngredientId = canonicalId,
                RequiredAmount = 25m,
                ReservedAmount = 25m,
                RequiredUnit = "ml",
                Status = "Active",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
        ]);

        var repo = new BrewPlanAdaptationReadRepository(uow);
        var pools = await repo.GetStockAvailabilityForCanonicalsAsync(ownerId, [canonicalId]);

        var gramPool = Assert.Single(pools, p => p.Unit == "g");
        Assert.Equal(100m, gramPool.TotalPhysicalAmount);
        Assert.Equal(0m, gramPool.ReservedAmount);

        var mlPool = Assert.Single(pools, p => p.Unit == "ml");
        Assert.Equal(100m, mlPool.TotalPhysicalAmount);
        Assert.Equal(25m, mlPool.ReservedAmount);
    }

    [Fact]
    public async Task Substitution_releases_unbound_target_line_reservation_without_counting_own_plan_as_other_plans()
    {
        var now = new DateTimeOffset(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);
        var ownerId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        var otherPlanId = Guid.NewGuid();
        var revisionId = Guid.NewGuid();
        var targetLineId = Guid.NewGuid();
        var otherLineInSamePlanId = Guid.NewGuid();
        var canonicalId = Guid.NewGuid();
        var pkgId = Guid.NewGuid();
        var recipeVersionId = Guid.NewGuid();

        var uow = new RepositoryTestUnitOfWork();
        uow.RegisterTable([
            new BrewPlanRow
            {
                Id = planId,
                UserId = ownerId,
                Name = "Planned Plan",
                Status = "Planned",
                SourceRecipeVersionId = recipeVersionId,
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
                RevisionNumber = 1,
                TargetVolumeMl = 20000m,
                TargetVolumeBasis = "IntoFermenter",
                CreatedAt = now,
            },
        ]);
        uow.RegisterTable([
            new BrewPlanIngredientRow
            {
                Id = targetLineId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                SourceRecipeVersionId = recipeVersionId,
                CanonicalIngredientId = canonicalId,
                IngredientKind = "Hop",
                OriginalName = "Cascade",
                Amount = 60m,
                Unit = "g",
                Position = 0,
                Stage = "Boil",
                PropertyBasis = "Package",
                StockMode = "Tracked",
                AlphaAcidPercent = 6.0m,
                CreatedAt = now,
            },
        ]);
        uow.RegisterTable([
            new InventoryItemRow
            {
                Id = pkgId,
                UserId = ownerId,
                CanonicalIngredientId = canonicalId,
                OriginalName = "Cascade 100g",
                IngredientKind = "Hop",
                InitialAmount = 100m,
                InitialUnit = "g",
                CurrentAmount = 100m,
                PackageState = "Open",
                AlphaAcidPercent = 6.0m,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
        ]);

        var reservations = new List<InventoryReservationRow>
        {
            // Target line holds an UNBOUND 60g reservation
            new()
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                PlanIngredientId = targetLineId,
                InventoryItemId = null,
                CanonicalIngredientId = canonicalId,
                RequiredAmount = 60m,
                ReservedAmount = 60m,
                RequiredUnit = "g",
                Status = "Active",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
        };
        uow.RegisterTable(reservations);

        var repo = new BrewPlanAdaptationReadRepository(uow);
        var queries = new BrewBotApp.Application.BrewPlans.Queries.BrewPlanAdaptationQueries(
            repo,
            new StubBeerStyleReadRepository(),
            new BrewBotApp.BrewingCalculations.Recipes.BrewRecipeAndBatchCalculator(),
            new BrewBotApp.BrewingCalculations.Volumes.BrewVolumeAndEquipmentCalculator(),
            new BrewBotApp.Application.Common.Identity.QueryAccessService(
                new FixedActorContext(ownerId)
            ),
            TimeProvider.System
        );

        var r1 = await queries.CalculateIngredientSubstitutionAsync(
            new BrewBotApp.Application.BrewPlans.Models.Queries.BrewPlanSubstitutionQuery(
                planId,
                targetLineId,
                ReplacementPackageId: pkgId
            )
        );
        Assert.True(r1.IsSuccess);
        Assert.Equal(0m, r1.Value!.PackageAvailability!.ReservedByOtherPlansAmount);
        Assert.Equal(100m, r1.Value.PackageAvailability.FreeAmount);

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
                RequiredAmount = 15m,
                ReservedAmount = 15m,
                RequiredUnit = "g",
                Status = "Active",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            }
        );
        uow.RegisterTable(reservations);
        var r2 = await queries.CalculateIngredientSubstitutionAsync(
            new BrewBotApp.Application.BrewPlans.Models.Queries.BrewPlanSubstitutionQuery(
                planId,
                targetLineId,
                ReplacementPackageId: pkgId
            )
        );
        Assert.True(r2.IsSuccess);
        Assert.Equal(15m, r2.Value!.PackageAvailability!.ReservedByOtherPlansAmount);
        Assert.Equal(85m, r2.Value.PackageAvailability.FreeAmount);

        reservations.Add(
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                PlanIngredientId = otherLineInSamePlanId,
                InventoryItemId = null,
                CanonicalIngredientId = canonicalId,
                RequiredAmount = 20m,
                ReservedAmount = 20m,
                RequiredUnit = "g",
                Status = "Active",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            }
        );
        uow.RegisterTable(reservations);
        var r3 = await queries.CalculateIngredientSubstitutionAsync(
            new BrewBotApp.Application.BrewPlans.Models.Queries.BrewPlanSubstitutionQuery(
                planId,
                targetLineId,
                ReplacementPackageId: pkgId
            )
        );
        Assert.True(r3.IsSuccess);
        Assert.Equal(15m, r3.Value!.PackageAvailability!.ReservedByOtherPlansAmount);
        Assert.Equal(65m, r3.Value.PackageAvailability.FreeAmount);
    }

    private sealed class FixedActorContext(Guid userId)
        : BrewBotApp.Application.Common.Identity.IApplicationActorContext
    {
        public Guid UserId => userId;
        public bool CanMutateDomain => false;
    }

    private sealed class StubBeerStyleReadRepository
        : BrewBotApp.Application.Canonical.IBeerStyleReadRepository
    {
        public Task<BrewBotApp.Application.Canonical.Models.Results.BeerStyleDetails?> GetStyleDetailsAsync(
            Guid beerStyleId,
            bool includeInactive,
            CancellationToken cancellationToken = default
        ) =>
            Task.FromResult<BrewBotApp.Application.Canonical.Models.Results.BeerStyleDetails?>(
                null
            );

        public Task<BrewBotApp.Application.Canonical.Models.Results.BeerStylePage> SearchStylesAsync(
            BrewBotApp.Application.Canonical.Models.Queries.BeerStyleSearchQuery query,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();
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
                .BuildPackageDirectReservationsQueryable(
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
