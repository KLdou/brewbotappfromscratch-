using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Common.Validation;
using BrewBotApp.Application.Recipes.Models.Queries;
using BrewBotApp.Application.Recipes.Models.Results;

namespace BrewBotApp.Application.Recipes.Queries;

public sealed class RecipeQueries : IRecipeQueries
{
    private readonly IRecipeRepository recipeRepository;
    private readonly IQueryAccessService accessService;
    private readonly IQueryRequestValidator requestValidator;

    public RecipeQueries(
        IRecipeRepository recipeRepository,
        IQueryAccessService accessService,
        IQueryRequestValidator requestValidator
    )
    {
        this.recipeRepository =
            recipeRepository ?? throw new ArgumentNullException(nameof(recipeRepository));
        this.accessService =
            accessService ?? throw new ArgumentNullException(nameof(accessService));
        this.requestValidator =
            requestValidator ?? throw new ArgumentNullException(nameof(requestValidator));
    }

    public async Task<QueryResult<RecipePage>> ListRecipesAsync(
        RecipeListQuery query,
        CancellationToken cancellationToken = default
    )
    {
        var access = this.accessService.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<RecipePage>.Failure(access.Error);
        }

        var (querySnapshot, validation) = this.ValidateListQuery(query);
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
        var access = this.accessService.CheckAccess(cancellationToken);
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

    private (RecipeListQuery? Snapshot, QueryError? Error) ValidateListQuery(RecipeListQuery? query)
    {
        if (query is null)
        {
            return (null, new QueryError(QueryFailureKind.InvalidRequest, "query"));
        }

        var pagingError = this.requestValidator.ValidatePagination(query.Offset, query.Limit);
        if (pagingError is not null)
        {
            return (null, pagingError);
        }

        string? normalizedText = null;
        if (query.Text is not null)
        {
            var trimmed = query.Text.Trim();
            if (trimmed.Contains('\0', StringComparison.Ordinal) || trimmed.Length > 200)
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
