using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Application.Recipes;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewSessionAnalysisReadRepository : IBrewSessionAnalysisReadRepository
{
    private readonly IUnitOfWork unitOfWork;

    public BrewSessionAnalysisReadRepository(IUnitOfWork unitOfWork)
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    public async Task<QueryResult<BrewSessionForecastSourceContext>> LoadForecastSourceAsync(
        Guid ownerId,
        Guid brewSessionId,
        bool includeArchived,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateArgs(ownerId, brewSessionId);

        var session = await this
            .unitOfWork.GetTable<BrewSessionRow>()
            .AsNoTracking()
            .Where(s => s.UserId == ownerId && s.Id == brewSessionId)
            .Where(s => includeArchived || s.ArchivedAt == null)
            .Select(s => new
            {
                s.Id,
                s.Status,
                s.BrewPlanId,
                s.PlanRevisionId,
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (session is null)
        {
            return QueryResult<BrewSessionForecastSourceContext>.Failure(
                new QueryError(QueryFailureKind.NotFound, "BrewSessionId")
            );
        }

        var revision = await this
            .unitOfWork.GetTable<BrewPlanRevisionRow>()
            .AsNoTracking()
            .Where(r =>
                r.UserId == ownerId
                && r.BrewPlanId == session.BrewPlanId
                && r.Id == session.PlanRevisionId
            )
            .Select(r => new
            {
                r.NameSnapshot,
                r.TargetVolumeMl,
                r.TargetVolumeBasis,
                r.TargetOgBrix,
                r.TargetFgBrix,
                r.TargetIbu,
                r.TargetColorEbc,
                r.TargetAbvPercent,
                r.EfficiencyPercent,
                r.EfficiencyBasis,
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (revision is null)
        {
            return QueryResult<BrewSessionForecastSourceContext>.Failure(
                new QueryError(QueryFailureKind.InvalidData, "PlanRevisionId")
            );
        }

        var usages = await this
            .unitOfWork.GetTable<BrewIngredientUsageRow>()
            .AsNoTracking()
            .Where(u =>
                u.UserId == ownerId && u.BrewSessionId == session.Id && u.CurrentRevisionId != null
            )
            .Join(
                this.unitOfWork.GetTable<BrewUsageRevisionRow>().AsNoTracking(),
                u => new
                {
                    u.UserId,
                    u.Id,
                    RevId = u.CurrentRevisionId!.Value,
                },
                r => new
                {
                    r.UserId,
                    Id = r.UsageId,
                    RevId = r.Id,
                },
                (u, r) => new { Usage = u, Revision = r }
            )
            .Where(x => !x.Revision.IsVoid)
            .OrderBy(x => x.Revision.OccurredAt == null)
            .ThenBy(x => x.Revision.OccurredAt)
            .ThenBy(x => x.Usage.Id)
            .Select(x => new
            {
                x.Usage.Id,
                x.Usage.PlanIngredientId,
                RevisionId = x.Revision.Id,
                x.Revision.OriginalName,
                x.Revision.CanonicalAtUseId,
                x.Revision.Amount,
                x.Revision.Unit,
                x.Revision.IngredientKind,
                x.Revision.Form,
                x.Revision.AlphaAcidPercent,
                x.Revision.ColorEbc,
                x.Revision.ExtractPercent,
                x.Revision.ExtractBasis,
                x.Revision.MoisturePercent,
                x.Revision.DensityGPerMl,
            })
            .ToListAsync(cancellationToken);

        var planIngredients = await this
            .unitOfWork.GetTable<BrewPlanIngredientRow>()
            .AsNoTracking()
            .Where(pi =>
                pi.UserId == ownerId
                && pi.BrewPlanId == session.BrewPlanId
                && pi.PlanRevisionId == session.PlanRevisionId
            )
            .Select(pi => new { pi.Id, pi.Stage })
            .ToDictionaryAsync(pi => pi.Id, pi => pi.Stage, cancellationToken);

        var planSteps = await this
            .unitOfWork.GetTable<BrewPlanStepRow>()
            .AsNoTracking()
            .Where(ps =>
                ps.UserId == ownerId
                && ps.BrewPlanId == session.BrewPlanId
                && ps.PlanRevisionId == session.PlanRevisionId
            )
            .OrderBy(ps => ps.Position)
            .ThenBy(ps => ps.Id)
            .Select(ps => new PlanStepTimingProjection(
                ps.Id,
                ps.ParentStepId,
                ps.Position,
                ps.IngredientId,
                ps.DurationSeconds,
                ps.RelativeOffsetSeconds,
                ps.TemperatureMinC,
                ps.TemperatureMaxC
            ))
            .ToListAsync(cancellationToken);

        var stepById = new Dictionary<Guid, PlanStepTimingProjection>(planSteps.Count);
        foreach (var step in planSteps)
        {
            stepById.TryAdd(step.Id, step);
        }

        var candidatesByPlanIngId = planSteps
            .Where(s => s.IngredientId.HasValue)
            .GroupBy(s => s.IngredientId!.Value)
            .ToDictionary(g => g.Key, g => g.OrderBy(s => s.Position).ThenBy(s => s.Id).ToList());

        var refIdsNeeded = usages
            .Where(u =>
                u.CanonicalAtUseId.HasValue
                && (
                    string.Equals(u.IngredientKind, "Malt", StringComparison.Ordinal)
                    || string.Equals(u.IngredientKind, "Adjunct", StringComparison.Ordinal)
                )
                && (!u.ExtractPercent.HasValue || !u.ColorEbc.HasValue)
            )
            .Select(u => u.CanonicalAtUseId!.Value)
            .Distinct()
            .ToArray();

        var refsByCanonical =
            new Dictionary<
                Guid,
                (decimal? ExtractPercent, string? ExtractBasis, decimal? ColorEbc)
            >();
        if (refIdsNeeded.Length > 0)
        {
            var refs = await this
                .unitOfWork.GetTable<IngredientReferenceRow>()
                .AsNoTracking()
                .Where(r => refIdsNeeded.Contains(r.CanonicalIngredientId))
                .Select(r => new
                {
                    r.CanonicalIngredientId,
                    r.ExtractPercent,
                    r.ExtractBasis,
                    r.ColorEbc,
                })
                .ToListAsync(cancellationToken);

            foreach (var r in refs)
            {
                refsByCanonical[r.CanonicalIngredientId] = (
                    r.ExtractPercent,
                    r.ExtractBasis,
                    r.ColorEbc
                );
            }
        }

        var forecastUsages = new List<BrewSessionForecastUsageInput>(usages.Count);
        foreach (var u in usages)
        {
            string? planStage = null;
            int? plannedDuration = null;
            decimal? wpTemp = null;
            if (u.PlanIngredientId.HasValue)
            {
                planIngredients.TryGetValue(u.PlanIngredientId.Value, out planStage);
                (plannedDuration, wpTemp) = ResolveHopTimingAndTemperature(
                    u.PlanIngredientId.Value,
                    candidatesByPlanIngId,
                    stepById
                );
            }

            decimal? refExtract = null;
            string? refExtractBasis = null;
            decimal? refColor = null;
            if (
                u.CanonicalAtUseId.HasValue
                && refsByCanonical.TryGetValue(u.CanonicalAtUseId.Value, out var refVals)
            )
            {
                refExtract = refVals.ExtractPercent;
                refExtractBasis = refVals.ExtractBasis;
                refColor = refVals.ColorEbc;
            }

            forecastUsages.Add(
                new BrewSessionForecastUsageInput(
                    u.Id,
                    u.RevisionId,
                    u.PlanIngredientId,
                    u.OriginalName,
                    u.CanonicalAtUseId,
                    u.Amount,
                    u.Unit,
                    u.IngredientKind,
                    u.Form,
                    u.AlphaAcidPercent,
                    u.ColorEbc,
                    u.ExtractPercent,
                    u.ExtractBasis,
                    u.MoisturePercent,
                    u.DensityGPerMl,
                    refExtract,
                    refExtractBasis,
                    refColor,
                    planStage,
                    plannedDuration,
                    PlannedRelativeOffsetSeconds: null,
                    wpTemp,
                    PlannedTotalBoilDurationSeconds: null
                )
            );
        }

        var (selectedPreBoilGravity, selectedPreBoilVolume, measurementDiagnostics) =
            await this.LoadPreBoilMeasurementsAsync(ownerId, session.Id, cancellationToken);

        return QueryResult<BrewSessionForecastSourceContext>.Success(
            new BrewSessionForecastSourceContext(
                session.Id,
                session.Status,
                session.BrewPlanId,
                session.PlanRevisionId,
                revision.NameSnapshot,
                revision.TargetVolumeMl,
                revision.TargetVolumeBasis,
                revision.TargetOgBrix,
                revision.TargetFgBrix,
                revision.TargetIbu,
                revision.TargetColorEbc,
                revision.TargetAbvPercent,
                revision.EfficiencyPercent,
                revision.EfficiencyBasis,
                PlanKettleLossMl: null,
                YeastApparentAttenuationPercent: null,
                forecastUsages,
                SelectedPreBoilGravity: selectedPreBoilGravity,
                SelectedPreBoilVolume: selectedPreBoilVolume,
                MeasurementDiagnostics: measurementDiagnostics
            )
        );
    }

    public async Task<QueryResult<BrewSessionTimelinePage>> ListSessionTimelineAsync(
        Guid ownerId,
        BrewSessionTimelineQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(query);
        ValidateArgs(ownerId, query.BrewSessionId);

        var session = await this
            .unitOfWork.GetTable<BrewSessionRow>()
            .AsNoTracking()
            .Where(s => s.UserId == ownerId && s.Id == query.BrewSessionId)
            .Where(s => query.IncludeArchived || s.ArchivedAt == null)
            .Select(s => new { s.Id, s.Status })
            .SingleOrDefaultAsync(cancellationToken);

        if (session is null)
        {
            return QueryResult<BrewSessionTimelinePage>.Failure(
                new QueryError(QueryFailureKind.NotFound, "BrewSessionId")
            );
        }

        var eventsQuery = this
            .unitOfWork.GetTable<BrewEventRow>()
            .AsNoTracking()
            .Where(e => e.UserId == ownerId && e.BrewSessionId == session.Id);

        if (query.EventKinds is { Count: > 0 })
        {
            var kinds = query
                .EventKinds.Select(k => k.Trim())
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            eventsQuery = eventsQuery.Where(e => kinds.Contains(e.Kind));
        }

        if (query.UsageId.HasValue)
        {
            var usageId = query.UsageId.Value;
            eventsQuery = eventsQuery.Where(e => e.UsageId == usageId);
        }

        if (query.StepId.HasValue)
        {
            var stepId = query.StepId.Value;
            eventsQuery = eventsQuery.Where(e => e.StepId == stepId);
        }

        var totalEvents = await eventsQuery.CountAsync(cancellationToken);

        List<BrewSessionTimelineEvent> events;
        if (totalEvents == 0 || query.Offset >= totalEvents)
        {
            events = [];
        }
        else
        {
            var rawEvents = await eventsQuery
                .OrderBy(e => e.CreatedAt)
                .ThenBy(e => e.Id)
                .Skip(query.Offset)
                .Take(query.Limit)
                .Select(e => new
                {
                    e.Id,
                    e.OperationId,
                    e.Kind,
                    e.OccurredAt,
                    e.Description,
                    e.StepId,
                    e.UsageId,
                    e.MeasurementId,
                    e.Metadata,
                    e.CreatedAt,
                })
                .ToListAsync(cancellationToken);

            events = new List<BrewSessionTimelineEvent>(rawEvents.Count);
            foreach (var e in rawEvents)
            {
                string? metadataJson = null;
                if (e.Metadata is not null)
                {
                    try
                    {
                        metadataJson = e.Metadata.RootElement.GetRawText();
                    }
                    finally
                    {
                        e.Metadata.Dispose();
                    }
                }

                events.Add(
                    new BrewSessionTimelineEvent(
                        e.Id,
                        e.OperationId,
                        e.Kind,
                        e.OccurredAt,
                        e.Description,
                        e.StepId,
                        e.UsageId,
                        e.MeasurementId,
                        metadataJson,
                        e.CreatedAt
                    )
                );
            }
        }

        var usagesQuery = this
            .unitOfWork.GetTable<BrewIngredientUsageRow>()
            .AsNoTracking()
            .Where(u => u.UserId == ownerId && u.BrewSessionId == session.Id);

        if (query.UsageId.HasValue)
        {
            var usageId = query.UsageId.Value;
            usagesQuery = usagesQuery.Where(u => u.Id == usageId);
        }

        var usageRows = await usagesQuery
            .OrderBy(u => u.CreatedAt)
            .ThenBy(u => u.Id)
            .Select(u => new
            {
                u.Id,
                u.StockMode,
                u.InventoryItemId,
                u.CanonicalIngredientId,
                u.PlanIngredientId,
                u.ConcurrencyVersion,
                Revisions = u
                    .BrewUsageRevisionItems.OrderBy(r => r.RevisionNumber)
                    .Select(r => new BrewSessionUsageRevisionSummary(
                        r.Id,
                        r.RevisionNumber,
                        r.OperationId,
                        r.OriginalName,
                        r.CanonicalAtUseId,
                        r.Amount,
                        r.Unit,
                        r.IngredientKind,
                        r.IsVoid,
                        r.OccurredAt,
                        r.Notes,
                        r.CreatedAt
                    ))
                    .ToList(),
                Allocations = u
                    .UsageLedgerAllocationItems.OrderBy(a => a.CreatedAt)
                    .ThenBy(a => a.Id)
                    .Select(a => new BrewSessionUsageAllocationSummary(
                        a.Id,
                        a.InventoryItemId,
                        a.TransactionId,
                        a.OperationId,
                        a.LineNumber,
                        a.ConsumedDelta,
                        a.Kind,
                        a.ReversesId,
                        a.CreatedAt
                    ))
                    .ToList(),
            })
            .ToListAsync(cancellationToken);

        var usageHistory = usageRows
            .Where(u =>
                query.IncludeVoidedUsages || (u.Revisions.Count > 0 && !u.Revisions[^1].IsVoid)
            )
            .Select(u => new BrewSessionUsageHistoryItem(
                u.Id,
                u.StockMode,
                u.InventoryItemId,
                u.CanonicalIngredientId,
                u.PlanIngredientId,
                u.ConcurrencyVersion,
                u.Revisions,
                u.Allocations
            ))
            .ToArray();

        var hasMore = (long)query.Offset + events.Count < totalEvents;
        return QueryResult<BrewSessionTimelinePage>.Success(
            new BrewSessionTimelinePage(
                session.Id,
                session.Status,
                totalEvents,
                hasMore,
                events,
                usageHistory
            )
        );
    }

    private sealed record PlanStepTimingProjection(
        Guid Id,
        Guid? ParentStepId,
        int Position,
        Guid? IngredientId,
        int? DurationSeconds,
        int? RelativeOffsetSeconds,
        decimal? TemperatureMinC,
        decimal? TemperatureMaxC
    );

    private static (int? DurationSeconds, decimal? TemperatureC) ResolveHopTimingAndTemperature(
        Guid planIngredientId,
        Dictionary<Guid, List<PlanStepTimingProjection>> candidatesByPlanIngId,
        Dictionary<Guid, PlanStepTimingProjection> stepById
    )
    {
        if (!candidatesByPlanIngId.TryGetValue(planIngredientId, out var linkedSteps))
        {
            return (null, null);
        }

        foreach (var step in linkedSteps)
        {
            if (step.DurationSeconds is < 0)
            {
                continue;
            }

            if (!step.DurationSeconds.HasValue && step.RelativeOffsetSeconds is < 0)
            {
                continue;
            }

            PlanStepTimingProjection? parent =
                step.ParentStepId.HasValue
                && step.ParentStepId.Value != step.Id
                && stepById.TryGetValue(step.ParentStepId.Value, out var resolvedParent)
                    ? resolvedParent
                    : null;

            var parentDuration = parent?.DurationSeconds is >= 0 ? parent.DurationSeconds : null;
            var duration = HopStepTiming.ResolveDurationSeconds(
                step.DurationSeconds,
                step.RelativeOffsetSeconds,
                parentDuration
            );

            if (duration is >= 0)
            {
                var temp = HopStepTiming.ResolveTemperatureC(
                    step.TemperatureMinC,
                    step.TemperatureMaxC,
                    parent?.TemperatureMinC,
                    parent?.TemperatureMaxC
                );
                return (duration, temp);
            }
        }

        return (null, null);
    }

    private static void ValidateArgs(Guid ownerId, Guid sessionId)
    {
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner ID cannot be empty.", nameof(ownerId));
        }

        if (sessionId == Guid.Empty)
        {
            throw new ArgumentException("BrewSession ID cannot be empty.", nameof(sessionId));
        }
    }
}
