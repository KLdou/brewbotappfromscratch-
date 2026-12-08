using BrewBotApp.Application.Canonical.Models.Queries;
using BrewBotApp.Application.Canonical.Models.Results;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Common.Validation;

namespace BrewBotApp.Application.Canonical.Queries;

public sealed class CanonicalIngredientCatalogQueries : ICanonicalIngredientCatalogQueries
{
    private const int maxTextLength = 200;
    private const int maxTagKeysCount = 20;
    private const int maxTagKeyLength = 100;

    private static readonly Dictionary<string, string> allowedKinds = new(
        StringComparer.OrdinalIgnoreCase
    )
    {
        ["Malt"] = "Malt",
        ["Hop"] = "Hop",
        ["Yeast"] = "Yeast",
        ["WaterAddition"] = "WaterAddition",
        ["Adjunct"] = "Adjunct",
        ["FiningOrProcessingAid"] = "FiningOrProcessingAid",
        ["Other"] = "Other",
    };

    private readonly ICanonicalIngredientCatalogRepository repository;
    private readonly IQueryAccessService accessService;
    private readonly IQueryRequestValidator requestValidator;

    public CanonicalIngredientCatalogQueries(
        ICanonicalIngredientCatalogRepository repository,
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

    public async Task<QueryResult<CanonicalIngredientDetails>> GetDetailsAsync(
        CanonicalIngredientDetailsQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var access = this.accessService.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<CanonicalIngredientDetails>.Failure(access.Error);
        }

        if (query is null)
        {
            return QueryResult<CanonicalIngredientDetails>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "query")
            );
        }

        if (query.CanonicalIngredientId == Guid.Empty)
        {
            return QueryResult<CanonicalIngredientDetails>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "CanonicalIngredientId")
            );
        }

        var details = await this.repository.GetDetailsAsync(
            query.CanonicalIngredientId,
            query.IncludeInactive,
            cancellationToken
        );

        return details is null
            ? QueryResult<CanonicalIngredientDetails>.Failure(
                new QueryError(QueryFailureKind.NotFound, "CanonicalIngredient")
            )
            : QueryResult<CanonicalIngredientDetails>.Success(details);
    }

    public async Task<QueryResult<CanonicalIngredientBrowsePage>> BrowseAsync(
        CanonicalIngredientBrowseQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var access = this.accessService.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<CanonicalIngredientBrowsePage>.Failure(access.Error);
        }

        if (query is null)
        {
            return QueryResult<CanonicalIngredientBrowsePage>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "query")
            );
        }

        var pagingError = this.requestValidator.ValidatePagination(query.Offset, query.Limit);
        if (pagingError is not null)
        {
            return QueryResult<CanonicalIngredientBrowsePage>.Failure(pagingError);
        }

        string? normalizedKind = null;
        if (query.Kind is not null)
        {
            if (query.Kind.Contains('\0', StringComparison.Ordinal))
            {
                return QueryResult<CanonicalIngredientBrowsePage>.Failure(
                    new QueryError(QueryFailureKind.InvalidRequest, "Kind")
                );
            }

            var trimmedKind = query.Kind.Trim();
            if (trimmedKind.Length > 0)
            {
                if (!allowedKinds.TryGetValue(trimmedKind, out var canonicalKind))
                {
                    return QueryResult<CanonicalIngredientBrowsePage>.Failure(
                        new QueryError(QueryFailureKind.InvalidRequest, "Kind")
                    );
                }

                normalizedKind = canonicalKind;
            }
        }

        IReadOnlyList<string>? normalizedTagKeys = null;
        if (query.TagKeys is not null && query.TagKeys.Count > 0)
        {
            if (query.TagKeys.Count > maxTagKeysCount)
            {
                return QueryResult<CanonicalIngredientBrowsePage>.Failure(
                    new QueryError(QueryFailureKind.InvalidRequest, "TagKeys")
                );
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            var list = new List<string>(query.TagKeys.Count);
            for (var i = 0; i < query.TagKeys.Count; i++)
            {
                var rawTag = query.TagKeys[i];
                if (
                    string.IsNullOrWhiteSpace(rawTag)
                    || rawTag.Contains('\0', StringComparison.Ordinal)
                )
                {
                    return QueryResult<CanonicalIngredientBrowsePage>.Failure(
                        new QueryError(QueryFailureKind.InvalidRequest, $"TagKeys[{i}]")
                    );
                }

                var trimmedTag = rawTag.Trim();
                if (trimmedTag.Length > maxTagKeyLength)
                {
                    return QueryResult<CanonicalIngredientBrowsePage>.Failure(
                        new QueryError(QueryFailureKind.InvalidRequest, $"TagKeys[{i}]")
                    );
                }

                if (seen.Add(trimmedTag))
                {
                    list.Add(trimmedTag);
                }
            }

            normalizedTagKeys = list.AsReadOnly();
        }

        string? normalizedText = null;
        if (query.Text is not null)
        {
            if (query.Text.Contains('\0', StringComparison.Ordinal))
            {
                return QueryResult<CanonicalIngredientBrowsePage>.Failure(
                    new QueryError(QueryFailureKind.InvalidRequest, "Text")
                );
            }

            var trimmedText = query.Text.Trim();
            if (trimmedText.Length > maxTextLength)
            {
                return QueryResult<CanonicalIngredientBrowsePage>.Failure(
                    new QueryError(QueryFailureKind.InvalidRequest, "Text")
                );
            }

            if (trimmedText.Length > 0)
            {
                normalizedText = trimmedText;
            }
        }

        if (query.ParentId == Guid.Empty)
        {
            return QueryResult<CanonicalIngredientBrowsePage>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "ParentId")
            );
        }

        var normalizedQuery = new CanonicalIngredientBrowseQuery(
            Kind: normalizedKind,
            TagKeys: normalizedTagKeys,
            Text: normalizedText,
            ParentId: query.ParentId,
            IncludeInactive: query.IncludeInactive,
            Offset: query.Offset,
            Limit: query.Limit
        );

        var page = await this.repository.BrowseAsync(normalizedQuery, cancellationToken);
        return QueryResult<CanonicalIngredientBrowsePage>.Success(page);
    }
}
