using BrewBotApp.Application.Account;
using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewPlans;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.Canonical;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Equipment;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Notifications;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Application.Recipes;
using BrewBotApp.Application.WaterChemistry;
using BrewBotApp.BrewingCalculations.Recipes;
using BrewBotApp.BrewingCalculations.Volumes;
using BrewBotApp.Infrastructure;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.Postgres.IntegrationTests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BrewBotApp.Postgres.IntegrationTests.Commands;

internal static class PostgresCommandTestServiceCollectionExtensions
{
    public static IServiceCollection AddBrewBotCommandTestServices(
        this IServiceCollection services,
        BrewBotDbContext context,
        Guid ownerId,
        TimeProvider? timeProvider = null,
        bool canMutateDomain = true,
        IBrewMeasurementConfirmationContext? confirmationContext = null
    )
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(context);

        services.AddBrewBotApplication();
        services.Replace(ServiceDescriptor.Singleton(timeProvider ?? TimeProvider.System));
        if (confirmationContext is not null)
        {
            services.Replace(ServiceDescriptor.Scoped(_ => confirmationContext));
        }
        services.TryAddSingleton<
            IBrewVolumeAndEquipmentCalculator,
            BrewVolumeAndEquipmentCalculator
        >();
        services.AddScoped<BrewBotDbContext>(_ => context);
        services.AddScoped<IUnitOfWork, EfUnitOfWork>();
        services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
        services.AddScoped<IAccountReadRepository, AccountReadRepository>();
        services.AddScoped<IAccountWriteRepository, AccountWriteRepository>();
        services.AddScoped<IInventoryRepository, InventoryRepository>();
        services.AddScoped<IInventoryFreshnessRepository, InventoryFreshnessRepository>();
        services.AddScoped<IInventoryMatchingRepository, InventoryMatchingRepository>();
        services.AddScoped<ICanonicalHierarchyRepository, CanonicalHierarchyRepository>();
        services.AddScoped<
            ICanonicalIngredientSearchRepository,
            CanonicalIngredientSearchRepository
        >();
        services.AddScoped<
            ICanonicalIngredientCatalogRepository,
            CanonicalIngredientCatalogRepository
        >();
        services.AddScoped<IBeerStyleReadRepository, BeerStyleReadRepository>();
        services.AddScoped<IInventoryReceiptRepository, InventoryReceiptRepository>();
        services.AddScoped<IInventoryBalanceRepository, InventoryBalanceRepository>();
        services.AddScoped<IInventoryWasteRepository, InventoryWasteRepository>();
        services.AddScoped<IInventoryPackageWriteRepository, InventoryPackageWriteRepository>();
        services.AddScoped<IInventoryMappingRepository, InventoryMappingRepository>();
        services.AddScoped<IRecipeRepository, RecipeRepository>();
        services.AddScoped<IRecipePreviewReadRepository, RecipePreviewReadRepository>();
        services.AddScoped<IRecipeWriteRepository, RecipeWriteRepository>();
        services.AddScoped<IEquipmentRepository, EquipmentRepository>();
        services.AddScoped<IEquipmentWriteRepository, EquipmentWriteRepository>();
        services.AddScoped<IEquipmentOccupancyRepository, EquipmentOccupancyRepository>();
        services.AddScoped<IEquipmentMatchingRepository, EquipmentMatchingRepository>();
        services.AddScoped<IMeasurementDeviceReadRepository, MeasurementDeviceReadRepository>();
        services.AddScoped<IMeasurementDeviceWriteRepository, MeasurementDeviceWriteRepository>();
        services.AddScoped<IBrewPlanRepository, BrewPlanRepository>();
        services.AddScoped<IBrewPlanResourcesRepository, BrewPlanResourcesRepository>();
        services.AddScoped<IBrewPlanAdaptationReadRepository, BrewPlanAdaptationReadRepository>();
        services.AddScoped<IBrewPlanWriteRepository, BrewPlanWriteRepository>();
        services.AddScoped<IBrewPlanReservationReadRepository, BrewPlanReservationReadRepository>();
        services.AddScoped<IBrewPlanLifecycleWriteRepository, BrewPlanLifecycleWriteRepository>();
        services.AddScoped<IBrewSessionRepository, BrewSessionRepository>();
        services.AddScoped<IBrewSessionProgressReadRepository, BrewSessionProgressReadRepository>();
        services.AddScoped<IBrewSessionWriteRepository, BrewSessionWriteRepository>();
        services.AddScoped<
            IBrewSessionBoilStepWriteRepository,
            BrewSessionBoilStepWriteRepository
        >();
        services.AddScoped<ISessionReminderWriteRepository, SessionReminderWriteRepository>();
        services.AddScoped<
            IReminderAcknowledgementWriteRepository,
            ReminderAcknowledgementWriteRepository
        >();
        services.AddScoped<ISessionReminderReadRepository, ReminderReadRepository>();
        services.AddScoped<IBrewSessionUsageWriteRepository, BrewSessionUsageWriteRepository>();
        services.AddScoped<IBrewSessionAnalysisReadRepository, BrewSessionAnalysisReadRepository>();
        services.AddScoped<
            IBrewSessionPostBrewWriteRepository,
            BrewSessionPostBrewWriteRepository
        >();
        services.AddScoped<IBrewSessionPostBrewReadRepository, BrewSessionPostBrewReadRepository>();
        services.AddScoped<IBrewMeasurementRepository, BrewMeasurementRepository>();
        services.AddScoped<IBrewActualResultReadRepository, BrewActualResultReadRepository>();
        services.AddScoped<BrewMeasurementWriteRepository>();
        services.AddScoped<IBrewMeasurementWriteRepository>(sp =>
            sp.GetRequiredService<BrewMeasurementWriteRepository>()
        );
        services.AddScoped<IBrewMeasurementSelectionWriteRepository>(sp =>
            sp.GetRequiredService<BrewMeasurementWriteRepository>()
        );
        services.TryAddSingleton<IBrewRecipeAndBatchCalculator, BrewRecipeAndBatchCalculator>();
        services.TryAddScoped<IBrewActualResultCalculator, BrewActualResultCalculator>();
        services.AddScoped<IBrewActualResultWriter, BrewActualResultWriter>();
        services.AddScoped<IBrewActualResultAutoRecalculator, BrewActualResultAutoRecalculator>();
        services.AddScoped<IBrewActualResultWriteRepository, BrewActualResultWriteRepository>();
        services.AddScoped<IWaterProfileReadRepository, WaterProfileReadRepository>();
        services.AddScoped<IWaterProfileWriteRepository, WaterProfileWriteRepository>();
        services.AddScoped<IWaterCalculationReadRepository, WaterCalculationReadRepository>();
        services.AddScoped<IApplicationActorContext>(_ => new TestActor(ownerId, canMutateDomain));

        return services;
    }

    public static ScopedCommandTestSession CreateCommandTestSession(
        this OwnedPersistenceFixture fixture,
        Guid ownerId,
        TimeProvider? timeProvider = null,
        bool canMutateDomain = true,
        IBrewMeasurementConfirmationContext? confirmationContext = null,
        params IInterceptor[] interceptors
    )
    {
        var optionsBuilder = new DbContextOptionsBuilder<BrewBotDbContext>().UseNpgsql(
            fixture.Lease.RuntimeDataSource
        );
        if (interceptors is { Length: > 0 })
        {
            optionsBuilder.AddInterceptors(interceptors);
        }

        var context = new BrewBotDbContext(optionsBuilder.Options, timeProvider);
        var services = new ServiceCollection();
        services.AddBrewBotCommandTestServices(
            context,
            ownerId,
            timeProvider,
            canMutateDomain,
            confirmationContext
        );

        var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
        var scope = provider.CreateAsyncScope();
        return new ScopedCommandTestSession(provider, scope, context);
    }

    private sealed class TestActor(Guid userId, bool canMutateDomain) : IApplicationActorContext
    {
        public Guid UserId { get; } = userId;

        public bool CanMutateDomain { get; } = canMutateDomain;
    }

    internal sealed class ScopedCommandTestSession(
        ServiceProvider provider,
        AsyncServiceScope scope,
        BrewBotDbContext context
    ) : IAsyncDisposable
    {
        public IServiceProvider ServiceProvider => scope.ServiceProvider;

        public async ValueTask DisposeAsync()
        {
            await scope.DisposeAsync();
            await context.DisposeAsync();
            await provider.DisposeAsync();
        }
    }
}
