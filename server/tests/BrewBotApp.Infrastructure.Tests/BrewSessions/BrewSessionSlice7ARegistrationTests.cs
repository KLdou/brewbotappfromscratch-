using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Commands;
using BrewBotApp.Application.BrewSessions.Queries;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests.BrewSessions;

public sealed class BrewSessionSlice7ARegistrationTests
{
    [Fact]
    public async Task BrewSession_Slice7A_services_are_resolvable_and_scoped()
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

        var progressQueries = Assert.IsType<BrewSessionProgressQueries>(
            first.ServiceProvider.GetRequiredService<IBrewSessionProgressQueries>()
        );
        var lifecycleCommands = Assert.IsType<BrewSessionLifecycleCommands>(
            first.ServiceProvider.GetRequiredService<IBrewSessionLifecycleCommands>()
        );
        var stepCommands = Assert.IsType<BrewSessionStepCommands>(
            first.ServiceProvider.GetRequiredService<IBrewSessionStepCommands>()
        );
        var progressRepo = Assert.IsType<BrewSessionProgressReadRepository>(
            first.ServiceProvider.GetRequiredService<IBrewSessionProgressReadRepository>()
        );
        var writeRepo = Assert.IsType<BrewSessionWriteRepository>(
            first.ServiceProvider.GetRequiredService<IBrewSessionWriteRepository>()
        );

        Assert.Same(
            progressQueries,
            first.ServiceProvider.GetRequiredService<IBrewSessionProgressQueries>()
        );
        Assert.Same(
            lifecycleCommands,
            first.ServiceProvider.GetRequiredService<IBrewSessionLifecycleCommands>()
        );
        Assert.Same(
            stepCommands,
            first.ServiceProvider.GetRequiredService<IBrewSessionStepCommands>()
        );
        Assert.Same(
            progressRepo,
            first.ServiceProvider.GetRequiredService<IBrewSessionProgressReadRepository>()
        );
        Assert.Same(
            writeRepo,
            first.ServiceProvider.GetRequiredService<IBrewSessionWriteRepository>()
        );

        Assert.NotSame(
            progressQueries,
            second.ServiceProvider.GetRequiredService<IBrewSessionProgressQueries>()
        );
        Assert.NotSame(
            lifecycleCommands,
            second.ServiceProvider.GetRequiredService<IBrewSessionLifecycleCommands>()
        );
        Assert.NotSame(
            stepCommands,
            second.ServiceProvider.GetRequiredService<IBrewSessionStepCommands>()
        );
        Assert.NotSame(
            progressRepo,
            second.ServiceProvider.GetRequiredService<IBrewSessionProgressReadRepository>()
        );
        Assert.NotSame(
            writeRepo,
            second.ServiceProvider.GetRequiredService<IBrewSessionWriteRepository>()
        );
    }

    private sealed class Actor : IApplicationActorContext
    {
        public Guid UserId => Guid.Parse("22222222-2222-2222-2222-222222222222");

        public bool CanMutateDomain => true;
    }
}
