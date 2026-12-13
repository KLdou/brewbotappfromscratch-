using BrewBotApp.Application.BrewPlans;
using BrewBotApp.Application.BrewPlans.Commands;
using BrewBotApp.Application.BrewPlans.Queries;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests.BrewPlans;

public sealed class BrewPlanDraftRegistrationTests
{
    [Fact]
    public async Task BrewPlan_adaptation_and_draft_services_are_resolvable_and_scoped()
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

        var queries = Assert.IsType<BrewPlanAdaptationQueries>(
            first.ServiceProvider.GetRequiredService<IBrewPlanAdaptationQueries>()
        );
        var commands = Assert.IsType<BrewPlanDraftCommands>(
            first.ServiceProvider.GetRequiredService<IBrewPlanDraftCommands>()
        );
        var readRepo = Assert.IsType<BrewPlanAdaptationReadRepository>(
            first.ServiceProvider.GetRequiredService<IBrewPlanAdaptationReadRepository>()
        );
        var writeRepo = Assert.IsType<BrewPlanWriteRepository>(
            first.ServiceProvider.GetRequiredService<IBrewPlanWriteRepository>()
        );

        Assert.Same(
            queries,
            first.ServiceProvider.GetRequiredService<IBrewPlanAdaptationQueries>()
        );
        Assert.Same(commands, first.ServiceProvider.GetRequiredService<IBrewPlanDraftCommands>());
        Assert.Same(
            readRepo,
            first.ServiceProvider.GetRequiredService<IBrewPlanAdaptationReadRepository>()
        );
        Assert.Same(
            writeRepo,
            first.ServiceProvider.GetRequiredService<IBrewPlanWriteRepository>()
        );

        Assert.NotSame(
            queries,
            second.ServiceProvider.GetRequiredService<IBrewPlanAdaptationQueries>()
        );
        Assert.NotSame(
            commands,
            second.ServiceProvider.GetRequiredService<IBrewPlanDraftCommands>()
        );
        Assert.NotSame(
            readRepo,
            second.ServiceProvider.GetRequiredService<IBrewPlanAdaptationReadRepository>()
        );
        Assert.NotSame(
            writeRepo,
            second.ServiceProvider.GetRequiredService<IBrewPlanWriteRepository>()
        );
    }

    private sealed class Actor : IApplicationActorContext
    {
        public Guid UserId => Guid.Parse("22222222-2222-2222-2222-222222222222");

        public bool CanMutateDomain => true;
    }
}
