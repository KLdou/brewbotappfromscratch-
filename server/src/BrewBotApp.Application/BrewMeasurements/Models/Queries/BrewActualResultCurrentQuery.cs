namespace BrewBotApp.Application.BrewMeasurements.Models.Queries;

public sealed record BrewActualResultCurrentQuery(Guid BrewSessionId, bool IncludeArchived = false);
