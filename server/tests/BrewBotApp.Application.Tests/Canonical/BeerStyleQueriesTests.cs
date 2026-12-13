using BrewBotApp.Application.Canonical;
using BrewBotApp.Application.Canonical.Models.Queries;
using BrewBotApp.Application.Canonical.Models.Results;
using BrewBotApp.Application.Canonical.Queries;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Common.Validation;

namespace BrewBotApp.Application.Tests.Canonical;

public sealed class BeerStyleQueriesTests
{
    private static readonly Guid actorId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid styleId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");

    [Fact]
    public void Constructor_null_arguments_throw()
    {
        var repo = new StyleRepositoryFake();
        var access = new QueryAccessService(new Actor(actorId));
        var validator = new QueryRequestValidator();

        Assert.Throws<ArgumentNullException>(() => new BeerStyleQueries(null!, access, validator));
        Assert.Throws<ArgumentNullException>(() => new BeerStyleQueries(repo, null!, validator));
        Assert.Throws<ArgumentNullException>(() => new BeerStyleQueries(repo, access, null!));
    }

    [Fact]
    public async Task Cancellation_precedes_authentication_and_validation()
    {
        var repo = new StyleRepositoryFake();
        var sut = CreateSut(repo, Guid.Empty);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sut.SearchStylesAsync(null!, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sut.GetStyleDetailsAsync(null!, cts.Token)
        );
        Assert.Empty(repo.SearchCalls);
        Assert.Empty(repo.DetailCalls);
    }

    [Fact]
    public async Task Unauthenticated_actor_precedes_validation_and_repository()
    {
        var repo = new StyleRepositoryFake();
        var sut = CreateSut(repo, Guid.Empty);

        Assert.Equal(
            new QueryError(QueryFailureKind.AuthenticationRequired),
            (await sut.SearchStylesAsync(null!)).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.AuthenticationRequired),
            (await sut.GetStyleDetailsAsync(null!)).Error
        );
        Assert.Empty(repo.SearchCalls);
        Assert.Empty(repo.DetailCalls);
    }

    [Fact]
    public async Task SearchStylesAsync_validates_pagination_and_text_fields()
    {
        var repo = new StyleRepositoryFake();
        var sut = CreateSut(repo, actorId);

        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "query"),
            (await sut.SearchStylesAsync(null!)).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "Offset"),
            (await sut.SearchStylesAsync(new BeerStyleSearchQuery(Offset: -1))).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "Limit"),
            (await sut.SearchStylesAsync(new BeerStyleSearchQuery(Limit: 0))).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "Limit"),
            (await sut.SearchStylesAsync(new BeerStyleSearchQuery(Limit: 201))).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "Text"),
            (
                await sut.SearchStylesAsync(new BeerStyleSearchQuery(Text: new string('x', 201)))
            ).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "Text"),
            (await sut.SearchStylesAsync(new BeerStyleSearchQuery(Text: "bad\0"))).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "Standard"),
            (
                await sut.SearchStylesAsync(
                    new BeerStyleSearchQuery(Standard: new string('s', 101))
                )
            ).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "Standard"),
            (await sut.SearchStylesAsync(new BeerStyleSearchQuery(Standard: "BJCP\0"))).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "StandardVersion"),
            (
                await sut.SearchStylesAsync(
                    new BeerStyleSearchQuery(StandardVersion: new string('v', 101))
                )
            ).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "StandardVersion"),
            (await sut.SearchStylesAsync(new BeerStyleSearchQuery(StandardVersion: "2021\0"))).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "Code"),
            (
                await sut.SearchStylesAsync(new BeerStyleSearchQuery(Code: new string('c', 101)))
            ).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "Code"),
            (await sut.SearchStylesAsync(new BeerStyleSearchQuery(Code: "3B\0"))).Error
        );

        // Multi-error precedence: Offset -> Limit -> Text -> Standard -> StandardVersion -> Code
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "Offset"),
            (
                await sut.SearchStylesAsync(
                    new BeerStyleSearchQuery(
                        Text: "bad\0",
                        Standard: "bad\0",
                        StandardVersion: "bad\0",
                        Code: "bad\0",
                        Offset: -1,
                        Limit: 0
                    )
                )
            ).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "Limit"),
            (
                await sut.SearchStylesAsync(
                    new BeerStyleSearchQuery(
                        Text: "bad\0",
                        Standard: "bad\0",
                        StandardVersion: "bad\0",
                        Code: "bad\0",
                        Offset: 0,
                        Limit: 201
                    )
                )
            ).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "Text"),
            (
                await sut.SearchStylesAsync(
                    new BeerStyleSearchQuery(
                        Text: "bad\0",
                        Standard: "bad\0",
                        StandardVersion: "bad\0",
                        Code: "bad\0"
                    )
                )
            ).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "Standard"),
            (
                await sut.SearchStylesAsync(
                    new BeerStyleSearchQuery(
                        Text: "ok",
                        Standard: "bad\0",
                        StandardVersion: "bad\0",
                        Code: "bad\0"
                    )
                )
            ).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "StandardVersion"),
            (
                await sut.SearchStylesAsync(
                    new BeerStyleSearchQuery(
                        Text: "ok",
                        Standard: "BJCP",
                        StandardVersion: "bad\0",
                        Code: "bad\0"
                    )
                )
            ).Error
        );
        Assert.Empty(repo.SearchCalls);
    }

    [Fact]
    public async Task SearchStylesAsync_normalizes_whitespace_and_passes_through_page()
    {
        var repo = new StyleRepositoryFake();
        var sut = CreateSut(repo, actorId);

        var res = await sut.SearchStylesAsync(
            new BeerStyleSearchQuery(
                Text: "  pilsner ",
                Standard: " bjcp ",
                StandardVersion: "  ",
                Code: " 3B ",
                IncludeInactive: true,
                Offset: 2,
                Limit: 200
            )
        );
        Assert.True(res.IsSuccess);
        var call = Assert.Single(repo.SearchCalls);
        Assert.Equal("pilsner", call.Text);
        Assert.Equal("bjcp", call.Standard);
        Assert.Null(call.StandardVersion);
        Assert.Equal("3B", call.Code);
        Assert.True(call.IncludeInactive);
        Assert.Equal(2, call.Offset);
        Assert.Equal(200, call.Limit);

        repo.SearchCalls.Clear();
        var allWhitespace = await sut.SearchStylesAsync(
            new BeerStyleSearchQuery(
                Text: "   ",
                Standard: "   ",
                StandardVersion: "   ",
                Code: "   "
            )
        );
        Assert.True(allWhitespace.IsSuccess);
        var wsCall = Assert.Single(repo.SearchCalls);
        Assert.Null(wsCall.Text);
        Assert.Null(wsCall.Standard);
        Assert.Null(wsCall.StandardVersion);
        Assert.Null(wsCall.Code);

        repo.SearchCalls.Clear();
        var maxLengths = await sut.SearchStylesAsync(
            new BeerStyleSearchQuery(
                Text: new string('t', 200),
                Standard: new string('s', 100),
                StandardVersion: new string('v', 100),
                Code: new string('c', 100),
                Limit: 1
            )
        );
        Assert.True(maxLengths.IsSuccess);
        var maxCall = Assert.Single(repo.SearchCalls);
        Assert.Equal(200, maxCall.Text!.Length);
        Assert.Equal(100, maxCall.Standard!.Length);
        Assert.Equal(100, maxCall.StandardVersion!.Length);
        Assert.Equal(100, maxCall.Code!.Length);
    }

    [Fact]
    public async Task GetStyleDetailsAsync_validates_id_maps_not_found_and_returns_details()
    {
        var repo = new StyleRepositoryFake();
        var sut = CreateSut(repo, actorId);

        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "query"),
            (await sut.GetStyleDetailsAsync(null!)).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "BeerStyleId"),
            (await sut.GetStyleDetailsAsync(new BeerStyleDetailsQuery(Guid.Empty))).Error
        );
        Assert.Empty(repo.DetailCalls);

        Assert.Equal(
            new QueryError(QueryFailureKind.NotFound, "BeerStyle"),
            (await sut.GetStyleDetailsAsync(new BeerStyleDetailsQuery(styleId))).Error
        );

        repo.DetailResult = SampleDetails(styleId);
        var found = await sut.GetStyleDetailsAsync(
            new BeerStyleDetailsQuery(styleId, IncludeInactive: true)
        );
        Assert.True(found.IsSuccess);
        Assert.Equal("3B", found.Value!.Code);
        var call = Assert.Single(repo.DetailCalls, c => c.IncludeInactive);
        Assert.Equal(styleId, call.BeerStyleId);
        Assert.True(call.IncludeInactive);
    }

    private static BeerStyleQueries CreateSut(StyleRepositoryFake repo, Guid userId) =>
        new(repo, new QueryAccessService(new Actor(userId)), new QueryRequestValidator());

    private static BeerStyleDetails SampleDetails(Guid id) =>
        new(
            id,
            "BJCP",
            "2021",
            "2021-v1",
            "3B",
            "Czech Premium Pale Lager",
            "Rich Czech lager",
            new BeerStyleRange(11.3m, 14.1m),
            new BeerStyleRange(3.2m, 4.8m),
            new BeerStyleRange(4.2m, 5.8m),
            new BeerStyleRange(30m, 45m),
            new BeerStyleRange(6.9m, 11.8m),
            new BeerStyleWaterTargets(
                new BeerStyleRange(10m, 50m),
                new BeerStyleRange(0m, 10m),
                new BeerStyleRange(0m, 10m),
                new BeerStyleRange(0m, 50m),
                new BeerStyleRange(0m, 50m),
                new BeerStyleRange(0m, 50m),
                "Balanced"
            ),
            null,
            true,
            new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero)
        );

    private sealed class Actor(Guid userId) : IApplicationActorContext
    {
        public Guid UserId { get; } = userId;

        public bool CanMutateDomain => false;
    }

    private sealed class StyleRepositoryFake : IBeerStyleReadRepository
    {
        public List<BeerStyleSearchQuery> SearchCalls { get; } = [];
        public List<(Guid BeerStyleId, bool IncludeInactive)> DetailCalls { get; } = [];
        public BeerStyleDetails? DetailResult { get; set; }

        public Task<BeerStylePage> SearchStylesAsync(
            BeerStyleSearchQuery query,
            CancellationToken cancellationToken = default
        )
        {
            this.SearchCalls.Add(query);
            return Task.FromResult(new BeerStylePage(query, [], 0, false));
        }

        public Task<BeerStyleDetails?> GetStyleDetailsAsync(
            Guid beerStyleId,
            bool includeInactive,
            CancellationToken cancellationToken = default
        )
        {
            this.DetailCalls.Add((beerStyleId, includeInactive));
            return Task.FromResult(this.DetailResult);
        }
    }
}
