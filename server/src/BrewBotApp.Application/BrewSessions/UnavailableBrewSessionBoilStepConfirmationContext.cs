namespace BrewBotApp.Application.BrewSessions;

public sealed class UnavailableBrewSessionBoilStepConfirmationContext
    : IBrewSessionBoilStepConfirmationContext
{
    public BrewSessionBoilStepConfirmation? Current => null;
}
