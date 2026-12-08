using BrewBotApp.Application.Canonical.Models.Queries;
using BrewBotApp.Application.Canonical.Models.Results;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Common.Validation;

namespace BrewBotApp.Application.Canonical.Queries;

public sealed class BeerStyleQueries : IBeerStyleQueries
{
    private const int maxTextLength = 200;
    private const int maxFilterLength = 100;

    private readonly IBeerStyleReadRepository repository;
    private readonly IQueryAccessService accessService;
    private readonly IQueryRequestValidator requestValidator;

    public BeerStyleQueries(
        IBeerStyleReadRepository repository,
        IQueryAccessService accessService,
        IQueryRequestValidator requestValidator
    )
    {
        this.repository = repository ?? throw new ArgumentNullException(nameof(repository));
        this.accessService =
            accessService ?? throw new ArgumentNullException(nameof(accessService));
        this.requestValidator =
            requestValidator ?? throw new ArgumentNullException(nameof(requestValidator));
    }

    public async Task<QueryResult<BeerStylePage>> SearchStylesAsync(
        BeerStyleSearchQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var access = this.accessService.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<BeerStylePage>.Failure(access.Error);
        }

        if (query is null)
        {
            return QueryResult<BeerStylePage>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "query")
            );
        }

        var pagingError = this.requestValidator.ValidatePagination(query.Offset, query.Limit);
        if (pagingError is not null)
        {
            return QueryResult<BeerStylePage>.Failure(pagingError);
        }

        if (
            !TryNormalizeOptionalFilter(
                query.Text,
                "Text",
                maxTextLength,
                out var normalizedText,
                out var textError
            )
        )
        {
            return QueryResult<BeerStylePage>.Failure(textError!);
        }

        if (
            !TryNormalizeOptionalFilter(
                query.Standard,
                "Standard",
                maxFilterLength,
                out var normalizedStandard,
                out var standardError
            )
        )
        {
            return QueryResult<BeerStylePage>.Failure(standardError!);
        }

        if (
            !TryNormalizeOptionalFilter(
                query.StandardVersion,
                "StandardVersion",
                maxFilterLength,
                out var normalizedVersion,
                out var versionError
            )
        )
        {
            return QueryResult<BeerStylePage>.Failure(versionError!);
        }

        if (
            !TryNormalizeOptionalFilter(
                query.Code,
                "Code",
                maxFilterLength,
                out var normalizedCode,
                out var codeError
            )
        )
        {
            return QueryResult<BeerStylePage>.Failure(codeError!);
        }

        var normalizedQuery = new BeerStyleSearchQuery(
            Text: normalizedText,
            Standard: normalizedStandard,
            StandardVersion: normalizedVersion,
            Code: normalizedCode,
            IncludeInactive: query.IncludeInactive,
            Offset: query.Offset,
            Limit: query.Limit
        );

        var page = await this.repository.SearchStylesAsync(normalizedQuery, cancellationToken);
        return QueryResult<BeerStylePage>.Success(page);
    }

    public async Task<QueryResult<BeerStyleDetails>> GetStyleDetailsAsync(
        BeerStyleDetailsQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var access = this.accessService.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<BeerStyleDetails>.Failure(access.Error);
        }

        if (query is null)
        {
            return QueryResult<BeerStyleDetails>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "query")
            );
        }

        if (query.BeerStyleId == Guid.Empty)
        {
            return QueryResult<BeerStyleDetails>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "BeerStyleId")
            );
        }

        var details = await this.repository.GetStyleDetailsAsync(
            query.BeerStyleId,
            query.IncludeInactive,
            cancellationToken
        );

        return details is null
            ? QueryResult<BeerStyleDetails>.Failure(
                new QueryError(QueryFailureKind.NotFound, "BeerStyle")
            )
            : QueryResult<BeerStyleDetails>.Success(details);
    }

    private static bool TryNormalizeOptionalFilter(
        string? raw,
        string fieldName,
        int maxLength,
        out string? normalized,
        out QueryError? error
    )
    {
        if (raw is null)
        {
            normalized = null;
            error = null;
            return true;
        }

        if (raw.Contains('\0', StringComparison.Ordinal))
        {
            normalized = null;
            error = new QueryError(QueryFailureKind.InvalidRequest, fieldName);
            return false;
        }

        var trimmed = raw.Trim();
        if (trimmed.Length > maxLength)
        {
            normalized = null;
            error = new QueryError(QueryFailureKind.InvalidRequest, fieldName);
            return false;
        }

        normalized = trimmed.Length == 0 ? null : trimmed;
        error = null;
        return true;
    }
}
