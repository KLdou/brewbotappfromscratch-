using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Queries;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewActualResultReadRepository : IBrewActualResultReadRepository
{
    private const string actualResultScope = "ActualResult";
    private const string actualForecastScope = "ActualForecast";

    private readonly IUnitOfWork unitOfWork;

    public BrewActualResultReadRepository(IUnitOfWork unitOfWork)
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    public async Task<QueryResult<BrewActualResultCurrent>> GetCurrentAsync(
        Guid ownerId,
        BrewActualResultCurrentQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner ID cannot be empty.", nameof(ownerId));
        }

        ArgumentNullException.ThrowIfNull(query);

        var session = await this.LoadVisibleSessionAsync(
            ownerId,
            query.BrewSessionId,
            query.IncludeArchived,
            cancellationToken
        );
        if (session is null)
        {
            return QueryResult<BrewActualResultCurrent>.Failure(
                new QueryError(QueryFailureKind.NotFound)
            );
        }

        if (session.CurrentCalculationId is null)
        {
            return QueryResult<BrewActualResultCurrent>.Success(
                new BrewActualResultCurrent(query.BrewSessionId, null)
            );
        }

        var currentCalcId = session.CurrentCalculationId.Value;
        if (currentCalcId == Guid.Empty)
        {
            return QueryResult<BrewActualResultCurrent>.Failure(
                new QueryError(QueryFailureKind.InvalidData, "CurrentCalculationId")
            );
        }

        var calc = await this
            .unitOfWork.GetTable<BrewCalculationRow>()
            .AsNoTracking()
            .Where(c => c.UserId == ownerId && c.Id == currentCalcId)
            .Select(c => new CalculationDetailProjection
            {
                Id = c.Id,
                UserId = c.UserId,
                BrewSessionId = c.BrewSessionId,
                BrewPlanId = c.BrewPlanId,
                PlanRevisionId = c.PlanRevisionId,
                Scope = c.Scope,
                PlanVersion = c.PlanVersion,
                SessionVersion = c.SessionVersion,
                CalculationPolicyId = c.CalculationPolicyId,
                CreatedAt = c.CreatedAt,
                EngineVersion = c.EngineVersion,
                AbvPercent = c.AbvPercent,
                AbvMethod = c.AbvMethod,
                AbvFormulaVersion = c.AbvFormulaVersion,
                Ibu = c.Ibu,
                IbuMethod = c.IbuMethod,
                IbuFormulaVersion = c.IbuFormulaVersion,
                ColorEbc = c.ColorEbc,
                OgBrix = c.OgBrix,
                FgBrix = c.FgBrix,
                PreBoilMl = c.PreBoilMl,
                PostBoilMl = c.PostBoilMl,
                IntoFermenterMl = c.IntoFermenterMl,
                PackagedMl = c.PackagedMl,
                PredictedIntoFermenterMl = c.PredictedIntoFermenterMl,
                EffectiveEfficiencyPercent = c.EffectiveEfficiencyPercent,
                EffectiveEfficiencyBasis = c.EffectiveEfficiencyBasis,
                EfficiencySource = c.EfficiencySource,
                BoilStepId = c.BoilStepId,
                BoilStepVersion = c.BoilStepVersion,
                BoilStepStatus = c.BoilStepStatus,
                BoilStartedAt = c.BoilStartedAt,
                BoilEndedAt = c.BoilEndedAt,
                MissingInputCodes = c.MissingInputCodes,
            })
            .FirstOrDefaultAsync(cancellationToken);

        // Verify ownership & exact session/plan/frozen-revision context BEFORE checking ActualForecast.
        if (
            calc is null
            || calc.UserId != ownerId
            || calc.Id != currentCalcId
            || calc.BrewSessionId != session.Id
            || calc.BrewPlanId != session.BrewPlanId
            || calc.PlanRevisionId != session.PlanRevisionId
        )
        {
            return QueryResult<BrewActualResultCurrent>.Failure(
                new QueryError(QueryFailureKind.InvalidData, "CurrentCalculationId")
            );
        }

        if (string.Equals(calc.Scope, actualForecastScope, StringComparison.Ordinal))
        {
            return QueryResult<BrewActualResultCurrent>.Success(
                new BrewActualResultCurrent(query.BrewSessionId, null)
            );
        }

        if (!string.Equals(calc.Scope, actualResultScope, StringComparison.Ordinal))
        {
            return QueryResult<BrewActualResultCurrent>.Failure(
                new QueryError(QueryFailureKind.InvalidData, "CurrentCalculationId")
            );
        }

        var inputsResult = await this.LoadAndValidateInputsAsync(
            ownerId,
            session.Id,
            calc.Id,
            cancellationToken
        );
        if (inputsResult.Error is not null)
        {
            return QueryResult<BrewActualResultCurrent>.Failure(inputsResult.Error);
        }

        var details = MapDetails(
            calc,
            isCurrent: true,
            inputsResult.MeasurementInputs!,
            inputsResult.UsageInputs!
        );
        return QueryResult<BrewActualResultCurrent>.Success(
            new BrewActualResultCurrent(query.BrewSessionId, details)
        );
    }

    public async Task<QueryResult<BrewActualResultPage>> ListHistoryAsync(
        Guid ownerId,
        BrewActualResultHistoryQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner ID cannot be empty.", nameof(ownerId));
        }

        ArgumentNullException.ThrowIfNull(query);

        var session = await this.LoadVisibleSessionAsync(
            ownerId,
            query.BrewSessionId,
            query.IncludeArchived,
            cancellationToken
        );
        if (session is null)
        {
            return QueryResult<BrewActualResultPage>.Failure(
                new QueryError(QueryFailureKind.NotFound)
            );
        }

        var scoped = this
            .unitOfWork.GetTable<BrewCalculationRow>()
            .AsNoTracking()
            .Where(c =>
                c.UserId == ownerId
                && c.BrewSessionId == session.Id
                && c.BrewPlanId == session.BrewPlanId
                && c.PlanRevisionId == session.PlanRevisionId
                && c.Scope == actualResultScope
            );

        var totalRows = await scoped.CountAsync(cancellationToken);
        if (totalRows == 0 || query.Offset >= totalRows)
        {
            return QueryResult<BrewActualResultPage>.Success(
                new BrewActualResultPage(query, [], totalRows, false)
            );
        }

        var pageRows = await scoped
            .OrderByDescending(c => c.CreatedAt)
            .ThenByDescending(c => c.Id)
            .Skip(query.Offset)
            .Take(query.Limit)
            .Select(c => new CalculationSummaryProjection
            {
                Id = c.Id,
                BrewSessionId = c.BrewSessionId,
                BrewPlanId = c.BrewPlanId,
                PlanRevisionId = c.PlanRevisionId,
                PlanVersion = c.PlanVersion,
                SessionVersion = c.SessionVersion,
                CalculationPolicyId = c.CalculationPolicyId,
                CreatedAt = c.CreatedAt,
                EngineVersion = c.EngineVersion,
                AbvPercent = c.AbvPercent,
                AbvMethod = c.AbvMethod,
                AbvFormulaVersion = c.AbvFormulaVersion,
                Ibu = c.Ibu,
                IbuMethod = c.IbuMethod,
                IbuFormulaVersion = c.IbuFormulaVersion,
                ColorEbc = c.ColorEbc,
                OgBrix = c.OgBrix,
                FgBrix = c.FgBrix,
                PreBoilMl = c.PreBoilMl,
                PostBoilMl = c.PostBoilMl,
                IntoFermenterMl = c.IntoFermenterMl,
                PackagedMl = c.PackagedMl,
                PredictedIntoFermenterMl = c.PredictedIntoFermenterMl,
                EffectiveEfficiencyPercent = c.EffectiveEfficiencyPercent,
                EffectiveEfficiencyBasis = c.EffectiveEfficiencyBasis,
                EfficiencySource = c.EfficiencySource,
                MissingInputCodes = c.MissingInputCodes,
            })
            .ToListAsync(cancellationToken);

        var items = new List<BrewActualResultSummary>(pageRows.Count);
        foreach (var row in pageRows)
        {
            var isCurrent =
                session.CurrentCalculationId.HasValue
                && session.CurrentCalculationId.Value == row.Id;
            items.Add(MapSummary(row, session.Id, isCurrent));
        }

        var hasMore = (long)query.Offset + items.Count < totalRows;
        return QueryResult<BrewActualResultPage>.Success(
            new BrewActualResultPage(query, items, totalRows, hasMore)
        );
    }

    public async Task<QueryResult<BrewActualResultDetails>> GetDetailsAsync(
        Guid ownerId,
        BrewActualResultDetailsQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner ID cannot be empty.", nameof(ownerId));
        }

        ArgumentNullException.ThrowIfNull(query);

        var root = await (
            from session in this.unitOfWork.GetTable<BrewSessionRow>().AsNoTracking()
            join c in this.unitOfWork.GetTable<BrewCalculationRow>().AsNoTracking()
                on new
                {
                    session.UserId,
                    BrewSessionId = (Guid?)session.Id,
                    session.BrewPlanId,
                    session.PlanRevisionId,
                } equals new
                {
                    c.UserId,
                    c.BrewSessionId,
                    c.BrewPlanId,
                    c.PlanRevisionId,
                }
            where
                session.UserId == ownerId
                && session.Id == query.BrewSessionId
                && (query.IncludeArchived || session.ArchivedAt == null)
                && c.Id == query.CalculationId
                && c.Scope == actualResultScope
            select new CalculationDetailWithSessionProjection
            {
                SessionId = session.Id,
                SessionCurrentCalculationId = session.CurrentCalculationId,
                Calculation = new CalculationDetailProjection
                {
                    Id = c.Id,
                    UserId = c.UserId,
                    BrewSessionId = c.BrewSessionId,
                    BrewPlanId = c.BrewPlanId,
                    PlanRevisionId = c.PlanRevisionId,
                    Scope = c.Scope,
                    PlanVersion = c.PlanVersion,
                    SessionVersion = c.SessionVersion,
                    CalculationPolicyId = c.CalculationPolicyId,
                    CreatedAt = c.CreatedAt,
                    EngineVersion = c.EngineVersion,
                    AbvPercent = c.AbvPercent,
                    AbvMethod = c.AbvMethod,
                    AbvFormulaVersion = c.AbvFormulaVersion,
                    Ibu = c.Ibu,
                    IbuMethod = c.IbuMethod,
                    IbuFormulaVersion = c.IbuFormulaVersion,
                    ColorEbc = c.ColorEbc,
                    OgBrix = c.OgBrix,
                    FgBrix = c.FgBrix,
                    PreBoilMl = c.PreBoilMl,
                    PostBoilMl = c.PostBoilMl,
                    IntoFermenterMl = c.IntoFermenterMl,
                    PackagedMl = c.PackagedMl,
                    PredictedIntoFermenterMl = c.PredictedIntoFermenterMl,
                    EffectiveEfficiencyPercent = c.EffectiveEfficiencyPercent,
                    EffectiveEfficiencyBasis = c.EffectiveEfficiencyBasis,
                    EfficiencySource = c.EfficiencySource,
                    BoilStepId = c.BoilStepId,
                    BoilStepVersion = c.BoilStepVersion,
                    BoilStepStatus = c.BoilStepStatus,
                    BoilStartedAt = c.BoilStartedAt,
                    BoilEndedAt = c.BoilEndedAt,
                    MissingInputCodes = c.MissingInputCodes,
                },
            }
        ).FirstOrDefaultAsync(cancellationToken);

        if (root is null)
        {
            return QueryResult<BrewActualResultDetails>.Failure(
                new QueryError(QueryFailureKind.NotFound)
            );
        }

        var inputsResult = await this.LoadAndValidateInputsAsync(
            ownerId,
            root.SessionId,
            root.Calculation.Id,
            cancellationToken
        );
        if (inputsResult.Error is not null)
        {
            return QueryResult<BrewActualResultDetails>.Failure(inputsResult.Error);
        }

        var isCurrent =
            root.SessionCurrentCalculationId.HasValue
            && root.SessionCurrentCalculationId.Value == root.Calculation.Id;
        var details = MapDetails(
            root.Calculation,
            isCurrent,
            inputsResult.MeasurementInputs!,
            inputsResult.UsageInputs!
        );
        return QueryResult<BrewActualResultDetails>.Success(details);
    }

    private Task<SessionPointerProjection?> LoadVisibleSessionAsync(
        Guid ownerId,
        Guid brewSessionId,
        bool includeArchived,
        CancellationToken cancellationToken
    ) =>
        this
            .unitOfWork.GetTable<BrewSessionRow>()
            .AsNoTracking()
            .Where(session =>
                session.UserId == ownerId
                && session.Id == brewSessionId
                && (includeArchived || session.ArchivedAt == null)
            )
            .Select(session => new SessionPointerProjection
            {
                Id = session.Id,
                UserId = session.UserId,
                BrewPlanId = session.BrewPlanId,
                PlanRevisionId = session.PlanRevisionId,
                CurrentCalculationId = session.CurrentCalculationId,
            })
            .FirstOrDefaultAsync(cancellationToken);
}
