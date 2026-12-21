using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewSessionBoilStepRegistrationTests
{
    [Fact]
    public async Task AddBrewBotApplication_and_AddBrewBotPersistence_register_scoped_boil_step_services_with_fail_closed_default_context()
    {
        var services = new ServiceCollection();
        services.AddBrewBotApplication();
        services.AddBrewBotPersistence("Host=localhost;Database=unused_di_test;Username=u");
        services.AddScoped<IApplicationActorContext>(_ => new TestActor(Guid.NewGuid()));

        await using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );

        await using var scope1 = provider.CreateAsyncScope();
        var cmd1 = scope1.ServiceProvider.GetRequiredService<IBrewSessionBoilStepCommands>();
        var cmd2 = scope1.ServiceProvider.GetRequiredService<IBrewSessionBoilStepCommands>();
        var repo1 =
            scope1.ServiceProvider.GetRequiredService<IBrewSessionBoilStepWriteRepository>();
        var repo2 =
            scope1.ServiceProvider.GetRequiredService<IBrewSessionBoilStepWriteRepository>();
        var ctx1 =
            scope1.ServiceProvider.GetRequiredService<IBrewSessionBoilStepConfirmationContext>();

        Assert.Same(cmd1, cmd2);
        Assert.Same(repo1, repo2);
        Assert.IsType<UnavailableBrewSessionBoilStepConfirmationContext>(ctx1);
        Assert.Null(ctx1.Current);

        await using var scope2 = provider.CreateAsyncScope();
        Assert.NotSame(
            cmd1,
            scope2.ServiceProvider.GetRequiredService<IBrewSessionBoilStepCommands>()
        );
        Assert.NotSame(
            repo1,
            scope2.ServiceProvider.GetRequiredService<IBrewSessionBoilStepWriteRepository>()
        );
        Assert.NotSame(
            ctx1,
            scope2.ServiceProvider.GetRequiredService<IBrewSessionBoilStepConfirmationContext>()
        );
    }

    [Fact]
    public async Task AddBrewBotApplication_alone_provides_fail_closed_confirmation_context_and_preserves_custom_override()
    {
        var defaultServices = new ServiceCollection();
        defaultServices.AddBrewBotApplication();
        await using var defaultProvider = defaultServices.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true }
        );
        await using (var scope = defaultProvider.CreateAsyncScope())
        {
            var ctx =
                scope.ServiceProvider.GetRequiredService<IBrewSessionBoilStepConfirmationContext>();
            Assert.IsType<UnavailableBrewSessionBoilStepConfirmationContext>(ctx);
            Assert.Null(ctx.Current);
        }

        var customServices = new ServiceCollection();
        customServices.AddScoped<
            IBrewSessionBoilStepConfirmationContext,
            BrewSessionBoilStepTestData.TestBoilStepConfirmationContext
        >();
        customServices.AddBrewBotApplication();
        customServices.AddBrewBotPersistence("Host=localhost;Database=unused_di_test;Username=u");
        customServices.AddScoped<IApplicationActorContext>(_ => new TestActor(Guid.NewGuid()));

        await using var customProvider = customServices.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
        await using var customScope = customProvider.CreateAsyncScope();
        var resolved =
            customScope.ServiceProvider.GetRequiredService<IBrewSessionBoilStepConfirmationContext>();
        Assert.IsType<BrewSessionBoilStepTestData.TestBoilStepConfirmationContext>(resolved);
    }

    private sealed class TestActor(Guid userId) : IApplicationActorContext
    {
        public Guid UserId => userId;
        public bool CanMutateDomain => true;
    }
}
