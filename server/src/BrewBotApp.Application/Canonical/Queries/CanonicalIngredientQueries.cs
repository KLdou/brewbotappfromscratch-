using BrewBotApp.Application.Canonical.Models.Queries;
using BrewBotApp.Application.Canonical.Models.Results;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Common.Validation;

namespace BrewBotApp.Application.Canonical.Queries;

public sealed class CanonicalIngredientQueries : ICanonicalIngredientQueries
{
    private readonly ICanonicalIngredientSearchRepository searchRepository;
    private readonly IQueryAccessService accessService;
    private readonly IQueryRequestValidator requestValidator;

    public CanonicalIngredientQueries(
        ICanonicalIngredientSearchRepository searchRepository,
        IQueryAccessService accessService,
        IQueryRequestValidator requestValidator
    )
    {
        this.searchRepository =
            searchRepository ?? throw new ArgumentNullException(nameof(searchRepository));
        this.accessService =
            accessService ?? throw new ArgumentNullException(nameof(accessService));
        this.requestValidator =
            requestValidator ?? throw new ArgumentNullException(nameof(requestValidator));
    }

    public async Task<QueryResult<CanonicalIngredientSearchPage>> SearchAsync(
        CanonicalIngredientSearchQuery query,
        CancellationToken cancellationToken = default
    )
    {
        var access = this.accessService.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<CanonicalIngredientSearchPage>.Failure(access.Error);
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
            || query.Text.Contains('\0', StringComparison.Ordinal)
            || query.Text.Trim().Length > 200
        )
        {
            return QueryResult<CanonicalIngredientSearchPage>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "Text")
            );
        }

        var (snapshot, ingredientError) = this.requestValidator.SnapshotIngredients(
            query.Ingredients
        );
        if (ingredientError is not null)
        {
            return QueryResult<CanonicalIngredientSearchPage>.Failure(ingredientError);
        }

        var pagingError = this.requestValidator.ValidatePagination(query.Offset, query.Limit);
        if (pagingError is not null)
        {
            return QueryResult<CanonicalIngredientSearchPage>.Failure(pagingError);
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
