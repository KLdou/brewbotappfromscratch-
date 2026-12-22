using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Queries;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Infrastructure;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests;

public sealed class BrewActualResultReadRegistrationTests
{
    [Fact]
    public void AddBrewBotApplication_registers_IBrewActualResultQueries_as_scoped()
    {
        var services = new ServiceCollection();
        services.AddBrewBotApplication();

        var descriptor = Assert.Single(
            services,
            d => d.ServiceType == typeof(IBrewActualResultQueries)
        );
        Assert.Equal(ServiceLifetime.Scoped, descriptor.Lifetime);
        Assert.Equal(typeof(BrewActualResultQueries), descriptor.ImplementationType);
    }

    [Fact]
    public async Task AddBrewBotPersistence_registers_IBrewActualResultReadRepository_and_resolves_queries_without_db_access()
    {
        var services = new ServiceCollection();
        services.AddBrewBotApplication();
        services.AddBrewBotPersistence("Host=localhost;Database=unused_di_test;Username=u");
        services.AddScoped<IApplicationActorContext>(_ => new TestActor());

        var repoDescriptor = Assert.Single(
            services,
            d => d.ServiceType == typeof(IBrewActualResultReadRepository)
        );
        Assert.Equal(ServiceLifetime.Scoped, repoDescriptor.Lifetime);
        Assert.Equal(typeof(BrewActualResultReadRepository), repoDescriptor.ImplementationType);

        await using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = false }
        );

        IBrewActualResultQueries scope1First;
        await using (var scope1 = provider.CreateAsyncScope())
        {
            scope1First = scope1.ServiceProvider.GetRequiredService<IBrewActualResultQueries>();
            var scope1Second =
                scope1.ServiceProvider.GetRequiredService<IBrewActualResultQueries>();
            var repo = scope1.ServiceProvider.GetRequiredService<IBrewActualResultReadRepository>();

            Assert.IsType<BrewActualResultQueries>(scope1First);
            Assert.Same(scope1First, scope1Second);
            Assert.IsType<BrewActualResultReadRepository>(repo);
        }

        await using (var scope2 = provider.CreateAsyncScope())
        {
            var scope2Instance =
                scope2.ServiceProvider.GetRequiredService<IBrewActualResultQueries>();
            Assert.IsType<BrewActualResultQueries>(scope2Instance);
            Assert.NotSame(scope1First, scope2Instance);
        }
    }

    private sealed class TestActor : IApplicationActorContext
    {
        public Guid UserId => Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        public bool IsAdmin => false;
        public bool CanMutateDomain => false;
    }
}
