using BrewBotApp.Application.Canonical.Models.Queries;
using BrewBotApp.Application.Canonical.Models.Results;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Common.Validation;

namespace BrewBotApp.Application.Canonical.Queries;

public sealed class CanonicalIngredientQueries : ICanonicalIngredientQueries
{
    private readonly ICanonicalIngredientSearchRepository searchRepository;
    private readonly IApplicationActorContext actorContext;

    public CanonicalIngredientQueries(
        ICanonicalIngredientSearchRepository searchRepository,
        IApplicationActorContext actorContext
    )
    {
        ArgumentNullException.ThrowIfNull(searchRepository);
        ArgumentNullException.ThrowIfNull(actorContext);

        this.searchRepository = searchRepository;
        this.actorContext = actorContext;
    }

    public async Task<QueryResult<CanonicalIngredientSearchPage>> SearchAsync(
        CanonicalIngredientSearchQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var actorId = this.actorContext.UserId;
        if (actorId == Guid.Empty)
        {
            return QueryResult<CanonicalIngredientSearchPage>.Failure(
                new QueryError(QueryFailureKind.AuthenticationRequired)
            );
        }

        if (!this.actorContext.HasPermission(ApplicationPermission.CanonicalRead))
        {
            return QueryResult<CanonicalIngredientSearchPage>.Failure(
                new QueryError(QueryFailureKind.PermissionDenied)
            );
        }

        if (query is null)
        {
            return QueryResult<CanonicalIngredientSearchPage>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "query")
            );
        }

        if (
            query.Text is null
            || string.IsNullOrWhiteSpace(query.Text)
            || query.Text.Trim().Length > 200
        )
        {
            return QueryResult<CanonicalIngredientSearchPage>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "Text")
            );
        }

        IReadOnlyList<IngredientIdentity>? snapshot = null;
        if (query.Ingredients is not null)
        {
            if (query.Ingredients.Count > IngredientSelectionValidation.MaxSelections)
            {
                return QueryResult<CanonicalIngredientSearchPage>.Failure(
                    new QueryError(QueryFailureKind.InvalidRequest, "Ingredients")
                );
            }

            snapshot = query.Ingredients.ToArray();
            var selectionError = IngredientSelectionValidation.Validate(snapshot);
            if (selectionError is not null)
            {
                return QueryResult<CanonicalIngredientSearchPage>.Failure(selectionError);
            }
        }

        if (query.Offset < 0)
        {
            return QueryResult<CanonicalIngredientSearchPage>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "Offset")
            );
        }

        if (query.Limit < 1 || query.Limit > 200)
        {
            return QueryResult<CanonicalIngredientSearchPage>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "Limit")
            );
        }

        var normalizedQuery = new CanonicalIngredientSearchQuery(
            query.Text.Trim(),
            snapshot,
            query.IncludeInactive,
            query.Offset,
            query.Limit
        );

        var totalRows = await this.searchRepository.CountMatchesAsync(
            normalizedQuery,
            cancellationToken
        );
        var items = await this.searchRepository.ListMatchesAsync(
            normalizedQuery,
            cancellationToken
        );

        var hasMore = (long)normalizedQuery.Offset + items.Count < totalRows;
        var matchStatus = totalRows switch
        {
            0 => CanonicalIngredientMatchStatus.NoMatch,
            1 => CanonicalIngredientMatchStatus.Unique,
            _ => CanonicalIngredientMatchStatus.Ambiguous,
        };

        return QueryResult<CanonicalIngredientSearchPage>.Success(
            new CanonicalIngredientSearchPage(
                items,
                normalizedQuery,
                totalRows,
                hasMore,
                matchStatus
            )
        );
    }
}
