using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Commands;
using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewSessionUsageWriteRepository
{
    private static BrewUsageReservationPreview BuildReservationImpactPreview(
        Guid ownerId,
        PreparedRecordBrewIngredientUsage command,
        string sessionStatus,
        long sessionConcurrencyVersion,
        Guid? resolvedPlanIngredientId,
        BrewUsageProjectionEvidence evidence,
        IReadOnlyList<BrewSessionUsageProjection.ScopedPlanChoice> resolvedChoices,
        DateTimeOffset issuedAtUtc,
        DateTimeOffset expiresAtUtc
    )
    {
        var snapshotsById = evidence.Reservations.ToDictionary(r => r.ReservationId);

        var packages = evidence
            .Packages.OrderBy(p => p.PackageId)
            .Select(p => new BrewUsageAffectedPackagePreview(
                p.PackageId,
                p.CanonicalIngredientId,
                p.Unit,
                p.AmountBefore,
                p.AmountAfter,
                p.ConcurrencyVersion
            ))
            .ToArray();

        var changes = evidence
            .Result.AllChanges.OrderBy(c => c.Kind)
            .ThenBy(c => c.BrewPlanId)
            .ThenBy(c => c.PlanIngredientId)
            .ThenBy(c => c.ReservationId)
            .ThenBy(c => c.Scope)
            .Select(c =>
            {
                var snap = snapshotsById[c.ReservationId];
                var reduction =
                    c.ReservedDelta < 0m
                    && c.Kind
                        is BrewSessionUsageProjection.UsageReservationChangeKind.OtherPlanReduction
                            or BrewSessionUsageProjection
                                .UsageReservationChangeKind
                                .SiblingReduction
                        ? -c.ReservedDelta
                        : 0m;
                return new BrewUsageReservationPreviewLine(
                    c.ReservationId,
                    c.BrewPlanId,
                    snap.PlanRevisionId,
                    c.PlanIngredientId,
                    c.PlanName,
                    c.ScheduledAt,
                    c.ScheduledOn,
                    c.Kind,
                    c.Scope,
                    snap.Unit,
                    c.OldFulfilledAmount,
                    c.NewFulfilledAmount,
                    c.OldReservedAmount,
                    c.NewReservedAmount,
                    reduction,
                    c.ResultingDeficitAmount,
                    c.OldStatus,
                    c.NewStatus,
                    snap.ConcurrencyVersion
                );
            })
            .ToArray();

        var intentHash = BrewSessionUsageRecordRequestHash.ComputeImpactPreviewIntentHash(
            command,
            resolvedPlanIngredientId
        );
        var previewHash = BrewSessionUsageRecordRequestHash.ComputeImpactPreviewHash(
            ownerId,
            command.IdempotencyKey,
            recordUsageOperationKind,
            intentHash,
            command.BrewSessionId,
            sessionStatus,
            sessionConcurrencyVersion,
            evidence.BrewPlanId,
            evidence.PlanRevisionId,
            resolvedPlanIngredientId,
            command.OutsidePlan,
            evidence.Result.RequiresOtherPlanConfirmation,
            evidence.Result.RequiresSiblingConfirmation,
            resolvedChoices,
            packages,
            changes,
            issuedAtUtc,
            expiresAtUtc
        );

        return new BrewUsageReservationPreview(
            previewHash,
            issuedAtUtc,
            expiresAtUtc,
            evidence.Unit,
            evidence.Result.RequiresOtherPlanConfirmation,
            evidence.Result.RequiresSiblingConfirmation,
            resolvedChoices.ToArray(),
            packages,
            changes
        );
    }

    private static IReadOnlyList<AffectedBrewPlanImpact> GroupAffectedPlans(
        BrewSessionUsageProjection.UsageProjectionResult result
    )
    {
        var cuts = result.OtherPlanChanges.Concat(result.SiblingChanges).ToList();
        if (cuts.Count == 0)
        {
            return [];
        }

        return cuts.GroupBy(c => c.BrewPlanId)
            .OrderBy(g => g.Key)
            .Select(g =>
            {
                var first = g.First();
                var perReservation = g.GroupBy(c => c.ReservationId);
                var currentReserved = perReservation.Sum(rg => rg.First().OldReservedAmount);
                var totalReduction = g.Sum(c => -c.ReservedDelta);
                var finalDeficit = perReservation.Sum(rg => rg.Last().ResultingDeficitAmount);

                return new AffectedBrewPlanImpact(
                    g.Key,
                    first.PlanName,
                    first.ScheduledAt,
                    first.ScheduledOn,
                    currentReserved,
                    totalReduction,
                    finalDeficit
                );
            })
            .ToArray();
    }

    private static BrewUsageTargetPlanClarification MapTargetPlanClarification(
        BrewSessionUsageProjection.TargetPlanClarification clarification
    ) =>
        new(
            clarification.PoolKey,
            clarification.RemainingShortageAmount,
            clarification.CandidatePlanIds.ToArray(),
            clarification.ResolvedChoicePrefix.ToArray(),
            clarification.IsSiblingPool
        );

    private static Guid? ResolveSingleProposedOtherPlanId(
        BrewSessionUsageProjection.UsageProjectionResult result
    )
    {
        var ids = result.OtherPlanChanges.Select(c => c.BrewPlanId).Distinct().ToList();
        return ids.Count == 1 ? ids[0] : null;
    }
}
