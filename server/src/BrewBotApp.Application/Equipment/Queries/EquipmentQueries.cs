using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Common.Validation;
using BrewBotApp.Application.Equipment.Models.Queries;
using BrewBotApp.Application.Equipment.Models.Results;

namespace BrewBotApp.Application.Equipment.Queries;

public sealed class EquipmentQueries : IEquipmentQueries
{
    private readonly IEquipmentRepository repository;
    private readonly IQueryAccessService accessService;
    private readonly IQueryRequestValidator requestValidator;

    public EquipmentQueries(
        IEquipmentRepository repository,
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

    public async Task<QueryResult<EquipmentPage>> ListEquipmentAsync(
        EquipmentListQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var access = this.accessService.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<EquipmentPage>.Failure(access.Error);
        }

        if (query is null)
        {
            return QueryResult<EquipmentPage>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "query")
            );
        }

        var pagingError = this.requestValidator.ValidatePagination(query.Offset, query.Limit);
        if (pagingError is not null)
        {
            return QueryResult<EquipmentPage>.Failure(pagingError);
        }

        string? normalizedText = null;
        if (query.Text is not null)
        {
            var trimmedText = query.Text.Trim();
            if (trimmedText.Contains('\0', StringComparison.Ordinal) || trimmedText.Length > 200)
            {
                return QueryResult<EquipmentPage>.Failure(
                    new QueryError(QueryFailureKind.InvalidRequest, "Text")
                );
            }

            if (trimmedText.Length > 0)
            {
                normalizedText = trimmedText;
            }
        }

        string? normalizedKind = null;
        if (!string.IsNullOrWhiteSpace(query.Kind))
        {
            var trimmedKind = query.Kind.Trim();
            normalizedKind = CanonicalizeKind(trimmedKind);
            if (normalizedKind is null)
            {
                return QueryResult<EquipmentPage>.Failure(
                    new QueryError(QueryFailureKind.InvalidRequest, "Kind")
                );
            }
        }

        string? normalizedStatus = null;
        if (!string.IsNullOrWhiteSpace(query.OperationalStatus))
        {
            var trimmedStatus = query.OperationalStatus.Trim();
            normalizedStatus = CanonicalizeStatus(trimmedStatus);
            if (normalizedStatus is null)
            {
                return QueryResult<EquipmentPage>.Failure(
                    new QueryError(QueryFailureKind.InvalidRequest, "OperationalStatus")
                );
            }
        }

        var normalizedQuery = new EquipmentListQuery(
            Text: normalizedText,
            Kind: normalizedKind,
            OperationalStatus: normalizedStatus,
            IncludeArchived: query.IncludeArchived,
            Offset: query.Offset,
            Limit: query.Limit
        );

        return await this.repository.ListEquipmentAsync(
            access.UserId,
            normalizedQuery,
            cancellationToken
        );
    }

    public async Task<QueryResult<EquipmentDetails>> GetEquipmentAsync(
        EquipmentDetailsQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var access = this.accessService.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<EquipmentDetails>.Failure(access.Error);
        }

        if (query is null)
        {
            return QueryResult<EquipmentDetails>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "query")
            );
        }

        if (query.EquipmentId == Guid.Empty)
        {
            return QueryResult<EquipmentDetails>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "EquipmentId")
            );
        }

        return await this.repository.GetEquipmentAsync(access.UserId, query, cancellationToken);
    }

    private static readonly string[] validKinds =
    [
        "Kettle",
        "Fermenter",
        "Mill",
        "Chiller",
        "TemperatureController",
        "MeasuringDevice",
        "Other",
    ];

    private static readonly string[] validStatuses =
    [
        "Unknown",
        "Serviceable",
        "Faulty",
        "Maintenance",
    ];

    private static string? CanonicalizeKind(string value)
    {
        foreach (var valid in validKinds)
        {
            if (string.Equals(value, valid, StringComparison.OrdinalIgnoreCase))
            {
                return valid;
            }
        }

        return null;
    }

    private static string? CanonicalizeStatus(string value)
    {
        foreach (var valid in validStatuses)
        {
            if (string.Equals(value, valid, StringComparison.OrdinalIgnoreCase))
            {
                return valid;
            }
        }

        return null;
    }
}
