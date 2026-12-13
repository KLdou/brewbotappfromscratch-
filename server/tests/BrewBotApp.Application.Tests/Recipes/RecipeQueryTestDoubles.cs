using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Recipes;
using BrewBotApp.Application.Recipes.Models.Queries;
using BrewBotApp.Application.Recipes.Models.Results;

namespace BrewBotApp.Application.Tests.Recipes;

internal sealed class ActorFake : IApplicationActorContext
{
    private readonly Guid userId;

    public ActorFake(Guid userId)
    {
        this.userId = userId;
    }

    public int UserIdReadCount { get; private set; }

    public Guid UserId
    {
        get
        {
            this.UserIdReadCount++;
            return this.userId;
        }
    }

    public bool CanMutateDomain => false;
}

internal sealed class RecipeRepositoryFake : IRecipeRepository
{
    public int CallCount { get; private set; }
    public Guid OwnerId { get; private set; }
    public RecipeListQuery? ListQuery { get; private set; }
    public RecipeVersionQuery? VersionQuery { get; private set; }
    public CancellationToken CancellationToken { get; private set; }

    public QueryResult<RecipePage> ListResult { get; set; } =
        QueryResult<RecipePage>.Success(new RecipePage([], new RecipeListQuery(), 0, false));

    public QueryResult<RecipeDetails>? VersionResult { get; set; }

    public Task<QueryResult<RecipePage>> ListRecipesAsync(
        Guid ownerId,
        RecipeListQuery query,
        CancellationToken cancellationToken = default
    )
    {
        this.CallCount++;
        this.OwnerId = ownerId;
        this.ListQuery = query;
        this.CancellationToken = cancellationToken;
        return Task.FromResult(this.ListResult);
    }

    public Task<QueryResult<RecipeDetails>> GetVersionAsync(
        Guid ownerId,
        RecipeVersionQuery query,
        CancellationToken cancellationToken = default
    )
    {
        this.CallCount++;
        this.OwnerId = ownerId;
        this.VersionQuery = query;
        this.CancellationToken = cancellationToken;
        return Task.FromResult(
            this.VersionResult
                ?? QueryResult<RecipeDetails>.Failure(new QueryError(QueryFailureKind.NotFound))
        );
    }
}
