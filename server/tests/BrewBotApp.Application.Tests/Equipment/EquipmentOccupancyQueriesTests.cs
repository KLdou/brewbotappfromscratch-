using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Common.Validation;
using BrewBotApp.Application.Equipment;
using BrewBotApp.Application.Equipment.Models.Queries;
using BrewBotApp.Application.Equipment.Models.Results;
using BrewBotApp.Application.Equipment.Queries;

namespace BrewBotApp.Application.Tests.Equipment;

public sealed class EquipmentOccupancyQueriesTests
{
    private static readonly Guid ownerA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid equipmentA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

    [Fact]
    public void Constructor_null_arguments_throw()
    {
        var repo = new OccupancyRepositoryFake();
        var access = new QueryAccessService(new Actor(ownerA));
        var validator = new QueryRequestValidator();

        Assert.Throws<ArgumentNullException>(() =>
            new EquipmentOccupancyQueries(null!, access, validator)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new EquipmentOccupancyQueries(repo, null!, validator)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new EquipmentOccupancyQueries(repo, access, null!)
        );
    }

    [Fact]
    public async Task Cancellation_precedes_authentication_and_validation()
    {
        var repo = new OccupancyRepositoryFake();
        var sut = CreateSut(repo, Guid.Empty);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sut.ListOccupancyAsync(null!, cts.Token)
        );
        Assert.Empty(repo.Calls);
    }

    [Fact]
    public async Task Unauthenticated_actor_precedes_validation_and_repository()
    {
        var repo = new OccupancyRepositoryFake();
        var sut = CreateSut(repo, Guid.Empty);

        var res = await sut.ListOccupancyAsync(new EquipmentOccupancyQuery(Offset: -1));
        Assert.Equal(QueryFailureKind.AuthenticationRequired, res.Error?.Kind);
        Assert.Empty(repo.Calls);
    }

    [Theory]
    [InlineData("query-null", "query")]
    [InlineData("offset-negative", "Offset")]
    [InlineData("limit-zero", "Limit")]
    [InlineData("limit-over-200", "Limit")]
    [InlineData("equipment-empty", "EquipmentId")]
    [InlineData("kind-invalid", "Kind")]
    public async Task Validation_enforces_exact_field_precedence(
        string scenario,
        string expectedField
    )
    {
        var repo = new OccupancyRepositoryFake();
        var sut = CreateSut(repo, ownerA);

        var query = scenario switch
        {
            "query-null" => null!,
            "offset-negative" => new EquipmentOccupancyQuery(Offset: -1),
            "limit-zero" => new EquipmentOccupancyQuery(Limit: 0),
            "limit-over-200" => new EquipmentOccupancyQuery(Limit: 201),
            "equipment-empty" => new EquipmentOccupancyQuery(EquipmentId: Guid.Empty),
            "kind-invalid" => new EquipmentOccupancyQuery(Kind: "Boiler"),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
        };

        var res = await sut.ListOccupancyAsync(query);
        Assert.False(res.IsSuccess);
        Assert.Equal(new QueryError(QueryFailureKind.InvalidRequest, expectedField), res.Error);
        Assert.Empty(repo.Calls);
    }

    [Fact]
    public async Task Default_query_keeps_include_archived_true_and_canonicalizes_kind()
    {
        var repo = new OccupancyRepositoryFake();
        var sut = CreateSut(repo, ownerA);

        var res = await sut.ListOccupancyAsync(
            new EquipmentOccupancyQuery(EquipmentId: equipmentA, Kind: "  fermenter ", Limit: 25)
        );

        Assert.True(res.IsSuccess);
        var (owner, normalized) = Assert.Single(repo.Calls);
        Assert.Equal(ownerA, owner);
        Assert.Equal(equipmentA, normalized.EquipmentId);
        Assert.Equal("Fermenter", normalized.Kind);
        Assert.True(normalized.IncludeArchivedEquipment);
        Assert.Equal(0, normalized.Offset);
        Assert.Equal(25, normalized.Limit);
    }

    private static EquipmentOccupancyQueries CreateSut(OccupancyRepositoryFake repo, Guid userId) =>
        new(repo, new QueryAccessService(new Actor(userId)), new QueryRequestValidator());

    private sealed class Actor(Guid userId) : IApplicationActorContext
    {
        public Guid UserId { get; } = userId;

        public bool CanMutateDomain => false;
    }

    private sealed class OccupancyRepositoryFake : IEquipmentOccupancyRepository
    {
        public List<(Guid OwnerId, EquipmentOccupancyQuery Query)> Calls { get; } = [];

        public Task<QueryResult<EquipmentOccupancyPage>> ListOccupancyAsync(
            Guid ownerId,
            EquipmentOccupancyQuery query,
            CancellationToken cancellationToken = default
        )
        {
            this.Calls.Add((ownerId, query));
            return Task.FromResult(
                QueryResult<EquipmentOccupancyPage>.Success(
                    new EquipmentOccupancyPage(query, [], 0, false)
                )
            );
        }
    }
}
