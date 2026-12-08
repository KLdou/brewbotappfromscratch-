using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Common.Validation;
using BrewBotApp.Application.WaterChemistry.Models.Queries;
using BrewBotApp.Application.WaterChemistry.Models.Results;

namespace BrewBotApp.Application.WaterChemistry.Queries;

public sealed class WaterProfileQueries : IWaterProfileQueries
{
    private readonly IWaterProfileReadRepository readRepository;
    private readonly IQueryAccessService accessService;
    private readonly IQueryRequestValidator requestValidator;

    public WaterProfileQueries(
        IWaterProfileReadRepository readRepository,
        IQueryAccessService accessService,
        IQueryRequestValidator requestValidator
    )
    {
        this.readRepository =
            readRepository ?? throw new ArgumentNullException(nameof(readRepository));
        this.accessService =
            accessService ?? throw new ArgumentNullException(nameof(accessService));
        this.requestValidator =
            requestValidator ?? throw new ArgumentNullException(nameof(requestValidator));
    }

    public async Task<QueryResult<WaterProfilePage>> ListProfilesAsync(
        WaterProfileListQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var access = this.accessService.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<WaterProfilePage>.Failure(access.Error);
        }

        if (query is null)
        {
            return QueryResult<WaterProfilePage>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "query")
            );
        }

        var paginationError = this.requestValidator.ValidatePagination(query.Offset, query.Limit);
        if (paginationError is not null)
        {
            return QueryResult<WaterProfilePage>.Failure(paginationError);
        }

        if (!TryNormalizeSearchText(query.Text, out var normalizedText, out var textError))
        {
            return QueryResult<WaterProfilePage>.Failure(textError!);
        }

        var normalizedQuery = query with { Text = normalizedText };
        var page = await this.readRepository.ListProfilesAsync(
            access.UserId,
            normalizedQuery,
            cancellationToken
        );
        return QueryResult<WaterProfilePage>.Success(page);
    }

    public async Task<QueryResult<WaterProfileDetails>> GetProfileDetailsAsync(
        WaterProfileDetailsQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var access = this.accessService.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<WaterProfileDetails>.Failure(access.Error);
        }

        if (query is null)
        {
            return QueryResult<WaterProfileDetails>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "query")
            );
        }

        if (query.WaterProfileId == Guid.Empty)
        {
            return QueryResult<WaterProfileDetails>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "WaterProfileId")
            );
        }

        var details = await this.readRepository.GetProfileDetailsAsync(
            access.UserId,
            query.WaterProfileId,
            query.IncludeArchived,
            cancellationToken
        );

        return details is null
            ? QueryResult<WaterProfileDetails>.Failure(
                new QueryError(QueryFailureKind.NotFound, "WaterProfile")
            )
            : QueryResult<WaterProfileDetails>.Success(details);
    }

    private static bool TryNormalizeSearchText(
        string? raw,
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
            error = new QueryError(QueryFailureKind.InvalidRequest, "Text");
            return false;
        }

        var trimmed = raw.Trim();
        if (trimmed.Length == 0)
        {
            normalized = null;
            error = null;
            return true;
        }

        if (trimmed.Length > WaterProfileValidation.MaxSearchTextLength)
        {
            normalized = null;
            error = new QueryError(QueryFailureKind.InvalidRequest, "Text");
            return false;
        }

        normalized = trimmed;
        error = null;
        return true;
    }
}
