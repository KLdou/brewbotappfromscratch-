namespace BrewBotApp.Application.BrewSessions;

public interface IBrewSessionBoilStepConfirmationContext
{
    BrewSessionBoilStepConfirmation? Current { get; }
}
