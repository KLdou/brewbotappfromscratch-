using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Common.Validation;
using BrewBotApp.Application.Equipment.Models.Queries;
using BrewBotApp.Application.Equipment.Models.Results;

namespace BrewBotApp.Application.Equipment.Queries;

public sealed class EquipmentOccupancyQueries : IEquipmentOccupancyQueries
{
    private readonly IEquipmentOccupancyRepository repository;
    private readonly IQueryAccessService accessService;
    private readonly IQueryRequestValidator requestValidator;

    public EquipmentOccupancyQueries(
        IEquipmentOccupancyRepository repository,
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

    public async Task<QueryResult<EquipmentOccupancyPage>> ListOccupancyAsync(
        EquipmentOccupancyQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var access = this.accessService.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<EquipmentOccupancyPage>.Failure(access.Error);
        }

        if (query is null)
        {
            return QueryResult<EquipmentOccupancyPage>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "query")
            );
        }

        var pagingError = this.requestValidator.ValidatePagination(query.Offset, query.Limit);
        if (pagingError is not null)
        {
            return QueryResult<EquipmentOccupancyPage>.Failure(pagingError);
        }

        if (query.EquipmentId.HasValue && query.EquipmentId.Value == Guid.Empty)
        {
            return QueryResult<EquipmentOccupancyPage>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "EquipmentId")
            );
        }

        string? normalizedKind = null;
        if (!string.IsNullOrWhiteSpace(query.Kind))
        {
            if (
                !EquipmentCommandValidation.TryCanonicalizeVocabulary(
                    query.Kind,
                    EquipmentCommandValidation.AllowedKinds,
                    "Kind",
                    out var canonicalKind,
                    out _
                )
            )
            {
                return QueryResult<EquipmentOccupancyPage>.Failure(
                    new QueryError(QueryFailureKind.InvalidRequest, "Kind")
                );
            }

            normalizedKind = canonicalKind;
        }

        var normalizedQuery = new EquipmentOccupancyQuery(
            EquipmentId: query.EquipmentId,
            Kind: normalizedKind,
            IncludeArchivedEquipment: query.IncludeArchivedEquipment,
            Offset: query.Offset,
            Limit: query.Limit
        );

        return await this.repository.ListOccupancyAsync(
            access.UserId,
            normalizedQuery,
            cancellationToken
        );
    }
}
