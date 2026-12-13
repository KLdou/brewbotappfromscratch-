using BrewBotApp.Application.Account;
using BrewBotApp.Application.Account.Commands;
using BrewBotApp.Application.Account.Queries;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests;

public sealed class AccountRegistrationTests
{
    [Fact]
    public async Task Account_components_are_resolvable_and_scoped()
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

        var queries = Assert.IsType<AccountQueries>(
            first.ServiceProvider.GetRequiredService<IAccountQueries>()
        );
        var commands = Assert.IsType<AccountCommands>(
            first.ServiceProvider.GetRequiredService<IAccountCommands>()
        );
        var readRepo = Assert.IsType<AccountReadRepository>(
            first.ServiceProvider.GetRequiredService<IAccountReadRepository>()
        );
        var writeRepo = Assert.IsType<AccountWriteRepository>(
            first.ServiceProvider.GetRequiredService<IAccountWriteRepository>()
        );

        Assert.Same(queries, first.ServiceProvider.GetRequiredService<IAccountQueries>());
        Assert.Same(commands, first.ServiceProvider.GetRequiredService<IAccountCommands>());
        Assert.Same(readRepo, first.ServiceProvider.GetRequiredService<IAccountReadRepository>());
        Assert.Same(writeRepo, first.ServiceProvider.GetRequiredService<IAccountWriteRepository>());

        Assert.NotSame(queries, second.ServiceProvider.GetRequiredService<IAccountQueries>());
        Assert.NotSame(commands, second.ServiceProvider.GetRequiredService<IAccountCommands>());
        Assert.NotSame(
            readRepo,
            second.ServiceProvider.GetRequiredService<IAccountReadRepository>()
        );
        Assert.NotSame(
            writeRepo,
            second.ServiceProvider.GetRequiredService<IAccountWriteRepository>()
        );
    }

    private sealed class Actor : IApplicationActorContext
    {
        public Guid UserId { get; } = Guid.NewGuid();

        public bool CanMutateDomain => true;
    }
}
