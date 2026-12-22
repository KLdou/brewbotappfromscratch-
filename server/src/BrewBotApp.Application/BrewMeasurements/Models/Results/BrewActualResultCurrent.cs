namespace BrewBotApp.Application.BrewMeasurements.Models.Results;

public sealed record BrewActualResultCurrent(Guid BrewSessionId, BrewActualResultDetails? Result);
