using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Validation;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests;

public sealed class QueryServicesRegistrationTests
{
    [Fact]
    public async Task AddBrewBotApplication_RegistersQueryServices_AsScopedAndIsolated()
    {
        var services = new ServiceCollection().AddBrewBotApplication();
        var userA = Guid.NewGuid();
        var userB = Guid.NewGuid();

        services.AddScoped<IApplicationActorContext>(sp =>
        {
            var holder = sp.GetService<ActorHolder>();
            return holder is not null
                ? new TestActorContext(holder.UserId)
                : new TestActorContext(userA);
        });
        services.AddScoped<ActorHolder>();

        await using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true }
        );

        await using var scopeA = provider.CreateAsyncScope();
        scopeA.ServiceProvider.GetRequiredService<ActorHolder>().UserId = userA;

        var accessA1 = scopeA.ServiceProvider.GetRequiredService<IQueryAccessService>();
        var accessA2 = scopeA.ServiceProvider.GetRequiredService<IQueryAccessService>();
        var cmdAccessA1 = scopeA.ServiceProvider.GetRequiredService<ICommandAccessService>();
        var cmdAccessA2 = scopeA.ServiceProvider.GetRequiredService<ICommandAccessService>();
        var validatorA1 = scopeA.ServiceProvider.GetRequiredService<IQueryRequestValidator>();
        var validatorA2 = scopeA.ServiceProvider.GetRequiredService<IQueryRequestValidator>();

        Assert.Same(accessA1, accessA2);
        Assert.Same(cmdAccessA1, cmdAccessA2);
        Assert.Same(validatorA1, validatorA2);
        Assert.Equal(userA, accessA1.CheckAccess().UserId);
        Assert.Equal(userA, cmdAccessA1.CheckMutationAccess().UserId);

        await using var scopeB = provider.CreateAsyncScope();
        scopeB.ServiceProvider.GetRequiredService<ActorHolder>().UserId = userB;

        var accessB = scopeB.ServiceProvider.GetRequiredService<IQueryAccessService>();
        var cmdAccessB = scopeB.ServiceProvider.GetRequiredService<ICommandAccessService>();
        var validatorB = scopeB.ServiceProvider.GetRequiredService<IQueryRequestValidator>();

        Assert.NotSame(accessA1, accessB);
        Assert.NotSame(cmdAccessA1, cmdAccessB);
        Assert.NotSame(validatorA1, validatorB);
        Assert.Equal(userB, accessB.CheckAccess().UserId);
        Assert.Equal(userB, cmdAccessB.CheckMutationAccess().UserId);
        Assert.Equal(userA, accessA1.CheckAccess().UserId);
        Assert.Equal(userA, cmdAccessA1.CheckMutationAccess().UserId);
    }

    [Fact]
    public async Task AddBrewBotApplication_QueryAccessService_RequiresHostActorContext()
    {
        var services = new ServiceCollection().AddBrewBotApplication();

        await using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true }
        );
        await using var scope = provider.CreateAsyncScope();

        Assert.Throws<InvalidOperationException>(() =>
            scope.ServiceProvider.GetRequiredService<IQueryAccessService>()
        );
        Assert.Throws<InvalidOperationException>(() =>
            scope.ServiceProvider.GetRequiredService<ICommandAccessService>()
        );
    }

    [Fact]
    public async Task AddBrewBotApplication_QueryRequestValidator_ResolvesWithoutActorContext()
    {
        var services = new ServiceCollection().AddBrewBotApplication();

        await using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true }
        );
        await using var scope = provider.CreateAsyncScope();

        var validator = scope.ServiceProvider.GetRequiredService<IQueryRequestValidator>();
        Assert.NotNull(validator);
        Assert.IsType<QueryRequestValidator>(validator);
    }

    private sealed class ActorHolder
    {
        public Guid UserId { get; set; }
    }

    private sealed class TestActorContext : IApplicationActorContext
    {
        public TestActorContext(Guid userId, bool canMutateDomain = true)
        {
            this.UserId = userId;
            this.CanMutateDomain = canMutateDomain;
        }

        public Guid UserId { get; }

        public bool CanMutateDomain { get; }
    }
}
