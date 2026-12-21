namespace BrewBotApp.Application.BrewSessions.Models.Commands;

public sealed record PreparedChangeBrewSessionBoilStep(
    ChangeBrewSessionBoilStepCommand Command,
    string RequestHash
);
