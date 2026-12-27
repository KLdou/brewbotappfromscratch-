namespace BrewBotApp.Application.BrewSessions.Models.Results;

public sealed record BrewSessionUsageCorrection(
    string Action,
    Guid OperationId,
    Guid? EventId,
    string? Reason,
    bool? ExplicitPlanLineDetach,
    Guid? BeforeUsageId,
    Guid? BeforeRevisionId,
    Guid? BeforeInventoryItemId,
    Guid? BeforePlanIngredientId,
    Guid? AfterUsageId,
    Guid? AfterRevisionId,
    Guid? AfterInventoryItemId,
    Guid? AfterPlanIngredientId,
    Guid? VoidRevisionId,
    string? MetadataJson
);
