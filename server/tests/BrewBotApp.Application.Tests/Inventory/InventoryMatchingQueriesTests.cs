using BrewBotApp.Application.Canonical;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Matching;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.BrewingCalculations.Recipes;

namespace BrewBotApp.Application.Tests.Inventory;

public sealed class InventoryMatchingQueriesTests
{
    private static readonly Guid ownerA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid targetId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb1");
    private static readonly Guid parentId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb2");
    private static readonly Guid descendantId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb3");
    private static readonly Guid siblingId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb4");
    private static readonly Guid tagRelatedId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb5");
    private static readonly Guid unrelatedId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb6");

    private static readonly DateOnly defaultDate = new(2026, 12, 6);

    [Fact]
    public void Constructor_null_arguments_throw()
    {
        var repo = new MatchingRepositoryFake();
        var hierarchy = new CanonicalHierarchyRepositoryFake([]);
        var calc = new BrewRecipeAndBatchCalculator();
        var access = new QueryAccessService(new ActorFake(ownerA));
        var clock = new FixedTimeProvider(new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero));

        Assert.Throws<ArgumentNullException>(() =>
            new InventoryMatchingQueries(null!, hierarchy, calc, access, clock)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new InventoryMatchingQueries(repo, null!, calc, access, clock)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new InventoryMatchingQueries(repo, hierarchy, null!, access, clock)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new InventoryMatchingQueries(repo, hierarchy, calc, null!, clock)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new InventoryMatchingQueries(repo, hierarchy, calc, access, null!)
        );
    }

    [Fact]
    public async Task Cancellation_and_unauthenticated_actor_precede_validation_and_repo()
    {
        var repo = new MatchingRepositoryFake();
        var sut = CreateSut(repo, Guid.Empty);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sut.MatchPackagesAsync(null!, cts.Token)
        );

        var authResult = await sut.MatchPackagesAsync(null!);
        Assert.False(authResult.IsSuccess);
        Assert.Equal(QueryFailureKind.AuthenticationRequired, authResult.Error!.Kind);
        Assert.Empty(repo.CanonicalLookups);
    }

    [Theory]
    [InlineData("null-query", "query")]
    [InlineData("empty-canonical", "CanonicalIngredientId")]
    [InlineData("zero-amount", "RequiredAmount")]
    [InlineData("underflow-amount", "RequiredAmount")]
    [InlineData("overflow-amount", "RequiredAmount")]
    [InlineData("invalid-unit", "Unit")]
    [InlineData("fractional-each", "RequiredAmount")]
    [InlineData("negative-max-subs", "MaxSubstitutes")]
    [InlineData("too-high-max-subs", "MaxSubstitutes")]
    [InlineData("ref-aa-zero", "ReferenceProperties.AlphaAcidPercent")]
    [InlineData("ref-extract-without-basis", "ReferenceProperties.ExtractBasis")]
    [InlineData("ref-conc-without-basis", "ReferenceProperties.ConcentrationBasis")]
    [InlineData("ref-density-zero", "ReferenceProperties.DensityGPerMl")]
    [InlineData("ref-boil-time-negative", "ReferenceProperties.BoilTime")]
    [InlineData("ref-batch-volume-zero", "ReferenceProperties.BatchVolumeMl")]
    [InlineData("ref-boil-gravity-low", "ReferenceProperties.BoilGravitySg")]
    [InlineData("ref-boil-gravity-high", "ReferenceProperties.BoilGravitySg")]
    [InlineData("ref-form-whitespace", "ReferenceProperties.Form")]
    [InlineData("ref-grain-state-unknown", "ReferenceProperties.GrainState")]
    public async Task Validation_rejects_invalid_inputs_with_exact_field(
        string scenario,
        string expectedField
    )
    {
        var repo = new MatchingRepositoryFake();
        var sut = CreateSut(repo, ownerA);

        InventoryPackageMatchQuery? query = scenario switch
        {
            "null-query" => null,
            "empty-canonical" => new InventoryPackageMatchQuery(Guid.Empty, 100m, "g"),
            "zero-amount" => new InventoryPackageMatchQuery(targetId, 0m, "g"),
            "underflow-amount" => new InventoryPackageMatchQuery(targetId, 0.0000001m, "g"),
            "overflow-amount" => new InventoryPackageMatchQuery(targetId, 1_000_000_000_000m, "g"),
            "invalid-unit" => new InventoryPackageMatchQuery(targetId, 100m, "kg"),
            "fractional-each" => new InventoryPackageMatchQuery(targetId, 1.5m, "each"),
            "negative-max-subs" => new InventoryPackageMatchQuery(
                targetId,
                100m,
                "g",
                MaxSubstitutes: -1
            ),
            "too-high-max-subs" => new InventoryPackageMatchQuery(
                targetId,
                100m,
                "g",
                MaxSubstitutes: 51
            ),
            "ref-aa-zero" => new InventoryPackageMatchQuery(
                targetId,
                20m,
                "g",
                ReferenceProperties: new InventoryMatchReferenceProperties(AlphaAcidPercent: 0m)
            ),
            "ref-extract-without-basis" => new InventoryPackageMatchQuery(
                targetId,
                5000m,
                "g",
                ReferenceProperties: new InventoryMatchReferenceProperties(ExtractPercent: 80m)
            ),
            "ref-conc-without-basis" => new InventoryPackageMatchQuery(
                targetId,
                5m,
                "ml",
                ReferenceProperties: new InventoryMatchReferenceProperties(
                    ConcentrationPercent: 80m
                )
            ),
            "ref-density-zero" => new InventoryPackageMatchQuery(
                targetId,
                5m,
                "ml",
                ReferenceProperties: new InventoryMatchReferenceProperties(DensityGPerMl: 0m)
            ),
            "ref-boil-time-negative" => new InventoryPackageMatchQuery(
                targetId,
                20m,
                "g",
                ReferenceProperties: new InventoryMatchReferenceProperties(
                    BoilTime: TimeSpan.FromMinutes(-1)
                )
            ),
            "ref-batch-volume-zero" => new InventoryPackageMatchQuery(
                targetId,
                20m,
                "g",
                ReferenceProperties: new InventoryMatchReferenceProperties(BatchVolumeMl: 0m)
            ),
            "ref-boil-gravity-low" => new InventoryPackageMatchQuery(
                targetId,
                20m,
                "g",
                ReferenceProperties: new InventoryMatchReferenceProperties(BoilGravitySg: 0.979m)
            ),
            "ref-boil-gravity-high" => new InventoryPackageMatchQuery(
                targetId,
                20m,
                "g",
                ReferenceProperties: new InventoryMatchReferenceProperties(BoilGravitySg: 1.251m)
            ),
            "ref-form-whitespace" => new InventoryPackageMatchQuery(
                targetId,
                20m,
                "g",
                ReferenceProperties: new InventoryMatchReferenceProperties(Form: "   ")
            ),
            "ref-grain-state-unknown" => new InventoryPackageMatchQuery(
                targetId,
                5000m,
                "g",
                ReferenceProperties: new InventoryMatchReferenceProperties(GrainState: "Crushed")
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
        };

        var result = await sut.MatchPackagesAsync(query!);

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidRequest, result.Error!.Kind);
        Assert.Equal(expectedField, result.Error.Field);
        Assert.Empty(repo.CanonicalLookups);
    }

    [Fact]
    public async Task Missing_canonical_returns_not_found()
    {
        var repo = new MatchingRepositoryFake { TargetCanonical = null };
        var sut = CreateSut(repo, ownerA);

        var result = await sut.MatchPackagesAsync(
            new InventoryPackageMatchQuery(targetId, 100m, " G ", AsOfDate: defaultDate)
        );

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, result.Error!.Kind);
        Assert.Equal("CanonicalIngredientId", result.Error.Field);
    }

    [Fact]
    public async Task Expired_packages_are_never_auto_selected_and_open_packages_rank_by_earliest_best_before_then_opened_on()
    {
        var expiredId = Guid.NewGuid();
        var openLaterId = Guid.NewGuid();
        var openEarlierId = Guid.NewGuid();
        var openEarliestOpenedId = Guid.NewGuid();
        var sealedId = Guid.NewGuid();

        var repo = new MatchingRepositoryFake
        {
            TargetCanonical = new InventoryMatchingCanonicalInfo(
                targetId,
                null,
                "Malt",
                "Pilsner",
                true
            ),
            SameCanonicalPackages =
            [
                CreatePkg(
                    expiredId,
                    targetId,
                    "Malt",
                    "Pilsner",
                    1000m,
                    "g",
                    "Open",
                    bestBefore: defaultDate.AddDays(-1),
                    openedOn: defaultDate.AddDays(-20)
                ),
                CreatePkg(
                    sealedId,
                    targetId,
                    "Malt",
                    "Pilsner",
                    1000m,
                    "g",
                    "Sealed",
                    bestBefore: defaultDate.AddDays(5)
                ),
                CreatePkg(
                    openLaterId,
                    targetId,
                    "Malt",
                    "Pilsner",
                    1000m,
                    "g",
                    "Open",
                    bestBefore: defaultDate.AddDays(30),
                    openedOn: defaultDate.AddDays(-10)
                ),
                CreatePkg(
                    openEarlierId,
                    targetId,
                    "Malt",
                    "Pilsner",
                    1000m,
                    "g",
                    "Open",
                    bestBefore: defaultDate.AddDays(10),
                    openedOn: defaultDate.AddDays(-5)
                ),
                CreatePkg(
                    openEarliestOpenedId,
                    targetId,
                    "Malt",
                    "Pilsner",
                    1000m,
                    "g",
                    "Open",
                    bestBefore: defaultDate.AddDays(10),
                    openedOn: defaultDate.AddDays(-15)
                ),
            ],
        };
        var sut = CreateSut(repo, ownerA);

        var result = await sut.MatchPackagesAsync(
            new InventoryPackageMatchQuery(targetId, 500m, "g", AsOfDate: defaultDate)
        );

        Assert.True(result.IsSuccess);
        var value = result.Value!;
        Assert.Equal(InventoryMatchSelectionOutcome.AutoSelected, value.SelectionOutcome);
        Assert.Equal(openEarliestOpenedId, value.RecommendedPackageId);
        Assert.False(value.RequiresReservationConfirmation);
        Assert.Equal(
            [openEarliestOpenedId, openEarlierId, openLaterId, sealedId],
            value.SameCanonicalPackages.Select(x => x.Package.Package.Id)
        );
        var expired = Assert.Single(value.ExpiredSameCanonicalPackages);
        Assert.Equal(expiredId, expired.Package.Package.Id);
        Assert.True(expired.IsExpired);
        Assert.NotEmpty(value.Warnings);
        Assert.False(value.SubstitutesEvaluated);
    }

    [Fact]
    public async Task Only_expired_packages_yields_no_usable_stock_and_triggers_substitutes()
    {
        var expiredId = Guid.NewGuid();
        var descPkgId = Guid.NewGuid();

        var repo = new MatchingRepositoryFake
        {
            TargetCanonical = new InventoryMatchingCanonicalInfo(
                targetId,
                parentId,
                "Malt",
                "Base Malt",
                true
            ),
            SameCanonicalPackages =
            [
                CreatePkg(
                    expiredId,
                    targetId,
                    "Malt",
                    "Base Malt",
                    2000m,
                    "g",
                    "Open",
                    bestBefore: defaultDate.AddDays(-2)
                ),
            ],
            OtherCanonicalPackages =
            [
                CreatePkg(
                    descPkgId,
                    descendantId,
                    "Malt",
                    "Pilsner",
                    2000m,
                    "g",
                    "Sealed",
                    bestBefore: defaultDate.AddDays(90)
                ),
            ],
        };
        var hierarchy = new CanonicalHierarchyRepositoryFake([
            new CanonicalHierarchyNode(parentId, null, "Malt", "All Malt"),
            new CanonicalHierarchyNode(targetId, parentId, "Malt", "Base Malt"),
            new CanonicalHierarchyNode(descendantId, targetId, "Malt", "Pilsner"),
        ]);
        var sut = CreateSut(repo, ownerA, hierarchy);

        var result = await sut.MatchPackagesAsync(
            new InventoryPackageMatchQuery(targetId, 500m, "g", AsOfDate: defaultDate)
        );

        Assert.True(result.IsSuccess);
        var value = result.Value!;
        Assert.Equal(InventoryMatchSelectionOutcome.NoUsableStock, value.SelectionOutcome);
        Assert.Null(value.RecommendedPackageId);
        Assert.Empty(value.SameCanonicalPackages);
        Assert.Single(value.ExpiredSameCanonicalPackages);
        Assert.True(value.SubstitutesEvaluated);
        var sub = Assert.Single(value.Substitutes);
        Assert.Equal(descendantId, sub.CanonicalIngredientId);
        Assert.Equal(InventorySubstituteMatchBasis.HierarchyDescendant, sub.MatchBasis);
    }

    [Fact]
    public async Task Reservation_impact_sets_requires_reservation_confirmation_and_split_sets_split_outcome()
    {
        var pkg1 = Guid.NewGuid();
        var pkg2 = Guid.NewGuid();

        var repo = new MatchingRepositoryFake
        {
            TargetCanonical = new InventoryMatchingCanonicalInfo(
                targetId,
                null,
                "Malt",
                "Pilsner",
                true
            ),
            SameCanonicalPackages =
            [
                CreatePkg(pkg1, targetId, "Malt", "Pilsner", 300m, "g", "Open"),
                CreatePkg(pkg2, targetId, "Malt", "Pilsner", 400m, "g", "Sealed"),
            ],
            Reservations =
            [
                new InventoryMatchingReservationRecord(Guid.NewGuid(), pkg1, targetId, 200m, "g"),
            ],
        };
        var sut = CreateSut(repo, ownerA);

        // Single package 1 covers 250g physically (300g), but impacts 200g pinned reservation (only 100g free)
        var singleWithConflict = await sut.MatchPackagesAsync(
            new InventoryPackageMatchQuery(
                targetId,
                250m,
                "g",
                AsOfDate: defaultDate,
                IncludeSubstitutes: false
            )
        );
        Assert.True(singleWithConflict.IsSuccess);
        Assert.Equal(
            InventoryMatchSelectionOutcome.AutoSelected,
            singleWithConflict.Value!.SelectionOutcome
        );
        Assert.Equal(pkg1, singleWithConflict.Value.RecommendedPackageId);
        Assert.True(singleWithConflict.Value.RequiresReservationConfirmation);
        Assert.Equal(
            100m,
            singleWithConflict.Value.SameCanonicalPackages[0].AvailableWithoutReservationImpact
        );

        // 500g requires splitting across pkg1 (300g) + pkg2 (400g)
        var splitResult = await sut.MatchPackagesAsync(
            new InventoryPackageMatchQuery(
                targetId,
                500m,
                "g",
                AsOfDate: defaultDate,
                IncludeSubstitutes: false
            )
        );
        Assert.True(splitResult.IsSuccess);
        Assert.Equal(
            InventoryMatchSelectionOutcome.SplitConfirmationRequired,
            splitResult.Value!.SelectionOutcome
        );
        Assert.Equal(pkg1, splitResult.Value.RecommendedPackageId);
        Assert.Equal(500m, splitResult.Value.SameCanonicalFreeUsableAmount);
    }

    [Fact]
    public async Task Example_b_hop_recalculation_preserves_bitterness_and_missing_aa_is_reported_explicitly()
    {
        var pkg142Id = Guid.NewGuid();
        var pkgUnknownAaId = Guid.NewGuid();
        var repo = new MatchingRepositoryFake
        {
            TargetCanonical = new InventoryMatchingCanonicalInfo(
                targetId,
                null,
                "Hop",
                "Magnum",
                true
            ),
            SameCanonicalPackages =
            [
                CreatePkg(
                    pkg142Id,
                    targetId,
                    "Hop",
                    "Magnum",
                    100m,
                    "g",
                    "Sealed",
                    alphaAcid: 14.2m
                ),
                CreatePkg(
                    pkgUnknownAaId,
                    targetId,
                    "Hop",
                    "Magnum",
                    100m,
                    "g",
                    "Sealed",
                    alphaAcid: null
                ),
            ],
        };
        var sut = CreateSut(repo, ownerA);

        var withRefAa = await sut.MatchPackagesAsync(
            new InventoryPackageMatchQuery(
                targetId,
                20m,
                "g",
                AsOfDate: defaultDate,
                IncludeSubstitutes: false,
                ReferenceProperties: new InventoryMatchReferenceProperties(AlphaAcidPercent: 12.0m)
            )
        );

        Assert.True(withRefAa.IsSuccess);
        Assert.Equal(
            InventoryMatchSelectionOutcome.ChoiceRequired,
            withRefAa.Value!.SelectionOutcome
        );
        Assert.True(withRefAa.Value.HasDifferingSameCanonicalProperties);
        var calcCandidate = withRefAa.Value.SameCanonicalPackages.Single(x =>
            x.Package.Package.Id == pkg142Id
        );
        Assert.Equal(
            InventorySubstitutionAdjustmentStatus.Calculated,
            calcCandidate.Adjustment.Status
        );
        Assert.Equal(16.90m, calcCandidate.Adjustment.AdjustedAmount);
        Assert.Equal("hop_substitution_ibu_preserving", calcCandidate.Adjustment.FormulaKey);
        Assert.Equal(16.90m, calcCandidate.EffectiveRequiredAmount);

        var unknownAaCandidate = withRefAa.Value.SameCanonicalPackages.Single(x =>
            x.Package.Package.Id == pkgUnknownAaId
        );
        Assert.Equal(
            InventorySubstitutionAdjustmentStatus.UnavailableMissingCandidateProperty,
            unknownAaCandidate.Adjustment.Status
        );
        Assert.Null(unknownAaCandidate.Adjustment.AdjustedAmount);

        // Missing reference AA -> cannot derive exact AA equivalence
        var withoutRefAa = await sut.MatchPackagesAsync(
            new InventoryPackageMatchQuery(
                targetId,
                20m,
                "g",
                AsOfDate: defaultDate,
                IncludeSubstitutes: false
            )
        );
        Assert.True(withoutRefAa.IsSuccess);
        var missingRefCandidate = withoutRefAa.Value!.SameCanonicalPackages.Single(x =>
            x.Package.Package.Id == pkg142Id
        );
        Assert.Equal(
            InventorySubstitutionAdjustmentStatus.UnavailableMissingReference,
            missingRefCandidate.Adjustment.Status
        );
        Assert.Null(missingRefCandidate.Adjustment.AdjustedAmount);
    }

    [Fact]
    public async Task Fermentable_extract_recalculation_delegates_to_calculator_and_unknown_basis_stays_unavailable()
    {
        var pkg75Id = Guid.NewGuid();
        var pkgUnknownBasisId = Guid.NewGuid();
        var repo = new MatchingRepositoryFake
        {
            TargetCanonical = new InventoryMatchingCanonicalInfo(
                targetId,
                null,
                "Malt",
                "Pale Malt",
                true
            ),
            SameCanonicalPackages =
            [
                CreatePkg(
                    pkg75Id,
                    targetId,
                    "Malt",
                    "Pale Malt",
                    6000m,
                    "g",
                    "Sealed",
                    extractPercent: 75m,
                    extractBasis: "AsIs"
                ),
                CreatePkg(
                    pkgUnknownBasisId,
                    targetId,
                    "Malt",
                    "Pale Malt",
                    6000m,
                    "g",
                    "Sealed",
                    extractPercent: 75m,
                    extractBasis: "Unknown"
                ),
            ],
        };
        var sut = CreateSut(repo, ownerA);

        var result = await sut.MatchPackagesAsync(
            new InventoryPackageMatchQuery(
                targetId,
                5000m,
                "g",
                AsOfDate: defaultDate,
                IncludeSubstitutes: false,
                ReferenceProperties: new InventoryMatchReferenceProperties(
                    ExtractPercent: 80m,
                    ExtractBasis: "AsIs"
                )
            )
        );

        Assert.True(result.IsSuccess);
        var calculated = result.Value!.SameCanonicalPackages.Single(x =>
            x.Package.Package.Id == pkg75Id
        );
        Assert.Equal(
            InventorySubstitutionAdjustmentStatus.Calculated,
            calculated.Adjustment.Status
        );
        Assert.Equal(5333.33m, calculated.Adjustment.AdjustedAmount);
        Assert.Equal(
            "fermentable_substitution_extract_preserving",
            calculated.Adjustment.FormulaKey
        );

        var unknownBasis = result.Value.SameCanonicalPackages.Single(x =>
            x.Package.Package.Id == pkgUnknownBasisId
        );
        Assert.Equal(
            InventorySubstitutionAdjustmentStatus.UnavailableInvalidOrIncompleteInputs,
            unknownBasis.Adjustment.Status
        );
        Assert.Null(unknownBasis.Adjustment.AdjustedAmount);
    }

    [Fact]
    public async Task Substitutes_follow_hierarchy_and_tag_tiers_exclude_unrelated_and_respect_include_flag()
    {
        var repo = new MatchingRepositoryFake
        {
            TargetCanonical = new InventoryMatchingCanonicalInfo(
                targetId,
                parentId,
                "Malt",
                "Target Malt",
                true
            ),
            SameCanonicalPackages =
            [
                CreatePkg(Guid.NewGuid(), targetId, "Malt", "Target Malt", 500m, "g", "Sealed"),
            ],
            OtherCanonicalPackages =
            [
                CreatePkg(Guid.NewGuid(), unrelatedId, "Malt", "Unrelated", 5000m, "g", "Sealed"),
                CreatePkg(Guid.NewGuid(), tagRelatedId, "Malt", "Tagged", 1000m, "g", "Sealed"),
                CreatePkg(Guid.NewGuid(), parentId, "Malt", "Parent", 1000m, "g", "Sealed"),
                CreatePkg(Guid.NewGuid(), siblingId, "Malt", "Sibling", 1000m, "g", "Sealed"),
                CreatePkg(Guid.NewGuid(), descendantId, "Malt", "Descendant", 1000m, "g", "Sealed"),
            ],
            TagLinks =
            [
                new InventoryCanonicalTagLink(targetId, "base", "Base"),
                new InventoryCanonicalTagLink(tagRelatedId, "base", "Base"),
            ],
        };
        var hierarchy = new CanonicalHierarchyRepositoryFake([
            new CanonicalHierarchyNode(parentId, null, "Malt", "Parent"),
            new CanonicalHierarchyNode(targetId, parentId, "Malt", "Target Malt"),
            new CanonicalHierarchyNode(siblingId, parentId, "Malt", "Sibling"),
            new CanonicalHierarchyNode(descendantId, targetId, "Malt", "Descendant"),
            new CanonicalHierarchyNode(tagRelatedId, null, "Malt", "Tagged"),
            new CanonicalHierarchyNode(unrelatedId, null, "Malt", "Unrelated"),
        ]);
        var sut = CreateSut(repo, ownerA, hierarchy);

        // Sufficient same-canonical free stock with IncludeSubstitutes=null -> substitutes NOT loaded
        var noSubResult = await sut.MatchPackagesAsync(
            new InventoryPackageMatchQuery(targetId, 400m, "g", AsOfDate: defaultDate)
        );
        Assert.True(noSubResult.IsSuccess);
        Assert.False(noSubResult.Value!.SubstitutesEvaluated);
        Assert.Empty(noSubResult.Value.Substitutes);

        // Force IncludeSubstitutes=true with MaxSubstitutes=3 -> ranks Descendant, Sibling, Parent, Tag (truncated to 3, Total=4)
        var forcedResult = await sut.MatchPackagesAsync(
            new InventoryPackageMatchQuery(
                targetId,
                400m,
                "g",
                AsOfDate: defaultDate,
                IncludeSubstitutes: true,
                MaxSubstitutes: 3
            )
        );
        Assert.True(forcedResult.IsSuccess);
        Assert.True(forcedResult.Value!.SubstitutesEvaluated);
        Assert.Equal(4, forcedResult.Value.TotalMatchingSubstitutes);
        Assert.Equal(
            [descendantId, siblingId, parentId],
            forcedResult.Value.Substitutes.Select(x => x.CanonicalIngredientId)
        );
        Assert.Equal(
            [
                InventorySubstituteMatchBasis.HierarchyDescendant,
                InventorySubstituteMatchBasis.HierarchySibling,
                InventorySubstituteMatchBasis.HierarchyParent,
            ],
            forcedResult.Value.Substitutes.Select(x => x.MatchBasis)
        );

        // IncludeSubstitutes=false suppresses substitutes even on shortage
        var suppressedResult = await sut.MatchPackagesAsync(
            new InventoryPackageMatchQuery(
                targetId,
                900m,
                "g",
                AsOfDate: defaultDate,
                IncludeSubstitutes: false
            )
        );
        Assert.True(suppressedResult.IsSuccess);
        Assert.Equal(
            InventoryMatchSelectionOutcome.InsufficientPhysicalStock,
            suppressedResult.Value!.SelectionOutcome
        );
        Assert.False(suppressedResult.Value.SubstitutesEvaluated);
        Assert.Empty(suppressedResult.Value.Substitutes);
    }

    [Fact]
    public async Task Over_reserved_package_reduces_unified_canonical_pool_to_50g_in_same_and_substitute_pools()
    {
        // Per user decision (2026-12-23), unified canonical pool rule replaces per-package deficit isolation:
        // 50g in A with 100g pinned + 100g free in B => max(0, 150 - 100) = 50g free in the pool.
        var sameOverPkg = Guid.NewGuid();
        var sameFreePkg = Guid.NewGuid();
        var subOverPkg = Guid.NewGuid();
        var subFreePkg = Guid.NewGuid();
        var repo = new MatchingRepositoryFake
        {
            TargetCanonical = new InventoryMatchingCanonicalInfo(
                targetId,
                parentId,
                "Malt",
                "Pilsner",
                true
            ),
            SameCanonicalPackages =
            [
                CreatePkg(sameOverPkg, targetId, "Malt", "Pilsner", 50m, "g", "Sealed"),
                CreatePkg(sameFreePkg, targetId, "Malt", "Pilsner", 100m, "g", "Open"),
            ],
            OtherCanonicalPackages =
            [
                CreatePkg(subOverPkg, siblingId, "Malt", "Vienna", 50m, "g", "Sealed"),
                CreatePkg(subFreePkg, siblingId, "Malt", "Vienna", 100m, "g", "Open"),
            ],
            Reservations =
            [
                new InventoryMatchingReservationRecord(
                    Guid.NewGuid(),
                    sameOverPkg,
                    targetId,
                    100m,
                    "g"
                ),
                new InventoryMatchingReservationRecord(
                    Guid.NewGuid(),
                    subOverPkg,
                    siblingId,
                    100m,
                    "g"
                ),
            ],
        };
        var hierarchy = new CanonicalHierarchyRepositoryFake([
            new CanonicalHierarchyNode(parentId, null, "Malt", "Base Malts"),
            new CanonicalHierarchyNode(targetId, parentId, "Malt", "Pilsner"),
            new CanonicalHierarchyNode(siblingId, parentId, "Malt", "Vienna"),
        ]);

        // Boundary 50g: covered freely without reservation impact, auto-substitutes not triggered when IncludeSubstitutes is null.
        var atBoundary = await CreateSut(repo, ownerA, hierarchy)
            .MatchPackagesAsync(
                new InventoryPackageMatchQuery(
                    targetId,
                    50m,
                    "g",
                    AsOfDate: defaultDate,
                    IncludeSubstitutes: null
                )
            );
        Assert.True(atBoundary.IsSuccess, $"Unexpected error: {atBoundary.Error}");
        Assert.Equal(50m, atBoundary.Value!.SameCanonicalFreeUsableAmount);
        Assert.Equal(sameFreePkg, atBoundary.Value.RecommendedPackageId);
        Assert.False(atBoundary.Value.RequiresReservationConfirmation);
        Assert.False(atBoundary.Value.SubstitutesEvaluated);

        // Boundary 51g: exceeds 50g free pool -> requires reservation confirmation and auto-triggers substitutes.
        var overBoundary = await CreateSut(repo, ownerA, hierarchy)
            .MatchPackagesAsync(
                new InventoryPackageMatchQuery(
                    targetId,
                    51m,
                    "g",
                    AsOfDate: defaultDate,
                    IncludeSubstitutes: null
                )
            );
        Assert.True(overBoundary.IsSuccess, $"Unexpected error: {overBoundary.Error}");
        Assert.Equal(50m, overBoundary.Value!.SameCanonicalFreeUsableAmount);
        Assert.Equal(sameFreePkg, overBoundary.Value.RecommendedPackageId);
        Assert.True(overBoundary.Value.RequiresReservationConfirmation);
        Assert.True(overBoundary.Value.SubstitutesEvaluated);
        var freeCandidate = Assert.Single(
            overBoundary.Value.SameCanonicalPackages,
            c => c.Package.Package.Id == sameFreePkg
        );
        Assert.Equal(50m, freeCandidate.AvailableWithoutReservationImpact);
        Assert.True(freeCandidate.WouldAffectOtherReservations);
        Assert.True(freeCandidate.CoversRequiredPhysically);

        var subGroup = Assert.Single(overBoundary.Value.Substitutes);
        Assert.Equal(50m, subGroup.FreeUsableAmount);
        Assert.False(subGroup.CoversRequiredFreely);
        var freeSubCandidate = Assert.Single(
            subGroup.Packages,
            c => c.Package.Package.Id == subFreePkg
        );
        Assert.Equal(50m, freeSubCandidate.AvailableWithoutReservationImpact);
        Assert.True(freeSubCandidate.WouldAffectOtherReservations);
    }

    [Fact]
    public async Task Unified_pool_accounts_for_unbound_zero_stock_pinned_and_excess_reservations_without_double_counting()
    {
        var pkgA = Guid.NewGuid();
        var pkgB = Guid.NewGuid();
        var zeroStockPkg = Guid.NewGuid();
        var repo = new MatchingRepositoryFake
        {
            TargetCanonical = new InventoryMatchingCanonicalInfo(
                targetId,
                parentId,
                "Malt",
                "Pilsner",
                true
            ),
            SameCanonicalPackages =
            [
                CreatePkg(pkgA, targetId, "Malt", "Pilsner", 50m, "g", "Sealed"),
                CreatePkg(pkgB, targetId, "Malt", "Pilsner", 100m, "g", "Open"),
            ],
            Reservations =
            [
                // 100g pinned on A (with both InventoryItemId & CanonicalIngredientId set -> must NOT double-count)
                new InventoryMatchingReservationRecord(Guid.NewGuid(), pkgA, targetId, 100m, "g"),
                // 30g unbound on target canonical -> 150 - 100 - 30 = 20g free
                new InventoryMatchingReservationRecord(Guid.NewGuid(), null, targetId, 30m, "g"),
            ],
        };

        var withUnbound = await CreateSut(repo, ownerA)
            .MatchPackagesAsync(
                new InventoryPackageMatchQuery(
                    targetId,
                    20m,
                    "g",
                    AsOfDate: defaultDate,
                    IncludeSubstitutes: false
                )
            );
        Assert.True(withUnbound.IsSuccess, $"Unexpected error: {withUnbound.Error}");
        Assert.Equal(150m, withUnbound.Value!.SameCanonicalUsablePhysicalAmount);
        Assert.Equal(130m, withUnbound.Value.SameCanonicalReservedAmount);
        Assert.Equal(20m, withUnbound.Value.SameCanonicalFreeUsableAmount);
        Assert.False(withUnbound.Value.RequiresReservationConfirmation);
        var candB = Assert.Single(
            withUnbound.Value.SameCanonicalPackages,
            c => c.Package.Package.Id == pkgB
        );
        Assert.Equal(20m, candB.AvailableWithoutReservationImpact);

        // Add 15g pinned on a zero-stock non-archived package (not in SameCanonicalPackages) -> 5g free, zero-stock pkg not listed.
        repo.Reservations =
        [
            .. repo.Reservations,
            new InventoryMatchingReservationRecord(
                Guid.NewGuid(),
                zeroStockPkg,
                targetId,
                15m,
                "g"
            ),
        ];
        var withZeroStockPinned = await CreateSut(repo, ownerA)
            .MatchPackagesAsync(
                new InventoryPackageMatchQuery(
                    targetId,
                    10m,
                    "g",
                    AsOfDate: defaultDate,
                    IncludeSubstitutes: false
                )
            );
        Assert.True(withZeroStockPinned.IsSuccess);
        Assert.Equal(145m, withZeroStockPinned.Value!.SameCanonicalReservedAmount);
        Assert.Equal(5m, withZeroStockPinned.Value.SameCanonicalFreeUsableAmount);
        Assert.DoesNotContain(
            withZeroStockPinned.Value.SameCanonicalPackages,
            c => c.Package.Package.Id == zeroStockPkg
        );
        Assert.True(withZeroStockPinned.Value.RequiresReservationConfirmation);

        // Excess reservations over entire pool clamp free to 0.
        repo.Reservations =
        [
            .. repo.Reservations,
            new InventoryMatchingReservationRecord(Guid.NewGuid(), null, targetId, 50m, "g"),
        ];
        var overPool = await CreateSut(repo, ownerA)
            .MatchPackagesAsync(
                new InventoryPackageMatchQuery(
                    targetId,
                    10m,
                    "g",
                    AsOfDate: defaultDate,
                    IncludeSubstitutes: false
                )
            );
        Assert.True(overPool.IsSuccess);
        Assert.Equal(195m, overPool.Value!.SameCanonicalReservedAmount);
        Assert.Equal(0m, overPool.Value.SameCanonicalFreeUsableAmount);
    }

    [Fact]
    public async Task Canonical_reservations_are_reported_even_when_no_same_canonical_packages_exist()
    {
        var repo = new MatchingRepositoryFake
        {
            TargetCanonical = new InventoryMatchingCanonicalInfo(
                targetId,
                null,
                "Malt",
                "Pilsner",
                true
            ),
            SameCanonicalPackages = [],
            Reservations =
            [
                new InventoryMatchingReservationRecord(
                    Guid.NewGuid(),
                    InventoryItemId: null,
                    CanonicalIngredientId: targetId,
                    ReservedAmount: 400m,
                    Unit: "g"
                ),
            ],
        };

        var result = await CreateSut(repo, ownerA)
            .MatchPackagesAsync(
                new InventoryPackageMatchQuery(
                    targetId,
                    200m,
                    "g",
                    AsOfDate: defaultDate,
                    IncludeSubstitutes: false
                )
            );

        Assert.True(result.IsSuccess);
        Assert.Equal(InventoryMatchSelectionOutcome.NoUsableStock, result.Value!.SelectionOutcome);
        Assert.Equal(400m, result.Value.SameCanonicalReservedAmount);
        Assert.Equal(0m, result.Value.SameCanonicalFreeUsableAmount);
    }

    private static InventoryMatchingQueries CreateSut(
        MatchingRepositoryFake repo,
        Guid userId,
        CanonicalHierarchyRepositoryFake? hierarchy = null,
        DateTimeOffset? utcNow = null
    ) =>
        new(
            repo,
            hierarchy ?? new CanonicalHierarchyRepositoryFake([]),
            new BrewRecipeAndBatchCalculator(),
            new QueryAccessService(new ActorFake(userId)),
            new FixedTimeProvider(
                utcNow ?? new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero)
            )
        );

    private static InventoryMatchingPackageRecord CreatePkg(
        Guid id,
        Guid canonicalId,
        string kind,
        string canonicalName,
        decimal amount,
        string unit,
        string packageState,
        DateOnly? bestBefore = null,
        DateOnly? openedOn = null,
        decimal? alphaAcid = null,
        decimal? extractPercent = null,
        string? extractBasis = null,
        string? form = null
    ) =>
        new(
            new InventoryPackageDetails(
                new InventoryPackageSummary(
                    id,
                    new IngredientIdentity(kind, canonicalId),
                    canonicalName,
                    canonicalName,
                    amount,
                    unit,
                    packageState,
                    alphaAcid,
                    openedOn,
                    bestBefore,
                    new DateTimeOffset(2026, 10, 1, 0, 0, 0, TimeSpan.Zero),
                    null,
                    1L
                ),
                amount,
                null,
                null,
                null,
                null,
                null,
                extractPercent,
                extractBasis,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                new DateTimeOffset(2026, 10, 1, 0, 0, 0, TimeSpan.Zero)
            ) with
            {
                Form = form,
            },
            canonicalId,
            canonicalName,
            kind
        );

    [Fact]
    public async Task MatchPackagesAsync_HopForm_recognizes_WholeCone_alias_for_hop_form_recalculation()
    {
        var wholeLeafId = Guid.NewGuid();
        var wholeConeId = Guid.NewGuid();
        var wholeLeafPkg = CreatePkg(
            wholeLeafId,
            targetId,
            "Hop",
            "Magnum",
            100m,
            "g",
            "Sealed",
            alphaAcid: 10.0m
        );
        wholeLeafPkg = wholeLeafPkg with
        {
            Details = wholeLeafPkg.Details with { Form = "WholeLeaf" },
        };
        var wholeConePkg = CreatePkg(
            wholeConeId,
            targetId,
            "Hop",
            "Magnum",
            100m,
            "g",
            "Sealed",
            alphaAcid: 10.0m
        );
        wholeConePkg = wholeConePkg with
        {
            Details = wholeConePkg.Details with { Form = " WholeCone " },
        };

        var repo = new MatchingRepositoryFake
        {
            TargetCanonical = new InventoryMatchingCanonicalInfo(
                targetId,
                null,
                "Hop",
                "Magnum",
                true
            ),
            SameCanonicalPackages = [wholeLeafPkg, wholeConePkg],
        };
        var sut = CreateSut(repo, ownerA);

        var result = await sut.MatchPackagesAsync(
            new InventoryPackageMatchQuery(
                targetId,
                20m,
                "g",
                AsOfDate: defaultDate,
                IncludeSubstitutes: false,
                ReferenceProperties: new InventoryMatchReferenceProperties(
                    AlphaAcidPercent: 10.0m,
                    Form: "Pellet"
                )
            )
        );

        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        var wholeLeafCandidate = result.Value!.SameCanonicalPackages.Single(x =>
            x.Package.Package.Id == wholeLeafId
        );
        var wholeConeCandidate = result.Value.SameCanonicalPackages.Single(x =>
            x.Package.Package.Id == wholeConeId
        );

        Assert.Equal(
            InventorySubstitutionAdjustmentStatus.Calculated,
            wholeLeafCandidate.Adjustment.Status
        );
        Assert.Equal(
            InventorySubstitutionAdjustmentStatus.Calculated,
            wholeConeCandidate.Adjustment.Status
        );
        Assert.NotNull(wholeLeafCandidate.Adjustment.AdjustedAmount);
        Assert.True(wholeLeafCandidate.Adjustment.AdjustedAmount > 20m);
        Assert.Equal(
            wholeLeafCandidate.Adjustment.AdjustedAmount,
            wholeConeCandidate.Adjustment.AdjustedAmount
        );
    }

    private static async Task<(
        InventoryPackageMatchResult Value,
        Guid[] PackageIds
    )> MatchByFormsAsync(
        string kind,
        decimal requiredAmount,
        string? referenceForm,
        params string?[] packageForms
    )
    {
        var name = kind == "Hop" ? "Magnum" : "Pilsner";
        decimal? aa = kind == "Hop" ? 10.0m : null;
        var amount = kind == "Hop" ? 100m : 1000m;
        var ids = packageForms.Select(_ => Guid.NewGuid()).ToArray();
        var repo = new MatchingRepositoryFake
        {
            TargetCanonical = new InventoryMatchingCanonicalInfo(targetId, null, kind, name, true),
            SameCanonicalPackages = packageForms
                .Select(
                    (form, i) =>
                        CreatePkg(
                            ids[i],
                            targetId,
                            kind,
                            name,
                            amount,
                            "g",
                            "Sealed",
                            alphaAcid: aa,
                            form: form
                        )
                )
                .ToArray(),
        };
        var result = await CreateSut(repo, ownerA)
            .MatchPackagesAsync(
                new InventoryPackageMatchQuery(
                    targetId,
                    requiredAmount,
                    "g",
                    AsOfDate: defaultDate,
                    IncludeSubstitutes: false,
                    ReferenceProperties: new InventoryMatchReferenceProperties(
                        AlphaAcidPercent: aa,
                        Form: referenceForm
                    )
                )
            );
        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        return (result.Value!, ids);
    }

    [Theory]
    [InlineData("WholeLeaf", "WholeCone", null)]
    [InlineData("WholeLeaf", "WholeLeaf", " WholeCone ")]
    [InlineData("Pellet", "Pellets", " pellets ")]
    [InlineData("Plug", "Plugs", " plugs ")]
    [InlineData("WholeLeaf", "Whole", "Whole Leaf")]
    [InlineData("WholeCone", "Cone", "Cones")]
    [InlineData("Leaf", "WholeLeaf", "WholeCone")]
    public async Task MatchPackagesAsync_HopForm_alias_families_match_without_difference_or_choice(
        string refForm,
        string pkg1Form,
        string? pkg2Form
    )
    {
        var forms = pkg2Form is null ? new[] { pkg1Form } : [pkg1Form, pkg2Form];
        var (value, ids) = await MatchByFormsAsync("Hop", 20m, refForm, forms);

        Assert.False(value.HasDifferingSameCanonicalProperties);
        Assert.Equal(InventoryMatchSelectionOutcome.AutoSelected, value.SelectionOutcome);
        if (forms.Length == 1)
        {
            Assert.Equal(ids[0], value.RecommendedPackageId);
        }

        for (var i = 0; i < forms.Length; i++)
        {
            var c = value.SameCanonicalPackages.Single(x => x.Package.Package.Id == ids[i]);
            Assert.Empty(c.Differences);
            Assert.Equal(InventorySubstitutionAdjustmentStatus.Calculated, c.Adjustment.Status);
            Assert.Equal(20m, c.Adjustment.AdjustedAmount);
            Assert.Equal(20m, c.EffectiveRequiredAmount);
            Assert.Equal(forms[i], c.Package.Form);
        }
    }

    [Fact]
    public async Task MatchPackagesAsync_HopForm_distinct_Plug_and_Pellet_remain_distinct_even_when_amounts_round_alike()
    {
        var (value, ids) = await MatchByFormsAsync("Hop", 0.05m, "Plugs", "Plug", "Pellets");

        Assert.True(value.HasDifferingSameCanonicalProperties);
        Assert.Equal(InventoryMatchSelectionOutcome.ChoiceRequired, value.SelectionOutcome);

        var plug = value.SameCanonicalPackages.Single(x => x.Package.Package.Id == ids[0]);
        var pellet = value.SameCanonicalPackages.Single(x => x.Package.Package.Id == ids[1]);
        Assert.Equal(InventorySubstitutionAdjustmentStatus.Calculated, plug.Adjustment.Status);
        Assert.Equal(InventorySubstitutionAdjustmentStatus.Calculated, pellet.Adjustment.Status);
        Assert.Equal(0.05m, plug.EffectiveRequiredAmount);
        Assert.Equal(0.05m, pellet.EffectiveRequiredAmount);
        Assert.Empty(plug.Differences);

        var diff = Assert.Single(pellet.Differences);
        Assert.Equal(nameof(InventoryMatchReferenceProperties.Form), diff.PropertyName);
        Assert.Equal("Plugs", diff.ReferenceValue);
        Assert.Equal("Pellets", diff.CandidateValue);
        Assert.False(diff.IsUnknownOnReference);
        Assert.False(diff.IsUnknownOnCandidate);
    }

    [Theory]
    [InlineData("Hop", "Cryo", "Cryo", true, "Pellet")]
    [InlineData("Hop", "Cryo", "cryo", false, null)]
    [InlineData("Hop", null, null, true, "WholeCone")]
    [InlineData("Hop", "WholeLeaf", "WholeCone", true, null)]
    [InlineData("Malt", "WholeLeaf", "WholeLeaf", true, "WholeCone")]
    public async Task MatchPackagesAsync_HopForm_unknown_missing_and_non_hop_controls_preserve_existing_semantics(
        string kind,
        string? refForm,
        string? matchPkgForm,
        bool hasDiffPkg,
        string? diffPkgForm
    )
    {
        var forms = hasDiffPkg ? new[] { matchPkgForm, diffPkgForm } : [matchPkgForm];
        var requiredAmount = kind == "Hop" ? 20m : 500m;
        var (value, ids) = await MatchByFormsAsync(kind, requiredAmount, refForm, forms);

        Assert.Equal(hasDiffPkg, value.HasDifferingSameCanonicalProperties);
        Assert.Equal(
            hasDiffPkg
                ? InventoryMatchSelectionOutcome.ChoiceRequired
                : InventoryMatchSelectionOutcome.AutoSelected,
            value.SelectionOutcome
        );
        Assert.Empty(
            value.SameCanonicalPackages.Single(x => x.Package.Package.Id == ids[0]).Differences
        );

        if (hasDiffPkg)
        {
            var diff = Assert.Single(
                value.SameCanonicalPackages.Single(x => x.Package.Package.Id == ids[1]).Differences
            );
            Assert.Equal(nameof(InventoryMatchReferenceProperties.Form), diff.PropertyName);
            Assert.Equal(refForm, diff.ReferenceValue);
            Assert.Equal(diffPkgForm, diff.CandidateValue);
            Assert.Equal(refForm is null, diff.IsUnknownOnReference);
            Assert.Equal(diffPkgForm is null, diff.IsUnknownOnCandidate);
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class MatchingRepositoryFake : IInventoryMatchingRepository
    {
        public string? TimeZone { get; set; }
        public InventoryMatchingCanonicalInfo? TargetCanonical { get; set; }
        public IReadOnlyList<InventoryMatchingPackageRecord> SameCanonicalPackages { get; set; } =
        [];
        public IReadOnlyList<InventoryMatchingPackageRecord> OtherCanonicalPackages { get; set; } =
        [];
        public IReadOnlyList<InventoryMatchingReservationRecord> Reservations { get; set; } = [];
        public IReadOnlyList<InventoryCanonicalTagLink> TagLinks { get; set; } = [];
        public List<Guid> CanonicalLookups { get; } = [];

        public Task<string?> GetOwnerTimeZoneAsync(
            Guid ownerId,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(this.TimeZone);

        public Task<InventoryMatchingCanonicalInfo?> GetCanonicalIngredientAsync(
            Guid canonicalIngredientId,
            CancellationToken cancellationToken = default
        )
        {
            this.CanonicalLookups.Add(canonicalIngredientId);
            return Task.FromResult(this.TargetCanonical);
        }

        public Task<IReadOnlyList<InventoryMatchingPackageRecord>> ListCanonicalPackagesAsync(
            Guid ownerId,
            Guid canonicalIngredientId,
            string unit,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(this.SameCanonicalPackages);

        public Task<
            IReadOnlyList<InventoryMatchingPackageRecord>
        > ListOtherActiveCanonicalPackagesAsync(
            Guid ownerId,
            string ingredientKind,
            Guid excludedCanonicalId,
            string unit,
            DateOnly asOfDate,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(this.OtherCanonicalPackages);

        public Task<
            IReadOnlyList<InventoryMatchingReservationRecord>
        > ListActiveReservationsForCanonicalsAsync(
            Guid ownerId,
            IReadOnlyCollection<Guid> canonicalIds,
            IReadOnlyCollection<Guid> packageIds,
            string unit,
            DateOnly asOfDate,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(this.Reservations);

        public Task<IReadOnlyList<InventoryCanonicalTagLink>> ListCanonicalTagsAsync(
            IReadOnlyCollection<Guid> canonicalIds,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(this.TagLinks);
    }
}
