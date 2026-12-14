using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Commands;
using BrewBotApp.Application.BrewSessions.Queries;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewSessionSlice7CRegistrationTests
{
    [Fact]
    public async Task AddBrewBotApplication_and_AddBrewBotPersistence_resolve_all_slice7c_services_with_validate_scopes()
    {
        var services = new ServiceCollection();
        services.AddBrewBotApplication();
        services.AddBrewBotPersistence("Host=localhost;Database=unused_di_test;Username=u");
        services.AddScoped<IApplicationActorContext>(_ => new TestActor(Guid.NewGuid()));

        await using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );

        await using var scope = provider.CreateAsyncScope();
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IBrewSessionPostBrewCommands>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IBrewSessionPostBrewQueries>());
        Assert.NotNull(
            scope.ServiceProvider.GetRequiredService<IBrewSessionPostBrewWriteRepository>()
        );
        Assert.NotNull(
            scope.ServiceProvider.GetRequiredService<IBrewSessionPostBrewReadRepository>()
        );
    }

    private sealed class TestActor(Guid userId) : IApplicationActorContext
    {
        public Guid UserId => userId;

        public bool CanMutateDomain => true;
    }
}
