using BrewBotApp.Application.Canonical;
using BrewBotApp.Application.Canonical.Models.Queries;
using BrewBotApp.Application.Canonical.Models.Results;
using BrewBotApp.Application.Canonical.Queries;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Common.Validation;

namespace BrewBotApp.Application.Tests.Canonical;

public sealed class CanonicalIngredientQueriesTests
{
    private static CanonicalIngredientQueries CreateQueries(
        ICanonicalIngredientSearchRepository repository,
        IApplicationActorContext actor
    )
    {
        return new CanonicalIngredientQueries(
            repository,
            new QueryAccessService(actor),
            new QueryRequestValidator()
        );
    }

    [Fact]
    public void Constructor_GuardsAgainstNullDependencies()
    {
        var repo = new CanonicalSearchRepositoryFake();
        var actor = new CanonicalSearchActorFake(Guid.NewGuid());
        var access = new QueryAccessService(actor);
        var validator = new QueryRequestValidator();

        Assert.Throws<ArgumentNullException>(() =>
            new CanonicalIngredientQueries(null!, access, validator)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new CanonicalIngredientQueries(repo, null!, validator)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new CanonicalIngredientQueries(repo, access, null!)
        );
    }

    [Fact]
    public async Task SearchAsync_PreCancelledToken_ThrowsOperationCanceledException()
    {
        var queries = CreateQueries(
            new CanonicalSearchRepositoryFake(),
            new CanonicalSearchActorFake(Guid.NewGuid())
        );
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            queries.SearchAsync(new CanonicalIngredientSearchQuery("Pilsner"), cts.Token)
        );
    }

    [Fact]
    public async Task SearchAsync_EmptyActorId_ReturnsAuthenticationRequired()
    {
        var actor = new CanonicalSearchActorFake(Guid.Empty);
        var repo = new CanonicalSearchRepositoryFake();
        var queries = CreateQueries(repo, actor);

        var result = await queries.SearchAsync(new CanonicalIngredientSearchQuery("Pilsner"));

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.AuthenticationRequired, result.Error!.Kind);
        Assert.Null(result.Error.Field);
        Assert.Equal(1, actor.UserIdReadCount);
        Assert.Empty(repo.CallOrder);
    }

    [Fact]
    public async Task SearchAsync_AuthenticatedActor_SucceedsWithoutPermissionCheck()
    {
        var actor = new CanonicalSearchActorFake(Guid.NewGuid());
        var repo = new CanonicalSearchRepositoryFake { TotalRows = 0, Items = [] };
        var queries = CreateQueries(repo, actor);

        var result = await queries.SearchAsync(new CanonicalIngredientSearchQuery("Pilsner"));

        Assert.True(result.IsSuccess);
        Assert.Equal(1, actor.UserIdReadCount);
        Assert.Equal(["Count", "List"], repo.CallOrder);
    }

    [Fact]
    public async Task SearchAsync_NullQuery_ReturnsInvalidRequest_query()
    {
        var actor = new CanonicalSearchActorFake(Guid.NewGuid());
        var repo = new CanonicalSearchRepositoryFake();
        var queries = CreateQueries(repo, actor);

        var result = await queries.SearchAsync(null!);

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidRequest, result.Error!.Kind);
        Assert.Equal("query", result.Error.Field);
        Assert.Empty(repo.CallOrder);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\0")]
    [InlineData(" \0 ")]
    [InlineData("pale\0malt")]
    public async Task SearchAsync_NullOrWhitespaceText_ReturnsInvalidRequest_Text(string? text)
    {
        var queries = CreateQueries(
            new CanonicalSearchRepositoryFake(),
            new CanonicalSearchActorFake(Guid.NewGuid())
        );

        var result = await queries.SearchAsync(new CanonicalIngredientSearchQuery(text!));

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidRequest, result.Error!.Kind);
        Assert.Equal("Text", result.Error.Field);
    }

    [Fact]
    public async Task SearchAsync_TextLongerThan200CodeUnits_ReturnsInvalidRequest_Text()
    {
        var queries = CreateQueries(
            new CanonicalSearchRepositoryFake(),
            new CanonicalSearchActorFake(Guid.NewGuid())
        );
        var longText = new string('a', 201);

        var result = await queries.SearchAsync(new CanonicalIngredientSearchQuery(longText));

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidRequest, result.Error!.Kind);
        Assert.Equal("Text", result.Error.Field);
    }

    [Fact]
    public async Task SearchAsync_ValidationPrecedence_TextBeforeIngredientsBeforeOffsetBeforeLimit()
    {
        var queries = CreateQueries(
            new CanonicalSearchRepositoryFake(),
            new CanonicalSearchActorFake(Guid.NewGuid())
        );

        // Text vs Offset/Limit
        var textVsOthers = await queries.SearchAsync(
            new CanonicalIngredientSearchQuery("", Offset: -1, Limit: 0)
        );
        Assert.Equal("Text", textVsOthers.Error!.Field);

        // Ingredients vs Offset
        var ingVsOffset = await queries.SearchAsync(
            new CanonicalIngredientSearchQuery(
                "Pilsner",
                Ingredients: [new(null, null)],
                Offset: -1
            )
        );
        Assert.Equal("Ingredients[0]", ingVsOffset.Error!.Field);

        // Offset vs Limit
        var offsetVsLimit = await queries.SearchAsync(
            new CanonicalIngredientSearchQuery("Pilsner", Offset: -1, Limit: 0)
        );
        Assert.Equal("Offset", offsetVsLimit.Error!.Field);

        // Limit invalid
        var limitZero = await queries.SearchAsync(
            new CanonicalIngredientSearchQuery("Pilsner", Limit: 0)
        );
        Assert.Equal("Limit", limitZero.Error!.Field);

        var limitTooHigh = await queries.SearchAsync(
            new CanonicalIngredientSearchQuery("Pilsner", Limit: 201)
        );
        Assert.Equal("Limit", limitTooHigh.Error!.Field);
    }

    [Fact]
    public async Task SearchAsync_IngredientsExceeding100_ReturnsInvalidRequest_Ingredients()
    {
        var queries = CreateQueries(
            new CanonicalSearchRepositoryFake(),
            new CanonicalSearchActorFake(Guid.NewGuid())
        );
        var list = Enumerable
            .Range(0, 101)
            .Select(_ => new IngredientIdentity("Hop", null))
            .ToList();

        var result = await queries.SearchAsync(new CanonicalIngredientSearchQuery("Saaz", list));

        Assert.False(result.IsSuccess);
        Assert.Equal("Ingredients", result.Error!.Field);
    }

    [Fact]
    public async Task SearchAsync_IngredientsIndexedValidationErrors()
    {
        var queries = CreateQueries(
            new CanonicalSearchRepositoryFake(),
            new CanonicalSearchActorFake(Guid.NewGuid())
        );

        var emptyPair = await queries.SearchAsync(
            new CanonicalIngredientSearchQuery("Saaz", [new(null, null)])
        );
        Assert.Equal("Ingredients[0]", emptyPair.Error!.Field);

        var invalidKind = await queries.SearchAsync(
            new CanonicalIngredientSearchQuery("Saaz", [new("InvalidKind", null)])
        );
        Assert.Equal("Ingredients[0].IngredientKind", invalidKind.Error!.Field);

        var emptyGuid = await queries.SearchAsync(
            new CanonicalIngredientSearchQuery("Saaz", [new("Hop", Guid.Empty)])
        );
        Assert.Equal("Ingredients[0].CanonicalIngredientId", emptyGuid.Error!.Field);
    }

    [Fact]
    public async Task SearchAsync_SinglePageItemWithMultipleMatches_RemainsAmbiguous()
    {
        var actor = new CanonicalSearchActorFake(Guid.NewGuid());
        var candidate = new CanonicalIngredientCandidate(
            new IngredientIdentity("Malt", Guid.NewGuid()),
            "Pilsner",
            null,
            null,
            true
        );
        var repository = new CanonicalSearchRepositoryFake { TotalRows = 2, Items = [candidate] };
        var queries = CreateQueries(repository, actor);
        var result = await queries.SearchAsync(
            new CanonicalIngredientSearchQuery(" Пилснер ", Limit: 1)
        );

        Assert.True(result.IsSuccess);
        Assert.Equal("Пилснер", result.Value!.Query.Text);
        Assert.Equal(CanonicalIngredientMatchStatus.Ambiguous, result.Value.MatchStatus);
        Assert.Equal(2, result.Value.TotalRows);
        Assert.True(result.Value.HasMore);
        Assert.Equal(1, actor.UserIdReadCount);
        Assert.Equal(new[] { "Count", "List" }, repository.CallOrder);
    }

    [Fact]
    public async Task SearchAsync_NoMatch_ReturnsZeroRowsAndNoMatchStatus()
    {
        var queries = CreateQueries(
            new CanonicalSearchRepositoryFake { TotalRows = 0, Items = [] },
            new CanonicalSearchActorFake(Guid.NewGuid())
        );

        var result = await queries.SearchAsync(new CanonicalIngredientSearchQuery("Nonexistent"));

        Assert.True(result.IsSuccess);
        Assert.Equal(CanonicalIngredientMatchStatus.NoMatch, result.Value!.MatchStatus);
        Assert.Equal(0, result.Value.TotalRows);
        Assert.Empty(result.Value.Items);
        Assert.False(result.Value.HasMore);
    }

    [Fact]
    public async Task SearchAsync_Unique_ReturnsTotalRows1AndUniqueStatus()
    {
        var candidate = new CanonicalIngredientCandidate(
            new IngredientIdentity("Malt", Guid.NewGuid()),
            "Pilsner",
            new IngredientIdentity("Malt", Guid.NewGuid()),
            "Base Malt",
            true
        );
        var queries = CreateQueries(
            new CanonicalSearchRepositoryFake { TotalRows = 1, Items = [candidate] },
            new CanonicalSearchActorFake(Guid.NewGuid())
        );

        var result = await queries.SearchAsync(new CanonicalIngredientSearchQuery("Pilsner"));

        Assert.True(result.IsSuccess);
        Assert.Equal(CanonicalIngredientMatchStatus.Unique, result.Value!.MatchStatus);
        Assert.Equal(1, result.Value.TotalRows);
        Assert.Single(result.Value.Items);
        Assert.False(result.Value.HasMore);
    }

    [Fact]
    public async Task SearchAsync_BeyondEnd_PreservesMatchStatus_AndHasMoreFalse()
    {
        var queries = CreateQueries(
            new CanonicalSearchRepositoryFake { TotalRows = 1, Items = [] },
            new CanonicalSearchActorFake(Guid.NewGuid())
        );

        var result = await queries.SearchAsync(
            new CanonicalIngredientSearchQuery("Pilsner", Offset: 100, Limit: 10)
        );

        Assert.True(result.IsSuccess);
        Assert.Equal(CanonicalIngredientMatchStatus.Unique, result.Value!.MatchStatus);
        Assert.Equal(1, result.Value.TotalRows);
        Assert.Empty(result.Value.Items);
        Assert.False(result.Value.HasMore);
    }

    [Fact]
    public async Task SearchAsync_PreservesMutableListSnapshot_CallerMutationDuringCountDoesNotAffectListOrEcho()
    {
        var repo = new CanonicalSearchRepositoryFake { TotalRows = 1 };
        var countStarted = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var proceedCount = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );

        repo.OnCountMatches = async (_, _) =>
        {
            countStarted.SetResult(true);
            await proceedCount.Task;
        };

        var queries = CreateQueries(repo, new CanonicalSearchActorFake(Guid.NewGuid()));
        var mutableList = new List<IngredientIdentity> { new("Hop", null) };
        var query = new CanonicalIngredientSearchQuery("Saaz", mutableList);

        var task = queries.SearchAsync(query);
        await countStarted.Task;

        // Mutate caller list during count
        mutableList.Add(new IngredientIdentity("Malt", null));
        mutableList.Add(new IngredientIdentity("Yeast", null));

        proceedCount.SetResult(true);
        var result = await task;

        Assert.True(result.IsSuccess);
        Assert.NotNull(repo.LastCountQuery!.Ingredients);
        Assert.Single(repo.LastCountQuery.Ingredients);
        Assert.NotNull(repo.LastListQuery!.Ingredients);
        Assert.Single(repo.LastListQuery.Ingredients);
        Assert.NotNull(result.Value!.Query.Ingredients);
        Assert.Single(result.Value.Query.Ingredients);
        Assert.Equal("Hop", result.Value.Query.Ingredients[0].IngredientKind);
    }

    [Fact]
    public async Task SearchAsync_RepositoryExceptionsPropagate_CountExceptionPreventsList()
    {
        var expectedEx = new InvalidOperationException("DB failed");
        var repo = new CanonicalSearchRepositoryFake { CountException = expectedEx };
        var queries = CreateQueries(repo, new CanonicalSearchActorFake(Guid.NewGuid()));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            queries.SearchAsync(new CanonicalIngredientSearchQuery("Pilsner"))
        );

        Assert.Same(expectedEx, ex);
        Assert.Equal(["Count"], repo.CallOrder);
    }

    [Fact]
    public async Task SearchAsync_ForwardsCancellationToken_ToBothRepositoryCalls()
    {
        using var cts = new CancellationTokenSource();
        var repo = new CanonicalSearchRepositoryFake { TotalRows = 1 };
        var queries = CreateQueries(repo, new CanonicalSearchActorFake(Guid.NewGuid()));

        await queries.SearchAsync(new CanonicalIngredientSearchQuery("Pilsner"), cts.Token);

        Assert.Equal(cts.Token, repo.LastCountToken);
        Assert.Equal(cts.Token, repo.LastListToken);
    }
}
