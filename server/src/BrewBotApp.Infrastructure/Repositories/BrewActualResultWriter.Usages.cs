using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewActualResultWriter
{
    private sealed record ActiveUsageRevisionInfo(
        Guid RevisionId,
        Guid? CanonicalAtUseId,
        decimal? AlphaAcidPercent
    );

    private sealed record LoadedUsagesResult(
        IReadOnlyList<BrewActualResultUsage> Usages,
        IReadOnlyDictionary<Guid, ActiveUsageRevisionInfo> ActiveRevisionInfoByUsageId
    );

    private async Task<CommandResult<LoadedUsagesResult>> LoadUsageFactsAsync(
        BrewActualResultWriteContext context,
        SessionRootProjection session,
        CancellationToken cancellationToken
    )
    {
        var usageRows = await BuildUsagesQueryable(
                this.unitOfWork.GetTable<BrewIngredientUsageRow>(),
                context.OwnerId,
                context.BrewSessionId
            )
            .ToListAsync(cancellationToken);

        if (usageRows.Count == 0)
        {
            return CommandResult<LoadedUsagesResult>.Success(
                new LoadedUsagesResult([], new Dictionary<Guid, ActiveUsageRevisionInfo>())
            );
        }

        var seenUsageIds = new HashSet<Guid>();
        var revisionIds = new HashSet<Guid>();
        foreach (var u in usageRows)
        {
            if (
                u.Id == Guid.Empty
                || u.UserId != context.OwnerId
                || u.BrewSessionId != context.BrewSessionId
                || u.BrewPlanId != session.BrewPlanId
                || u.PlanRevisionId != session.PlanRevisionId
                || u.ConcurrencyVersion < 1
                || !u.CurrentRevisionId.HasValue
                || u.CurrentRevisionId.Value == Guid.Empty
                || !seenUsageIds.Add(u.Id)
            )
            {
                return InvalidData<LoadedUsagesResult>("Usages");
            }

            revisionIds.Add(u.CurrentRevisionId.Value);
        }

        var revisionRows = await BuildUsageRevisionsBatchQueryable(
                this.unitOfWork.GetTable<BrewUsageRevisionRow>(),
                context.OwnerId,
                context.BrewSessionId,
                revisionIds
            )
            .ToListAsync(cancellationToken);

        var revisionsById = new Dictionary<Guid, UsageRevisionProjection>(revisionRows.Count);
        foreach (var r in revisionRows)
        {
            if (
                r.Id == Guid.Empty
                || r.UserId != context.OwnerId
                || r.BrewSessionId != context.BrewSessionId
                || r.UsageId == Guid.Empty
                || r.RevisionNumber < 1
                || r.OperationId == Guid.Empty
                || !revisionsById.TryAdd(r.Id, r)
            )
            {
                return InvalidData<LoadedUsagesResult>("UsageRevisions");
            }
        }

        if (revisionsById.Count != revisionIds.Count)
        {
            return InvalidData<LoadedUsagesResult>("UsageRevisions");
        }

        var activeRevisionIds = new HashSet<Guid>();
        var activePairs = new HashSet<(Guid UsageId, Guid OperationId)>();
        var activeRevisionInfoByUsageId = new Dictionary<Guid, ActiveUsageRevisionInfo>();
        var orderedPairs = new List<(UsageProjection Usage, UsageRevisionProjection Revision)>(
            usageRows.Count
        );

        foreach (var u in usageRows.OrderBy(x => x.Id.ToString("D"), StringComparer.Ordinal))
        {
            var currentRevId = u.CurrentRevisionId!.Value;
            if (!revisionsById.TryGetValue(currentRevId, out var rev) || rev.UsageId != u.Id)
            {
                return InvalidData<LoadedUsagesResult>("UsageRevisions");
            }

            orderedPairs.Add((u, rev));
            if (!rev.IsVoid)
            {
                activeRevisionIds.Add(rev.Id);
                activePairs.Add((u.Id, rev.OperationId));
                activeRevisionInfoByUsageId[u.Id] = new ActiveUsageRevisionInfo(
                    rev.Id,
                    rev.CanonicalAtUseId,
                    rev.AlphaAcidPercent
                );
            }
        }

        var eventStepByUsageOp = new Dictionary<(Guid UsageId, Guid OperationId), Guid?>();
        if (activeRevisionIds.Count > 0)
        {
            var eventRows = await BuildUsageEventsBatchQueryable(
                    this.unitOfWork.GetTable<BrewEventRow>(),
                    this.unitOfWork.GetTable<BrewUsageRevisionRow>(),
                    context.OwnerId,
                    context.BrewSessionId,
                    activeRevisionIds
                )
                .ToListAsync(cancellationToken);

            var stepIdsByKey = new Dictionary<(Guid UsageId, Guid OperationId), HashSet<Guid>>();
            var nonBoilReferencedStepIds = new HashSet<Guid>();

            foreach (var ev in eventRows)
            {
                if (
                    !ev.UsageId.HasValue
                    || !activePairs.Contains((ev.UsageId.Value, ev.OperationId))
                )
                {
                    continue;
                }

                if (
                    ev.Id == Guid.Empty
                    || ev.UserId != context.OwnerId
                    || ev.BrewSessionId != context.BrewSessionId
                    || ev.UsageId.Value == Guid.Empty
                    || ev.OperationId == Guid.Empty
                )
                {
                    return InvalidData<LoadedUsagesResult>("UsageEvents");
                }

                if (!ev.StepId.HasValue)
                {
                    continue;
                }

                if (ev.StepId.Value == Guid.Empty)
                {
                    return InvalidData<LoadedUsagesResult>("UsageEventStepId");
                }

                var key = (ev.UsageId.Value, ev.OperationId);
                if (!stepIdsByKey.TryGetValue(key, out var stepSet))
                {
                    stepSet = [];
                    stepIdsByKey[key] = stepSet;
                }

                stepSet.Add(ev.StepId.Value);
            }

            foreach (var (u, rev) in orderedPairs)
            {
                if (rev.IsVoid)
                {
                    continue;
                }

                var key = (u.Id, rev.OperationId);
                if (!stepIdsByKey.TryGetValue(key, out var stepSet) || stepSet.Count == 0)
                {
                    eventStepByUsageOp[key] = null;
                    continue;
                }

                if (stepSet.Count > 1)
                {
                    return InvalidData<LoadedUsagesResult>("UsageEventStepId");
                }

                var singleStepId = stepSet.First();
                eventStepByUsageOp[key] = singleStepId;
                if (!session.BoilStepId.HasValue || singleStepId != session.BoilStepId.Value)
                {
                    nonBoilReferencedStepIds.Add(singleStepId);
                }
            }

            if (nonBoilReferencedStepIds.Count > 0)
            {
                var ownedSteps = await BuildOwnedStepsBatchQueryable(
                        this.unitOfWork.GetTable<BrewSessionStepRow>(),
                        context.OwnerId,
                        context.BrewSessionId,
                        nonBoilReferencedStepIds
                    )
                    .ToListAsync(cancellationToken);

                var validStepIds = new HashSet<Guid>();
                foreach (var st in ownedSteps)
                {
                    if (
                        st.UserId != context.OwnerId
                        || st.BrewSessionId != context.BrewSessionId
                        || st.BrewPlanId != session.BrewPlanId
                        || st.PlanRevisionId != session.PlanRevisionId
                    )
                    {
                        return InvalidData<LoadedUsagesResult>("UsageEventStepId");
                    }

                    validStepIds.Add(st.Id);
                }

                if (validStepIds.Count != nonBoilReferencedStepIds.Count)
                {
                    return InvalidData<LoadedUsagesResult>("UsageEventStepId");
                }
            }
        }

        var usages = new List<BrewActualResultUsage>(orderedPairs.Count);
        foreach (var (u, rev) in orderedPairs)
        {
            eventStepByUsageOp.TryGetValue((u.Id, rev.OperationId), out var eventStepId);
            usages.Add(
                new BrewActualResultUsage(
                    UserId: rev.UserId,
                    BrewSessionId: rev.BrewSessionId,
                    UsageId: u.Id,
                    CurrentRevisionId: u.CurrentRevisionId!.Value,
                    RevisionId: rev.Id,
                    IsVoid: rev.IsVoid,
                    IngredientKind: rev.IngredientKind,
                    CanonicalAtUseId: rev.CanonicalAtUseId,
                    OriginalName: rev.OriginalName,
                    Amount: rev.Amount,
                    Unit: rev.Unit,
                    Form: rev.Form,
                    AlphaAcidPercent: rev.AlphaAcidPercent,
                    OccurredAt: rev.OccurredAt,
                    EventStepId: rev.IsVoid ? null : eventStepId
                )
            );
        }

        return CommandResult<LoadedUsagesResult>.Success(
            new LoadedUsagesResult(usages, activeRevisionInfoByUsageId)
        );
    }
}
