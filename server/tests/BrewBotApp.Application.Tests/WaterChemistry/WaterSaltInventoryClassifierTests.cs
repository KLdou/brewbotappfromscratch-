using BrewBotApp.Application.Canonical;
using BrewBotApp.Application.Canonical.Models.Queries;
using BrewBotApp.Application.Canonical.Models.Results;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.WaterChemistry;
using BrewBotApp.Application.WaterChemistry.Models.Queries;
using BrewBotApp.Application.WaterChemistry.Models.Results;
using BrewBotApp.Application.WaterChemistry.Queries;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Volumes;
using BrewBotApp.BrewingCalculations.Water;

namespace BrewBotApp.Application.Tests.WaterChemistry;

public sealed class WaterSaltInventoryClassifierTests
{
    private static readonly Guid ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid profileId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid styleId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb1");
    private static readonly Guid sharedCanonicalId = Guid.Parse(
        "20000000-0000-0000-0000-000000000001"
    );
    private static readonly Guid otherPlanId = Guid.Parse("30000000-0000-0000-0000-000000000001");
    private static readonly DateTimeOffset fixedNow = new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Single_salt_type_bucket_applies_canonical_reservation_once()
    {
        var pkgId = Guid.NewGuid();
        var sut = CreateSut(
            [Pkg(pkgId, sharedCanonicalId, "Calcium Chloride", 100m)],
            [new(otherPlanId, null, sharedCanonicalId, 30m)]
        );

        var result = await sut.CalculateSaltAdditionsAsync(
            new WaterSaltCalculationQuery(
                WaterVolumeMl: 20000m,
                WaterProfileId: profileId,
                BeerStyleId: styleId,
                UseInventoryStock: true,
                InventorySaltBindings:
                [
                    new WaterSaltInventoryBinding(
                        SaltType.CalciumChlorideDihydrate,
                        InventoryItemId: pkgId
                    ),
                ]
            )
        );

        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        Assert.Empty(result.Value!.InventoryIssues);
        var single = Assert.Single(result.Value.InventoryAvailability);
        Assert.Equal(SaltType.CalciumChlorideDihydrate, single.SaltType);
        Assert.Equal(30m, single.ReservedG);
        Assert.Equal(70m, single.FreeAvailableG);
    }

    [Theory]
    [InlineData(100, 0, 100, 0, 40, 20, 20, 80, 80)]
    [InlineData(75, 0, 25, 0, 20, 15, 5, 60, 20)]
    [InlineData(60, 0, 40, 0, 150, 110, 40, 0, 0)]
    [InlineData(100, 100, 100, 0, 40, 100, 40, 0, 60)]
    public async Task Shared_canonical_across_multiple_salt_types_partitions_canonical_reserve_without_double_counting(
        decimal dihydrateAmount,
        decimal dihydratePkgReserved,
        decimal anhydrousAmount,
        decimal anhydrousPkgReserved,
        decimal canonicalReserved,
        decimal expectedDihydrateReserved,
        decimal expectedAnhydrousReserved,
        decimal expectedDihydrateFree,
        decimal expectedAnhydrousFree
    )
    {
        var dihydratePkg = Guid.Parse("10000000-0000-0000-0000-000000000001");
        var anhydrousPkg = Guid.Parse("10000000-0000-0000-0000-000000000002");
        var reservations = new List<WaterSaltInventoryReservationRecord>
        {
            new(otherPlanId, null, sharedCanonicalId, canonicalReserved),
        };
        if (dihydratePkgReserved > 0m)
        {
            reservations.Add(
                new(otherPlanId, dihydratePkg, sharedCanonicalId, dihydratePkgReserved)
            );
        }

        if (anhydrousPkgReserved > 0m)
        {
            reservations.Add(
                new(otherPlanId, anhydrousPkg, sharedCanonicalId, anhydrousPkgReserved)
            );
        }

        var sut = CreateSut(
            [
                Pkg(dihydratePkg, sharedCanonicalId, "Calcium Chloride Dihydrate", dihydrateAmount),
                Pkg(anhydrousPkg, sharedCanonicalId, "Calcium Chloride Anhydrous", anhydrousAmount),
            ],
            reservations
        );

        var result = await sut.CalculateSaltAdditionsAsync(
            new WaterSaltCalculationQuery(
                WaterVolumeMl: 20000m,
                WaterProfileId: profileId,
                BeerStyleId: styleId,
                UseInventoryStock: true,
                InventorySaltBindings:
                [
                    new WaterSaltInventoryBinding(
                        SaltType.CalciumChlorideDihydrate,
                        InventoryItemId: dihydratePkg
                    ),
                    new WaterSaltInventoryBinding(
                        SaltType.CalciumChlorideAnhydrous,
                        InventoryItemId: anhydrousPkg
                    ),
                ]
            )
        );

        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        Assert.Empty(result.Value!.InventoryIssues);
        var availability = result.Value.InventoryAvailability;
        Assert.Equal(2, availability.Count);

        var dihydrate = Assert.Single(
            availability,
            a => a.SaltType == SaltType.CalciumChlorideDihydrate
        );
        var anhydrous = Assert.Single(
            availability,
            a => a.SaltType == SaltType.CalciumChlorideAnhydrous
        );

        Assert.Equal(expectedDihydrateReserved, dihydrate.ReservedG);
        Assert.Equal(expectedAnhydrousReserved, anhydrous.ReservedG);
        Assert.Equal(expectedDihydrateFree, dihydrate.FreeAvailableG);
        Assert.Equal(expectedAnhydrousFree, anhydrous.FreeAvailableG);

        var totalCanonPkgFree =
            Math.Max(0m, dihydrateAmount - dihydratePkgReserved)
            + Math.Max(0m, anhydrousAmount - anhydrousPkgReserved);
        Assert.Equal(
            dihydratePkgReserved + anhydrousPkgReserved + canonicalReserved,
            availability.Sum(a => a.ReservedG)
        );
        Assert.Equal(
            Math.Max(0m, totalCanonPkgFree - canonicalReserved),
            availability.Sum(a => a.FreeAvailableG)
        );
    }

    private static WaterSaltInventoryPackageRecord Pkg(
        Guid id,
        Guid canonicalId,
        string name,
        decimal amount
    ) => new(id, canonicalId, name, name, "WaterAddition", amount, "g", null, null, null, null);

    private static WaterCalculationQueries CreateSut(
        IReadOnlyList<WaterSaltInventoryPackageRecord> packages,
        IReadOnlyList<WaterSaltInventoryReservationRecord> reservations
    ) =>
        new(
            new CalcRepoStub(packages, reservations),
            new ProfileRepoStub(),
            new StyleRepoStub(),
            new BrewVolumeAndEquipmentCalculator(),
            new WaterChemistryCalculator(),
            new QueryAccessService(new ActorStub()),
            new FixedTimeProvider(fixedNow)
        );

    private sealed class ActorStub : IApplicationActorContext
    {
        public Guid UserId => ownerId;
        public bool CanMutateDomain => false;
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class CalcRepoStub(
        IReadOnlyList<WaterSaltInventoryPackageRecord> packages,
        IReadOnlyList<WaterSaltInventoryReservationRecord> reservations
    ) : IWaterCalculationReadRepository
    {
        public Task<WaterPlanVolumeContext?> GetPlanWaterVolumeContextAsync(
            Guid ownerId,
            Guid brewPlanId,
            CancellationToken cancellationToken = default
        ) => Task.FromResult<WaterPlanVolumeContext?>(null);

        public Task<WaterEquipmentVolumeContext?> GetEquipmentVolumeContextAsync(
            Guid ownerId,
            Guid equipmentId,
            CancellationToken cancellationToken = default
        ) => Task.FromResult<WaterEquipmentVolumeContext?>(null);

        public Task<WaterPlanMashPhContext?> GetPlanMashPhContextAsync(
            Guid ownerId,
            Guid brewPlanId,
            CancellationToken cancellationToken = default
        ) => Task.FromResult<WaterPlanMashPhContext?>(null);

        public Task<
            IReadOnlyList<WaterSaltInventoryPackageRecord>
        > ListWaterSaltInventoryPackagesAsync(
            Guid ownerId,
            IReadOnlyCollection<Guid>? explicitPackageIds,
            IReadOnlyCollection<Guid>? explicitCanonicalIds,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(packages);

        public Task<
            IReadOnlyList<WaterSaltInventoryReservationRecord>
        > ListActiveSaltReservationsAsync(
            Guid ownerId,
            IReadOnlyCollection<Guid> canonicalIds,
            IReadOnlyCollection<Guid> packageIds,
            Guid? excludeBrewPlanId,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(reservations);
    }

    private sealed class ProfileRepoStub : IWaterProfileReadRepository
    {
        public Task<WaterProfilePage> ListProfilesAsync(
            Guid ownerId,
            WaterProfileListQuery query,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(new WaterProfilePage(query, [], 0, false));

        public Task<WaterProfileDetails?> GetProfileDetailsAsync(
            Guid ownerId,
            Guid waterProfileId,
            bool includeArchived,
            CancellationToken cancellationToken = default
        )
        {
            var eval = WaterProfileChemistryEvaluator.Evaluate(0m, 0m, 0m, 0m, 0m, 0m, 7.0m);
            return Task.FromResult<WaterProfileDetails?>(
                new WaterProfileDetails(
                    profileId,
                    "RO Water",
                    0m,
                    0m,
                    0m,
                    0m,
                    0m,
                    0m,
                    7.0m,
                    eval.ChemistryStatus,
                    eval.KnownIons,
                    eval.UnknownIons,
                    eval.IsPhKnown,
                    null,
                    null,
                    fixedNow,
                    fixedNow,
                    1L,
                    null
                )
            );
        }
    }

    private sealed class StyleRepoStub : IBeerStyleReadRepository
    {
        public Task<BeerStylePage> SearchStylesAsync(
            BeerStyleSearchQuery query,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(new BeerStylePage(query, [], 0, false));

        public Task<BeerStyleDetails?> GetStyleDetailsAsync(
            Guid beerStyleId,
            bool includeInactive,
            CancellationToken cancellationToken = default
        ) =>
            Task.FromResult<BeerStyleDetails?>(
                new BeerStyleDetails(
                    styleId,
                    "BJCP",
                    "2021",
                    "2021-v1",
                    "21A",
                    "American IPA",
                    null,
                    new BeerStyleRange(14.0m, 17.5m),
                    new BeerStyleRange(2.5m, 4.0m),
                    new BeerStyleRange(5.5m, 7.5m),
                    new BeerStyleRange(40m, 70m),
                    new BeerStyleRange(11.8m, 27.6m),
                    new BeerStyleWaterTargets(
                        new BeerStyleRange(50m, 150m),
                        new BeerStyleRange(0m, 30m),
                        new BeerStyleRange(0m, 50m),
                        new BeerStyleRange(20m, 75m),
                        new BeerStyleRange(100m, 250m),
                        new BeerStyleRange(0m, 50m),
                        "Hop"
                    ),
                    null,
                    true,
                    fixedNow
                )
            );
    }
}
