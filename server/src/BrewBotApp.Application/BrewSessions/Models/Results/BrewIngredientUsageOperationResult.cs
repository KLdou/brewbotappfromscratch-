namespace BrewBotApp.Application.BrewSessions.Models.Results;

public sealed record BrewIngredientUsageOperationResult(
    BrewIngredientUsageOperationStatus Status,
    Guid? OperationId,
    Guid BrewSessionId,
    string SessionStatus,
    long SessionConcurrencyVersion,
    BrewSessionActualIngredient? Usage,
    Guid? VoidedUsageId,
    Guid? InventoryItemId,
    long? PackageConcurrencyVersion,
    decimal? RemainingPackageAmount,
    decimal? StockDeltaAmount,
    string? Unit,
    decimal? MissingPhysicalAmount,
    decimal? AvailablePhysicalAmount,
    bool RequiresTerminalSessionConfirmation,
    bool RequiresCrossPlanConfirmation,
    bool RequiresAssociationConfirmation,
    bool RequiresTargetPlanClarification,
    Guid? ProposedAffectedPlanId,
    IReadOnlyList<AffectedBrewPlanImpact> AffectedPlans,
    StandaloneTransactionAssociationPreview? AssociationPreview,
    IReadOnlyList<BrewSessionUsageWarning> Warnings,
    DateTimeOffset? CommittedAt,
    bool WasReplayed,
    IReadOnlyList<BrewUsagePlanLineChoice>? PlanIngredientChoices = null
);
