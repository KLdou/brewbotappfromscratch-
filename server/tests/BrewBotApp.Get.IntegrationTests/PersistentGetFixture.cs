using System.Collections.Concurrent;
using BrewBotApp.Application.Account;
using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Queries;
using BrewBotApp.Application.BrewPlans;
using BrewBotApp.Application.BrewPlans.Queries;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.Canonical;
using BrewBotApp.Application.Canonical.Queries;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Equipment;
using BrewBotApp.Application.Equipment.Queries;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Freshness;
using BrewBotApp.Application.Inventory.Matching;
using BrewBotApp.Application.Inventory.Packages;
using BrewBotApp.Application.Inventory.Queries;
using BrewBotApp.Application.Inventory.Reservations;
using BrewBotApp.Application.Notifications;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Application.Recipes;
using BrewBotApp.Application.Recipes.Queries;
using BrewBotApp.Application.WaterChemistry;
using BrewBotApp.Application.WaterChemistry.Queries;
using BrewBotApp.BrewingCalculations.Recipes;
using BrewBotApp.Get.IntegrationTests.Queries;
using BrewBotApp.Infrastructure;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.TestSupport.Postgres.Reads;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace BrewBotApp.Get.IntegrationTests;

public sealed class PersistentGetFixture : IAsyncLifetime
{
    private ReadTestDatabase? database;
    private readonly ConcurrentBag<QuerySession> trackedSessions = [];

    public ReadDatabaseIdentity? Identity { get; private set; }

    public async Task InitializeAsync()
    {
        var envPath =
            Environment.GetEnvironmentVariable("BREWBOT_TEST_READ_ENV_FILE")
            ?? Environment.GetEnvironmentVariable("BREWBOT_TEST_GET_ENV_FILE");
        if (string.IsNullOrWhiteSpace(envPath))
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null)
            {
                var candidate = Path.Combine(dir.FullName, ".env.get-tests.local");
                if (File.Exists(candidate))
                {
                    envPath = candidate;
                    break;
                }

                dir = dir.Parent;
            }
        }

        var settings = ReadTestDatabaseSettings.Load(envPath);
        this.database = new ReadTestDatabase(settings);
        this.Identity = await this.database.ValidateAsync();
        Console.WriteLine($"DOTNET_WORKER_PROCESSOR_COUNT={Environment.ProcessorCount}");
    }

    public async Task DisposeAsync()
    {
        foreach (var session in this.trackedSessions)
        {
            await session.DisposeAsync();
        }

        if (this.database is not null)
        {
            await this.database.DisposeAsync();
        }
    }

    public QuerySession CreateSession(
        IApplicationActorContext actor,
        ReadCommandRecorder? recorder = null
    )
    {
        if (this.database is null)
        {
            throw new InvalidOperationException("PersistentGetFixture has not been initialized.");
        }

        var rec = recorder ?? new ReadCommandRecorder();
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(this.database.DataSource)
            .AddInterceptors(rec)
            .Options;
        var context = new BrewBotDbContext(options);

        var services = new ServiceCollection();
        services.AddBrewBotApplication();
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<BrewBotDbContext>(_ => context);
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
        services.AddScoped<
            IBrewSessionBoilStepWriteRepository,
            BrewSessionBoilStepWriteRepository
        >();
        services.AddScoped<ISessionReminderReadRepository, ReminderReadRepository>();
        services.AddScoped<ISessionReminderWriteRepository, SessionReminderWriteRepository>();
        services.AddScoped<
            IReminderAcknowledgementWriteRepository,
            ReminderAcknowledgementWriteRepository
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
        services.AddScoped<IApplicationActorContext>(_ => actor);

        var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
        var scope = provider.CreateScope();
        var session = new QuerySession(provider, scope, context, rec);
        this.trackedSessions.Add(session);
        return session;
    }

    public IInventoryQueries InventoryQueriesFor(Guid userId, ReadCommandRecorder? recorder = null)
    {
        var session = this.CreateSession(new TestActor(userId), recorder);
        return session.GetRequiredService<IInventoryQueries>();
    }

    public IInventoryQueries InventoryQueriesFor(
        Guid userId,
        out ReadCommandRecorder recorder,
        out BrewBotDbContext context
    )
    {
        var rec = new ReadCommandRecorder();
        var session = this.CreateSession(new TestActor(userId), rec);
        recorder = rec;
        context = session.Context;
        return session.GetRequiredService<IInventoryQueries>();
    }

    public IInventoryPackageQueries PackageQueriesFor(
        Guid userId,
        ReadCommandRecorder? recorder = null
    )
    {
        var session = this.CreateSession(new TestActor(userId), recorder);
        return session.GetRequiredService<IInventoryPackageQueries>();
    }

    public IInventoryPackageQueries PackageQueriesFor(
        Guid userId,
        out ReadCommandRecorder recorder,
        out BrewBotDbContext context
    )
    {
        var rec = new ReadCommandRecorder();
        var session = this.CreateSession(new TestActor(userId), rec);
        recorder = rec;
        context = session.Context;
        return session.GetRequiredService<IInventoryPackageQueries>();
    }

    public IInventoryFreshnessQueries FreshnessQueriesFor(
        Guid userId,
        out ReadCommandRecorder recorder,
        out BrewBotDbContext context
    )
    {
        var rec = new ReadCommandRecorder();
        var session = this.CreateSession(new TestActor(userId), rec);
        recorder = rec;
        context = session.Context;
        return session.GetRequiredService<IInventoryFreshnessQueries>();
    }

    public IInventoryMatchingQueries MatchingQueriesFor(
        Guid userId,
        out ReadCommandRecorder recorder,
        out BrewBotDbContext context
    )
    {
        var rec = new ReadCommandRecorder();
        var session = this.CreateSession(new TestActor(userId), rec);
        recorder = rec;
        context = session.Context;
        return session.GetRequiredService<IInventoryMatchingQueries>();
    }

    public IInventoryReservationQueries ReservationQueriesFor(
        Guid userId,
        ReadCommandRecorder? recorder = null
    )
    {
        var session = this.CreateSession(new TestActor(userId), recorder);
        return session.GetRequiredService<IInventoryReservationQueries>();
    }

    public IInventoryReservationQueries ReservationQueriesFor(
        Guid userId,
        out ReadCommandRecorder recorder,
        out BrewBotDbContext context
    )
    {
        var rec = new ReadCommandRecorder();
        var session = this.CreateSession(new TestActor(userId), rec);
        recorder = rec;
        context = session.Context;
        return session.GetRequiredService<IInventoryReservationQueries>();
    }

    public ICanonicalIngredientQueries CanonicalQueriesFor(
        Guid userId,
        ReadCommandRecorder? recorder = null
    )
    {
        var session = this.CreateSession(new TestActor(userId), recorder);
        return session.GetRequiredService<ICanonicalIngredientQueries>();
    }

    public ICanonicalIngredientQueries CanonicalQueriesFor(
        Guid userId,
        out ReadCommandRecorder recorder,
        out BrewBotDbContext context
    )
    {
        var rec = new ReadCommandRecorder();
        var session = this.CreateSession(new TestActor(userId), rec);
        recorder = rec;
        context = session.Context;
        return session.GetRequiredService<ICanonicalIngredientQueries>();
    }

    public ICanonicalIngredientCatalogQueries CanonicalCatalogQueriesFor(
        Guid userId,
        out ReadCommandRecorder recorder,
        out BrewBotDbContext context
    )
    {
        var rec = new ReadCommandRecorder();
        var session = this.CreateSession(new TestActor(userId), rec);
        recorder = rec;
        context = session.Context;
        return session.GetRequiredService<ICanonicalIngredientCatalogQueries>();
    }

    public IBeerStyleQueries BeerStyleQueriesFor(
        Guid userId,
        out ReadCommandRecorder recorder,
        out BrewBotDbContext context
    )
    {
        var rec = new ReadCommandRecorder();
        var session = this.CreateSession(new TestActor(userId), rec);
        recorder = rec;
        context = session.Context;
        return session.GetRequiredService<IBeerStyleQueries>();
    }

    public IRecipeQueries RecipeQueriesFor(Guid userId, ReadCommandRecorder? recorder = null)
    {
        var session = this.CreateSession(new TestActor(userId), recorder);
        return session.GetRequiredService<IRecipeQueries>();
    }

    public IEquipmentQueries EquipmentQueriesFor(
        Guid userId,
        out ReadCommandRecorder recorder,
        out BrewBotDbContext context
    )
    {
        var rec = new ReadCommandRecorder();
        var session = this.CreateSession(new TestActor(userId), rec);
        recorder = rec;
        context = session.Context;
        return session.GetRequiredService<IEquipmentQueries>();
    }

    public IMeasurementDeviceQueries MeasurementDeviceQueriesFor(
        Guid userId,
        out ReadCommandRecorder recorder,
        out BrewBotDbContext context
    )
    {
        var rec = new ReadCommandRecorder();
        var session = this.CreateSession(new TestActor(userId), rec);
        recorder = rec;
        context = session.Context;
        return session.GetRequiredService<IMeasurementDeviceQueries>();
    }

    public IRecipeQueries RecipeQueriesFor(
        Guid userId,
        out ReadCommandRecorder recorder,
        out BrewBotDbContext context
    )
    {
        var rec = new ReadCommandRecorder();
        var session = this.CreateSession(new TestActor(userId), rec);
        recorder = rec;
        context = session.Context;
        return session.GetRequiredService<IRecipeQueries>();
    }

    public IRecipePreviewQueries RecipePreviewQueriesFor(
        Guid userId,
        out ReadCommandRecorder recorder,
        out BrewBotDbContext context
    )
    {
        var rec = new ReadCommandRecorder();
        var session = this.CreateSession(new TestActor(userId), rec);
        recorder = rec;
        context = session.Context;
        return session.GetRequiredService<IRecipePreviewQueries>();
    }

    public IWaterProfileQueries WaterProfileQueriesFor(
        Guid userId,
        out ReadCommandRecorder recorder,
        out BrewBotDbContext context
    )
    {
        var rec = new ReadCommandRecorder();
        var session = this.CreateSession(new TestActor(userId), rec);
        recorder = rec;
        context = session.Context;
        return session.GetRequiredService<IWaterProfileQueries>();
    }

    public IWaterCalculationQueries WaterCalculationQueriesFor(
        Guid userId,
        out ReadCommandRecorder recorder,
        out BrewBotDbContext context
    )
    {
        var rec = new ReadCommandRecorder();
        var session = this.CreateSession(new TestActor(userId), rec);
        recorder = rec;
        context = session.Context;
        return session.GetRequiredService<IWaterCalculationQueries>();
    }

    public IBrewPlanAdaptationQueries BrewPlanAdaptationQueriesFor(
        Guid userId,
        out ReadCommandRecorder recorder,
        out BrewBotDbContext context
    )
    {
        var rec = new ReadCommandRecorder();
        var session = this.CreateSession(new TestActor(userId), rec);
        recorder = rec;
        context = session.Context;
        return session.GetRequiredService<IBrewPlanAdaptationQueries>();
    }

    public IBrewActualResultQueries BrewActualResultQueriesFor(
        Guid userId,
        out ReadCommandRecorder recorder,
        out BrewBotDbContext context
    )
    {
        var rec = new ReadCommandRecorder();
        var session = this.CreateSession(new TestActor(userId), rec);
        recorder = rec;
        context = session.Context;
        return session.GetRequiredService<IBrewActualResultQueries>();
    }
}
