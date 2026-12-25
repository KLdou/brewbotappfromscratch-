using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Commands;
using BrewBotApp.Application.BrewMeasurements.Queries;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewMeasurementWriteRegistrationTests
{
    [Fact]
    public async Task AddBrewBotApplication_and_AddBrewBotPersistence_resolve_slice8a_services_with_validate_scopes()
    {
        var services = new ServiceCollection();
        services.AddBrewBotApplication();
        services.AddBrewBotPersistence("Host=localhost;Database=unused_di_test;Username=u");
        services.AddScoped<IApplicationActorContext>(_ => new TestActor(Guid.NewGuid()));

        await using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );

        await using var scope = provider.CreateAsyncScope();
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IBrewMeasurementCommands>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IBrewMeasurementWriteRepository>());
        Assert.NotNull(
            scope.ServiceProvider.GetRequiredService<IBrewMeasurementSelectionCommands>()
        );
        Assert.NotNull(
            scope.ServiceProvider.GetRequiredService<IBrewMeasurementSelectionWriteRepository>()
        );
        Assert.NotNull(
            scope.ServiceProvider.GetRequiredService<IBrewMeasurementCorrectionService>()
        );
        var writeRepo = scope.ServiceProvider.GetRequiredService<IBrewMeasurementWriteRepository>();
        Assert.Same(
            writeRepo,
            scope.ServiceProvider.GetRequiredService<IBrewMeasurementSelectionWriteRepository>()
        );
        await using var secondScope = provider.CreateAsyncScope();
        Assert.NotSame(
            writeRepo,
            secondScope.ServiceProvider.GetRequiredService<IBrewMeasurementWriteRepository>()
        );
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IBrewMeasurementQueries>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IBrewMeasurementRepository>());
        var confirmationContext =
            scope.ServiceProvider.GetRequiredService<IBrewMeasurementConfirmationContext>();
        Assert.IsType<UnavailableBrewMeasurementConfirmationContext>(confirmationContext);
        Assert.Null(confirmationContext.Current);
    }

    [Fact]
    public async Task Custom_confirmation_context_registered_before_persistence_is_preserved_by_TryAddScoped()
    {
        var services = new ServiceCollection();
        services.AddScoped<
            IBrewMeasurementConfirmationContext,
            TestBrewMeasurementConfirmationContext
        >();
        services.AddBrewBotApplication();
        services.AddBrewBotPersistence("Host=localhost;Database=unused_di_test;Username=u");
        services.AddScoped<IApplicationActorContext>(_ => new TestActor(Guid.NewGuid()));

        await using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );

        await using var scope = provider.CreateAsyncScope();
        var confirmationContext =
            scope.ServiceProvider.GetRequiredService<IBrewMeasurementConfirmationContext>();
        Assert.IsType<TestBrewMeasurementConfirmationContext>(confirmationContext);
    }

    private sealed class TestActor(Guid userId) : IApplicationActorContext
    {
        public Guid UserId => userId;

        public bool CanMutateDomain => true;
    }
}
