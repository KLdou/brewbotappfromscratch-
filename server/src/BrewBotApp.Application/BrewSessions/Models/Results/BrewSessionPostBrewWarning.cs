namespace BrewBotApp.Application.BrewSessions.Models.Results;

public sealed record BrewSessionPostBrewWarning(
    string Code,
    string Message,
    Guid? EquipmentId = null,
    Guid? EquipmentUseId = null,
    Guid? ConflictingSessionId = null
);
