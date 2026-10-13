using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Recipes.Models.Queries;
using BrewBotApp.Application.Recipes.Models.Results;

namespace BrewBotApp.Application.Recipes.Queries;

public sealed class RecipeQueries : IRecipeQueries
{
    private readonly IRecipeRepository recipeRepository;
    private readonly IApplicationActorContext actorContext;

    public RecipeQueries(IRecipeRepository recipeRepository, IApplicationActorContext actorContext)
    {
        this.recipeRepository =
            recipeRepository ?? throw new ArgumentNullException(nameof(recipeRepository));
        this.actorContext = actorContext ?? throw new ArgumentNullException(nameof(actorContext));
    }

    public async Task<QueryResult<RecipePage>> ListRecipesAsync(
        RecipeListQuery query,
        CancellationToken cancellationToken = default
    )
    {
        var access = this.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<RecipePage>.Failure(access.Error);
        }

        var (querySnapshot, validation) = ValidateListQuery(query);
        if (validation is not null)
        {
            return QueryResult<RecipePage>.Failure(validation);
        }

        return await this.recipeRepository.ListRecipesAsync(
            access.UserId,
            querySnapshot!,
            cancellationToken
        );
    }

    public async Task<QueryResult<RecipeDetails>> GetVersionAsync(
        RecipeVersionQuery query,
        CancellationToken cancellationToken = default
    )
    {
        var access = this.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<RecipeDetails>.Failure(access.Error);
        }

        var validation = ValidateVersionQuery(query);
        if (validation is not null)
        {
            return QueryResult<RecipeDetails>.Failure(validation);
        }

        return await this.recipeRepository.GetVersionAsync(access.UserId, query, cancellationToken);
    }

    private (Guid UserId, QueryError? Error) CheckAccess(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var userId = this.actorContext.UserId;
        if (userId == Guid.Empty)
        {
            return (Guid.Empty, new QueryError(QueryFailureKind.AuthenticationRequired));
        }

        if (!this.actorContext.HasPermission(ApplicationPermission.RecipesRead))
        {
            return (Guid.Empty, new QueryError(QueryFailureKind.PermissionDenied));
        }

        return (userId, null);
    }

    private static (RecipeListQuery? Snapshot, QueryError? Error) ValidateListQuery(
        RecipeListQuery? query
    )
    {
        if (query is null)
        {
            return (null, new QueryError(QueryFailureKind.InvalidRequest, "query"));
        }

        if (query.Offset < 0)
        {
            return (null, new QueryError(QueryFailureKind.InvalidRequest, nameof(query.Offset)));
        }

        if (query.Limit is < 1 or > 200)
        {
            return (null, new QueryError(QueryFailureKind.InvalidRequest, nameof(query.Limit)));
        }

        string? normalizedText = null;
        if (query.Text is not null)
        {
            var trimmed = query.Text.Trim();
            if (trimmed.Length > 200)
            {
                return (null, new QueryError(QueryFailureKind.InvalidRequest, nameof(query.Text)));
            }

            if (trimmed.Length > 0)
            {
                normalizedText = trimmed;
            }
        }

        return (query with { Text = normalizedText }, null);
    }

    private static QueryError? ValidateVersionQuery(RecipeVersionQuery? query)
    {
        if (query is null)
        {
            return new QueryError(QueryFailureKind.InvalidRequest, "query");
        }

        if (query.RecipeId == Guid.Empty)
        {
            return new QueryError(QueryFailureKind.InvalidRequest, nameof(query.RecipeId));
        }

        if (query.VersionId.HasValue && query.VersionId.Value == Guid.Empty)
        {
            return new QueryError(QueryFailureKind.InvalidRequest, nameof(query.VersionId));
        }

        return null;
    }
}
