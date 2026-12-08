using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Common.Validation;
using BrewBotApp.Application.Equipment.Models.Queries;
using BrewBotApp.Application.Equipment.Models.Results;

namespace BrewBotApp.Application.Equipment.Queries;

public sealed class MeasurementDeviceQueries : IMeasurementDeviceQueries
{
    private const int maxTextLength = 200;

    private readonly IMeasurementDeviceReadRepository repository;
    private readonly IQueryAccessService accessService;
    private readonly IQueryRequestValidator requestValidator;

    public MeasurementDeviceQueries(
        IMeasurementDeviceReadRepository repository,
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

    public async Task<QueryResult<MeasurementDevicePage>> ListDevicesAsync(
        MeasurementDeviceListQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var access = this.accessService.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<MeasurementDevicePage>.Failure(access.Error);
        }

        if (query is null)
        {
            return QueryResult<MeasurementDevicePage>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "query")
            );
        }

        var pagingError = this.requestValidator.ValidatePagination(query.Offset, query.Limit);
        if (pagingError is not null)
        {
            return QueryResult<MeasurementDevicePage>.Failure(pagingError);
        }

        string? normalizedText = null;
        if (query.Text is not null)
        {
            var trimmedText = query.Text.Trim();
            if (
                trimmedText.Contains('\0', StringComparison.Ordinal)
                || trimmedText.Length > maxTextLength
            )
            {
                return QueryResult<MeasurementDevicePage>.Failure(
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
            if (
                !MeasurementDeviceValidation.TryCanonicalizeDeviceKind(
                    query.Kind,
                    out var canonicalKind,
                    out _
                )
            )
            {
                return QueryResult<MeasurementDevicePage>.Failure(
                    new QueryError(QueryFailureKind.InvalidRequest, "Kind")
                );
            }

            normalizedKind = canonicalKind;
        }

        string? normalizedStatus = null;
        if (!string.IsNullOrWhiteSpace(query.EquipmentOperationalStatus))
        {
            if (
                !EquipmentCommandValidation.TryCanonicalizeVocabulary(
                    query.EquipmentOperationalStatus,
                    EquipmentCommandValidation.AllowedOperationalStatuses,
                    "EquipmentOperationalStatus",
                    out var canonicalStatus,
                    out _
                )
            )
            {
                return QueryResult<MeasurementDevicePage>.Failure(
                    new QueryError(QueryFailureKind.InvalidRequest, "EquipmentOperationalStatus")
                );
            }

            normalizedStatus = canonicalStatus;
        }

        var normalizedQuery = new MeasurementDeviceListQuery(
            Text: normalizedText,
            Kind: normalizedKind,
            EquipmentOperationalStatus: normalizedStatus,
            IncludeArchived: query.IncludeArchived,
            Offset: query.Offset,
            Limit: query.Limit
        );

        var page = await this.repository.ListDevicesAsync(
            access.UserId,
            normalizedQuery,
            cancellationToken
        );
        return QueryResult<MeasurementDevicePage>.Success(page);
    }

    public async Task<QueryResult<MeasurementDeviceDetails>> GetDeviceDetailsAsync(
        MeasurementDeviceDetailsQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var access = this.accessService.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<MeasurementDeviceDetails>.Failure(access.Error);
        }

        if (query is null)
        {
            return QueryResult<MeasurementDeviceDetails>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "query")
            );
        }

        if (query.MeasurementDeviceId == Guid.Empty)
        {
            return QueryResult<MeasurementDeviceDetails>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "MeasurementDeviceId")
            );
        }

        var details = await this.repository.GetDeviceDetailsAsync(
            access.UserId,
            query.MeasurementDeviceId,
            query.IncludeArchived,
            cancellationToken
        );

        return details is null
            ? QueryResult<MeasurementDeviceDetails>.Failure(
                new QueryError(QueryFailureKind.NotFound, "MeasurementDevice")
            )
            : QueryResult<MeasurementDeviceDetails>.Success(details);
    }
}
