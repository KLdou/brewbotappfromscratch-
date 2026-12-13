using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Postgres.Reads;
using Xunit;

namespace BrewBotApp.Get.IntegrationTests.Queries;

public sealed class InventoryMatchingReadTests : IClassFixture<PersistentGetFixture>
{
    private const string expectedInventoryHistoryFixtureSha256 =
        "164d7721ea8c6dd623640c89492f5d7eac2ede49a95a8b9121c967f52a7d63df";

    private readonly PersistentGetFixture fixture;
    private readonly Xunit.Abstractions.ITestOutputHelper output;

    public InventoryMatchingReadTests(
        PersistentGetFixture fixture,
        Xunit.Abstractions.ITestOutputHelper output
    )
    {
        this.fixture = fixture;
        this.output = output;
        this.output.WriteLine($"DOTNET_WORKER_PROCESSOR_COUNT={Environment.ProcessorCount}");
    }

    [Fact]
    [Trait("GetScenario", "inventory.matching")]
    public async Task Pilsner_matching_ranks_open_first_separates_expired_on_dec_1_and_tracks_active_reservations()
    {
        this.AssertInventoryHistoryProfileActive();

        var queries = this.fixture.MatchingQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );

        // On 2026-11-15, OwnerAPilsnerPackage2 (Open) is not yet expired and ranks first
        var novResult = await queries.MatchPackagesAsync(
            new InventoryPackageMatchQuery(
                ReadFixtureIds.PilsnerMalt,
                50m,
                "g",
                AsOfDate: new DateOnly(2026, 11, 15),
                IncludeSubstitutes: false
            )
        );

        Assert.True(novResult.IsSuccess);
        var nov = novResult.Value!;
        Assert.Equal(InventoryMatchSelectionOutcome.ChoiceRequired, nov.SelectionOutcome);
        Assert.Equal(ReadFixtureIds.OwnerAPilsnerPackage2, nov.RecommendedPackageId);
        Assert.True(nov.RequiresReservationConfirmation);
        Assert.True(nov.HasDifferingSameCanonicalProperties);
        Assert.Equal(1550m, nov.SameCanonicalUsablePhysicalAmount);
        Assert.Equal(1500m, nov.SameCanonicalReservedAmount);
        Assert.Equal(50m, nov.SameCanonicalFreeUsableAmount);
        Assert.Empty(nov.ExpiredSameCanonicalPackages);
        Assert.Equal(
            [
                ReadFixtureIds.OwnerAPilsnerPackage2,
                ReadFixtureIds.OwnerAPilsnerPackage1,
                ReadFixtureIds.OwnerAKindMismatchPackage,
            ],
            nov.SameCanonicalPackages.Select(x => x.Package.Package.Id)
        );
        VerifyReadBoundaries(recorder, context);

        // On 2026-12-01, OwnerAPilsnerPackage2 is expired and moved to ExpiredSameCanonicalPackages
        recorder.Reset();
        var decResult = await queries.MatchPackagesAsync(
            new InventoryPackageMatchQuery(
                ReadFixtureIds.PilsnerMalt,
                50m,
                "g",
                AsOfDate: new DateOnly(2026, 12, 1),
                IncludeSubstitutes: false
            )
        );

        Assert.True(decResult.IsSuccess);
        var dec = decResult.Value!;
        Assert.Equal(InventoryMatchSelectionOutcome.ChoiceRequired, dec.SelectionOutcome);
        Assert.Equal(ReadFixtureIds.OwnerAPilsnerPackage1, dec.RecommendedPackageId);
        Assert.Equal(1050m, dec.SameCanonicalUsablePhysicalAmount);
        Assert.Equal(1000m, dec.SameCanonicalReservedAmount);
        Assert.Equal(50m, dec.SameCanonicalFreeUsableAmount);
        Assert.Equal(
            [ReadFixtureIds.OwnerAPilsnerPackage1, ReadFixtureIds.OwnerAKindMismatchPackage],
            dec.SameCanonicalPackages.Select(x => x.Package.Package.Id)
        );
        var expired = Assert.Single(dec.ExpiredSameCanonicalPackages);
        Assert.Equal(ReadFixtureIds.OwnerAPilsnerPackage2, expired.Package.Package.Id);
        Assert.True(expired.IsExpired);
        VerifyReadBoundaries(recorder, context);
    }

    [Fact]
    [Trait("GetScenario", "inventory.matching")]
    public async Task Magnum_hop_recalculates_mass_for_recipe_aa_and_handles_missing_reference_aa()
    {
        this.AssertInventoryHistoryProfileActive();

        var queries = this.fixture.MatchingQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );

        var withRefAa = await queries.MatchPackagesAsync(
            new InventoryPackageMatchQuery(
                ReadFixtureIds.MagnumHop,
                20m,
                "g",
                AsOfDate: new DateOnly(2026, 12, 1),
                ReferenceProperties: new InventoryMatchReferenceProperties(AlphaAcidPercent: 12.0m)
            )
        );

        Assert.True(withRefAa.IsSuccess);
        var val = withRefAa.Value!;
        Assert.Equal(InventoryMatchSelectionOutcome.ChoiceRequired, val.SelectionOutcome);
        Assert.Equal(ReadFixtureIds.OwnerAMagnumPackage, val.RecommendedPackageId);
        Assert.False(val.SubstitutesEvaluated);
        var candidate = Assert.Single(val.SameCanonicalPackages);
        Assert.Equal(InventorySubstitutionAdjustmentStatus.Calculated, candidate.Adjustment.Status);
        Assert.Equal(16.55m, candidate.Adjustment.AdjustedAmount);
        Assert.Equal(16.55m, candidate.EffectiveRequiredAmount);
        Assert.Equal("hop_substitution_ibu_preserving", candidate.Adjustment.FormulaKey);
        VerifyReadBoundaries(recorder, context);

        recorder.Reset();
        var matchingAa = await queries.MatchPackagesAsync(
            new InventoryPackageMatchQuery(
                ReadFixtureIds.MagnumHop,
                20m,
                "g",
                AsOfDate: new DateOnly(2026, 12, 1),
                ReferenceProperties: new InventoryMatchReferenceProperties(AlphaAcidPercent: 14.5m)
            )
        );
        Assert.True(matchingAa.IsSuccess);
        Assert.Equal(
            InventoryMatchSelectionOutcome.AutoSelected,
            matchingAa.Value!.SelectionOutcome
        );
        Assert.Equal(
            20.00m,
            Assert.Single(matchingAa.Value.SameCanonicalPackages).EffectiveRequiredAmount
        );

        recorder.Reset();
        var missingRefAa = await queries.MatchPackagesAsync(
            new InventoryPackageMatchQuery(
                ReadFixtureIds.MagnumHop,
                20m,
                "g",
                AsOfDate: new DateOnly(2026, 12, 1)
            )
        );
        Assert.True(missingRefAa.IsSuccess);
        Assert.Equal(
            InventorySubstitutionAdjustmentStatus.UnavailableMissingReference,
            Assert.Single(missingRefAa.Value!.SameCanonicalPackages).Adjustment.Status
        );
        VerifyReadBoundaries(recorder, context);
    }

    [Fact]
    [Trait("GetScenario", "inventory.matching")]
    public async Task OwnerB_isolation_and_no_usable_stock_with_substitutes_disabled_enforce_scope()
    {
        this.AssertInventoryHistoryProfileActive();

        var ownerBQueries = this.fixture.MatchingQueriesFor(
            ReadFixtureIds.OwnerB,
            out var recorderB,
            out var contextB
        );
        var ownerBResult = await ownerBQueries.MatchPackagesAsync(
            new InventoryPackageMatchQuery(
                ReadFixtureIds.PilsnerMalt,
                1000m,
                "g",
                AsOfDate: new DateOnly(2026, 12, 1),
                IncludeSubstitutes: false
            )
        );

        Assert.True(ownerBResult.IsSuccess);
        var ownerBVal = ownerBResult.Value!;
        Assert.Equal(InventoryMatchSelectionOutcome.AutoSelected, ownerBVal.SelectionOutcome);
        Assert.Equal(ReadFixtureIds.OwnerBPackage, ownerBVal.RecommendedPackageId);
        Assert.False(ownerBVal.RequiresReservationConfirmation);
        Assert.Equal(3000m, ownerBVal.SameCanonicalUsablePhysicalAmount);
        Assert.Equal(1500m, ownerBVal.SameCanonicalReservedAmount);
        Assert.Equal(1500m, ownerBVal.SameCanonicalFreeUsableAmount);
        var ownerBPkg = Assert.Single(ownerBVal.SameCanonicalPackages);
        Assert.Equal(ReadFixtureIds.OwnerBPackage, ownerBPkg.Package.Package.Id);
        VerifyReadBoundaries(recorderB, contextB);

        var ownerAQueries = this.fixture.MatchingQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorderA,
            out var contextA
        );
        var rootResult = await ownerAQueries.MatchPackagesAsync(
            new InventoryPackageMatchQuery(
                ReadFixtureIds.RootMalt,
                100m,
                "g",
                AsOfDate: new DateOnly(2026, 12, 1),
                IncludeSubstitutes: false
            )
        );

        Assert.True(rootResult.IsSuccess);
        var rootVal = rootResult.Value!;
        Assert.Equal(InventoryMatchSelectionOutcome.NoUsableStock, rootVal.SelectionOutcome);
        Assert.False(rootVal.SubstitutesEvaluated);
        Assert.Empty(rootVal.SameCanonicalPackages);
        Assert.Equal(3, recorderA.SelectCount);
        VerifyReadBoundaries(recorderA, contextA);
    }

    [Fact]
    [Trait("GetScenario", "inventory.matching")]
    public async Task Unknown_canonical_returns_not_found_and_invalid_or_unauthenticated_calls_execute_no_sql()
    {
        this.AssertInventoryHistoryProfileActive();

        var queries = this.fixture.MatchingQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            queries.MatchPackagesAsync(
                new InventoryPackageMatchQuery(ReadFixtureIds.PilsnerMalt, 100m, "g"),
                cts.Token
            )
        );
        var invalidUnit = await queries.MatchPackagesAsync(
            new InventoryPackageMatchQuery(ReadFixtureIds.PilsnerMalt, 100m, "kg")
        );
        Assert.Equal("Unit", invalidUnit.Error!.Field);
        Assert.Empty(recorder.Commands);

        var missingCanonical = await queries.MatchPackagesAsync(
            new InventoryPackageMatchQuery(
                Guid.Parse("99999999-9999-9999-9999-999999999999"),
                100m,
                "g",
                AsOfDate: new DateOnly(2026, 12, 1)
            )
        );
        Assert.False(missingCanonical.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, missingCanonical.Error!.Kind);
        Assert.Equal("CanonicalIngredientId", missingCanonical.Error.Field);
        Assert.Equal(1, recorder.SelectCount);
        VerifyReadBoundaries(recorder, context);

        var anonQueries = this.fixture.MatchingQueriesFor(
            Guid.Empty,
            out var anonRecorder,
            out var anonContext
        );
        var anon = await anonQueries.MatchPackagesAsync(
            new InventoryPackageMatchQuery(ReadFixtureIds.PilsnerMalt, 100m, "g")
        );
        Assert.False(anon.IsSuccess);
        Assert.Equal(QueryFailureKind.AuthenticationRequired, anon.Error!.Kind);
        Assert.Empty(anonRecorder.Commands);
        VerifyReadBoundaries(anonRecorder, anonContext);
    }

    private void AssertInventoryHistoryProfileActive()
    {
        Assert.NotNull(this.fixture.Identity);
        Assert.Equal(
            ReadFixtureProfiles
                .Resolve(ReadFixtureProfiles.InventoryHistoryId)
                .LoadExpectedManifest()
                .FixtureSha256,
            this.fixture.Identity!.FixtureSha256
        );
        Assert.Equal(expectedInventoryHistoryFixtureSha256, this.fixture.Identity.FixtureSha256);
    }

    private static void VerifyReadBoundaries(
        ReadCommandRecorder recorder,
        BrewBotApp.Infrastructure.Persistence.BrewBotDbContext context
    )
    {
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
        Assert.All(
            recorder.Commands,
            sql =>
            {
                Assert.DoesNotContain("domain_operation", sql, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("app_user", sql, StringComparison.OrdinalIgnoreCase);
            }
        );
    }
}
