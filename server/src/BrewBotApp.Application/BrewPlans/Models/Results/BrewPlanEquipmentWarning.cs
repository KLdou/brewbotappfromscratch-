namespace BrewBotApp.Application.BrewPlans.Models.Results;

public sealed record BrewPlanEquipmentWarning(
    Guid EquipmentId,
    string Role,
    string EquipmentName,
    string WarningCode,
    string Message,
    Guid? RelatedSessionId = null,
    string? RelatedSessionName = null,
    decimal? LimitMl = null,
    decimal? PlannedMl = null
);
