using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Infrastructure;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewActualResultCommandRegistrationTests
{
    [Fact]
    public async Task AddBrewBotApplication_and_AddBrewBotPersistence_register_scoped_actual_result_command_services_in_both_orders()
    {
        // Order 1: Application then Persistence
        {
            var services = new ServiceCollection();
            services.AddBrewBotApplication();
            services.AddBrewBotPersistence("Host=localhost;Database=unused_di_test;Username=u");
            services.AddScoped<IApplicationActorContext>(_ => new TestActor(Guid.NewGuid()));

            await using var provider = services.BuildServiceProvider(
                new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
            );

            await using var scope1 = provider.CreateAsyncScope();
            var cmd1 = scope1.ServiceProvider.GetRequiredService<IBrewActualResultCommands>();
            var cmd2 = scope1.ServiceProvider.GetRequiredService<IBrewActualResultCommands>();
            var repo1 =
                scope1.ServiceProvider.GetRequiredService<IBrewActualResultWriteRepository>();
            var repo2 =
                scope1.ServiceProvider.GetRequiredService<IBrewActualResultWriteRepository>();

            Assert.Same(cmd1, cmd2);
            Assert.Same(repo1, repo2);

            await using var scope2 = provider.CreateAsyncScope();
            Assert.NotSame(
                cmd1,
                scope2.ServiceProvider.GetRequiredService<IBrewActualResultCommands>()
            );
            Assert.NotSame(
                repo1,
                scope2.ServiceProvider.GetRequiredService<IBrewActualResultWriteRepository>()
            );
        }

        // Order 2: Persistence then Application
        {
            var services = new ServiceCollection();
            services.AddBrewBotPersistence("Host=localhost;Database=unused_di_test;Username=u");
            services.AddBrewBotApplication();
            services.AddScoped<IApplicationActorContext>(_ => new TestActor(Guid.NewGuid()));

            await using var provider = services.BuildServiceProvider(
                new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
            );

            await using var scope = provider.CreateAsyncScope();
            Assert.NotNull(scope.ServiceProvider.GetRequiredService<IBrewActualResultCommands>());
            Assert.NotNull(
                scope.ServiceProvider.GetRequiredService<IBrewActualResultWriteRepository>()
            );
        }
    }

    [Fact]
    public async Task AddBrewBotPersistence_alone_registers_repository_and_writer_with_scope_validation()
    {
        var services = new ServiceCollection();
        services.AddBrewBotPersistence("Host=localhost;Database=unused_di_test;Username=u");

        await using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );

        await using var scope = provider.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<IBrewActualResultWriteRepository>();
        var writer = scope.ServiceProvider.GetRequiredService<IBrewActualResultWriter>();
        Assert.NotNull(repo);
        Assert.NotNull(writer);
    }

    private sealed class TestActor(Guid userId) : IApplicationActorContext
    {
        public Guid UserId => userId;
        public bool CanMutateDomain => true;
    }
}
