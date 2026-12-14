namespace BrewBotApp.Application.BrewMeasurements;

public sealed class UnavailableBrewMeasurementConfirmationContext
    : IBrewMeasurementConfirmationContext
{
    public BrewMeasurementConfirmation? Current => null;
}
