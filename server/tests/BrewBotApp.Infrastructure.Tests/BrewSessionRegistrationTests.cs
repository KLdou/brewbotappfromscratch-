using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Queries;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests;

public sealed class BrewSessionRegistrationTests
{
    [Fact]
    public async Task Session_list_components_are_resolvable_and_scoped()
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

        var queries = Assert.IsType<BrewSessionQueries>(
            first.ServiceProvider.GetRequiredService<IBrewSessionQueries>()
        );
        var repository = Assert.IsType<BrewSessionRepository>(
            first.ServiceProvider.GetRequiredService<IBrewSessionRepository>()
        );
        Assert.Same(queries, first.ServiceProvider.GetRequiredService<IBrewSessionQueries>());
        Assert.Same(repository, first.ServiceProvider.GetRequiredService<IBrewSessionRepository>());
        Assert.NotSame(queries, second.ServiceProvider.GetRequiredService<IBrewSessionQueries>());
        Assert.NotSame(
            repository,
            second.ServiceProvider.GetRequiredService<IBrewSessionRepository>()
        );
    }

    private sealed class Actor : IApplicationActorContext
    {
        public Guid UserId { get; } = Guid.NewGuid();

        public bool CanMutateDomain => true;
    }
}
