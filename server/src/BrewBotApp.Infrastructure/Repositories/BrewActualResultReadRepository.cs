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

        var rows = await BuildHistorySnapshotQueryable(
                this.unitOfWork.GetTable<BrewSessionRow>(),
                this.unitOfWork.GetTable<BrewCalculationRow>(),
                ownerId,
                query
            )
            .ToListAsync(cancellationToken);

        if (rows.Count == 0)
        {
            return QueryResult<BrewActualResultPage>.Failure(
                new QueryError(QueryFailureKind.NotFound)
            );
        }

        var header = rows[0];
        var totalRows = header.TotalRows;
        var items = new List<BrewActualResultSummary>(rows.Count);
        foreach (var row in rows)
        {
            if (!row.CalculationId.HasValue)
            {
                continue;
            }

            var isCurrent =
                header.SessionCurrentCalculationId.HasValue
                && header.SessionCurrentCalculationId.Value == row.CalculationId.Value;
            items.Add(
                MapSummary(
                    new CalculationSummaryProjection
                    {
                        Id = row.CalculationId.Value,
                        BrewSessionId = row.BrewSessionId,
                        BrewPlanId = row.BrewPlanId!.Value,
                        PlanRevisionId = row.PlanRevisionId!.Value,
                        PlanVersion = row.PlanVersion!.Value,
                        SessionVersion = row.SessionVersion,
                        CalculationPolicyId = row.CalculationPolicyId,
                        CreatedAt = row.CreatedAt!.Value,
                        EngineVersion = row.EngineVersion!,
                        AbvPercent = row.AbvPercent,
                        AbvMethod = row.AbvMethod,
                        AbvFormulaVersion = row.AbvFormulaVersion,
                        Ibu = row.Ibu,
                        IbuMethod = row.IbuMethod,
                        IbuFormulaVersion = row.IbuFormulaVersion,
                        ColorEbc = row.ColorEbc,
                        OgBrix = row.OgBrix,
                        FgBrix = row.FgBrix,
                        PreBoilMl = row.PreBoilMl,
                        PostBoilMl = row.PostBoilMl,
                        IntoFermenterMl = row.IntoFermenterMl,
                        PackagedMl = row.PackagedMl,
                        PredictedIntoFermenterMl = row.PredictedIntoFermenterMl,
                        EffectiveEfficiencyPercent = row.EffectiveEfficiencyPercent,
                        EffectiveEfficiencyBasis = row.EffectiveEfficiencyBasis,
                        EfficiencySource = row.EfficiencySource!,
                        MissingInputCodes = row.MissingInputCodes,
                    },
                    header.SessionId,
                    isCurrent
                )
            );
        }

        var hasMore = items.Count > 0 && (long)query.Offset + items.Count < totalRows;
        return QueryResult<BrewActualResultPage>.Success(
            new BrewActualResultPage(query, items, totalRows, hasMore)
        );
    }

    internal static IQueryable<HistorySnapshotRow> BuildHistorySnapshotQueryable(
        IQueryable<BrewSessionRow> sessions,
        IQueryable<BrewCalculationRow> calculations,
        Guid ownerId,
        BrewActualResultHistoryQuery query
    ) =>
        from s in sessions.AsNoTracking()
        where
            s.UserId == ownerId
            && s.Id == query.BrewSessionId
            && (query.IncludeArchived || s.ArchivedAt == null)
        let totalRows = calculations
            .AsNoTracking()
            .Count(c =>
                c.UserId == s.UserId
                && c.BrewSessionId == s.Id
                && c.BrewPlanId == s.BrewPlanId
                && c.PlanRevisionId == s.PlanRevisionId
                && c.Scope == actualResultScope
            )
        from c in calculations
            .AsNoTracking()
            .Where(c =>
                c.UserId == s.UserId
                && c.BrewSessionId == s.Id
                && c.BrewPlanId == s.BrewPlanId
                && c.PlanRevisionId == s.PlanRevisionId
                && c.Scope == actualResultScope
            )
            .OrderByDescending(c => c.CreatedAt)
            .ThenByDescending(c => c.Id)
            .Skip(query.Offset)
            .Take(query.Limit)
            .DefaultIfEmpty()
        orderby c != null ? (DateTimeOffset?)c.CreatedAt : null descending, c != null
            ? (Guid?)c.Id
            : null descending
        select new HistorySnapshotRow
        {
            SessionId = s.Id,
            SessionCurrentCalculationId = s.CurrentCalculationId,
            TotalRows = totalRows,
            CalculationId = c != null ? (Guid?)c.Id : null,
            BrewSessionId = c != null ? c.BrewSessionId : null,
            BrewPlanId = c != null ? (Guid?)c.BrewPlanId : null,
            PlanRevisionId = c != null ? (Guid?)c.PlanRevisionId : null,
            PlanVersion = c != null ? (long?)c.PlanVersion : null,
            SessionVersion = c != null ? c.SessionVersion : null,
            CalculationPolicyId = c != null ? c.CalculationPolicyId : null,
            CreatedAt = c != null ? (DateTimeOffset?)c.CreatedAt : null,
            EngineVersion = c != null ? c.EngineVersion : null,
            AbvPercent = c != null ? c.AbvPercent : null,
            AbvMethod = c != null ? c.AbvMethod : null,
            AbvFormulaVersion = c != null ? c.AbvFormulaVersion : null,
            Ibu = c != null ? c.Ibu : null,
            IbuMethod = c != null ? c.IbuMethod : null,
            IbuFormulaVersion = c != null ? c.IbuFormulaVersion : null,
            ColorEbc = c != null ? c.ColorEbc : null,
            OgBrix = c != null ? c.OgBrix : null,
            FgBrix = c != null ? c.FgBrix : null,
            PreBoilMl = c != null ? c.PreBoilMl : null,
            PostBoilMl = c != null ? c.PostBoilMl : null,
            IntoFermenterMl = c != null ? c.IntoFermenterMl : null,
            PackagedMl = c != null ? c.PackagedMl : null,
            PredictedIntoFermenterMl = c != null ? c.PredictedIntoFermenterMl : null,
            EffectiveEfficiencyPercent = c != null ? c.EffectiveEfficiencyPercent : null,
            EffectiveEfficiencyBasis = c != null ? c.EffectiveEfficiencyBasis : null,
            EfficiencySource = c != null ? c.EfficiencySource : null,
            MissingInputCodes = c != null ? c.MissingInputCodes : null,
        };

    internal sealed class HistorySnapshotRow
    {
        public Guid SessionId { get; init; }
        public Guid? SessionCurrentCalculationId { get; init; }
        public int TotalRows { get; init; }
        public Guid? CalculationId { get; init; }
        public Guid? BrewSessionId { get; init; }
        public Guid? BrewPlanId { get; init; }
        public Guid? PlanRevisionId { get; init; }
        public long? PlanVersion { get; init; }
        public long? SessionVersion { get; init; }
        public Guid? CalculationPolicyId { get; init; }
        public DateTimeOffset? CreatedAt { get; init; }
        public string? EngineVersion { get; init; }
        public decimal? AbvPercent { get; init; }
        public string? AbvMethod { get; init; }
        public string? AbvFormulaVersion { get; init; }
        public decimal? Ibu { get; init; }
        public string? IbuMethod { get; init; }
        public string? IbuFormulaVersion { get; init; }
        public decimal? ColorEbc { get; init; }
        public decimal? OgBrix { get; init; }
        public decimal? FgBrix { get; init; }
        public decimal? PreBoilMl { get; init; }
        public decimal? PostBoilMl { get; init; }
        public decimal? IntoFermenterMl { get; init; }
        public decimal? PackagedMl { get; init; }
        public decimal? PredictedIntoFermenterMl { get; init; }
        public decimal? EffectiveEfficiencyPercent { get; init; }
        public string? EffectiveEfficiencyBasis { get; init; }
        public string? EfficiencySource { get; init; }
        public string[]? MissingInputCodes { get; init; }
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
