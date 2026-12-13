using BrewBotApp.Application.BrewPlans;
using BrewBotApp.Application.BrewPlans.Commands;
using BrewBotApp.Application.BrewPlans.Queries;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests.BrewPlans;

public sealed class BrewPlanLifecycleRegistrationTests
{
    [Fact]
    public async Task BrewPlan_lifecycle_and_reservation_services_are_resolvable_and_scoped()
    {
        var services = new ServiceCollection()
            .AddBrewBotApplication()
            .AddBrewBotPersistence(
                "Host=localhost;Database=unused;Username=unused;Password=synthetic"
            );
        services.AddScoped<IApplicationActorContext, Actor>();
        await using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true }
        );

        await using var first = provider.CreateAsyncScope();
        await using var second = provider.CreateAsyncScope();

        var queries = Assert.IsType<BrewPlanReservationQueries>(
            first.ServiceProvider.GetRequiredService<IBrewPlanReservationQueries>()
        );
        var commands = Assert.IsType<BrewPlanLifecycleCommands>(
            first.ServiceProvider.GetRequiredService<IBrewPlanLifecycleCommands>()
        );
        var readRepo = Assert.IsType<BrewPlanReservationReadRepository>(
            first.ServiceProvider.GetRequiredService<IBrewPlanReservationReadRepository>()
        );
        var writeRepo = Assert.IsType<BrewPlanLifecycleWriteRepository>(
            first.ServiceProvider.GetRequiredService<IBrewPlanLifecycleWriteRepository>()
        );

        Assert.Same(
            queries,
            first.ServiceProvider.GetRequiredService<IBrewPlanReservationQueries>()
        );
        Assert.Same(
            commands,
            first.ServiceProvider.GetRequiredService<IBrewPlanLifecycleCommands>()
        );
        Assert.Same(
            readRepo,
            first.ServiceProvider.GetRequiredService<IBrewPlanReservationReadRepository>()
        );
        Assert.Same(
            writeRepo,
            first.ServiceProvider.GetRequiredService<IBrewPlanLifecycleWriteRepository>()
        );

        Assert.NotSame(
            queries,
            second.ServiceProvider.GetRequiredService<IBrewPlanReservationQueries>()
        );
        Assert.NotSame(
            commands,
            second.ServiceProvider.GetRequiredService<IBrewPlanLifecycleCommands>()
        );
        Assert.NotSame(
            readRepo,
            second.ServiceProvider.GetRequiredService<IBrewPlanReservationReadRepository>()
        );
        Assert.NotSame(
            writeRepo,
            second.ServiceProvider.GetRequiredService<IBrewPlanLifecycleWriteRepository>()
        );
    }

    private sealed class Actor : IApplicationActorContext
    {
        public Guid UserId => Guid.Parse("22222222-2222-2222-2222-222222222222");

        public bool CanMutateDomain => true;
    }
}
