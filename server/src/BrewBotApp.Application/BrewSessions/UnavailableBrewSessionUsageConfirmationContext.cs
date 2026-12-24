namespace BrewBotApp.Application.BrewSessions;

public sealed class UnavailableBrewSessionUsageConfirmationContext
    : IBrewSessionUsageConfirmationContext
{
    public BrewSessionUsageConfirmation? Current => null;
}
