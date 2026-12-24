namespace BrewBotApp.Application.BrewSessions;

public interface IBrewSessionUsageConfirmationContext
{
    BrewSessionUsageConfirmation? Current { get; }
}
