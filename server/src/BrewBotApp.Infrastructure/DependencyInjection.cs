using BrewBotApp.Application.Account;
using BrewBotApp.Application.Account.Commands;
using BrewBotApp.Application.Account.Queries;
using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Commands;
using BrewBotApp.Application.BrewMeasurements.Queries;
using BrewBotApp.Application.BrewPlans;
using BrewBotApp.Application.BrewPlans.Commands;
using BrewBotApp.Application.BrewPlans.Queries;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Commands;
using BrewBotApp.Application.BrewSessions.Queries;
using BrewBotApp.Application.Canonical;
using BrewBotApp.Application.Canonical.Queries;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Validation;
using BrewBotApp.Application.Communication.Tools.Binding;
using BrewBotApp.Application.Communication.Tools.Inventory;
using BrewBotApp.Application.Equipment;
using BrewBotApp.Application.Equipment.Commands;
using BrewBotApp.Application.Equipment.Queries;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Balances;
using BrewBotApp.Application.Inventory.Freshness;
using BrewBotApp.Application.Inventory.Mapping;
using BrewBotApp.Application.Inventory.Matching;
using BrewBotApp.Application.Inventory.Packages;
using BrewBotApp.Application.Inventory.Queries;
using BrewBotApp.Application.Inventory.Receipts;
using BrewBotApp.Application.Inventory.Reservations;
using BrewBotApp.Application.Inventory.Waste;
using BrewBotApp.Application.Notifications;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Application.Recipes;
using BrewBotApp.Application.Recipes.Commands;
using BrewBotApp.Application.Recipes.Queries;
using BrewBotApp.Application.WaterChemistry;
using BrewBotApp.Application.WaterChemistry.Commands;
using BrewBotApp.Application.WaterChemistry.Queries;
using BrewBotApp.BrewingCalculations.Carbonation;
using BrewBotApp.BrewingCalculations.MashAndBoil;
using BrewBotApp.BrewingCalculations.Measurements;
using BrewBotApp.BrewingCalculations.Recipes;
using BrewBotApp.BrewingCalculations.Units;
using BrewBotApp.BrewingCalculations.Volumes;
using BrewBotApp.BrewingCalculations.Water;
using BrewBotApp.BrewingCalculations.Yeast;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BrewBotApp.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddBrewBotApplication(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IQueryAccessService, QueryAccessService>();
        services.AddScoped<ICommandAccessService, CommandAccessService>();
        services.AddScoped<IQueryRequestValidator, QueryRequestValidator>();
        services.AddScoped<IAccountQueries, AccountQueries>();
        services.AddScoped<IAccountCommands, AccountCommands>();
        services.AddScoped<IInventoryQueries, InventoryQueries>();
        services.AddScoped<IInventoryPackageQueries, InventoryPackageQueries>();
        services.AddScoped<IInventoryFreshnessQueries, InventoryFreshnessQueries>();
        services.AddScoped<IInventoryMatchingQueries, InventoryMatchingQueries>();
        services.AddScoped<IInventoryReservationQueries, InventoryReservationQueries>();
        services.AddScoped<IInventoryReceiptCommands, InventoryReceiptCommands>();
        services.AddScoped<IInventoryBalanceCommands, InventoryBalanceCommands>();
        services.AddScoped<IInventoryWasteCommands, InventoryWasteCommands>();
        services.AddScoped<IInventoryPackageCommands, InventoryPackageCommands>();
        services.AddScoped<IInventoryMappingCommands, InventoryMappingCommands>();
        services.AddScoped<IInventoryToolAdapter, InventoryToolAdapter>();
        services.TryAddSingleton<IInventoryToolBinder, InventoryToolBinder>();
        services.AddScoped<ICanonicalIngredientQueries, CanonicalIngredientQueries>();
        services.AddScoped<ICanonicalIngredientCatalogQueries, CanonicalIngredientCatalogQueries>();
        services.AddScoped<IBeerStyleQueries, BeerStyleQueries>();
        services.AddScoped<IRecipeQueries, RecipeQueries>();
        services.AddScoped<IRecipePreviewQueries, RecipePreviewQueries>();
        services.AddScoped<IRecipeCommands, RecipeCommands>();
        services.AddScoped<IEquipmentQueries, EquipmentQueries>();
        services.AddScoped<IEquipmentCommands, EquipmentCommands>();
        services.AddScoped<IEquipmentOccupancyQueries, EquipmentOccupancyQueries>();
        services.AddScoped<IEquipmentMatchingQueries, EquipmentMatchingQueries>();
        services.AddScoped<IMeasurementDeviceQueries, MeasurementDeviceQueries>();
        services.AddScoped<IMeasurementDeviceCommands, MeasurementDeviceCommands>();
        services.AddScoped<IBrewPlanQueries, BrewPlanQueries>();
        services.AddScoped<IBrewPlanResourcesQueries, BrewPlanResourcesQueries>();
        services.AddScoped<IBrewPlanAdaptationQueries, BrewPlanAdaptationQueries>();
        services.AddScoped<IBrewPlanDraftCommands, BrewPlanDraftCommands>();
        services.AddScoped<IBrewPlanReservationQueries, BrewPlanReservationQueries>();
        services.AddScoped<IBrewPlanLifecycleCommands, BrewPlanLifecycleCommands>();
        services.AddScoped<IBrewSessionQueries, BrewSessionQueries>();
        services.AddScoped<IBrewSessionProgressQueries, BrewSessionProgressQueries>();
        services.AddScoped<IBrewSessionLifecycleCommands, BrewSessionLifecycleCommands>();
        services.AddScoped<IBrewSessionStepCommands, BrewSessionStepCommands>();
        services.AddScoped<IBrewSessionBoilStepCommands, BrewSessionBoilStepCommands>();
        services.AddScoped<ISessionReminderCommands, SessionReminderCommands>();
        services.AddScoped<IReminderAcknowledgementCommands, ReminderAcknowledgementCommands>();
        services.AddScoped<ISessionReminderReadQueries, SessionReminderReadQueries>();
        services.TryAddScoped<
            IBrewSessionBoilStepConfirmationContext,
            UnavailableBrewSessionBoilStepConfirmationContext
        >();
        services.TryAddScoped<
            IBrewSessionUsageConfirmationContext,
            UnavailableBrewSessionUsageConfirmationContext
        >();
        services.TryAddScoped<
            IBrewSessionCancellationConfirmationContext,
            UnavailableBrewSessionCancellationConfirmationContext
        >();
        services.AddScoped<IBrewSessionUsageCommands, BrewSessionUsageCommands>();
        services.AddScoped<IBrewSessionAnalysisQueries, BrewSessionAnalysisQueries>();
        services.AddScoped<IBrewSessionPostBrewCommands, BrewSessionPostBrewCommands>();
        services.AddScoped<IBrewSessionPostBrewQueries, BrewSessionPostBrewQueries>();
        services.AddScoped<IBrewMeasurementQueries, BrewMeasurementQueries>();
        services.AddScoped<IBrewActualResultQueries, BrewActualResultQueries>();
        services.AddScoped<IBrewMeasurementCommands, BrewMeasurementCommands>();
        services.AddScoped<IBrewMeasurementSelectionCommands, BrewMeasurementSelectionCommands>();
        services.AddScoped<IBrewActualResultCommands, BrewActualResultCommands>();
        services.AddScoped<IBrewMeasurementCorrectionService, BrewMeasurementCorrectionService>();
        services.TryAddScoped<IBrewActualResultCalculator, BrewActualResultCalculator>();
        services.TryAddScoped<
            IBrewMeasurementConfirmationContext,
            UnavailableBrewMeasurementConfirmationContext
        >();
        services.TryAddSingleton<ICarbonationCalculator, CarbonationCalculator>();
        services.TryAddSingleton<
            IMashAndBoilAdjustmentCalculator,
            MashAndBoilAdjustmentCalculator
        >();
        services.TryAddSingleton<
            IMeasurementCorrectionCalculator,
            MeasurementCorrectionCalculator
        >();
        services.TryAddSingleton<IBrewRecipeAndBatchCalculator, BrewRecipeAndBatchCalculator>();
        services.TryAddSingleton<IUnitConversionCalculator, UnitConversionCalculator>();
        services.TryAddSingleton<
            IBrewVolumeAndEquipmentCalculator,
            BrewVolumeAndEquipmentCalculator
        >();
        services.TryAddSingleton<IWaterChemistryCalculator, WaterChemistryCalculator>();
        services.TryAddSingleton<IYeastPitchingCalculator, YeastPitchingCalculator>();
        services.AddScoped<IMashPhCorrectionService, MashPhCorrectionService>();
        services.AddScoped<IWaterProfileQueries, WaterProfileQueries>();
        services.AddScoped<IWaterProfileCommands, WaterProfileCommands>();
        services.AddScoped<IWaterCalculationQueries, WaterCalculationQueries>();
        return services;
    }

    public static IServiceCollection AddBrewBotPersistence(
        this IServiceCollection services,
        string connectionString
    )
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<
            IBrewVolumeAndEquipmentCalculator,
            BrewVolumeAndEquipmentCalculator
        >();
        services.TryAddSingleton<
            IMeasurementCorrectionCalculator,
            MeasurementCorrectionCalculator
        >();
        services.TryAddSingleton<IUnitConversionCalculator, UnitConversionCalculator>();
        services.TryAddSingleton<IBrewRecipeAndBatchCalculator, BrewRecipeAndBatchCalculator>();
        services.TryAddScoped<
            IBrewMeasurementCorrectionService,
            BrewMeasurementCorrectionService
        >();
        services.TryAddScoped<IBrewActualResultCalculator, BrewActualResultCalculator>();
        services.AddDbContext<BrewBotDbContext>(options =>
            options.UseNpgsql(
                connectionString,
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")
            )
        );
        services.AddScoped<IUnitOfWork, EfUnitOfWork>();
        services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
        services.AddScoped<IAccountReadRepository, AccountReadRepository>();
        services.AddScoped<IAccountWriteRepository, AccountWriteRepository>();
        services.AddScoped<IInventoryRepository, InventoryRepository>();
        services.AddScoped<IInventoryFreshnessRepository, InventoryFreshnessRepository>();
        services.AddScoped<IInventoryMatchingRepository, InventoryMatchingRepository>();
        services.AddScoped<IInventoryReceiptRepository, InventoryReceiptRepository>();
        services.AddScoped<IInventoryBalanceRepository, InventoryBalanceRepository>();
        services.AddScoped<IInventoryWasteRepository, InventoryWasteRepository>();
        services.AddScoped<IInventoryPackageWriteRepository, InventoryPackageWriteRepository>();
        services.AddScoped<IInventoryMappingRepository, InventoryMappingRepository>();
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
        services.TryAddScoped<
            IBrewSessionBoilStepConfirmationContext,
            UnavailableBrewSessionBoilStepConfirmationContext
        >();
        services.AddScoped<
            IBrewSessionBoilStepWriteRepository,
            BrewSessionBoilStepWriteRepository
        >();
        services.AddScoped<ISessionReminderWriteRepository, SessionReminderWriteRepository>();
        services.AddScoped<
            IReminderAcknowledgementWriteRepository,
            ReminderAcknowledgementWriteRepository
        >();
        services.AddScoped<IReminderReconciliationRepository, ReminderReconciliationRepository>();
        services.AddScoped<IReminderDispatchRepository, ReminderDispatchRepository>();
        services.AddScoped<IReminderSendRepository, ReminderSendRepository>();
        services.AddScoped<IReminderSendService, ReminderSendService>();
        services.AddScoped<IReminderSweepDiscoveryRepository, ReminderSweepDiscoveryRepository>();
        services.AddScoped<IReminderSweepWorker, ReminderSweepWorker>();
        services.AddScoped<ISessionReminderReadRepository, ReminderReadRepository>();
        services.TryAddScoped<
            IBrewSessionUsageConfirmationContext,
            UnavailableBrewSessionUsageConfirmationContext
        >();
        services.TryAddScoped<
            IBrewSessionCancellationConfirmationContext,
            UnavailableBrewSessionCancellationConfirmationContext
        >();
        services.AddScoped<IBrewSessionUsageWriteRepository, BrewSessionUsageWriteRepository>();
        services.AddScoped<IBrewSessionAnalysisReadRepository, BrewSessionAnalysisReadRepository>();
        services.AddScoped<
            IBrewSessionPostBrewWriteRepository,
            BrewSessionPostBrewWriteRepository
        >();
        services.AddScoped<IBrewSessionPostBrewReadRepository, BrewSessionPostBrewReadRepository>();
        services.AddScoped<IBrewMeasurementRepository, BrewMeasurementRepository>();
        services.AddScoped<IBrewActualResultReadRepository, BrewActualResultReadRepository>();
        services.TryAddScoped<
            IBrewMeasurementConfirmationContext,
            UnavailableBrewMeasurementConfirmationContext
        >();
        services.AddScoped<BrewMeasurementWriteRepository>();
        services.AddScoped<IBrewMeasurementWriteRepository>(sp =>
            sp.GetRequiredService<BrewMeasurementWriteRepository>()
        );
        services.AddScoped<IBrewMeasurementSelectionWriteRepository>(sp =>
            sp.GetRequiredService<BrewMeasurementWriteRepository>()
        );
        services.AddScoped<IBrewActualResultWriter, BrewActualResultWriter>();
        services.AddScoped<IBrewActualResultAutoRecalculator, BrewActualResultAutoRecalculator>();
        services.AddScoped<IBrewActualResultWriteRepository, BrewActualResultWriteRepository>();
        services.AddScoped<IWaterProfileReadRepository, WaterProfileReadRepository>();
        services.AddScoped<IWaterProfileWriteRepository, WaterProfileWriteRepository>();
        services.AddScoped<IWaterCalculationReadRepository, WaterCalculationReadRepository>();
        return services;
    }
}
