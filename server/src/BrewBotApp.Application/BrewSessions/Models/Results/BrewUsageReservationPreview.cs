namespace BrewBotApp.Application.BrewSessions.Models.Results;

public sealed record BrewUsageReservationPreviewLine(
    Guid ReservationId,
    Guid BrewPlanId,
    Guid PlanRevisionId,
    Guid PlanIngredientId,
    string? PlanName,
    DateTimeOffset? ScheduledAt,
    DateOnly? ScheduledOn,
    BrewSessionUsageProjection.UsageReservationChangeKind Kind,
    BrewSessionUsageProjection.UsageReservationPoolScope? Scope,
    string Unit,
    decimal OldFulfilledAmount,
    decimal NewFulfilledAmount,
    decimal OldReservedAmount,
    decimal NewReservedAmount,
    decimal ProposedReductionAmount,
    decimal ResultingDeficitAmount,
    string OldStatus,
    string NewStatus,
    long ReservationConcurrencyVersion
);

public sealed record BrewUsageAffectedPackagePreview(
    Guid PackageId,
    Guid? CanonicalIngredientId,
    string Unit,
    decimal AmountBefore,
    decimal AmountAfter,
    long PackageConcurrencyVersion
);

public sealed record BrewUsageReservationPreview(
    string PreviewHash,
    DateTimeOffset IssuedAtUtc,
    DateTimeOffset ExpiresAtUtc,
    string Unit,
    bool RequiresOtherPlanConfirmation,
    bool RequiresSiblingConfirmation,
    IReadOnlyList<BrewSessionUsageProjection.ScopedPlanChoice> ResolvedChoices,
    IReadOnlyList<BrewUsageAffectedPackagePreview> Packages,
    IReadOnlyList<BrewUsageReservationPreviewLine> Changes,
    bool RequiresOwnReservationConfirmation = false,
    IReadOnlyList<BrewSessionUsageProjection.ScopedSiblingLineChoice>? ResolvedSiblingChoices = null
)
{
    public IReadOnlyList<BrewSessionUsageProjection.ScopedSiblingLineChoice> ResolvedSiblingChoices { get; init; } =
        ResolvedSiblingChoices ?? [];
}

public sealed record BrewUsageTargetPlanClarification(
    BrewSessionUsageProjection.ReservationPoolKey PoolKey,
    decimal RemainingShortageAmount,
    IReadOnlyList<Guid> CandidatePlanIds,
    IReadOnlyList<BrewSessionUsageProjection.ScopedPlanChoice> ResolvedChoicePrefix,
    bool IsSiblingPool,
    IReadOnlyList<BrewSessionUsageProjection.SiblingDonorCandidate>? CandidateSiblingLines = null,
    IReadOnlyList<BrewSessionUsageProjection.ScopedSiblingLineChoice>? ResolvedSiblingChoicePrefix =
        null
)
{
    public IReadOnlyList<BrewSessionUsageProjection.SiblingDonorCandidate> CandidateSiblingLines { get; init; } =
        CandidateSiblingLines ?? [];

    public IReadOnlyList<BrewSessionUsageProjection.ScopedSiblingLineChoice> ResolvedSiblingChoicePrefix { get; init; } =
        ResolvedSiblingChoicePrefix ?? [];
}
