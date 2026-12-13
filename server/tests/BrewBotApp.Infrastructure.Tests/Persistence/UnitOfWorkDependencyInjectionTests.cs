using BrewBotApp.Application.Persistence;
using BrewBotApp.BrewingCalculations.Carbonation;
using BrewBotApp.BrewingCalculations.MashAndBoil;
using BrewBotApp.BrewingCalculations.Measurements;
using BrewBotApp.BrewingCalculations.Recipes;
using BrewBotApp.BrewingCalculations.Units;
using BrewBotApp.BrewingCalculations.Volumes;
using BrewBotApp.BrewingCalculations.Water;
using BrewBotApp.BrewingCalculations.Yeast;
using BrewBotApp.Infrastructure;
using BrewBotApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure.Internal;

namespace BrewBotApp.Infrastructure.Tests.Persistence;

[Collection("DesignConnectionEnv")]
public sealed class UnitOfWorkDependencyInjectionTests
{
    [Fact]
    public async Task Consumers_share_unit_of_work_and_context_within_scope_but_not_across_scopes()
    {
        var services = new ServiceCollection();
        services.AddBrewBotPersistence(
            "Host=localhost;Database=brewbot_di_identity;Username=test;Password=test"
        );
        services.AddScoped<FirstConsumer>();
        services.AddScoped<SecondConsumer>();
        await using var provider = services.BuildServiceProvider(validateScopes: true);

        IUnitOfWork firstUnitOfWork;
        BrewBotDbContext firstContext;
        await using (var scope = provider.CreateAsyncScope())
        {
            var first = scope.ServiceProvider.GetRequiredService<FirstConsumer>();
            var second = scope.ServiceProvider.GetRequiredService<SecondConsumer>();
            firstUnitOfWork = first.UnitOfWork;
            firstContext = first.Context;
            Assert.Same(first.UnitOfWork, second.UnitOfWork);
            Assert.Same(first.Context, second.Context);
            Assert.Same(firstUnitOfWork, scope.ServiceProvider.GetRequiredService<IUnitOfWork>());
        }

        await using (var nextScope = provider.CreateAsyncScope())
        {
            var next = nextScope.ServiceProvider.GetRequiredService<FirstConsumer>();
            Assert.NotSame(firstUnitOfWork, next.UnitOfWork);
            Assert.NotSame(firstContext, next.Context);
        }
    }

    [Fact]
    public async Task AddBrewBotPersistence_ConfiguresPublicMigrationsHistoryTable()
    {
        var services = new ServiceCollection();
        services.AddBrewBotPersistence(
            "Host=localhost;Database=brewbot_di_identity;Username=test;Password=test"
        );
        await using var provider = services.BuildServiceProvider(validateScopes: true);
        await using var scope = provider.CreateAsyncScope();

        var options = scope.ServiceProvider.GetRequiredService<
            DbContextOptions<BrewBotDbContext>
        >();
        var relational = RelationalOptionsExtension.Extract(options);

        Assert.Equal("__EFMigrationsHistory", relational.MigrationsHistoryTableName);
        Assert.Equal("public", relational.MigrationsHistoryTableSchema);
    }

    [Fact]
    public async Task AddBrewBotPersistence_PreservesPreRegisteredTimeProvider()
    {
        var customClock = new FixedTimeProvider(
            new DateTimeOffset(2026, 12, 13, 12, 0, 0, TimeSpan.Zero)
        );
        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(customClock);
        services.AddBrewBotPersistence(
            "Host=localhost;Database=brewbot_di_identity;Username=test;Password=test"
        );

        await using var provider = services.BuildServiceProvider(validateScopes: true);

        Assert.Same(customClock, provider.GetRequiredService<TimeProvider>());
    }

    [Fact]
    public async Task AddBrewBotApplication_RegistersAllEightCalculatorsAsSingleton()
    {
        var services = new ServiceCollection().AddBrewBotApplication();
        Type[] calculatorInterfaces =
        [
            typeof(ICarbonationCalculator),
            typeof(IMashAndBoilAdjustmentCalculator),
            typeof(IMeasurementCorrectionCalculator),
            typeof(IBrewRecipeAndBatchCalculator),
            typeof(IUnitConversionCalculator),
            typeof(IBrewVolumeAndEquipmentCalculator),
            typeof(IWaterChemistryCalculator),
            typeof(IYeastPitchingCalculator),
        ];

        foreach (var calculatorType in calculatorInterfaces)
        {
            var descriptor = Assert.Single(services, d => d.ServiceType == calculatorType);
            Assert.Equal(ServiceLifetime.Singleton, descriptor.Lifetime);
        }

        await using var provider = services.BuildServiceProvider(validateScopes: true);
        await using var scopeA = provider.CreateAsyncScope();
        await using var scopeB = provider.CreateAsyncScope();

        foreach (var calculatorType in calculatorInterfaces)
        {
            Assert.Same(
                scopeA.ServiceProvider.GetRequiredService(calculatorType),
                scopeB.ServiceProvider.GetRequiredService(calculatorType)
            );
        }
    }

    [Fact]
    public void BrewBotDbContextFactory_RequiresEnvironmentConnectionString()
    {
        const string varName = "BREWBOT_DESIGN_CONNECTION";
        var original = Environment.GetEnvironmentVariable(varName);
        try
        {
            Environment.SetEnvironmentVariable(varName, null);
            var factory = new BrewBotDbContextFactory();
            Assert.Throws<InvalidOperationException>(() => factory.CreateDbContext([]));

            Environment.SetEnvironmentVariable(varName, "   ");
            Assert.Throws<InvalidOperationException>(() => factory.CreateDbContext([]));

            Environment.SetEnvironmentVariable(
                varName,
                "Host=localhost;Database=design_test;Username=design_test;Password=design_test"
            );
            using var context = factory.CreateDbContext([]);
            Assert.NotNull(context);
        }
        finally
        {
            Environment.SetEnvironmentVariable(varName, original);
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class FirstConsumer(IUnitOfWork unitOfWork, BrewBotDbContext context)
    {
        public IUnitOfWork UnitOfWork { get; } = unitOfWork;
        public BrewBotDbContext Context { get; } = context;
    }

    private sealed class SecondConsumer(IUnitOfWork unitOfWork, BrewBotDbContext context)
    {
        public IUnitOfWork UnitOfWork { get; } = unitOfWork;
        public BrewBotDbContext Context { get; } = context;
    }

    [Fact]
    public async Task AddBrewBotPersistence_validates_all_repository_registrations_without_add_brew_bot_application()
    {
        var services = new ServiceCollection();
        services.AddBrewBotPersistence(
            "Host=localhost;Database=brewbot_persistence_only_di;Username=test;Password=test"
        );

        await using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
        await using var scope = provider.CreateAsyncScope();
        Assert.NotNull(
            scope.ServiceProvider.GetRequiredService<BrewBotApp.Application.BrewPlans.IBrewPlanWriteRepository>()
        );
        Assert.NotNull(
            scope.ServiceProvider.GetRequiredService<BrewBotApp.Application.BrewPlans.IBrewPlanLifecycleWriteRepository>()
        );
        Assert.NotNull(
            scope.ServiceProvider.GetRequiredService<BrewBotApp.Application.BrewSessions.IBrewSessionWriteRepository>()
        );
    }
}

[CollectionDefinition("DesignConnectionEnv", DisableParallelization = true)]
public sealed class DesignConnectionEnvCollection;
