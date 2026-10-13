namespace BrewBotApp.Application.Equipment.Models.Queries;

public sealed record EquipmentDetailsQuery(Guid EquipmentId, bool IncludeArchived = false);
