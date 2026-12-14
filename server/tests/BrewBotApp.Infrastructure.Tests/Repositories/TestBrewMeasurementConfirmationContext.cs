using BrewBotApp.Application.BrewMeasurements;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

internal sealed class TestBrewMeasurementConfirmationContext : IBrewMeasurementConfirmationContext
{
    public BrewMeasurementConfirmation? Current { get; set; }
}
