using BrewBotApp.Application.BrewPlans.Models.Queries;
using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.BrewPlans.Queries;

public sealed class BrewPlanReservationQueries : IBrewPlanReservationQueries
{
    private readonly IBrewPlanReservationReadRepository readRepository;
    private readonly IQueryAccessService accessService;

    public BrewPlanReservationQueries(
        IBrewPlanReservationReadRepository readRepository,
        IQueryAccessService accessService
    )
    {
        this.readRepository =
            readRepository ?? throw new ArgumentNullException(nameof(readRepository));
        this.accessService =
            accessService ?? throw new ArgumentNullException(nameof(accessService));
    }

    public Task<QueryResult<BrewPlanCoverage>> GetPlanCoverageAsync(
        BrewPlanCoverageQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var access = this.accessService.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return Task.FromResult(QueryResult<BrewPlanCoverage>.Failure(access.Error));
        }

        if (query is null)
        {
            return Task.FromResult(
                QueryResult<BrewPlanCoverage>.Failure(
                    new QueryError(QueryFailureKind.InvalidRequest, "query")
                )
            );
        }

        if (query.BrewPlanId == Guid.Empty)
        {
            return Task.FromResult(
                QueryResult<BrewPlanCoverage>.Failure(
                    new QueryError(QueryFailureKind.InvalidRequest, "BrewPlanId")
                )
            );
        }

        if (query.RevisionId == Guid.Empty)
        {
            return Task.FromResult(
                QueryResult<BrewPlanCoverage>.Failure(
                    new QueryError(QueryFailureKind.InvalidRequest, "RevisionId")
                )
            );
        }

        return this.readRepository.GetPlanCoverageAsync(access.UserId, query, cancellationToken);
    }

    public Task<QueryResult<BrewPlanReservationsDetails>> GetPlanReservationsAsync(
        BrewPlanReservationsQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var access = this.accessService.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return Task.FromResult(QueryResult<BrewPlanReservationsDetails>.Failure(access.Error));
        }

        if (query is null)
        {
            return Task.FromResult(
                QueryResult<BrewPlanReservationsDetails>.Failure(
                    new QueryError(QueryFailureKind.InvalidRequest, "query")
                )
            );
        }

        if (query.BrewPlanId == Guid.Empty)
        {
            return Task.FromResult(
                QueryResult<BrewPlanReservationsDetails>.Failure(
                    new QueryError(QueryFailureKind.InvalidRequest, "BrewPlanId")
                )
            );
        }

        return this.readRepository.GetPlanReservationsAsync(
            access.UserId,
            query,
            cancellationToken
        );
    }
}
