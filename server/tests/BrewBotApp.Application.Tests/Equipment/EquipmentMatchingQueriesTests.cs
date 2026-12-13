using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Equipment;
using BrewBotApp.Application.Equipment.Models.Queries;
using BrewBotApp.Application.Equipment.Models.Results;
using BrewBotApp.Application.Equipment.Queries;
using BrewBotApp.BrewingCalculations.Volumes;

namespace BrewBotApp.Application.Tests.Equipment;

public sealed class EquipmentMatchingQueriesTests
{
    private static readonly Guid ownerA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly DateTimeOffset baseTime = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Constructor_null_arguments_throw()
    {
        var repo = new MatchingRepositoryFake();
        var calc = new BrewVolumeAndEquipmentCalculator();
        var access = new QueryAccessService(new Actor(ownerA));

        Assert.Throws<ArgumentNullException>(() =>
            new EquipmentMatchingQueries(null!, calc, access)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new EquipmentMatchingQueries(repo, null!, access)
        );
        Assert.Throws<ArgumentNullException>(() => new EquipmentMatchingQueries(repo, calc, null!));
    }

    [Fact]
    public async Task Cancellation_precedes_authentication_and_validation()
    {
        var repo = new MatchingRepositoryFake();
        var sut = CreateSut(repo, Guid.Empty);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sut.MatchEquipmentAsync(null!, cts.Token)
        );
        Assert.Empty(repo.Calls);
    }

    [Fact]
    public async Task Unauthenticated_actor_precedes_validation_and_repository()
    {
        var repo = new MatchingRepositoryFake();
        var sut = CreateSut(repo, Guid.Empty);

        var res = await sut.MatchEquipmentAsync(new EquipmentMatchQuery());
        Assert.Equal(QueryFailureKind.AuthenticationRequired, res.Error?.Kind);
        Assert.Empty(repo.Calls);
    }

    [Theory]
    [InlineData("query-null", "query")]
    [InlineData("no-requirements", "query")]
    [InlineData("kind-invalid", "Kind")]
    [InlineData("mash-negative", "MashTotalVolumeWithGrainMl")]
    [InlineData("preboil-negative", "PreBoilMl")]
    [InlineData("postboil-hot-negative", "PostBoilHotMl")]
    [InlineData("postboil-negative", "PostBoilMl")]
    [InlineData("fermenter-negative", "IntoFermenterMl")]
    [InlineData("power-zero", "MinimumPowerWatts")]
    [InlineData("power-negative", "MinimumPowerWatts")]
    public async Task Validation_rejects_missing_requirements_and_invalid_inputs(
        string scenario,
        string expectedField
    )
    {
        var repo = new MatchingRepositoryFake();
        var sut = CreateSut(repo, ownerA);

        var query = scenario switch
        {
            "query-null" => null!,
            "no-requirements" => new EquipmentMatchQuery(Kind: "Kettle"),
            "kind-invalid" => new EquipmentMatchQuery(Kind: "Boiler", PreBoilMl: 25000m),
            "mash-negative" => new EquipmentMatchQuery(MashTotalVolumeWithGrainMl: -1m),
            "preboil-negative" => new EquipmentMatchQuery(PreBoilMl: -0.1m),
            "postboil-hot-negative" => new EquipmentMatchQuery(PostBoilHotMl: -1m),
            "postboil-negative" => new EquipmentMatchQuery(PostBoilMl: -1m),
            "fermenter-negative" => new EquipmentMatchQuery(IntoFermenterMl: -1m),
            "power-zero" => new EquipmentMatchQuery(MinimumPowerWatts: 0),
            "power-negative" => new EquipmentMatchQuery(MinimumPowerWatts: -100),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
        };

        var res = await sut.MatchEquipmentAsync(query);
        Assert.False(res.IsSuccess);
        Assert.Equal(new QueryError(QueryFailureKind.InvalidRequest, expectedField), res.Error);
        Assert.Empty(repo.Calls);
    }

    [Fact]
    public async Task Evaluates_suitability_soft_recommended_warning_unknown_limits_occupancy_and_ranking()
    {
        var idSuitableFree = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var idRecommendedWarn = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var idUnknownLimits = Guid.Parse("00000000-0000-0000-0000-000000000003");
        var idOccupied = Guid.Parse("00000000-0000-0000-0000-000000000004");
        var idExceedsPower = Guid.Parse("00000000-0000-0000-0000-000000000005");
        var idFaulty = Guid.Parse("00000000-0000-0000-0000-000000000006");

        var repo = new MatchingRepositoryFake
        {
            CandidatesToReturn =
            [
                Candidate(
                    idFaulty,
                    "Kettle",
                    "Faulty Kettle",
                    "Faulty",
                    workingMinMl: 10000m,
                    workingMaxMl: 40000m,
                    powers: [3000]
                ),
                Candidate(
                    idExceedsPower,
                    "Kettle",
                    "Low Power Kettle",
                    "Serviceable",
                    workingMinMl: 10000m,
                    workingMaxMl: 40000m,
                    powers: [1500]
                ),
                Candidate(
                    idOccupied,
                    "Kettle",
                    "Occupied Kettle",
                    "Serviceable",
                    workingMinMl: 10000m,
                    workingMaxMl: 40000m,
                    powers: [3000],
                    occupancies:
                    [
                        new EquipmentOccupancySummary(
                            Guid.NewGuid(),
                            Guid.NewGuid(),
                            Guid.NewGuid(),
                            "IPA Brew",
                            "Brewing",
                            "Kettle",
                            baseTime
                        ),
                    ]
                ),
                Candidate(idUnknownLimits, "Kettle", "Unknown Specs Kettle", "Unknown", powers: []),
                Candidate(
                    idRecommendedWarn,
                    "Kettle",
                    "Tight Kettle",
                    "Serviceable",
                    workingMinMl: 10000m,
                    workingRecommendedMl: 25000m,
                    workingMaxMl: 35000m,
                    powers: [2500]
                ),
                Candidate(
                    idSuitableFree,
                    "Kettle",
                    "Ideal Kettle",
                    "Serviceable",
                    workingMinMl: 10000m,
                    workingRecommendedMl: 30000m,
                    workingMaxMl: 40000m,
                    powers: [3500]
                ),
            ],
        };

        var sut = CreateSut(repo, ownerA);
        var res = await sut.MatchEquipmentAsync(
            new EquipmentMatchQuery(
                Kind: " kettle ",
                PreBoilMl: 28000m,
                MinimumPowerWatts: 2000,
                IncludeUnserviceable: true
            )
        );

        Assert.True(res.IsSuccess);
        Assert.Equal("Kettle", res.Value!.Query.Kind);

        var ranked = res.Value.Candidates;
        Assert.Equal(6, ranked.Count);

        // 1. Ideal Kettle -> Suitable
        Assert.Equal(idSuitableFree, ranked[0].Equipment.EquipmentId);
        Assert.Equal(EquipmentMatchSuitability.Suitable, ranked[0].Suitability);
        Assert.False(ranked[0].HasUnknownLimits);
        Assert.False(ranked[0].HasUnknownPower);
        Assert.Empty(ranked[0].Violations);
        Assert.Empty(ranked[0].Warnings);

        // 2..4. SuitableWithWarnings exact order: free Serviceable (Tight Kettle) -> free Unknown (Unknown Specs Kettle) -> occupied Serviceable (Occupied Kettle)
        Assert.Equal(idRecommendedWarn, ranked[1].Equipment.EquipmentId);
        Assert.Equal(EquipmentMatchSuitability.SuitableWithWarnings, ranked[1].Suitability);
        Assert.Empty(ranked[1].Violations); // Recommended volume exceedance is soft warning!
        Assert.Contains(ranked[1].Warnings, w => w.Contains("KettleRecommendedVolumeExceeded"));

        Assert.Equal(idUnknownLimits, ranked[2].Equipment.EquipmentId);
        Assert.Equal(EquipmentMatchSuitability.SuitableWithWarnings, ranked[2].Suitability);
        Assert.True(ranked[2].HasUnknownLimits);
        Assert.True(ranked[2].HasUnknownPower);
        Assert.Contains(ranked[2].Warnings, w => w.Contains("OperationalStatusUnknown"));

        Assert.Equal(idOccupied, ranked[3].Equipment.EquipmentId);
        Assert.Equal(EquipmentMatchSuitability.SuitableWithWarnings, ranked[3].Suitability);
        Assert.Contains(ranked[3].Warnings, w => w.Contains("EquipmentOccupied"));

        // 5. Low Power Kettle -> ExceedsLimits
        Assert.Equal(idExceedsPower, ranked[4].Equipment.EquipmentId);
        Assert.Equal(EquipmentMatchSuitability.ExceedsLimits, ranked[4].Suitability);
        var powerViolation = Assert.Single(ranked[4].Violations);
        Assert.Equal("InsufficientHeatingPower", powerViolation.Code);
        Assert.Equal("W", powerViolation.Unit);
        Assert.Equal(1500m, powerViolation.ActualValue);
        Assert.Equal(2000m, powerViolation.LimitValue);
        Assert.Equal(-500m, powerViolation.DeltaValue);

        // 6. Faulty Kettle -> Unserviceable
        Assert.Equal(idFaulty, ranked[5].Equipment.EquipmentId);
        Assert.Equal(EquipmentMatchSuitability.Unserviceable, ranked[5].Suitability);
        Assert.Contains(ranked[5].Warnings, w => w.Contains("EquipmentFaulty"));
    }

    [Fact]
    public async Task Preserves_zero_limits_and_flags_fermenter_exceedance_without_calculator_rejection()
    {
        var zeroMaxKettle = Guid.Parse("00000000-0000-0000-0000-000000000010");
        var fermenter = Guid.Parse("00000000-0000-0000-0000-000000000011");

        var repo = new MatchingRepositoryFake
        {
            CandidatesToReturn =
            [
                Candidate(
                    zeroMaxKettle,
                    "Kettle",
                    "Zero Cap Kettle",
                    "Serviceable",
                    capacityMl: 0m,
                    workingMaxMl: 0m
                ),
                Candidate(
                    fermenter,
                    "Fermenter",
                    "Small Carboy",
                    "Serviceable",
                    fermentationMaxMl: 20000m
                ),
            ],
        };

        var sut = CreateSut(repo, ownerA);
        var res = await sut.MatchEquipmentAsync(
            new EquipmentMatchQuery(PreBoilMl: 5000m, IntoFermenterMl: 22000m)
        );

        Assert.True(res.IsSuccess);
        var kettleMatch = res.Value!.Candidates.Single(c =>
            c.Equipment.EquipmentId == zeroMaxKettle
        );
        Assert.Equal(EquipmentMatchSuitability.ExceedsLimits, kettleMatch.Suitability);
        Assert.Contains(
            kettleMatch.Violations,
            v => v.Code == "KettleCapacityExceeded" && v.LimitValue == 0m
        );

        var fermMatch = res.Value.Candidates.Single(c => c.Equipment.EquipmentId == fermenter);
        Assert.Equal(EquipmentMatchSuitability.ExceedsLimits, fermMatch.Suitability);
        Assert.Contains(fermMatch.Violations, v => v.Code == "FermenterCapacityExceeded");
    }

    [Fact]
    public async Task Evaluates_below_minimum_working_mash_tun_exceeded_and_capacity_fallback()
    {
        var kettleLowVol = Guid.Parse("00000000-0000-0000-0000-000000000020");
        var fermCapFallback = Guid.Parse("00000000-0000-0000-0000-000000000021");

        var repo = new MatchingRepositoryFake
        {
            CandidatesToReturn =
            [
                Candidate(
                    kettleLowVol,
                    "Kettle",
                    "Large Mash Kettle",
                    "Serviceable",
                    capacityMl: 25000m,
                    workingMinMl: 12000m
                ),
                Candidate(
                    fermCapFallback,
                    "Fermenter",
                    "Bucket 20L",
                    "Serviceable",
                    capacityMl: 20000m
                ),
            ],
        };

        var sut = CreateSut(repo, ownerA);
        var res = await sut.MatchEquipmentAsync(
            new EquipmentMatchQuery(
                MashTotalVolumeWithGrainMl: 28000m,
                PreBoilMl: 8000m,
                IntoFermenterMl: 21000m
            )
        );

        Assert.True(res.IsSuccess);
        var k = res.Value!.Candidates.Single(c => c.Equipment.EquipmentId == kettleLowVol);
        Assert.Equal(EquipmentMatchSuitability.ExceedsLimits, k.Suitability);
        Assert.Contains(k.Violations, v => v.Code == "MashTunCapacityExceeded");
        Assert.Contains(k.Violations, v => v.Code == "KettleBelowMinimumWorkingVolume");

        var f = res.Value.Candidates.Single(c => c.Equipment.EquipmentId == fermCapFallback);
        Assert.Equal(EquipmentMatchSuitability.ExceedsLimits, f.Suitability);
        Assert.Contains(
            f.Violations,
            v => v.Code == "FermenterCapacityExceeded" && v.LimitValue == 20000m
        );
    }

    [Fact]
    public async Task Cross_kind_combined_query_rates_both_suitable_and_catches_edge_cases()
    {
        var kettleId = Guid.Parse("00000000-0000-0000-0000-000000000030");
        var fermenterId = Guid.Parse("00000000-0000-0000-0000-000000000031");
        var minOnlyKettleId = Guid.Parse("00000000-0000-0000-0000-000000000032");
        var zeroRecKettleId = Guid.Parse("00000000-0000-0000-0000-000000000033");
        var inconsistentKettleId = Guid.Parse("00000000-0000-0000-0000-000000000034");
        var maintenanceKettleId = Guid.Parse("00000000-0000-0000-0000-000000000035");

        var repo = new MatchingRepositoryFake
        {
            CandidatesToReturn =
            [
                Candidate(
                    kettleId,
                    "Kettle",
                    "A-Kettle 35",
                    "Serviceable",
                    workingMinMl: 10000m,
                    workingMaxMl: 35000m
                ),
                Candidate(
                    fermenterId,
                    "Fermenter",
                    "B-Fermenter 30",
                    "Serviceable",
                    capacityMl: 30000m,
                    fermentationMaxMl: 25000m
                ),
                Candidate(
                    minOnlyKettleId,
                    "Kettle",
                    "C-MinOnly Kettle",
                    "Serviceable",
                    workingMinMl: 5000m
                ),
                Candidate(
                    zeroRecKettleId,
                    "Kettle",
                    "D-ZeroRec Kettle",
                    "Serviceable",
                    workingRecommendedMl: 0m,
                    workingMaxMl: 25000m
                ),
                Candidate(
                    inconsistentKettleId,
                    "Kettle",
                    "E-Inconsistent Kettle",
                    "Serviceable",
                    workingRecommendedMl: 35000m,
                    workingMaxMl: 25000m
                ),
                Candidate(
                    maintenanceKettleId,
                    "Kettle",
                    "F-Maint Kettle",
                    "Maintenance",
                    workingMaxMl: 40000m
                ),
            ],
        };

        var sut = CreateSut(repo, ownerA);
        var res = await sut.MatchEquipmentAsync(
            new EquipmentMatchQuery(
                MashTotalVolumeWithGrainMl: 24000m,
                PreBoilMl: 28000m,
                IntoFermenterMl: 22000m
            )
        );

        Assert.True(res.IsSuccess);
        var candidates = res.Value!.Candidates;

        // Both Kettle and Fermenter are Suitable on a combined plan query
        var k = candidates.Single(c => c.Equipment.EquipmentId == kettleId);
        Assert.Equal(EquipmentMatchSuitability.Suitable, k.Suitability);
        Assert.False(k.HasUnknownLimits);

        var f = candidates.Single(c => c.Equipment.EquipmentId == fermenterId);
        Assert.Equal(EquipmentMatchSuitability.Suitable, f.Suitability);
        Assert.False(f.HasUnknownLimits);
        Assert.Empty(f.Violations); // PreBoilMl 28000 must NOT trip fermenter's CapacityMl 30000 / WorkingMaxMl

        // WorkingMinMl-only kettle has unknown upper limit -> SuitableWithWarnings
        var minOnly = candidates.Single(c => c.Equipment.EquipmentId == minOnlyKettleId);
        Assert.Equal(EquipmentMatchSuitability.SuitableWithWarnings, minOnly.Suitability);
        Assert.True(minOnly.HasUnknownLimits);
        Assert.Contains(
            minOnly.Warnings,
            w => w.StartsWith("UnknownEquipmentLimits:", StringComparison.Ordinal)
        );

        // WorkingRecommendedMl == 0m with PreBoilMl > WorkingMaxMl emits only hard violation, not duplicate soft warning
        var zeroRec = candidates.Single(c => c.Equipment.EquipmentId == zeroRecKettleId);
        Assert.Equal(EquipmentMatchSuitability.ExceedsLimits, zeroRec.Suitability);
        Assert.Contains(zeroRec.Violations, v => v.Code == "KettleCapacityExceeded");
        Assert.DoesNotContain(
            zeroRec.Warnings,
            w => w.StartsWith("KettleRecommendedVolumeExceeded:", StringComparison.Ordinal)
        );

        // Inconsistent DB limits still catch hard KettleCapacityExceeded + surface InconsistentEquipmentLimits warning
        var inconsistent = candidates.Single(c => c.Equipment.EquipmentId == inconsistentKettleId);
        Assert.Equal(EquipmentMatchSuitability.ExceedsLimits, inconsistent.Suitability);
        Assert.True(inconsistent.HasUnknownLimits);
        Assert.Contains(
            inconsistent.Warnings,
            w => w.StartsWith("InconsistentEquipmentLimits:", StringComparison.Ordinal)
        );
        Assert.Contains(inconsistent.Violations, v => v.Code == "KettleCapacityExceeded");

        // Maintenance is Unserviceable
        var maint = candidates.Single(c => c.Equipment.EquipmentId == maintenanceKettleId);
        Assert.Equal(EquipmentMatchSuitability.Unserviceable, maint.Suitability);
        Assert.Contains(
            maint.Warnings,
            w => w.StartsWith("EquipmentInMaintenance:", StringComparison.Ordinal)
        );
    }

    private static EquipmentMatchCandidateRecord Candidate(
        Guid id,
        string kind,
        string name,
        string status,
        decimal? capacityMl = null,
        decimal? workingMinMl = null,
        decimal? workingRecommendedMl = null,
        decimal? workingMaxMl = null,
        decimal? fermentationMaxMl = null,
        int[]? powers = null,
        EquipmentOccupancySummary[]? occupancies = null
    ) =>
        new(
            new EquipmentSummary(
                id,
                kind,
                name,
                status,
                null,
                capacityMl,
                workingMinMl,
                workingRecommendedMl,
                workingMaxMl,
                fermentationMaxMl,
                baseTime,
                baseTime,
                null
            ),
            null,
            (powers ?? [])
                .Select(w => new EquipmentPower(Guid.NewGuid(), w, baseTime, baseTime, 1L, null))
                .ToList(),
            occupancies ?? []
        );

    private static EquipmentMatchingQueries CreateSut(MatchingRepositoryFake repo, Guid userId) =>
        new(
            repo,
            new BrewVolumeAndEquipmentCalculator(),
            new QueryAccessService(new Actor(userId))
        );

    private sealed class Actor(Guid userId) : IApplicationActorContext
    {
        public Guid UserId { get; } = userId;

        public bool CanMutateDomain => false;
    }

    private sealed class MatchingRepositoryFake : IEquipmentMatchingRepository
    {
        public List<(Guid OwnerId, string? Kind, bool IncludeUnserviceable)> Calls { get; } = [];
        public IReadOnlyList<EquipmentMatchCandidateRecord> CandidatesToReturn { get; set; } = [];

        public Task<IReadOnlyList<EquipmentMatchCandidateRecord>> GetCandidatesAsync(
            Guid ownerId,
            string? kind,
            bool includeUnserviceable,
            CancellationToken cancellationToken = default
        )
        {
            this.Calls.Add((ownerId, kind, includeUnserviceable));
            return Task.FromResult(this.CandidatesToReturn);
        }
    }
}
