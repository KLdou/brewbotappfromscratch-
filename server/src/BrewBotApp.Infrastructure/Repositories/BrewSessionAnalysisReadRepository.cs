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

        const int maxAttempts = 2;
        for (var attempt = 0; attempt < maxAttempts; attempt++)
        {
            var (result, shouldRetry) = await this.LoadForecastSourceAttemptAsync(
                ownerId,
                brewSessionId,
                includeArchived,
                cancellationToken
            );
            if (!shouldRetry)
            {
                return result!;
            }
        }

        return QueryResult<BrewSessionForecastSourceContext>.Failure(
            new QueryError(QueryFailureKind.InvalidData, "BrewSessionId")
        );
    }

    internal static IQueryable<long?> BuildSessionConcurrencyVersionQuery(
        IQueryable<BrewSessionRow> source,
        Guid ownerId,
        Guid brewSessionId,
        bool includeArchived
    ) =>
        source
            .AsNoTracking()
            .Where(s => s.UserId == ownerId && s.Id == brewSessionId)
            .Where(s => includeArchived || s.ArchivedAt == null)
            .Select(s => (long?)s.ConcurrencyVersion);

    private async Task<(
        QueryResult<BrewSessionForecastSourceContext>? Result,
        bool ShouldRetry
    )> LoadForecastSourceAttemptAsync(
        Guid ownerId,
        Guid brewSessionId,
        bool includeArchived,
        CancellationToken cancellationToken
    )
    {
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
                s.ConcurrencyVersion,
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (session is null)
        {
            return (
                QueryResult<BrewSessionForecastSourceContext>.Failure(
                    new QueryError(QueryFailureKind.NotFound, "BrewSessionId")
                ),
                false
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
            return (
                QueryResult<BrewSessionForecastSourceContext>.Failure(
                    new QueryError(QueryFailureKind.InvalidData, "PlanRevisionId")
                ),
                false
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
                CurrentCanonicalIngredientId = x.Usage.CanonicalIngredientId,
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
        var candidatesByPlanIngId = new Dictionary<Guid, List<PlanStepTimingProjection>>();
        // planSteps is already ordered by Position then Id from the query above.
        foreach (var step in planSteps)
        {
            stepById.TryAdd(step.Id, step);
            if (step.IngredientId is { } ingredientId)
            {
                if (!candidatesByPlanIngId.TryGetValue(ingredientId, out var candidates))
                {
                    candidates = [];
                    candidatesByPlanIngId.Add(ingredientId, candidates);
                }

                candidates.Add(step);
            }
        }

        var canonicalKindIdsNeeded = usages
            .Where(u => u.IngredientKind is null && u.CurrentCanonicalIngredientId.HasValue)
            .Select(u => u.CurrentCanonicalIngredientId!.Value)
            .Distinct()
            .ToArray();

        var canonicalKindById = new Dictionary<Guid, string>();
        if (canonicalKindIdsNeeded.Length > 0)
        {
            var canonicalKinds = await BuildCanonicalKindsQuery(
                    this.unitOfWork.GetTable<CanonicalIngredientRow>(),
                    canonicalKindIdsNeeded
                )
                .ToListAsync(cancellationToken);

            foreach (var c in canonicalKinds)
            {
                canonicalKindById.TryAdd(c.Id, c.Kind);
            }
        }

        var refIdsNeeded = usages
            .Where(u =>
            {
                var effectiveKind = ResolveEffectiveFermentableKind(
                    u.IngredientKind,
                    u.CurrentCanonicalIngredientId,
                    canonicalKindById
                );
                return (u.CurrentCanonicalIngredientId ?? u.CanonicalAtUseId).HasValue
                    && IsReferencableFermentableKind(effectiveKind)
                    && (
                        !u.ExtractPercent.HasValue
                        || !u.ColorEbc.HasValue
                        || (
                            string.Equals(u.ExtractBasis, "DryBasis", StringComparison.Ordinal)
                            && !u.MoisturePercent.HasValue
                        )
                    );
            })
            .Select(u => (u.CurrentCanonicalIngredientId ?? u.CanonicalAtUseId)!.Value)
            .Distinct()
            .ToArray();

        var refsByCanonical = new Dictionary<Guid, LatestReferenceProjection>();
        if (refIdsNeeded.Length > 0)
        {
            var refs = await BuildLatestReferencesQuery(
                    this.unitOfWork.GetTable<IngredientReferenceRow>(),
                    refIdsNeeded
                )
                .ToListAsync(cancellationToken);

            foreach (var r in refs)
            {
                refsByCanonical.TryAdd(r.CanonicalIngredientId, r);
            }
        }

        var resolvedTimingByPlanIngId =
            new Dictionary<Guid, (int? DurationSeconds, decimal? TemperatureC)>();
        var forecastUsages = new List<BrewSessionForecastUsageInput>(usages.Count);
        foreach (var u in usages)
        {
            string? planStage = null;
            int? plannedDuration = null;
            decimal? wpTemp = null;
            if (u.PlanIngredientId is { } planIngredientId)
            {
                planIngredients.TryGetValue(planIngredientId, out planStage);
                if (
                    !resolvedTimingByPlanIngId.TryGetValue(planIngredientId, out var resolvedTiming)
                )
                {
                    resolvedTiming = ResolveHopTimingAndTemperature(
                        planIngredientId,
                        candidatesByPlanIngId,
                        stepById
                    );
                    resolvedTimingByPlanIngId.Add(planIngredientId, resolvedTiming);
                }

                (plannedDuration, wpTemp) = resolvedTiming;
            }

            var effectiveKind = ResolveEffectiveFermentableKind(
                u.IngredientKind,
                u.CurrentCanonicalIngredientId,
                canonicalKindById
            );
            var currentCanonicalKind = u.IngredientKind is null ? effectiveKind : null;
            var effectiveCanonicalId = u.CurrentCanonicalIngredientId ?? u.CanonicalAtUseId;
            LatestReferenceProjection? refVals = null;
            if (effectiveCanonicalId.HasValue && IsReferencableFermentableKind(effectiveKind))
            {
                refsByCanonical.TryGetValue(effectiveCanonicalId.Value, out refVals);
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
                    refVals?.ExtractPercent,
                    refVals?.ExtractBasis,
                    refVals?.ColorEbc,
                    planStage,
                    plannedDuration,
                    PlannedRelativeOffsetSeconds: null,
                    wpTemp,
                    PlannedTotalBoilDurationSeconds: null,
                    CurrentCanonicalIngredientId: u.CurrentCanonicalIngredientId,
                    ReferenceId: refVals?.Id,
                    ReferenceRevisionNumber: refVals?.RevisionNumber,
                    ReferenceMoisturePercent: refVals?.MoisturePercent,
                    CurrentCanonicalIngredientKind: currentCanonicalKind
                )
            );
        }

        var (selectedPreBoilGravity, selectedPreBoilVolume, measurementDiagnostics) =
            await this.LoadPreBoilMeasurementsAsync(ownerId, session.Id, cancellationToken);

        var currentSessionVersion = await BuildSessionConcurrencyVersionQuery(
                this.unitOfWork.GetTable<BrewSessionRow>(),
                ownerId,
                session.Id,
                includeArchived
            )
            .SingleOrDefaultAsync(cancellationToken);

        if (!currentSessionVersion.HasValue)
        {
            return (
                QueryResult<BrewSessionForecastSourceContext>.Failure(
                    new QueryError(QueryFailureKind.NotFound, "BrewSessionId")
                ),
                false
            );
        }

        if (currentSessionVersion.Value != session.ConcurrencyVersion)
        {
            return (null, true);
        }

        return (
            QueryResult<BrewSessionForecastSourceContext>.Success(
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
            ),
            false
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
            return QueryResult<BrewSessionTimelinePage>.Failure(
                new QueryError(QueryFailureKind.NotFound, "BrewSessionId")
            );
        }

        var eventsQuery = BuildTimelineEventsQuery(
            this.unitOfWork.GetTable<BrewEventRow>(),
            this.unitOfWork.GetTable<BrewUsageRevisionRow>(),
            ownerId,
            session.Id,
            query
        );

        var totalEvents = await eventsQuery.CountAsync(cancellationToken);

        List<BrewSessionTimelineEvent> events;
        var alreadyLoadedCorrectionEvents = new List<RawCorrectionEvent>();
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
                var metadataJson = ExtractAndDisposeMetadata(e.Metadata);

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

                if (correctionEventKinds.Contains(e.Kind, StringComparer.Ordinal))
                {
                    alreadyLoadedCorrectionEvents.Add(
                        new RawCorrectionEvent(
                            e.Id,
                            e.OperationId,
                            e.Kind,
                            e.UsageId,
                            metadataJson,
                            e.CreatedAt
                        )
                    );
                }
            }
        }

        var usagesQuery = BuildTimelineUsagesQuery(
            this.unitOfWork.GetTable<BrewIngredientUsageRow>(),
            ownerId,
            session.Id,
            query
        );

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
                        r.CreatedAt,
                        r.ManufacturerName,
                        r.CountryOfOrigin,
                        r.Form,
                        r.CropYear,
                        r.AlphaAcidPercent,
                        r.ColorEbc,
                        r.ExtractPercent,
                        r.ExtractBasis,
                        r.MoisturePercent,
                        r.ConcentrationPercent,
                        r.ConcentrationBasis,
                        r.DensityGPerMl,
                        r.GrainState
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

        var loadedRevisionsById = new Dictionary<Guid, RevisionFact>();
        var loadedUsageInventoryById = new Dictionary<Guid, Guid?>(usageRows.Count);
        var revisionOpIds = new HashSet<Guid>();
        foreach (var u in usageRows)
        {
            loadedUsageInventoryById[u.Id] = u.InventoryItemId;
            foreach (var r in u.Revisions)
            {
                loadedRevisionsById[r.RevisionId] = new RevisionFact(
                    r.RevisionId,
                    u.Id,
                    r.OperationId,
                    r.RevisionNumber,
                    r.IsVoid
                );
                revisionOpIds.Add(r.OperationId);
            }
        }

        var correctionsByRevId = await this.LoadRevisionCorrectionsAsync(
            ownerId,
            session.Id,
            session.BrewPlanId,
            session.PlanRevisionId,
            revisionOpIds.ToArray(),
            loadedRevisionsById,
            loadedUsageInventoryById,
            alreadyLoadedCorrectionEvents,
            cancellationToken
        );

        var usageHistory = usageRows
            .Select(u => new BrewSessionUsageHistoryItem(
                u.Id,
                u.StockMode,
                u.InventoryItemId,
                u.CanonicalIngredientId,
                u.PlanIngredientId,
                u.ConcurrencyVersion,
                u.Revisions.Select(r =>
                        correctionsByRevId.TryGetValue(r.RevisionId, out var correction)
                            ? r with
                            {
                                Correction = correction,
                            }
                            : r
                    )
                    .ToArray(),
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

    internal sealed record LatestReferenceProjection(
        Guid Id,
        Guid CanonicalIngredientId,
        int RevisionNumber,
        decimal? ExtractPercent,
        string? ExtractBasis,
        decimal? MoisturePercent,
        decimal? ColorEbc
    );

    internal sealed record CanonicalKindProjection(Guid Id, string Kind);

    private static bool IsReferencableFermentableKind(string? ingredientKind) =>
        string.Equals(ingredientKind, "Malt", StringComparison.Ordinal)
        || string.Equals(ingredientKind, "Adjunct", StringComparison.Ordinal);

    private static string? ResolveEffectiveFermentableKind(
        string? revisionKind,
        Guid? currentCanonicalId,
        IReadOnlyDictionary<Guid, string> canonicalKindById
    )
    {
        if (revisionKind is not null)
        {
            return revisionKind;
        }

        if (
            currentCanonicalId.HasValue
            && canonicalKindById.TryGetValue(currentCanonicalId.Value, out var kind)
            && IsReferencableFermentableKind(kind)
        )
        {
            return kind;
        }

        return null;
    }

    internal static IQueryable<CanonicalKindProjection> BuildCanonicalKindsQuery(
        IQueryable<CanonicalIngredientRow> source,
        Guid[] canonicalIds
    ) =>
        source
            .AsNoTracking()
            .Where(c => canonicalIds.Contains(c.Id))
            .Select(c => new CanonicalKindProjection(c.Id, c.Kind));

    internal static IQueryable<LatestReferenceProjection> BuildLatestReferencesQuery(
        IQueryable<IngredientReferenceRow> source,
        Guid[] canonicalIds
    ) =>
        source
            .AsNoTracking()
            .Where(r => canonicalIds.Contains(r.CanonicalIngredientId))
            .Where(r =>
                r.Id
                == source
                    .AsNoTracking()
                    .Where(inner => inner.CanonicalIngredientId == r.CanonicalIngredientId)
                    .OrderByDescending(inner => inner.RevisionNumber)
                    .ThenByDescending(inner => inner.EffectiveFrom)
                    .ThenBy(inner => inner.Id)
                    .Select(inner => inner.Id)
                    .First()
            )
            .Select(r => new LatestReferenceProjection(
                r.Id,
                r.CanonicalIngredientId,
                r.RevisionNumber,
                r.ExtractPercent,
                r.ExtractBasis,
                r.MoisturePercent,
                r.ColorEbc
            ));
}
