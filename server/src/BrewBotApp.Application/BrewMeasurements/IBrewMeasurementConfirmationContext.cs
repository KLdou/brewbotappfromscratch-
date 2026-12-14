namespace BrewBotApp.Application.BrewMeasurements;

public interface IBrewMeasurementConfirmationContext
{
    BrewMeasurementConfirmation? Current { get; }
}
