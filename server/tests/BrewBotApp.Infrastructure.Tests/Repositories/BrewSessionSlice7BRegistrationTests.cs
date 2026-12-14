using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Commands;
using BrewBotApp.Application.BrewSessions.Queries;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewSessionSlice7BRegistrationTests
{
    [Fact]
    public async Task AddBrewBotApplication_and_AddBrewBotPersistence_resolve_all_slice7b_services_with_validate_scopes()
    {
        var services = new ServiceCollection();
        services.AddBrewBotApplication();
        services.AddBrewBotPersistence("Host=localhost;Database=unused_di_test;Username=u");
        services.AddScoped<IApplicationActorContext>(_ => new TestActor(Guid.NewGuid()));

        await using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );

        await using var scope = provider.CreateAsyncScope();
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IBrewSessionUsageCommands>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IBrewSessionAnalysisQueries>());
        Assert.NotNull(
            scope.ServiceProvider.GetRequiredService<IBrewSessionUsageWriteRepository>()
        );
        Assert.NotNull(
            scope.ServiceProvider.GetRequiredService<IBrewSessionAnalysisReadRepository>()
        );
    }

    private sealed class TestActor(Guid userId) : IApplicationActorContext
    {
        public Guid UserId => userId;
        public bool CanMutateDomain => true;
    }
}
