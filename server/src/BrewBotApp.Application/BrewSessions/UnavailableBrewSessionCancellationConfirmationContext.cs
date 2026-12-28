namespace BrewBotApp.Application.BrewSessions;

public sealed class UnavailableBrewSessionCancellationConfirmationContext
    : IBrewSessionCancellationConfirmationContext
{
    public BrewSessionCancellationConfirmation? Current => null;
}
