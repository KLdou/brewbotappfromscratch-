using System.Text.Json;
using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewSessionAnalysisReadRepository
{
    private const string correctedEventKind = "IngredientUsageCorrected";
    private const string voidedEventKind = "IngredientUsageVoided";
    private const string packageReplacedEventKind = "IngredientUsagePackageReplaced";

    private static readonly string[] correctionEventKinds =
    [
        correctedEventKind,
        voidedEventKind,
        packageReplacedEventKind,
    ];

    internal static IQueryable<BrewEventRow> BuildTimelineEventsQuery(
        IQueryable<BrewEventRow> events,
        IQueryable<BrewUsageRevisionRow> revisions,
        Guid ownerId,
        Guid sessionId,
        BrewSessionTimelineQuery query
    )
    {
        var eventsQuery = events
            .AsNoTracking()
            .Where(e => e.UserId == ownerId && e.BrewSessionId == sessionId);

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
            var scopedRevisions = revisions.AsNoTracking();
            var scopedEvents = events.AsNoTracking();
            eventsQuery = eventsQuery.Where(e =>
                e.UsageId == usageId
                || (
                    e.Kind == packageReplacedEventKind
                    && e.UsageId != null
                    && e.UsageId != usageId
                    && scopedRevisions.Count(r =>
                        r.UserId == ownerId
                        && r.BrewSessionId == sessionId
                        && r.OperationId == e.OperationId
                        && r.IsVoid
                    ) == 1
                    && scopedRevisions.Any(r =>
                        r.UserId == ownerId
                        && r.BrewSessionId == sessionId
                        && r.UsageId == usageId
                        && r.IsVoid
                        && r.OperationId == e.OperationId
                    )
                    && scopedRevisions.Count(r =>
                        r.UserId == ownerId
                        && r.BrewSessionId == sessionId
                        && r.OperationId == e.OperationId
                        && !r.IsVoid
                        && r.RevisionNumber == 1
                    ) == 1
                    && scopedRevisions.Any(r =>
                        r.UserId == ownerId
                        && r.BrewSessionId == sessionId
                        && r.UsageId == e.UsageId
                        && !r.IsVoid
                        && r.RevisionNumber == 1
                        && r.OperationId == e.OperationId
                    )
                    && scopedEvents.Count(other =>
                        other.UserId == ownerId
                        && other.BrewSessionId == sessionId
                        && other.OperationId == e.OperationId
                        && other.Kind == packageReplacedEventKind
                    ) == 1
                )
            );
        }

        if (query.StepId.HasValue)
        {
            var stepId = query.StepId.Value;
            eventsQuery = eventsQuery.Where(e => e.StepId == stepId);
        }

        return eventsQuery;
    }

    internal static IQueryable<BrewIngredientUsageRow> BuildTimelineUsagesQuery(
        IQueryable<BrewIngredientUsageRow> usages,
        Guid ownerId,
        Guid sessionId,
        BrewSessionTimelineQuery query
    )
    {
        var usagesQuery = usages
            .AsNoTracking()
            .Where(u => u.UserId == ownerId && u.BrewSessionId == sessionId);

        if (query.UsageId.HasValue)
        {
            var usageId = query.UsageId.Value;
            usagesQuery = usagesQuery.Where(u => u.Id == usageId);
        }

        if (!query.IncludeVoidedUsages)
        {
            usagesQuery = usagesQuery.Where(u =>
                u.BrewUsageRevisionItems.Any()
                && !u
                    .BrewUsageRevisionItems.OrderByDescending(r => r.RevisionNumber)
                    .Select(r => r.IsVoid)
                    .First()
            );
        }

        return usagesQuery;
    }

    internal int LastLegacyPredecessorLookupCount { get; private set; }

    private sealed class NonVoidRevisionPredecessorIndex
    {
        private readonly Dictionary<(Guid UsageId, int RevisionNumber), HashSet<Guid>> byKey = [];

        public int LookupCount { get; private set; }

        public void Add(RevisionFact fact)
        {
            if (fact.IsVoid)
            {
                return;
            }

            var key = (fact.UsageId, fact.RevisionNumber);
            if (!this.byKey.TryGetValue(key, out var ids))
            {
                ids = [];
                this.byKey[key] = ids;
            }

            ids.Add(fact.Id);
        }

        public bool HasAny(Guid usageId, int revisionNumber)
        {
            this.LookupCount++;
            return this.byKey.TryGetValue((usageId, revisionNumber), out var ids) && ids.Count > 0;
        }

        public bool TryGetSingleRevisionId(Guid usageId, int revisionNumber, out Guid revisionId)
        {
            this.LookupCount++;
            if (this.byKey.TryGetValue((usageId, revisionNumber), out var ids) && ids.Count == 1)
            {
                revisionId = ids.First();
                return true;
            }

            revisionId = Guid.Empty;
            return false;
        }
    }

    private sealed record RawCorrectionEvent(
        Guid EventId,
        Guid OperationId,
        string Kind,
        Guid? UsageId,
        string? MetadataJson,
        DateTimeOffset CreatedAt
    );

    private sealed record RevisionFact(
        Guid Id,
        Guid UsageId,
        Guid OperationId,
        int RevisionNumber,
        bool IsVoid
    );

    private sealed record ParsedSide(
        Guid UsageId,
        Guid RevisionId,
        bool HasInventoryItemId,
        Guid? InventoryItemId,
        Guid? PlanIngredientId
    );

    private sealed record ParsedV1CorrectionMetadata(
        string Action,
        string? Reason,
        bool? ExplicitPlanLineDetach,
        ParsedSide Before,
        ParsedSide? After,
        Guid? VoidRevisionId
    );

    internal static IQueryable<Guid> BuildValidPlanIngredientIdsQuery(
        IQueryable<BrewPlanIngredientRow> planIngredients,
        Guid ownerId,
        Guid brewPlanId,
        Guid planRevisionId,
        Guid[] referencedPlanIngredientIds
    ) =>
        planIngredients
            .AsNoTracking()
            .Where(pi =>
                pi.UserId == ownerId
                && pi.BrewPlanId == brewPlanId
                && pi.PlanRevisionId == planRevisionId
                && referencedPlanIngredientIds.Contains(pi.Id)
            )
            .Select(pi => pi.Id);

    private async Task<Dictionary<Guid, BrewSessionUsageCorrection>> LoadRevisionCorrectionsAsync(
        Guid ownerId,
        Guid sessionId,
        Guid brewPlanId,
        Guid planRevisionId,
        Guid[] revisionOperationIds,
        IReadOnlyDictionary<Guid, RevisionFact> loadedRevisionsById,
        IReadOnlyDictionary<Guid, Guid?> loadedUsageInventoryById,
        IReadOnlyList<RawCorrectionEvent> alreadyLoadedEvents,
        CancellationToken cancellationToken
    )
    {
        var result = new Dictionary<Guid, BrewSessionUsageCorrection>();
        if (revisionOperationIds.Length == 0)
        {
            return result;
        }

        var revisionOpIdSet = revisionOperationIds.ToHashSet();
        var alreadyLoadedIds = alreadyLoadedEvents.Select(e => e.EventId).ToHashSet();
        var events = alreadyLoadedEvents
            .Where(e =>
                revisionOpIdSet.Contains(e.OperationId)
                && correctionEventKinds.Contains(e.Kind, StringComparer.Ordinal)
            )
            .ToList();

        var rawEvents = await this
            .unitOfWork.GetTable<BrewEventRow>()
            .AsNoTracking()
            .Where(e =>
                e.UserId == ownerId
                && e.BrewSessionId == sessionId
                && revisionOperationIds.Contains(e.OperationId)
                && correctionEventKinds.Contains(e.Kind)
                && !alreadyLoadedIds.Contains(e.Id)
            )
            .OrderBy(e => e.CreatedAt)
            .ThenBy(e => e.Id)
            .Select(e => new
            {
                e.Id,
                e.OperationId,
                e.Kind,
                e.UsageId,
                e.Metadata,
                e.CreatedAt,
            })
            .ToListAsync(cancellationToken);

        foreach (var e in rawEvents)
        {
            var metadataJson = ExtractAndDisposeMetadata(e.Metadata);
            events.Add(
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

        events.Sort(
            static (left, right) =>
            {
                var byCreated = left.CreatedAt.CompareTo(right.CreatedAt);
                return byCreated != 0 ? byCreated : left.EventId.CompareTo(right.EventId);
            }
        );

        if (events.Count == 0)
        {
            return result;
        }

        var parsedByEventId = new Dictionary<Guid, ParsedV1CorrectionMetadata>();
        var referencedRevIds = new HashSet<Guid>();
        var referencedUsageIds = new HashSet<Guid>();
        var referencedPlanIngredientIds = new HashSet<Guid>();
        var correctionOpIds = events.Select(e => e.OperationId).Distinct().ToArray();

        foreach (var ev in events)
        {
            if (ev.MetadataJson is null)
            {
                continue;
            }

            var expectedAction = ExpectedActionForEventKind(ev.Kind);
            if (expectedAction is null)
            {
                continue;
            }

            var parsed = TryParseV1CorrectionMetadata(ev.MetadataJson, expectedAction);
            if (parsed is null)
            {
                continue;
            }

            parsedByEventId[ev.EventId] = parsed;
            referencedRevIds.Add(parsed.Before.RevisionId);
            referencedUsageIds.Add(parsed.Before.UsageId);
            if (parsed.Before.PlanIngredientId.HasValue)
            {
                referencedPlanIngredientIds.Add(parsed.Before.PlanIngredientId.Value);
            }

            if (parsed.After is not null)
            {
                referencedRevIds.Add(parsed.After.RevisionId);
                referencedUsageIds.Add(parsed.After.UsageId);
                if (parsed.After.PlanIngredientId.HasValue)
                {
                    referencedPlanIngredientIds.Add(parsed.After.PlanIngredientId.Value);
                }
            }

            if (parsed.VoidRevisionId.HasValue)
            {
                referencedRevIds.Add(parsed.VoidRevisionId.Value);
            }
        }

        var revIdsArray = referencedRevIds.ToArray();
        var factRows = await this
            .unitOfWork.GetTable<BrewUsageRevisionRow>()
            .AsNoTracking()
            .Where(r =>
                r.UserId == ownerId
                && r.BrewSessionId == sessionId
                && (correctionOpIds.Contains(r.OperationId) || revIdsArray.Contains(r.Id))
            )
            .Select(r => new RevisionFact(
                r.Id,
                r.UsageId,
                r.OperationId,
                r.RevisionNumber,
                r.IsVoid
            ))
            .ToListAsync(cancellationToken);

        var revById = new Dictionary<Guid, RevisionFact>(
            loadedRevisionsById.Count + factRows.Count
        );
        foreach (var kvp in loadedRevisionsById)
        {
            revById[kvp.Key] = kvp.Value;
        }

        foreach (var fact in factRows)
        {
            revById[fact.Id] = fact;
            referencedUsageIds.Add(fact.UsageId);
        }

        // Load immutable InventoryItemId for referenced usages not already loaded in usageRows.
        var usageInventoryById = new Dictionary<Guid, Guid?>(loadedUsageInventoryById.Count);
        foreach (var kvp in loadedUsageInventoryById)
        {
            usageInventoryById[kvp.Key] = kvp.Value;
        }

        var missingUsageIds = referencedUsageIds
            .Where(id => !usageInventoryById.ContainsKey(id))
            .ToArray();
        if (missingUsageIds.Length > 0)
        {
            var fetchedUsages = await this
                .unitOfWork.GetTable<BrewIngredientUsageRow>()
                .AsNoTracking()
                .Where(u =>
                    u.UserId == ownerId
                    && u.BrewSessionId == sessionId
                    && missingUsageIds.Contains(u.Id)
                )
                .Select(u => new { u.Id, u.InventoryItemId })
                .ToListAsync(cancellationToken);

            foreach (var u in fetchedUsages)
            {
                usageInventoryById[u.Id] = u.InventoryItemId;
            }
        }

        var opRevisionsByOpId = revById
            .Values.GroupBy(r => r.OperationId)
            .ToDictionary(g => g.Key, g => g.ToList());
        var allReplaceEventCountByOpId = events
            .Where(e => e.Kind == packageReplacedEventKind)
            .GroupBy(e => e.OperationId)
            .ToDictionary(g => g.Key, g => g.Count());
        var predecessorIndex = new NonVoidRevisionPredecessorIndex();
        foreach (var rev in revById.Values)
        {
            predecessorIndex.Add(rev);
        }

        // Filter-independent predecessor lookup for unambiguous legacy null-metadata swaps (one batched query).
        var missingPredUsageIds = new HashSet<Guid>();
        var missingPredRevNumbers = new HashSet<int>();
        foreach (var ev in events)
        {
            if (
                TryMatchLegacyPackageSwapStructure(
                    ev,
                    allReplaceEventCountByOpId,
                    opRevisionsByOpId,
                    out var voidRev,
                    out var newRev
                )
                && IsValidPackageSwapInventory(usageInventoryById, voidRev.UsageId, newRev.UsageId)
                && voidRev.RevisionNumber > 1
            )
            {
                var prevNum = voidRev.RevisionNumber - 1;
                if (!predecessorIndex.HasAny(voidRev.UsageId, prevNum))
                {
                    missingPredUsageIds.Add(voidRev.UsageId);
                    missingPredRevNumbers.Add(prevNum);
                }
            }
        }

        if (missingPredUsageIds.Count > 0)
        {
            var predUsageArray = missingPredUsageIds.ToArray();
            var predRevNumArray = missingPredRevNumbers.ToArray();
            var predecessors = await this
                .unitOfWork.GetTable<BrewUsageRevisionRow>()
                .AsNoTracking()
                .Where(r =>
                    r.UserId == ownerId
                    && r.BrewSessionId == sessionId
                    && !r.IsVoid
                    && predUsageArray.Contains(r.UsageId)
                    && predRevNumArray.Contains(r.RevisionNumber)
                )
                .Select(r => new RevisionFact(
                    r.Id,
                    r.UsageId,
                    r.OperationId,
                    r.RevisionNumber,
                    r.IsVoid
                ))
                .ToListAsync(cancellationToken);

            foreach (var p in predecessors)
            {
                revById[p.Id] = p;
                predecessorIndex.Add(p);
            }
        }

        HashSet<Guid> validPlanIngredientIds;
        if (referencedPlanIngredientIds.Count > 0)
        {
            var fetchedPlanIngredientIds = await BuildValidPlanIngredientIdsQuery(
                    this.unitOfWork.GetTable<BrewPlanIngredientRow>(),
                    ownerId,
                    brewPlanId,
                    planRevisionId,
                    referencedPlanIngredientIds.ToArray()
                )
                .ToListAsync(cancellationToken);
            validPlanIngredientIds = fetchedPlanIngredientIds.ToHashSet();
        }
        else
        {
            validPlanIngredientIds = [];
        }

        // Collect all valid candidate claims first so insertion/event order never decides conflicts.
        var claimsByRevId = new Dictionary<Guid, List<BrewSessionUsageCorrection>>();
        foreach (var ev in events)
        {
            if (ev.MetadataJson is not null)
            {
                if (!parsedByEventId.TryGetValue(ev.EventId, out var parsed))
                {
                    continue;
                }

                CollectValidatedV1Correction(
                    ev,
                    parsed,
                    revById,
                    usageInventoryById,
                    validPlanIngredientIds,
                    claimsByRevId
                );
            }
            else if (
                TryMatchLegacyPackageSwapStructure(
                    ev,
                    allReplaceEventCountByOpId,
                    opRevisionsByOpId,
                    out var voidRev,
                    out var newRev
                )
            )
            {
                CollectLegacyPackageSwapIfUnambiguous(
                    ev,
                    voidRev,
                    newRev,
                    usageInventoryById,
                    predecessorIndex,
                    claimsByRevId
                );
            }
        }

        this.LastLegacyPredecessorLookupCount = predecessorIndex.LookupCount;

        // Any revision claimed by >1 valid correction marks all linked DTOs conflicted (skipped deterministically).
        var conflictedEventIds = new HashSet<Guid>();
        foreach (var list in claimsByRevId.Values)
        {
            if (list.Count > 1)
            {
                foreach (var dto in list)
                {
                    if (dto.EventId.HasValue)
                    {
                        conflictedEventIds.Add(dto.EventId.Value);
                    }
                }
            }
        }

        foreach (var (revId, list) in claimsByRevId)
        {
            if (list.Count != 1)
            {
                continue;
            }

            var candidate = list[0];
            if (candidate.EventId.HasValue && conflictedEventIds.Contains(candidate.EventId.Value))
            {
                continue;
            }

            result[revId] = candidate;
        }

        return result;
    }

    private static void AddClaim(
        Dictionary<Guid, List<BrewSessionUsageCorrection>> target,
        Guid revisionId,
        BrewSessionUsageCorrection dto
    )
    {
        if (!target.TryGetValue(revisionId, out var list))
        {
            list = [];
            target[revisionId] = list;
        }

        list.Add(dto);
    }

    private static void CollectValidatedV1Correction(
        RawCorrectionEvent ev,
        ParsedV1CorrectionMetadata parsed,
        IReadOnlyDictionary<Guid, RevisionFact> revById,
        IReadOnlyDictionary<Guid, Guid?> usageInventoryById,
        IReadOnlySet<Guid> validPlanIngredientIds,
        Dictionary<Guid, List<BrewSessionUsageCorrection>> target
    )
    {
        if (
            !revById.TryGetValue(parsed.Before.RevisionId, out var beforeRev)
            || beforeRev.UsageId != parsed.Before.UsageId
            || beforeRev.IsVoid
            || !usageInventoryById.TryGetValue(parsed.Before.UsageId, out var beforeImmutableInv)
            || (
                parsed.Before.HasInventoryItemId
                && parsed.Before.InventoryItemId != beforeImmutableInv
            )
        )
        {
            return;
        }

        // Contradictory explicit detach with non-null after plan line is invalid.
        if (
            parsed.ExplicitPlanLineDetach == true
            && parsed.After?.PlanIngredientId.HasValue == true
        )
        {
            return;
        }

        // Non-null plan ingredient links on either side must belong to this session's frozen plan revision.
        if (
            (
                parsed.Before.PlanIngredientId.HasValue
                && !validPlanIngredientIds.Contains(parsed.Before.PlanIngredientId.Value)
            )
            || (
                parsed.After?.PlanIngredientId.HasValue == true
                && !validPlanIngredientIds.Contains(parsed.After.PlanIngredientId.Value)
            )
        )
        {
            return;
        }

        if (parsed.Action == "Correct")
        {
            if (
                ev.UsageId != parsed.Before.UsageId
                || parsed.After is null
                || parsed.After.UsageId != parsed.Before.UsageId
                || parsed.VoidRevisionId.HasValue
                || (
                    parsed.After.HasInventoryItemId
                    && parsed.After.InventoryItemId != beforeImmutableInv
                )
                || !revById.TryGetValue(parsed.After.RevisionId, out var afterRev)
                || afterRev.UsageId != parsed.After.UsageId
                || afterRev.OperationId != ev.OperationId
                || afterRev.IsVoid
                || afterRev.RevisionNumber != beforeRev.RevisionNumber + 1
            )
            {
                return;
            }

            AddClaim(target, afterRev.Id, BuildCorrectionDto(ev, parsed));
            return;
        }

        if (parsed.Action == "Void")
        {
            if (
                ev.UsageId != parsed.Before.UsageId
                || parsed.After is not null
                || !parsed.VoidRevisionId.HasValue
                || !revById.TryGetValue(parsed.VoidRevisionId.Value, out var voidRev)
                || voidRev.UsageId != parsed.Before.UsageId
                || voidRev.OperationId != ev.OperationId
                || !voidRev.IsVoid
                || voidRev.RevisionNumber != beforeRev.RevisionNumber + 1
            )
            {
                return;
            }

            AddClaim(target, voidRev.Id, BuildCorrectionDto(ev, parsed));
            return;
        }

        if (parsed.Action == "PackageSwap")
        {
            if (
                parsed.After is null
                || ev.UsageId != parsed.After.UsageId
                || parsed.After.UsageId == parsed.Before.UsageId
                || !usageInventoryById.TryGetValue(parsed.After.UsageId, out var afterImmutableInv)
                || !afterImmutableInv.HasValue
                || afterImmutableInv == beforeImmutableInv
                || (
                    parsed.After.HasInventoryItemId
                    && parsed.After.InventoryItemId != afterImmutableInv
                )
                || !parsed.VoidRevisionId.HasValue
                || !revById.TryGetValue(parsed.VoidRevisionId.Value, out var voidRev)
                || voidRev.UsageId != parsed.Before.UsageId
                || voidRev.OperationId != ev.OperationId
                || !voidRev.IsVoid
                || voidRev.RevisionNumber != beforeRev.RevisionNumber + 1
                || !revById.TryGetValue(parsed.After.RevisionId, out var afterRev)
                || afterRev.UsageId != parsed.After.UsageId
                || afterRev.OperationId != ev.OperationId
                || afterRev.IsVoid
                || afterRev.RevisionNumber != 1
            )
            {
                return;
            }

            var dto = BuildCorrectionDto(ev, parsed);
            AddClaim(target, voidRev.Id, dto);
            AddClaim(target, afterRev.Id, dto);
        }
    }

    private static bool IsValidPackageSwapInventory(
        IReadOnlyDictionary<Guid, Guid?> usageInventoryById,
        Guid beforeUsageId,
        Guid afterUsageId
    ) =>
        usageInventoryById.TryGetValue(beforeUsageId, out var beforeInv)
        && usageInventoryById.TryGetValue(afterUsageId, out var afterInv)
        && afterInv.HasValue
        && afterInv != beforeInv;

    private static bool TryMatchLegacyPackageSwapStructure(
        RawCorrectionEvent ev,
        IReadOnlyDictionary<Guid, int> allReplaceEventCountByOpId,
        IReadOnlyDictionary<Guid, List<RevisionFact>> opRevisionsByOpId,
        out RevisionFact voidRev,
        out RevisionFact newRev
    )
    {
        voidRev = null!;
        newRev = null!;
        if (
            ev.MetadataJson is not null
            || ev.Kind != packageReplacedEventKind
            || !ev.UsageId.HasValue
            || !allReplaceEventCountByOpId.TryGetValue(ev.OperationId, out var repCount)
            || repCount != 1
            || !opRevisionsByOpId.TryGetValue(ev.OperationId, out var opRevs)
        )
        {
            return false;
        }

        RevisionFact? foundVoid = null;
        RevisionFact? foundNew = null;
        var voidCount = 0;
        var initialCount = 0;
        foreach (var rev in opRevs)
        {
            if (rev.IsVoid)
            {
                voidCount++;
                foundVoid = rev;
            }
            else if (rev.RevisionNumber == 1)
            {
                initialCount++;
                foundNew = rev;
            }
        }

        if (
            voidCount != 1
            || initialCount != 1
            || foundNew!.UsageId != ev.UsageId.Value
            || foundVoid!.UsageId == ev.UsageId.Value
        )
        {
            return false;
        }

        voidRev = foundVoid;
        newRev = foundNew;
        return true;
    }

    private static void CollectLegacyPackageSwapIfUnambiguous(
        RawCorrectionEvent ev,
        RevisionFact voidRev,
        RevisionFact newRev,
        IReadOnlyDictionary<Guid, Guid?> usageInventoryById,
        NonVoidRevisionPredecessorIndex predecessorIndex,
        Dictionary<Guid, List<BrewSessionUsageCorrection>> target
    )
    {
        if (!IsValidPackageSwapInventory(usageInventoryById, voidRev.UsageId, newRev.UsageId))
        {
            return;
        }

        Guid? beforeRevId = null;
        if (
            voidRev.RevisionNumber > 1
            && predecessorIndex.TryGetSingleRevisionId(
                voidRev.UsageId,
                voidRev.RevisionNumber - 1,
                out var resolvedBeforeRevId
            )
        )
        {
            beforeRevId = resolvedBeforeRevId;
        }

        var dto = new BrewSessionUsageCorrection(
            Action: "PackageSwap",
            OperationId: ev.OperationId,
            EventId: ev.EventId,
            Reason: null,
            ExplicitPlanLineDetach: null,
            BeforeUsageId: voidRev.UsageId,
            BeforeRevisionId: beforeRevId,
            BeforeInventoryItemId: null,
            BeforePlanIngredientId: null,
            AfterUsageId: newRev.UsageId,
            AfterRevisionId: newRev.Id,
            AfterInventoryItemId: null,
            AfterPlanIngredientId: null,
            VoidRevisionId: voidRev.Id,
            MetadataJson: null
        );
        AddClaim(target, voidRev.Id, dto);
        AddClaim(target, newRev.Id, dto);
    }

    private static BrewSessionUsageCorrection BuildCorrectionDto(
        RawCorrectionEvent ev,
        ParsedV1CorrectionMetadata parsed
    ) =>
        new(
            Action: parsed.Action,
            OperationId: ev.OperationId,
            EventId: ev.EventId,
            Reason: parsed.Reason,
            ExplicitPlanLineDetach: parsed.ExplicitPlanLineDetach,
            BeforeUsageId: parsed.Before.UsageId,
            BeforeRevisionId: parsed.Before.RevisionId,
            BeforeInventoryItemId: parsed.Before.InventoryItemId,
            BeforePlanIngredientId: parsed.Before.PlanIngredientId,
            AfterUsageId: parsed.After?.UsageId,
            AfterRevisionId: parsed.After?.RevisionId,
            AfterInventoryItemId: parsed.After?.InventoryItemId,
            AfterPlanIngredientId: parsed.After?.PlanIngredientId,
            VoidRevisionId: parsed.VoidRevisionId,
            MetadataJson: ev.MetadataJson
        );

    private static string? ExtractAndDisposeMetadata(JsonDocument? metadata)
    {
        if (metadata is null)
        {
            return null;
        }

        try
        {
            return metadata.RootElement.GetRawText();
        }
        finally
        {
            metadata.Dispose();
        }
    }

    private static string? ExpectedActionForEventKind(string kind) =>
        kind switch
        {
            correctedEventKind => "Correct",
            voidedEventKind => "Void",
            packageReplacedEventKind => "PackageSwap",
            _ => null,
        };

    private static ParsedV1CorrectionMetadata? TryParseV1CorrectionMetadata(
        string metadataJson,
        string expectedAction
    )
    {
        try
        {
            using var doc = JsonDocument.Parse(metadataJson);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            if (
                !root.TryGetProperty("schemaVersion", out var versionProp)
                || versionProp.ValueKind != JsonValueKind.Number
                || !versionProp.TryGetInt32(out var version)
                || version != 1
            )
            {
                return null;
            }

            if (
                !root.TryGetProperty("action", out var actionProp)
                || actionProp.ValueKind != JsonValueKind.String
                || !string.Equals(actionProp.GetString(), expectedAction, StringComparison.Ordinal)
            )
            {
                return null;
            }

            string? reason = null;
            if (root.TryGetProperty("reason", out var reasonProp))
            {
                if (reasonProp.ValueKind == JsonValueKind.String)
                {
                    reason = reasonProp.GetString();
                }
                else if (reasonProp.ValueKind != JsonValueKind.Null)
                {
                    return null;
                }
            }

            bool? explicitDetach = null;
            if (root.TryGetProperty("explicitPlanLineDetach", out var detachProp))
            {
                if (
                    detachProp.ValueKind != JsonValueKind.True
                    && detachProp.ValueKind != JsonValueKind.False
                )
                {
                    return null;
                }

                explicitDetach = detachProp.GetBoolean();
            }

            if (
                !root.TryGetProperty("before", out var beforeProp)
                || !TryParseSide(beforeProp, out var before)
                || before is null
            )
            {
                return null;
            }

            ParsedSide? after = null;
            if (root.TryGetProperty("after", out var afterProp))
            {
                if (expectedAction == "Void")
                {
                    if (afterProp.ValueKind != JsonValueKind.Null)
                    {
                        return null;
                    }
                }
                else if (!TryParseSide(afterProp, out after) || after is null)
                {
                    return null;
                }
            }
            else if (expectedAction != "Void")
            {
                return null;
            }

            Guid? voidRevisionId = null;
            if (root.TryGetProperty("voidRevisionId", out var voidRevProp))
            {
                if (voidRevProp.ValueKind == JsonValueKind.String)
                {
                    if (
                        !Guid.TryParseExact(voidRevProp.GetString(), "D", out var parsedVoidRevId)
                        || parsedVoidRevId == Guid.Empty
                    )
                    {
                        return null;
                    }

                    voidRevisionId = parsedVoidRevId;
                }
                else if (voidRevProp.ValueKind != JsonValueKind.Null)
                {
                    return null;
                }
            }

            if (expectedAction == "Correct" && voidRevisionId.HasValue)
            {
                return null;
            }

            if (
                (expectedAction == "Void" || expectedAction == "PackageSwap")
                && !voidRevisionId.HasValue
            )
            {
                return null;
            }

            return new ParsedV1CorrectionMetadata(
                expectedAction,
                reason,
                explicitDetach,
                before,
                after,
                voidRevisionId
            );
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool TryParseSide(JsonElement element, out ParsedSide? side)
    {
        side = null;
        if (element.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        if (
            !TryReadRequiredGuid(element, "usageId", out var usageId)
            || !TryReadRequiredGuid(element, "revisionId", out var revisionId)
            || !TryReadOptionalGuid(
                element,
                "inventoryItemId",
                out var hasInventoryItemId,
                out var inventoryItemId
            )
            || !TryReadOptionalGuid(element, "planIngredientId", out _, out var planIngredientId)
        )
        {
            return false;
        }

        side = new ParsedSide(
            usageId,
            revisionId,
            hasInventoryItemId,
            inventoryItemId,
            planIngredientId
        );
        return true;
    }

    private static bool TryReadRequiredGuid(JsonElement obj, string propertyName, out Guid value)
    {
        value = Guid.Empty;
        if (
            !obj.TryGetProperty(propertyName, out var prop)
            || prop.ValueKind != JsonValueKind.String
        )
        {
            return false;
        }

        return Guid.TryParseExact(prop.GetString(), "D", out value) && value != Guid.Empty;
    }

    private static bool TryReadOptionalGuid(
        JsonElement obj,
        string propertyName,
        out bool present,
        out Guid? value
    )
    {
        present = false;
        value = null;
        if (!obj.TryGetProperty(propertyName, out var prop))
        {
            return true;
        }

        present = true;
        if (prop.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (
            prop.ValueKind != JsonValueKind.String
            || !Guid.TryParseExact(prop.GetString(), "D", out var parsed)
            || parsed == Guid.Empty
        )
        {
            return false;
        }

        value = parsed;
        return true;
    }
}
