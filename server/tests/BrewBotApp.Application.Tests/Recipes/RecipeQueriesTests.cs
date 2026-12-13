using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Common.Validation;
using BrewBotApp.Application.Recipes;
using BrewBotApp.Application.Recipes.Models.Queries;
using BrewBotApp.Application.Recipes.Models.Results;
using BrewBotApp.Application.Recipes.Queries;

namespace BrewBotApp.Application.Tests.Recipes;

public sealed class RecipeQueriesTests
{
    private readonly Guid ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private static RecipeQueries CreateQueries(
        IRecipeRepository repo,
        IApplicationActorContext actor
    )
    {
        return new RecipeQueries(repo, new QueryAccessService(actor), new QueryRequestValidator());
    }

    [Fact]
    public void Constructor_GuardsAgainstNullDependencies()
    {
        var repo = new RecipeRepositoryFake();
        var actor = new ActorFake(this.ownerId);
        var access = new QueryAccessService(actor);
        var validator = new QueryRequestValidator();

        Assert.Throws<ArgumentNullException>(() => new RecipeQueries(null!, access, validator));
        Assert.Throws<ArgumentNullException>(() => new RecipeQueries(repo, null!, validator));
        Assert.Throws<ArgumentNullException>(() => new RecipeQueries(repo, access, null!));
    }

    [Fact]
    public async Task ListRecipesAsync_Throws_When_Cancellation_Requested()
    {
        var actor = new ActorFake(this.ownerId);
        var repo = new RecipeRepositoryFake();
        var queries = CreateQueries(repo, actor);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            queries.ListRecipesAsync(new RecipeListQuery(), cts.Token)
        );
        Assert.Equal(0, repo.CallCount);
    }

    [Fact]
    public async Task ListRecipesAsync_Returns_AuthenticationRequired_When_Actor_Is_Empty()
    {
        var actor = new ActorFake(Guid.Empty);
        var repo = new RecipeRepositoryFake();
        var queries = CreateQueries(repo, actor);

        var result = await queries.ListRecipesAsync(new RecipeListQuery(Offset: -1));

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.AuthenticationRequired, result.Error!.Kind);
        Assert.Equal(0, repo.CallCount);
    }

    [Fact]
    public async Task ListRecipesAsync_Succeeds_When_Authenticated_Without_PermissionCheck()
    {
        var actor = new ActorFake(this.ownerId);
        var repo = new RecipeRepositoryFake();
        var queries = CreateQueries(repo, actor);

        var result = await queries.ListRecipesAsync(new RecipeListQuery());

        Assert.True(result.IsSuccess);
        Assert.Equal(1, repo.CallCount);
        Assert.Equal(this.ownerId, repo.OwnerId);
    }

    [Fact]
    public async Task ListRecipesAsync_Returns_InvalidRequest_When_Query_Is_Null()
    {
        var actor = new ActorFake(this.ownerId);
        var repo = new RecipeRepositoryFake();
        var queries = CreateQueries(repo, actor);

        var result = await queries.ListRecipesAsync(null!);

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidRequest, result.Error!.Kind);
        Assert.Equal("query", result.Error.Field);
        Assert.Equal(0, repo.CallCount);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(-10)]
    public async Task ListRecipesAsync_Returns_InvalidRequest_When_Offset_Negative(int offset)
    {
        var actor = new ActorFake(this.ownerId);
        var repo = new RecipeRepositoryFake();
        var queries = CreateQueries(repo, actor);

        var result = await queries.ListRecipesAsync(
            new RecipeListQuery(Text: new string('a', 201), Offset: offset, Limit: 0)
        );

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidRequest, result.Error!.Kind);
        Assert.Equal("Offset", result.Error.Field);
        Assert.Equal(0, repo.CallCount);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(201)]
    public async Task ListRecipesAsync_Returns_InvalidRequest_When_Limit_Out_Of_Range(int limit)
    {
        var actor = new ActorFake(this.ownerId);
        var repo = new RecipeRepositoryFake();
        var queries = CreateQueries(repo, actor);

        var result = await queries.ListRecipesAsync(
            new RecipeListQuery(Text: new string('a', 201), Limit: limit)
        );

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidRequest, result.Error!.Kind);
        Assert.Equal("Limit", result.Error.Field);
        Assert.Equal(0, repo.CallCount);
    }

    [Fact]
    public async Task ListRecipesAsync_Returns_InvalidRequest_When_Trimmed_Text_Exceeds_200()
    {
        var actor = new ActorFake(this.ownerId);
        var repo = new RecipeRepositoryFake();
        var queries = CreateQueries(repo, actor);
        var longText = "  " + new string('a', 201) + "  ";

        var result = await queries.ListRecipesAsync(new RecipeListQuery(Text: longText));

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidRequest, result.Error!.Kind);
        Assert.Equal("Text", result.Error.Field);
        Assert.Equal(0, repo.CallCount);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData("  pils  ", "pils")]
    public async Task ListRecipesAsync_Normalizes_Text_And_Forwards_Trusted_Owner(
        string? input,
        string? expected
    )
    {
        var actor = new ActorFake(this.ownerId);
        var repo = new RecipeRepositoryFake();
        var queries = CreateQueries(repo, actor);

        var result = await queries.ListRecipesAsync(
            new RecipeListQuery(Text: input, IncludeArchived: true, Offset: 10, Limit: 25)
        );

        Assert.True(result.IsSuccess);
        Assert.Equal(1, repo.CallCount);
        Assert.Equal(this.ownerId, repo.OwnerId);
        Assert.Equal(expected, repo.ListQuery!.Text);
        Assert.True(repo.ListQuery.IncludeArchived);
        Assert.Equal(10, repo.ListQuery.Offset);
        Assert.Equal(25, repo.ListQuery.Limit);
    }

    [Fact]
    public async Task ListRecipesAsync_Forwards_Repository_Failure()
    {
        var actor = new ActorFake(this.ownerId);
        var repo = new RecipeRepositoryFake
        {
            ListResult = QueryResult<RecipePage>.Failure(
                new QueryError(QueryFailureKind.InvalidData, "corrupted")
            ),
        };
        var queries = CreateQueries(repo, actor);

        var result = await queries.ListRecipesAsync(new RecipeListQuery());

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidData, result.Error!.Kind);
        Assert.Equal("corrupted", result.Error.Field);
    }

    [Fact]
    public async Task GetVersionAsync_Throws_When_Cancellation_Requested()
    {
        var actor = new ActorFake(this.ownerId);
        var repo = new RecipeRepositoryFake();
        var queries = CreateQueries(repo, actor);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            queries.GetVersionAsync(new RecipeVersionQuery(Guid.NewGuid()), cts.Token)
        );
        Assert.Equal(0, repo.CallCount);
    }

    [Fact]
    public async Task GetVersionAsync_Returns_AuthenticationRequired_When_Actor_Is_Empty()
    {
        var actor = new ActorFake(Guid.Empty);
        var repo = new RecipeRepositoryFake();
        var queries = CreateQueries(repo, actor);

        var result = await queries.GetVersionAsync(new RecipeVersionQuery(Guid.Empty));

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.AuthenticationRequired, result.Error!.Kind);
        Assert.Equal(0, repo.CallCount);
    }

    [Fact]
    public async Task GetVersionAsync_AuthenticatedActor_ReachesRepositoryWithoutPermissionCheck()
    {
        var actor = new ActorFake(this.ownerId);
        var repo = new RecipeRepositoryFake();
        var queries = CreateQueries(repo, actor);

        var result = await queries.GetVersionAsync(new RecipeVersionQuery(Guid.NewGuid()));

        Assert.Equal(QueryFailureKind.NotFound, result.Error!.Kind);
        Assert.Equal(1, repo.CallCount);
        Assert.Equal(this.ownerId, repo.OwnerId);
    }

    [Fact]
    public async Task GetVersionAsync_Returns_InvalidRequest_When_Query_Is_Null()
    {
        var actor = new ActorFake(this.ownerId);
        var repo = new RecipeRepositoryFake();
        var queries = CreateQueries(repo, actor);

        var result = await queries.GetVersionAsync(null!);

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidRequest, result.Error!.Kind);
        Assert.Equal("query", result.Error.Field);
        Assert.Equal(0, repo.CallCount);
    }

    [Fact]
    public async Task GetVersionAsync_Returns_InvalidRequest_When_RecipeId_Is_Empty()
    {
        var actor = new ActorFake(this.ownerId);
        var repo = new RecipeRepositoryFake();
        var queries = CreateQueries(repo, actor);

        var result = await queries.GetVersionAsync(new RecipeVersionQuery(Guid.Empty));

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidRequest, result.Error!.Kind);
        Assert.Equal("RecipeId", result.Error.Field);
        Assert.Equal(0, repo.CallCount);
    }

    [Fact]
    public async Task GetVersionAsync_Returns_InvalidRequest_When_Supplied_VersionId_Is_Empty()
    {
        var actor = new ActorFake(this.ownerId);
        var repo = new RecipeRepositoryFake();
        var queries = CreateQueries(repo, actor);

        var result = await queries.GetVersionAsync(
            new RecipeVersionQuery(Guid.NewGuid(), VersionId: Guid.Empty)
        );

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidRequest, result.Error!.Kind);
        Assert.Equal("VersionId", result.Error.Field);
        Assert.Equal(0, repo.CallCount);
    }

    [Theory]
    [InlineData("\0")]
    [InlineData(" \0 ")]
    [InlineData("ipa\0a")]
    public async Task ListRecipesAsync_Returns_InvalidRequest_When_Text_Contains_Null_Char(
        string text
    )
    {
        var actor = new ActorFake(this.ownerId);
        var repo = new RecipeRepositoryFake();
        var queries = CreateQueries(repo, actor);

        var result = await queries.ListRecipesAsync(new RecipeListQuery(Text: text));

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidRequest, result.Error!.Kind);
        Assert.Equal("Text", result.Error.Field);
        Assert.Equal(0, repo.CallCount);
    }

    [Fact]
    public async Task GetVersionAsync_Passes_Unchanged_Detail_Selector_And_Forwards_Trusted_Owner()
    {
        var actor = new ActorFake(this.ownerId);
        var recipeId = Guid.NewGuid();
        var versionId = Guid.NewGuid();
        var repo = new RecipeRepositoryFake();
        var queries = CreateQueries(repo, actor);

        var query = new RecipeVersionQuery(recipeId, versionId, IncludeArchived: true);
        var result = await queries.GetVersionAsync(query);

        Assert.False(result.IsSuccess); // default fake is NotFound
        Assert.Equal(1, repo.CallCount);
        Assert.Equal(this.ownerId, repo.OwnerId);
        Assert.Same(query, repo.VersionQuery);
    }

    [Fact]
    public async Task GetVersionAsync_Forwards_Repository_Success()
    {
        var actor = new ActorFake(this.ownerId);
        var recipeId = Guid.NewGuid();
        var versionId = Guid.NewGuid();
        var dummyDetails = new RecipeDetails(
            new RecipeMetadata(
                recipeId,
                "Test Recipe",
                "Private",
                DateTimeOffset.UtcNow,
                DateTimeOffset.UtcNow,
                null,
                null,
                null,
                null,
                1L
            ),
            versionId,
            true,
            new RecipeVersionSummary(
                versionId,
                recipeId,
                1,
                "V1",
                null,
                DateTimeOffset.UtcNow,
                DateTimeOffset.UtcNow,
                null,
                new RecipeTargets(null, null, null, null, null, null, null, null, null),
                null
            ),
            new RecipeSource("Manual", null, null, null, null),
            [],
            []
        );

        var repo = new RecipeRepositoryFake
        {
            VersionResult = QueryResult<RecipeDetails>.Success(dummyDetails),
        };
        var queries = CreateQueries(repo, actor);

        var result = await queries.GetVersionAsync(new RecipeVersionQuery(recipeId));

        Assert.True(result.IsSuccess);
        Assert.Same(dummyDetails, result.Value);
    }
}
