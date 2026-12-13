using BrewBotApp.Application.Canonical;
using BrewBotApp.Application.Canonical.Models.Queries;
using BrewBotApp.Application.Canonical.Models.Results;
using BrewBotApp.Application.Canonical.Queries;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Common.Validation;

namespace BrewBotApp.Application.Tests.Canonical;

public sealed class CanonicalIngredientCatalogQueriesTests
{
    private static readonly Guid actorId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid canonicalId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");

    [Fact]
    public void Constructor_null_arguments_throw()
    {
        var repo = new CatalogRepositoryFake();
        var access = new QueryAccessService(new Actor(actorId));
        var validator = new QueryRequestValidator();

        Assert.Throws<ArgumentNullException>(() =>
            new CanonicalIngredientCatalogQueries(null!, access, validator)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new CanonicalIngredientCatalogQueries(repo, null!, validator)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new CanonicalIngredientCatalogQueries(repo, access, null!)
        );
    }

    [Fact]
    public async Task Cancellation_precedes_authentication_and_validation()
    {
        var repo = new CatalogRepositoryFake();
        var sut = CreateSut(repo, Guid.Empty);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sut.GetDetailsAsync(null!, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sut.BrowseAsync(null!, cts.Token)
        );
        Assert.Empty(repo.DetailCalls);
        Assert.Empty(repo.BrowseCalls);
    }

    [Fact]
    public async Task Unauthenticated_actor_precedes_validation_and_repository()
    {
        var repo = new CatalogRepositoryFake();
        var sut = CreateSut(repo, Guid.Empty);

        Assert.Equal(
            new QueryError(QueryFailureKind.AuthenticationRequired),
            (await sut.GetDetailsAsync(null!)).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.AuthenticationRequired),
            (await sut.BrowseAsync(null!)).Error
        );
        Assert.Empty(repo.DetailCalls);
        Assert.Empty(repo.BrowseCalls);
    }

    [Fact]
    public async Task GetDetailsAsync_validates_id_maps_not_found_and_returns_details()
    {
        var repo = new CatalogRepositoryFake();
        var sut = CreateSut(repo, actorId);

        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "query"),
            (await sut.GetDetailsAsync(null!)).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "CanonicalIngredientId"),
            (await sut.GetDetailsAsync(new CanonicalIngredientDetailsQuery(Guid.Empty))).Error
        );
        Assert.Empty(repo.DetailCalls);

        Assert.Equal(
            new QueryError(QueryFailureKind.NotFound, "CanonicalIngredient"),
            (await sut.GetDetailsAsync(new CanonicalIngredientDetailsQuery(canonicalId))).Error
        );

        repo.DetailResult = SampleDetails(canonicalId);
        var found = await sut.GetDetailsAsync(
            new CanonicalIngredientDetailsQuery(canonicalId, IncludeInactive: true)
        );
        Assert.True(found.IsSuccess);
        Assert.Equal(canonicalId, found.Value!.CanonicalIngredientId);
        var call = Assert.Single(repo.DetailCalls, c => c.IncludeInactive);
        Assert.Equal(canonicalId, call.CanonicalIngredientId);
    }

    [Fact]
    public async Task BrowseAsync_validates_pagination_kind_tag_keys_text_and_parent_id()
    {
        var repo = new CatalogRepositoryFake();
        var sut = CreateSut(repo, actorId);

        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "query"),
            (await sut.BrowseAsync(null!)).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "Offset"),
            (await sut.BrowseAsync(new CanonicalIngredientBrowseQuery(Offset: -1))).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "Limit"),
            (await sut.BrowseAsync(new CanonicalIngredientBrowseQuery(Limit: 0))).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "Limit"),
            (await sut.BrowseAsync(new CanonicalIngredientBrowseQuery(Limit: 201))).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "Kind"),
            (await sut.BrowseAsync(new CanonicalIngredientBrowseQuery(Kind: "Grain"))).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "Kind"),
            (await sut.BrowseAsync(new CanonicalIngredientBrowseQuery(Kind: "bad\0"))).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "TagKeys"),
            (
                await sut.BrowseAsync(
                    new CanonicalIngredientBrowseQuery(
                        TagKeys: Enumerable.Range(0, 21).Select(i => $"tag-{i}").ToArray()
                    )
                )
            ).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "TagKeys"),
            (
                await sut.BrowseAsync(
                    new CanonicalIngredientBrowseQuery(
                        TagKeys: Enumerable.Repeat("caramel", 21).ToArray()
                    )
                )
            ).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "TagKeys[0]"),
            (await sut.BrowseAsync(new CanonicalIngredientBrowseQuery(TagKeys: [null!]))).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "TagKeys[0]"),
            (await sut.BrowseAsync(new CanonicalIngredientBrowseQuery(TagKeys: [""]))).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "TagKeys[0]"),
            (await sut.BrowseAsync(new CanonicalIngredientBrowseQuery(TagKeys: ["   "]))).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "TagKeys[1]"),
            (
                await sut.BrowseAsync(
                    new CanonicalIngredientBrowseQuery(TagKeys: ["base", "bad\0"])
                )
            ).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "TagKeys[0]"),
            (
                await sut.BrowseAsync(
                    new CanonicalIngredientBrowseQuery(TagKeys: [new string('t', 101)])
                )
            ).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "Text"),
            (
                await sut.BrowseAsync(
                    new CanonicalIngredientBrowseQuery(Text: new string('a', 201))
                )
            ).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "Text"),
            (await sut.BrowseAsync(new CanonicalIngredientBrowseQuery(Text: "bad\0"))).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "ParentId"),
            (await sut.BrowseAsync(new CanonicalIngredientBrowseQuery(ParentId: Guid.Empty))).Error
        );

        // Multi-error precedence: Offset -> Limit -> Kind -> TagKeys -> TagKeys[i] -> Text -> ParentId
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "Offset"),
            (
                await sut.BrowseAsync(
                    new CanonicalIngredientBrowseQuery(
                        Kind: "Invalid",
                        TagKeys: ["   "],
                        Text: "bad\0",
                        ParentId: Guid.Empty,
                        Offset: -1,
                        Limit: 0
                    )
                )
            ).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "Limit"),
            (
                await sut.BrowseAsync(
                    new CanonicalIngredientBrowseQuery(
                        Kind: "Invalid",
                        TagKeys: ["   "],
                        Text: "bad\0",
                        ParentId: Guid.Empty,
                        Offset: 0,
                        Limit: 201
                    )
                )
            ).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "Kind"),
            (
                await sut.BrowseAsync(
                    new CanonicalIngredientBrowseQuery(
                        Kind: "Invalid",
                        TagKeys: ["   "],
                        Text: "bad\0",
                        ParentId: Guid.Empty
                    )
                )
            ).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "TagKeys[0]"),
            (
                await sut.BrowseAsync(
                    new CanonicalIngredientBrowseQuery(
                        Kind: "Malt",
                        TagKeys: ["   "],
                        Text: "bad\0",
                        ParentId: Guid.Empty
                    )
                )
            ).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "Text"),
            (
                await sut.BrowseAsync(
                    new CanonicalIngredientBrowseQuery(
                        Kind: "Malt",
                        TagKeys: ["base"],
                        Text: "bad\0",
                        ParentId: Guid.Empty
                    )
                )
            ).Error
        );
        Assert.Empty(repo.BrowseCalls);
    }

    [Fact]
    public async Task BrowseAsync_canonicalizes_kind_deduplicates_tag_keys_and_normalizes_whitespace()
    {
        var repo = new CatalogRepositoryFake();
        var sut = CreateSut(repo, actorId);
        var parentId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb1");

        var result = await sut.BrowseAsync(
            new CanonicalIngredientBrowseQuery(
                Kind: "  finingorprocessingaid ",
                TagKeys: [" caramel ", "Caramel", "base", "caramel"],
                Text: "  pilsner ",
                ParentId: parentId,
                IncludeInactive: true,
                Offset: 10,
                Limit: 200
            )
        );
        Assert.True(result.IsSuccess);
        var call = Assert.Single(repo.BrowseCalls);
        Assert.Equal("FiningOrProcessingAid", call.Kind);
        Assert.Equal(new[] { "caramel", "Caramel", "base" }, call.TagKeys);
        Assert.False(call.TagKeys is List<string>);
        Assert.Equal("pilsner", call.Text);
        Assert.Equal(parentId, call.ParentId);
        Assert.True(call.IncludeInactive);
        Assert.Equal(10, call.Offset);
        Assert.Equal(200, call.Limit);

        // Inclusive max boundaries: 20 tags of 100 chars, 200-char text, and all 7 canonical kinds
        var maxTags = Enumerable
            .Range(0, 20)
            .Select(i => $"t{i:D2}_" + new string('k', 96))
            .ToArray();
        var maxText = new string('x', 200);
        var expectedKinds = new (string Input, string Canonical)[]
        {
            ("malt", "Malt"),
            ("HOP", "Hop"),
            ("yeast", "Yeast"),
            ("wateraddition", "WaterAddition"),
            ("adjunct", "Adjunct"),
            ("finingOrProcessingAid", "FiningOrProcessingAid"),
            ("OTHER", "Other"),
        };

        foreach (var (inputKind, expectedKind) in expectedKinds)
        {
            repo.BrowseCalls.Clear();
            var ok = await sut.BrowseAsync(
                new CanonicalIngredientBrowseQuery(
                    Kind: inputKind,
                    TagKeys: maxTags,
                    Text: maxText,
                    Limit: 1
                )
            );
            Assert.True(ok.IsSuccess);
            var recorded = Assert.Single(repo.BrowseCalls);
            Assert.Equal(expectedKind, recorded.Kind);
            Assert.Equal(20, recorded.TagKeys!.Count);
            Assert.Equal(200, recorded.Text!.Length);
        }

        repo.BrowseCalls.Clear();
        var emptyStrings = await sut.BrowseAsync(
            new CanonicalIngredientBrowseQuery(Kind: "   ", TagKeys: [], Text: "   ")
        );
        Assert.True(emptyStrings.IsSuccess);
        var emptyCall = Assert.Single(repo.BrowseCalls);
        Assert.Null(emptyCall.Kind);
        Assert.Null(emptyCall.TagKeys);
        Assert.Null(emptyCall.Text);
    }

    private static CanonicalIngredientCatalogQueries CreateSut(
        CatalogRepositoryFake repo,
        Guid userId
    ) => new(repo, new QueryAccessService(new Actor(userId)), new QueryRequestValidator());

    private static CanonicalIngredientDetails SampleDetails(Guid id)
    {
        var now = new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
        return new CanonicalIngredientDetails(
            id,
            "malt.vienna",
            "Malt",
            "Vienna Malt",
            ["Венский солод"],
            "Lightly kilned base malt",
            true,
            "Tracked",
            null,
            [],
            [],
            now,
            now,
            1L
        );
    }

    private sealed class Actor(Guid userId) : IApplicationActorContext
    {
        public Guid UserId { get; } = userId;

        public bool CanMutateDomain => false;
    }

    private sealed class CatalogRepositoryFake : ICanonicalIngredientCatalogRepository
    {
        public List<(Guid CanonicalIngredientId, bool IncludeInactive)> DetailCalls { get; } = [];
        public List<CanonicalIngredientBrowseQuery> BrowseCalls { get; } = [];
        public CanonicalIngredientDetails? DetailResult { get; set; }

        public Task<CanonicalIngredientDetails?> GetDetailsAsync(
            Guid canonicalIngredientId,
            bool includeInactive,
            CancellationToken cancellationToken = default
        )
        {
            this.DetailCalls.Add((canonicalIngredientId, includeInactive));
            return Task.FromResult(this.DetailResult);
        }

        public Task<CanonicalIngredientBrowsePage> BrowseAsync(
            CanonicalIngredientBrowseQuery query,
            CancellationToken cancellationToken = default
        )
        {
            this.BrowseCalls.Add(query);
            return Task.FromResult(new CanonicalIngredientBrowsePage(query, [], 0, false));
        }
    }
}
