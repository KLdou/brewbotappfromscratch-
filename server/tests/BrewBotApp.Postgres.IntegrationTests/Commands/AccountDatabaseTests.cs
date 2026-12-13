using System.Data.Common;
using System.Text;
using BrewBotApp.Application.Account;
using BrewBotApp.Application.Account.Commands;
using BrewBotApp.Application.Account.Models.Commands;
using BrewBotApp.Application.Account.Models.Results;
using BrewBotApp.Application.Account.Queries;
using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewPlans;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.Canonical;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Equipment;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Application.Recipes;
using BrewBotApp.Application.WaterChemistry;
using BrewBotApp.Infrastructure;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.Postgres.IntegrationTests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Postgres.IntegrationTests.Commands;

public sealed class AccountDatabaseTests(OwnedPersistenceFixture fixture)
    : IClassFixture<OwnedPersistenceFixture>
{
    private readonly OwnedPersistenceFixture fixture = fixture;

    [Fact]
    public async Task Profile_and_settings_lifecycle_covers_get_create_update_device_alignment_replay_and_errors()
    {
        await AssertOwnedDatabaseIdentityAsync();

        var ownerA = Guid.NewGuid();
        var ownerB = Guid.NewGuid();
        await SeedOwnerAsync(ownerA, "Initial Name");
        await SeedOwnerAsync(ownerB, "Owner B");
        var refractometerId = await SeedDensityDeviceAsync(ownerA, "EasyDens", "Refractometer");
        var foreignDeviceId = await SeedDensityDeviceAsync(
            ownerB,
            "Owner B Hydrometer",
            "Hydrometer"
        );

        // 1. Initial GetProfileAsync returns null settings
        await using (var scope = this.CreateScopedSession(ownerA))
        {
            var profile = await scope
                .ServiceProvider.GetRequiredService<IAccountQueries>()
                .GetProfileAsync();
            Assert.True(profile.IsSuccess);
            Assert.Equal("Initial Name", profile.Value!.DisplayName);
            Assert.Equal(1L, profile.Value.ProfileConcurrencyVersion);
            Assert.Null(profile.Value.Settings);
        }

        // 2. UpdateProfileAsync set + clear + replay
        UpdateAccountProfileResult prof1;
        await using (var scope = this.CreateScopedSession(ownerA))
        {
            var res = await scope
                .ServiceProvider.GetRequiredService<IAccountCommands>()
                .UpdateProfileAsync(
                    new UpdateAccountProfileCommand(
                        "prof-1",
                        1L,
                        AccountFieldPatch<string>.Set("Brewer A")
                    )
                );
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            prof1 = res.Value!;
            Assert.Equal("Brewer A", prof1.DisplayName);
            Assert.Equal(2L, prof1.ProfileConcurrencyVersion);
        }

        await using (var scope = this.CreateScopedSession(ownerA))
        {
            var clearRes = await scope
                .ServiceProvider.GetRequiredService<IAccountCommands>()
                .UpdateProfileAsync(
                    new UpdateAccountProfileCommand("prof-2", 2L, AccountFieldPatch<string>.Clear)
                );
            Assert.True(clearRes.IsSuccess);
            Assert.Null(clearRes.Value!.DisplayName);
            Assert.Equal(3L, clearRes.Value.ProfileConcurrencyVersion);

            var replayProf1 = await scope
                .ServiceProvider.GetRequiredService<IAccountCommands>()
                .UpdateProfileAsync(
                    new UpdateAccountProfileCommand(
                        "prof-1",
                        1L,
                        AccountFieldPatch<string>.Set("Brewer A")
                    )
                );
            Assert.True(replayProf1.IsSuccess);
            Assert.True(replayProf1.Value!.WasReplayed);
            Assert.Equal("Brewer A", replayProf1.Value.DisplayName);
        }

        // 3. Create settings with refractometer device (auto-aligns DensityMethod)
        UpdateAccountSettingsResult settingsCreate;
        await using (var scope = this.CreateScopedSession(ownerA))
        {
            var res = await scope
                .ServiceProvider.GetRequiredService<IAccountCommands>()
                .UpdateSettingsAsync(
                    new UpdateAccountSettingsCommand(
                        "set-create",
                        null,
                        TimeZone: AccountFieldPatch<string>.Set("Europe/Moscow"),
                        DefaultDensityDeviceId: AccountFieldPatch<Guid?>.Set(refractometerId)
                    )
                );
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            settingsCreate = res.Value!;
            Assert.True(settingsCreate.WasCreated);
            Assert.Equal("Refractometer", settingsCreate.Settings.DensityMethod);
            Assert.Equal(refractometerId, settingsCreate.Settings.DefaultDensityDeviceId);
            Assert.Equal(1L, settingsCreate.Settings.ConcurrencyVersion);
        }

        // 4. Foreign device rejected; changing method to Hydrometer auto-clears device
        await using (var scope = this.CreateScopedSession(ownerA))
        {
            var cmds = scope.ServiceProvider.GetRequiredService<IAccountCommands>();
            Assert.Equal(
                new CommandError(CommandFailureKind.NotFound, "DefaultDensityDeviceId"),
                (
                    await cmds.UpdateSettingsAsync(
                        new UpdateAccountSettingsCommand(
                            "set-foreign-dev",
                            1L,
                            DefaultDensityDeviceId: AccountFieldPatch<Guid?>.Set(foreignDeviceId)
                        )
                    )
                ).Error
            );
        }

        await using (var scope = this.CreateScopedSession(ownerA))
        {
            var cmds = scope.ServiceProvider.GetRequiredService<IAccountCommands>();
            var updated = await cmds.UpdateSettingsAsync(
                new UpdateAccountSettingsCommand(
                    "set-upd-1",
                    1L,
                    UnitSystem: AccountFieldPatch<string>.Set("Imperial"),
                    DensityUnit: AccountFieldPatch<string>.Set("SG"),
                    DensityMethod: AccountFieldPatch<string>.Set("Hydrometer"),
                    RemindersEnabled: AccountFieldPatch<bool?>.Set(false),
                    RepeatSeconds: AccountFieldPatch<int?>.Set(900)
                )
            );
            Assert.True(updated.IsSuccess, $"Unexpected error: {updated.Error}");
            Assert.Equal("Imperial", updated.Value!.Settings.UnitSystem);
            Assert.Equal("SG", updated.Value.Settings.DensityUnit);
            Assert.Equal("Hydrometer", updated.Value.Settings.DensityMethod);
            Assert.Null(updated.Value.Settings.DefaultDensityDeviceId);
            Assert.False(updated.Value.Settings.RemindersEnabled);
            Assert.Equal(900, updated.Value.Settings.RepeatSeconds);
            Assert.Equal(2L, updated.Value.Settings.ConcurrencyVersion);
        }

        // 5. GetProfileAsync reflects updated settings and replay of set-create stays immutable
        await using (var scope = this.CreateScopedSession(ownerA))
        {
            var profile = await scope
                .ServiceProvider.GetRequiredService<IAccountQueries>()
                .GetProfileAsync();
            Assert.True(profile.IsSuccess);
            Assert.NotNull(profile.Value!.Settings);
            Assert.Equal(2L, profile.Value.Settings!.ConcurrencyVersion);
            Assert.Equal("Hydrometer", profile.Value.Settings.DensityMethod);

            var replayCreate = await scope
                .ServiceProvider.GetRequiredService<IAccountCommands>()
                .UpdateSettingsAsync(
                    new UpdateAccountSettingsCommand(
                        "set-create",
                        null,
                        TimeZone: AccountFieldPatch<string>.Set("Europe/Moscow"),
                        DefaultDensityDeviceId: AccountFieldPatch<Guid?>.Set(refractometerId)
                    )
                );
            Assert.True(replayCreate.IsSuccess);
            Assert.True(replayCreate.Value!.WasReplayed);
            Assert.True(replayCreate.Value.WasCreated);
            Assert.Equal("Refractometer", replayCreate.Value.Settings.DensityMethod);
        }
    }

    [Fact]
    public async Task Rollback_on_commit_drop_and_concurrent_same_key_serialize_cleanly()
    {
        await AssertOwnedDatabaseIdentityAsync();
        var ownerId = Guid.NewGuid();
        await SeedOwnerAsync(ownerId, "Retry Brewer");

        await using (
            var failScope = this.CreateScopedSession(
                ownerId,
                interceptors: new ThrowBeforeCommitInterceptor()
            )
        )
        {
            await Assert.ThrowsAsync<CommitOutcomeUnknownException>(() =>
                failScope
                    .ServiceProvider.GetRequiredService<IAccountCommands>()
                    .UpdateSettingsAsync(
                        new UpdateAccountSettingsCommand(
                            "set-retry",
                            null,
                            TimeZone: AccountFieldPatch<string>.Set("UTC")
                        )
                    )
            );
        }

        await using var verifyCtx = this.fixture.CreateRuntimeContext();
        Assert.Empty(
            await verifyCtx.Set<UserSettingsRow>().Where(x => x.UserId == ownerId).ToListAsync()
        );

        var readyToCommit = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var releaseCommit = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var lockIssued = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );

        await using var firstScope = this.CreateScopedSession(
            ownerId,
            interceptors: new CommitBarrierInterceptor(readyToCommit, releaseCommit.Task)
        );
        var firstTask = firstScope
            .ServiceProvider.GetRequiredService<IAccountCommands>()
            .UpdateSettingsAsync(
                new UpdateAccountSettingsCommand(
                    "set-concurrent",
                    null,
                    TimeZone: AccountFieldPatch<string>.Set("UTC")
                )
            );

        await readyToCommit.Task.WaitAsync(TimeSpan.FromSeconds(10));

        await using var secondScope = this.CreateScopedSession(
            ownerId,
            interceptors: new LockAttemptObserverInterceptor(lockIssued)
        );
        var secondTask = secondScope
            .ServiceProvider.GetRequiredService<IAccountCommands>()
            .UpdateSettingsAsync(
                new UpdateAccountSettingsCommand(
                    "set-concurrent",
                    null,
                    TimeZone: AccountFieldPatch<string>.Set("UTC")
                )
            );

        await lockIssued.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.False(secondTask.IsCompleted);
        releaseCommit.SetResult();

        var firstResult = await firstTask;
        var secondResult = await secondTask;

        Assert.True(firstResult.IsSuccess);
        Assert.False(firstResult.Value!.WasReplayed);
        Assert.True(secondResult.IsSuccess);
        Assert.True(secondResult.Value!.WasReplayed);
        Assert.Equal(firstResult.Value.OperationId, secondResult.Value.OperationId);
    }

    private async Task AssertOwnedDatabaseIdentityAsync()
    {
        Assert.True(Encoding.UTF8.GetByteCount(this.fixture.Lease.DatabaseName) <= 63);
        await using var context = this.fixture.CreateRuntimeContext();
        await using var conn = context.Database.GetDbConnection();
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT current_database(), current_user";
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(this.fixture.Lease.DatabaseName, reader.GetString(0));
        Assert.Equal(this.fixture.Lease.RoleName, reader.GetString(1));
    }

    private async Task SeedOwnerAsync(Guid ownerId, string? displayName)
    {
        var now = DateTimeOffset.UtcNow;
        await using var context = this.fixture.CreateRuntimeContext();
        context.AppUsers.Add(
            new AppUserRow
            {
                Id = ownerId,
                DisplayName = displayName,
                IsAdmin = false,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            }
        );
        await context.SaveChangesAsync();
    }

    private async Task<Guid> SeedDensityDeviceAsync(Guid ownerId, string name, string kind)
    {
        var now = DateTimeOffset.UtcNow;
        var equipmentId = Guid.NewGuid();
        var deviceId = Guid.NewGuid();
        await using var context = this.fixture.CreateRuntimeContext();
        context
            .Set<EquipmentRow>()
            .Add(
                new EquipmentRow
                {
                    Id = equipmentId,
                    UserId = ownerId,
                    Kind = "MeasuringDevice",
                    Name = name,
                    OperationalStatus = "Serviceable",
                    CreatedAt = now,
                    UpdatedAt = now,
                    ConcurrencyVersion = 1L,
                }
            );
        context
            .Set<MeasurementDeviceRow>()
            .Add(
                new MeasurementDeviceRow
                {
                    Id = deviceId,
                    UserId = ownerId,
                    EquipmentId = equipmentId,
                    Kind = kind,
                    CreatedAt = now,
                    UpdatedAt = now,
                    ConcurrencyVersion = 1L,
                }
            );
        await context.SaveChangesAsync();
        return deviceId;
    }

    private ScopedSession CreateScopedSession(
        Guid ownerId,
        TimeProvider? timeProvider = null,
        params IInterceptor[] interceptors
    )
    {
        var optionsBuilder = new DbContextOptionsBuilder<BrewBotDbContext>().UseNpgsql(
            this.fixture.Lease.RuntimeDataSource
        );
        if (interceptors is { Length: > 0 })
        {
            optionsBuilder.AddInterceptors(interceptors);
        }

        var context = new BrewBotDbContext(optionsBuilder.Options, timeProvider);
        var services = new ServiceCollection();
        services.AddBrewBotApplication();
        services.AddSingleton(timeProvider ?? TimeProvider.System);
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
        services.AddScoped<IBrewMeasurementRepository, BrewMeasurementRepository>();
        services.AddScoped<IWaterProfileReadRepository, WaterProfileReadRepository>();
        services.AddScoped<IWaterProfileWriteRepository, WaterProfileWriteRepository>();
        services.AddScoped<IWaterCalculationReadRepository, WaterCalculationReadRepository>();
        services.AddScoped<IRecipePreviewReadRepository, RecipePreviewReadRepository>();
        services.AddScoped<IRecipeWriteRepository, RecipeWriteRepository>();
        services.AddScoped<IApplicationActorContext>(_ => new TestActor(ownerId));

        var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
        var scope = provider.CreateAsyncScope();
        return new ScopedSession(provider, scope, context);
    }

    private sealed class TestActor(Guid userId) : IApplicationActorContext
    {
        public Guid UserId { get; } = userId;

        public bool CanMutateDomain => true;
    }

    private sealed class ScopedSession(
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

    private sealed class ThrowBeforeCommitInterceptor : DbTransactionInterceptor
    {
        public override ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction,
            TransactionEventData eventData,
            InterceptionResult result,
            CancellationToken cancellationToken = default
        ) => throw new InvalidOperationException("Simulated commit drop.");
    }

    private sealed class CommitBarrierInterceptor(
        TaskCompletionSource readyToCommit,
        Task releaseCommit
    ) : DbTransactionInterceptor
    {
        public override async ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction,
            TransactionEventData eventData,
            InterceptionResult result,
            CancellationToken cancellationToken = default
        )
        {
            readyToCommit.TrySetResult();
            await releaseCommit.WaitAsync(cancellationToken);
            return await base.TransactionCommittingAsync(
                transaction,
                eventData,
                result,
                cancellationToken
            );
        }
    }

    private sealed class LockAttemptObserverInterceptor(TaskCompletionSource lockIssued)
        : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            this.Observe(command.CommandText);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default
        )
        {
            this.Observe(command.CommandText);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        private void Observe(string commandText)
        {
            if (commandText.Contains("pg_advisory_xact_lock", StringComparison.OrdinalIgnoreCase))
            {
                lockIssued.TrySetResult();
            }
        }
    }
}
