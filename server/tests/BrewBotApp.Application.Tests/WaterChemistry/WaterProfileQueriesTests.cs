using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Common.Validation;
using BrewBotApp.Application.WaterChemistry;
using BrewBotApp.Application.WaterChemistry.Models.Queries;
using BrewBotApp.Application.WaterChemistry.Models.Results;
using BrewBotApp.Application.WaterChemistry.Queries;
using BrewBotApp.BrewingCalculations.Water;

namespace BrewBotApp.Application.Tests.WaterChemistry;

public sealed class WaterProfileQueriesTests
{
    private static readonly Guid ownerA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid profileA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");

    [Fact]
    public void Constructor_null_arguments_throw()
    {
        var repo = new ReadRepositoryFake();
        var access = new QueryAccessService(new Actor(ownerA));
        var validator = new QueryRequestValidator();

        Assert.Throws<ArgumentNullException>(() =>
            new WaterProfileQueries(null!, access, validator)
        );
        Assert.Throws<ArgumentNullException>(() => new WaterProfileQueries(repo, null!, validator));
        Assert.Throws<ArgumentNullException>(() => new WaterProfileQueries(repo, access, null!));
    }

    [Fact]
    public async Task Cancellation_precedes_authentication_and_validation()
    {
        var repo = new ReadRepositoryFake();
        var sut = CreateSut(repo, Guid.Empty);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sut.ListProfilesAsync(null!, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sut.GetProfileDetailsAsync(null!, cts.Token)
        );
        Assert.Empty(repo.ListCalls);
        Assert.Empty(repo.DetailCalls);
    }

    [Fact]
    public async Task Unauthenticated_actor_precedes_validation_and_repository()
    {
        var repo = new ReadRepositoryFake();
        var sut = CreateSut(repo, Guid.Empty);

        Assert.Equal(
            new QueryError(QueryFailureKind.AuthenticationRequired),
            (await sut.ListProfilesAsync(null!)).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.AuthenticationRequired),
            (await sut.GetProfileDetailsAsync(null!)).Error
        );
        Assert.Empty(repo.ListCalls);
        Assert.Empty(repo.DetailCalls);
    }

    [Fact]
    public async Task ListProfilesAsync_validates_pagination_and_text_filters()
    {
        var repo = new ReadRepositoryFake();
        var sut = CreateSut(repo, ownerA);

        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "query"),
            (await sut.ListProfilesAsync(null!)).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "Offset"),
            (await sut.ListProfilesAsync(new WaterProfileListQuery(Offset: -1))).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "Limit"),
            (await sut.ListProfilesAsync(new WaterProfileListQuery(Limit: 0))).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "Limit"),
            (await sut.ListProfilesAsync(new WaterProfileListQuery(Limit: 201))).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "Text"),
            (await sut.ListProfilesAsync(new WaterProfileListQuery(Text: "bad\0text"))).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "Text"),
            (
                await sut.ListProfilesAsync(new WaterProfileListQuery(Text: new string('a', 201)))
            ).Error
        );
        Assert.Empty(repo.ListCalls);
    }

    [Fact]
    public async Task ListProfilesAsync_normalizes_text_and_forwards_owner_and_archive_flag()
    {
        var repo = new ReadRepositoryFake();
        var sut = CreateSut(repo, ownerA);

        var blankTextResult = await sut.ListProfilesAsync(
            new WaterProfileListQuery(Text: "   ", IncludeArchived: true, Offset: 10, Limit: 25)
        );
        Assert.True(blankTextResult.IsSuccess);

        var trimmedTextResult = await sut.ListProfilesAsync(
            new WaterProfileListQuery(Text: "  RO Water  ")
        );
        Assert.True(trimmedTextResult.IsSuccess);

        Assert.Collection(
            repo.ListCalls,
            call =>
            {
                Assert.Equal(ownerA, call.OwnerId);
                Assert.Null(call.Query.Text);
                Assert.True(call.Query.IncludeArchived);
                Assert.Equal(10, call.Query.Offset);
                Assert.Equal(25, call.Query.Limit);
            },
            call =>
            {
                Assert.Equal(ownerA, call.OwnerId);
                Assert.Equal("RO Water", call.Query.Text);
                Assert.False(call.Query.IncludeArchived);
                Assert.Equal(0, call.Query.Offset);
                Assert.Equal(50, call.Query.Limit);
            }
        );
    }

    [Fact]
    public async Task GetProfileDetailsAsync_validates_id_and_maps_missing_to_NotFound()
    {
        var repo = new ReadRepositoryFake();
        var sut = CreateSut(repo, ownerA);

        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "query"),
            (await sut.GetProfileDetailsAsync(null!)).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "WaterProfileId"),
            (await sut.GetProfileDetailsAsync(new WaterProfileDetailsQuery(Guid.Empty))).Error
        );

        var missing = await sut.GetProfileDetailsAsync(
            new WaterProfileDetailsQuery(profileA, IncludeArchived: true)
        );
        Assert.Equal(new QueryError(QueryFailureKind.NotFound, "WaterProfile"), missing.Error);
        var call = Assert.Single(repo.DetailCalls);
        Assert.Equal(ownerA, call.OwnerId);
        Assert.Equal(profileA, call.WaterProfileId);
        Assert.True(call.IncludeArchived);
    }

    [Fact]
    public async Task GetProfileDetailsAsync_returns_found_details_with_completeness_metadata()
    {
        var now = new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
        var (status, known, unknown, isPhKnown) = WaterProfileChemistryEvaluator.Evaluate(
            0m,
            0m,
            0m,
            0m,
            0m,
            0m,
            7.0m
        );
        var details = new WaterProfileDetails(
            profileA,
            "RO Water",
            0m,
            0m,
            0m,
            0m,
            0m,
            0m,
            7.0m,
            status,
            known,
            unknown,
            isPhKnown,
            null,
            "Confirmed zero ppm RO water",
            now,
            now,
            1L,
            null
        );

        var repo = new ReadRepositoryFake { DetailResult = details };
        var sut = CreateSut(repo, ownerA);

        var result = await sut.GetProfileDetailsAsync(new WaterProfileDetailsQuery(profileA));
        Assert.True(result.IsSuccess);
        Assert.Equal(WaterSourceStatus.Known, result.Value!.ChemistryStatus);
        Assert.Equal(6, result.Value.KnownIons.Count);
        Assert.Empty(result.Value.UnknownIons);
        Assert.True(result.Value.IsPhKnown);
    }

    [Fact]
    public void ChemistryEvaluator_treats_ph_only_as_UnknownSource_and_partial_ions_as_PartialSource()
    {
        var phOnly = WaterProfileChemistryEvaluator.Evaluate(
            null,
            null,
            null,
            null,
            null,
            null,
            7.4m
        );
        Assert.Equal(WaterSourceStatus.UnknownSource, phOnly.ChemistryStatus);
        Assert.Empty(phOnly.KnownIons);
        Assert.Equal(["Ca", "Mg", "Na", "Cl", "SO4", "HCO3"], phOnly.UnknownIons);
        Assert.True(phOnly.IsPhKnown);

        var partial = WaterProfileChemistryEvaluator.Evaluate(
            50m,
            null,
            0m,
            null,
            100m,
            null,
            null
        );
        Assert.Equal(WaterSourceStatus.PartialSource, partial.ChemistryStatus);
        Assert.Equal(["Ca", "Na", "SO4"], partial.KnownIons);
        Assert.Equal(["Mg", "Cl", "HCO3"], partial.UnknownIons);
        Assert.False(partial.IsPhKnown);
    }

    private static WaterProfileQueries CreateSut(ReadRepositoryFake repo, Guid actorId) =>
        new(repo, new QueryAccessService(new Actor(actorId)), new QueryRequestValidator());

    private sealed class Actor(Guid userId) : IApplicationActorContext
    {
        public Guid UserId { get; } = userId;

        public bool CanMutateDomain => false;
    }

    private sealed class ReadRepositoryFake : IWaterProfileReadRepository
    {
        public List<(Guid OwnerId, WaterProfileListQuery Query)> ListCalls { get; } = [];
        public List<(
            Guid OwnerId,
            Guid WaterProfileId,
            bool IncludeArchived
        )> DetailCalls { get; } = [];
        public WaterProfileDetails? DetailResult { get; init; }

        public Task<WaterProfilePage> ListProfilesAsync(
            Guid ownerId,
            WaterProfileListQuery query,
            CancellationToken cancellationToken = default
        )
        {
            this.ListCalls.Add((ownerId, query));
            return Task.FromResult(new WaterProfilePage(query, [], 0, false));
        }

        public Task<WaterProfileDetails?> GetProfileDetailsAsync(
            Guid ownerId,
            Guid waterProfileId,
            bool includeArchived,
            CancellationToken cancellationToken = default
        )
        {
            this.DetailCalls.Add((ownerId, waterProfileId, includeArchived));
            return Task.FromResult(this.DetailResult);
        }
    }
}
