namespace BrewBotApp.Application.WaterChemistry.Models.Queries;

public sealed record WaterProfileDetailsQuery(Guid WaterProfileId, bool IncludeArchived = false);
