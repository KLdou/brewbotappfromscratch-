using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewSessionUsageWriteRepository
{
    private sealed record UsageImpactGateRequest(
        Guid OwnerId,
        string OperationKind,
        string IdempotencyKey,
        Guid BrewSessionId,
        string SessionStatus,
        long SessionConcurrencyVersion,
        Guid? ResolvedPlanIngredientId,
        bool OutsidePlan,
        string IntentHash,
        bool ConfirmCrossPlanReservationImpact,
        bool ConfirmSiblingReservationImpact,
        Guid? TargetAffectedPlanId,
        IReadOnlyList<BrewSessionUsageProjection.ScopedPlanChoice>? ExplicitAffectedPlanChoices,
        string? ConfirmedPreviewHash,
        bool ConfirmOwnReservationImpact = false,
        IReadOnlyList<BrewSessionUsageProjection.ScopedSiblingLineChoice>? ExplicitSiblingLineChoices =
            null
    );

    private sealed record UsageImpactGateOutcome(
        BrewIngredientUsageOperationResult? GateResult,
        CommandError? Error,
        BrewUsageProjectionEvidence? ProjectionEvidence,
        IReadOnlyList<AffectedBrewPlanImpact> AffectedPlans,
        Guid? ProposedAffectedPlanId,
        VerifiedUsageConfirmation? VerifiedConfirmation
    );

    private async Task<UsageImpactGateOutcome> EvaluateProjectionGateAsync(
        UsageImpactGateRequest gate,
        BrewSessionRow session,
        InventoryItemRow displayPackage,
        BrewUsageProjectionRequest projectionRequest,
        IReadOnlyList<BrewSessionUsageWarning> warnings,
        CancellationToken cancellationToken,
        EffectiveTrackedUsageLoadResult? preloadedHistory = null
    )
    {
        var effectiveChoices = gate.ExplicitAffectedPlanChoices ?? [];
        var effectiveSiblingChoices = gate.ExplicitSiblingLineChoices ?? [];
        var projRequest = projectionRequest with
        {
            ExplicitAffectedPlanChoices = effectiveChoices,
            ExplicitSiblingLineChoices = effectiveSiblingChoices,
        };

        var projResult = await this.BuildUsageProjectionAsync(
            projRequest,
            cancellationToken,
            preloadedHistory
        );
        if (!projResult.IsSuccess)
        {
            return new UsageImpactGateOutcome(null, projResult.Error!, null, [], null, null);
        }

        var evidence = projResult.Value!;

        if (gate.TargetAffectedPlanId is Guid legacyTarget)
        {
            if (
                evidence.Result.Status
                == BrewSessionUsageProjection.UsageProjectionStatus.NeedsTargetPlanClarification
            )
            {
                var clar = evidence.Result.Clarification!;
                if (clar.IsSiblingPool)
                {
                    // Never feed a legacy plan ID into sibling line selection.
                    // Allow it only if it matches the single already-resolved other plan in prefix,
                    // while preserving the sibling clarification response.
                    var resolvedOtherIds = clar
                        .ResolvedChoicePrefix.Select(c => c.BrewPlanId)
                        .Distinct()
                        .ToList();
                    if (resolvedOtherIds.Count != 1 || resolvedOtherIds[0] != legacyTarget)
                    {
                        return new UsageImpactGateOutcome(
                            null,
                            new CommandError(
                                CommandFailureKind.InvalidRequest,
                                "TargetAffectedPlanId"
                            ),
                            null,
                            [],
                            null,
                            null
                        );
                    }
                }
                else
                {
                    if (!clar.CandidatePlanIds.Contains(legacyTarget))
                    {
                        return new UsageImpactGateOutcome(
                            null,
                            new CommandError(
                                CommandFailureKind.InvalidRequest,
                                "TargetAffectedPlanId"
                            ),
                            null,
                            [],
                            null,
                            null
                        );
                    }

                    effectiveChoices =
                    [
                        .. clar.ResolvedChoicePrefix,
                        new(clar.PoolKey, legacyTarget),
                    ];
                    projResult = await this.BuildUsageProjectionAsync(
                        projRequest with
                        {
                            ExplicitAffectedPlanChoices = effectiveChoices,
                            ExplicitSiblingLineChoices = effectiveSiblingChoices,
                        },
                        cancellationToken,
                        preloadedHistory
                    );
                    if (!projResult.IsSuccess)
                    {
                        return new UsageImpactGateOutcome(
                            null,
                            projResult.Error!,
                            null,
                            [],
                            null,
                            null
                        );
                    }

                    evidence = projResult.Value!;
                }
            }
            else if (
                evidence.Result.Status == BrewSessionUsageProjection.UsageProjectionStatus.Valid
            )
            {
                var distinctOtherIds = evidence
                    .Result.OtherPlanChanges.Select(c => c.BrewPlanId)
                    .Distinct()
                    .ToList();
                if (distinctOtherIds.Count != 1 || distinctOtherIds[0] != legacyTarget)
                {
                    return new UsageImpactGateOutcome(
                        null,
                        new CommandError(CommandFailureKind.InvalidRequest, "TargetAffectedPlanId"),
                        null,
                        [],
                        null,
                        null
                    );
                }
            }
        }

        if (
            evidence.Result.Status
            == BrewSessionUsageProjection.UsageProjectionStatus.NeedsTargetPlanClarification
        )
        {
            var clar = evidence.Result.Clarification!;
            return new UsageImpactGateOutcome(
                CreateGateResult(
                    BrewIngredientUsageOperationStatus.ConfirmationRequired,
                    session,
                    displayPackage,
                    displayPackage.InitialUnit,
                    requiresCrossPlanConfirmation: false,
                    requiresTargetPlanClarification: true,
                    proposedAffectedPlanId: null,
                    affectedPlans: [],
                    warnings: warnings,
                    requiresSiblingConfirmation: false,
                    reservationImpactPreview: null,
                    targetPlanClarification: MapTargetPlanClarification(clar),
                    requiresOwnReservationConfirmation: false
                ),
                null,
                null,
                [],
                null,
                null
            );
        }

        if (evidence.Result.Status != BrewSessionUsageProjection.UsageProjectionStatus.Valid)
        {
            if (
                string.Equals(
                    evidence.Result.ErrorField,
                    nameof(BrewSessionUsageProjection.ProjectionInput.ExplicitSiblingLineChoices),
                    StringComparison.Ordinal
                )
            )
            {
                return new UsageImpactGateOutcome(
                    null,
                    new CommandError(
                        CommandFailureKind.InvalidRequest,
                        "ExplicitSiblingLineChoices"
                    ),
                    null,
                    [],
                    null,
                    null
                );
            }

            return new UsageImpactGateOutcome(
                null,
                new CommandError(CommandFailureKind.InvalidData, "ProjectionResult"),
                null,
                [],
                null,
                null
            );
        }

        var affectedPlans = GroupAffectedPlans(evidence.Result);
        var proposedAffectedPlanId = ResolveSingleProposedOtherPlanId(evidence.Result);

        var hasPoolCuts =
            evidence.Result.OtherPlanChanges.Count > 0
            || evidence.Result.SiblingChanges.Count > 0
            || evidence.Result.OwnReservationReductions.Count > 0;

        if (!hasPoolCuts)
        {
            if (gate.ConfirmedPreviewHash is not null)
            {
                return new UsageImpactGateOutcome(
                    null,
                    new CommandError(CommandFailureKind.Conflict, "ConfirmedPreviewHash"),
                    null,
                    [],
                    null,
                    null
                );
            }

            return new UsageImpactGateOutcome(
                null,
                null,
                evidence,
                affectedPlans,
                proposedAffectedPlanId,
                null
            );
        }

        var needsOther = evidence.Result.RequiresOtherPlanConfirmation;
        var needsSibling = evidence.Result.RequiresSiblingConfirmation;
        var needsOwn = evidence.Result.RequiresOwnReservationConfirmation;
        if (
            (needsOther && !gate.ConfirmCrossPlanReservationImpact)
            || (needsSibling && !gate.ConfirmSiblingReservationImpact)
            || (needsOwn && !gate.ConfirmOwnReservationImpact)
            || gate.ConfirmedPreviewHash is null
        )
        {
            var previewNow = BrewSessionBoilStepValidation.NormalizeUtcToMicroseconds(
                this.timeProvider.GetUtcNow()
            );
            var preview = BuildReservationImpactPreview(
                gate,
                evidence,
                effectiveChoices,
                effectiveSiblingChoices,
                previewNow,
                previewNow + impactConfirmationLifetime
            );
            return new UsageImpactGateOutcome(
                CreateGateResult(
                    BrewIngredientUsageOperationStatus.ConfirmationRequired,
                    session,
                    displayPackage,
                    displayPackage.InitialUnit,
                    requiresCrossPlanConfirmation: needsOther,
                    requiresTargetPlanClarification: false,
                    proposedAffectedPlanId: proposedAffectedPlanId,
                    affectedPlans: affectedPlans,
                    warnings: warnings,
                    requiresSiblingConfirmation: needsSibling,
                    reservationImpactPreview: preview,
                    targetPlanClarification: null,
                    requiresOwnReservationConfirmation: needsOwn
                ),
                null,
                null,
                [],
                null,
                null
            );
        }

        var (verified, refreshedPreview, confirmationError) =
            await this.ValidateTrustedUsageConfirmationAsync(
                gate,
                evidence,
                effectiveChoices,
                effectiveSiblingChoices,
                cancellationToken
            );
        if (confirmationError is not null)
        {
            return new UsageImpactGateOutcome(null, confirmationError, null, [], null, null);
        }

        if (refreshedPreview is not null)
        {
            return new UsageImpactGateOutcome(
                CreateGateResult(
                    BrewIngredientUsageOperationStatus.ConfirmationRequired,
                    session,
                    displayPackage,
                    displayPackage.InitialUnit,
                    requiresCrossPlanConfirmation: needsOther,
                    requiresTargetPlanClarification: false,
                    proposedAffectedPlanId: proposedAffectedPlanId,
                    affectedPlans: affectedPlans,
                    warnings: warnings,
                    requiresSiblingConfirmation: needsSibling,
                    reservationImpactPreview: refreshedPreview,
                    targetPlanClarification: null,
                    requiresOwnReservationConfirmation: needsOwn
                ),
                null,
                null,
                [],
                null,
                null
            );
        }

        return new UsageImpactGateOutcome(
            null,
            null,
            evidence,
            affectedPlans,
            proposedAffectedPlanId,
            verified!
        );
    }

    private static BrewUsageReservationPreview BuildReservationImpactPreview(
        UsageImpactGateRequest gate,
        BrewUsageProjectionEvidence evidence,
        IReadOnlyList<BrewSessionUsageProjection.ScopedPlanChoice> resolvedChoices,
        IReadOnlyList<BrewSessionUsageProjection.ScopedSiblingLineChoice> resolvedSiblingChoices,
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
                            or BrewSessionUsageProjection
                                .UsageReservationChangeKind
                                .OwnReservationReduction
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

        var previewHash = BrewSessionUsageRecordRequestHash.ComputeImpactPreviewHash(
            gate.OwnerId,
            gate.IdempotencyKey,
            gate.OperationKind,
            gate.IntentHash,
            gate.BrewSessionId,
            gate.SessionStatus,
            gate.SessionConcurrencyVersion,
            evidence.BrewPlanId,
            evidence.PlanRevisionId,
            gate.ResolvedPlanIngredientId,
            gate.OutsidePlan,
            evidence.Result.RequiresOtherPlanConfirmation,
            evidence.Result.RequiresSiblingConfirmation,
            resolvedChoices,
            packages,
            changes,
            issuedAtUtc,
            expiresAtUtc,
            evidence.Result.RequiresOwnReservationConfirmation,
            resolvedSiblingChoices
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
            changes,
            evidence.Result.RequiresOwnReservationConfirmation,
            resolvedSiblingChoices.ToArray()
        );
    }

    private static IReadOnlyList<AffectedBrewPlanImpact> GroupAffectedPlans(
        BrewSessionUsageProjection.UsageProjectionResult result
    )
    {
        var cuts = result
            .OtherPlanChanges.Concat(result.SiblingChanges)
            .Concat(result.OwnReservationReductions)
            .ToList();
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
            clarification.IsSiblingPool,
            clarification.CandidateSiblingLines.ToArray(),
            clarification.ResolvedSiblingChoicePrefix.ToArray()
        );

    private static Guid? ResolveSingleProposedOtherPlanId(
        BrewSessionUsageProjection.UsageProjectionResult result
    )
    {
        var ids = result.OtherPlanChanges.Select(c => c.BrewPlanId).Distinct().ToList();
        return ids.Count == 1 ? ids[0] : null;
    }
}
