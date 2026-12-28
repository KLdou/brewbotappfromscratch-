namespace BrewBotApp.Application.BrewSessions;

public interface IBrewSessionCancellationConfirmationContext
{
    BrewSessionCancellationConfirmation? Current { get; }
}
