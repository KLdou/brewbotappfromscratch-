using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests;

public sealed class BrewActualResultRegistrationTests
{
    [Fact]
    public void AddBrewBotApplication_registers_IBrewActualResultCalculator_as_scoped_without_database_access()
    {
        var services = new ServiceCollection();
        services.AddBrewBotApplication();

        var descriptor = Assert.Single(
            services,
            d => d.ServiceType == typeof(IBrewActualResultCalculator)
        );
        Assert.Equal(ServiceLifetime.Scoped, descriptor.Lifetime);
        Assert.Equal(typeof(BrewActualResultCalculator), descriptor.ImplementationType);

        using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = false }
        );

        IBrewActualResultCalculator scope1First;
        IBrewActualResultCalculator scope1Second;
        using (var scope1 = provider.CreateScope())
        {
            scope1First = scope1.ServiceProvider.GetRequiredService<IBrewActualResultCalculator>();
            scope1Second = scope1.ServiceProvider.GetRequiredService<IBrewActualResultCalculator>();
            Assert.IsType<BrewActualResultCalculator>(scope1First);
            Assert.Same(scope1First, scope1Second);
        }

        using (var scope2 = provider.CreateScope())
        {
            var scope2Instance =
                scope2.ServiceProvider.GetRequiredService<IBrewActualResultCalculator>();
            Assert.IsType<BrewActualResultCalculator>(scope2Instance);
            Assert.NotSame(scope1First, scope2Instance);
        }
    }
}
