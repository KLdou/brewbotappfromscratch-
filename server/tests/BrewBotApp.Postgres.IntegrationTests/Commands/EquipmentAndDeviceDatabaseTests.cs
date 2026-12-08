using BrewBotApp.Application.Account;
using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewPlans;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.Canonical;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Equipment;
using BrewBotApp.Application.Equipment.Commands;
using BrewBotApp.Application.Equipment.Models.Commands;
using BrewBotApp.Application.Equipment.Models.Queries;
using BrewBotApp.Application.Equipment.Models.Results;
using BrewBotApp.Application.Equipment.Queries;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Application.Recipes;
using BrewBotApp.Infrastructure;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.Postgres.IntegrationTests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Postgres.IntegrationTests.Commands;

public sealed class EquipmentAndDeviceDatabaseTests(OwnedPersistenceFixture fixture)
    : IClassFixture<OwnedPersistenceFixture>
{
    private readonly OwnedPersistenceFixture fixture = fixture;

    [Fact]
    public async Task Equipment_commands_occupancy_and_matching_lifecycle_on_postgresql()
    {
        await this.AssertOwnedDatabaseIdentityAsync();

        var ownerA = Guid.NewGuid();
        var ownerB = Guid.NewGuid();
        await this.SeedOwnerAsync(ownerA);
        await this.SeedOwnerAsync(ownerB);

        // 1. Create kettle with power levels
        CreateEquipmentResult created;
        await using (var scope = this.CreateScopedSession(ownerA))
        {
            var res = await scope
                .ServiceProvider.GetRequiredService<IEquipmentCommands>()
                .CreateEquipmentAsync(
                    new CreateEquipmentCommand(
                        "eq-pg-create",
                        "Kettle",
                        "PG Kettle 35",
                        "Serviceable",
                        CapacityMl: 40000m,
                        WorkingMinMl: 10000m,
                        WorkingRecommendedMl: 25000m,
                        WorkingMaxMl: 35000m,
                        BoilOffMlPerHour: 2500m,
                        PowerWatts: [1000, 1800]
                    )
                );
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            created = res.Value!;
            Assert.Equal(2, created.Equipment.Powers.Count);
        }

        var equipmentId = created.Equipment.Equipment.EquipmentId;

        // 2. Set powers (archive 1800, keep 1000, add 2500) in its own scope
        SetEquipmentPowersResult p1;
        await using (var scope = this.CreateScopedSession(ownerA))
        {
            var res = await scope
                .ServiceProvider.GetRequiredService<IEquipmentCommands>()
                .SetEquipmentPowersAsync(
                    new SetEquipmentPowersCommand("eq-pg-pwr-1", equipmentId, 1L, [1000, 2500])
                );
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            p1 = res.Value!;
            Assert.Equal(new[] { 1000, 2500 }, p1.Powers.Select(x => x.Watts).ToArray());
        }

        // 3. Reactivate 1800 in its own scope and verify ConcurrencyVersion == 3L + replay
        SetEquipmentPowersResult p2;
        await using (var scope = this.CreateScopedSession(ownerA))
        {
            var res = await scope
                .ServiceProvider.GetRequiredService<IEquipmentCommands>()
                .SetEquipmentPowersAsync(
                    new SetEquipmentPowersCommand(
                        "eq-pg-pwr-2",
                        equipmentId,
                        p1.EquipmentConcurrencyVersion,
                        [1000, 1800, 2500]
                    )
                );
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            p2 = res.Value!;
            Assert.Equal(new[] { 1000, 1800, 2500 }, p2.Powers.Select(x => x.Watts).ToArray());
            Assert.Equal(3L, p2.Powers.Single(x => x.Watts == 1800).ConcurrencyVersion);
        }

        await using (var scope = this.CreateScopedSession(ownerA))
        {
            var replay = await scope
                .ServiceProvider.GetRequiredService<IEquipmentCommands>()
                .SetEquipmentPowersAsync(
                    new SetEquipmentPowersCommand(
                        "eq-pg-pwr-2",
                        equipmentId,
                        p1.EquipmentConcurrencyVersion,
                        [1000, 1800, 2500]
                    )
                );
            Assert.True(replay.IsSuccess);
            Assert.True(replay.Value!.WasReplayed);
            Assert.Equal(3L, replay.Value.Powers.Single(x => x.Watts == 1800).ConcurrencyVersion);
        }

        // 4. Update equipment status & note in its own scope
        UpdateEquipmentResult updated;
        await using (var scope = this.CreateScopedSession(ownerA))
        {
            var res = await scope
                .ServiceProvider.GetRequiredService<IEquipmentCommands>()
                .UpdateEquipmentAsync(
                    new UpdateEquipmentCommand(
                        "eq-pg-upd-1",
                        equipmentId,
                        p2.EquipmentConcurrencyVersion,
                        StatusNote: EquipmentFieldPatch<string>.Set("Checked elements"),
                        BoilOffMlPerHour: EquipmentFieldPatch<decimal?>.Set(0m)
                    )
                );
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            updated = res.Value!;
            Assert.Equal(0m, updated.Equipment.BoilOffMlPerHour);
        }

        // 5. Seed open BrewEquipmentUseRow and verify occupancy + matching + archive
        await this.SeedOpenUseAsync(ownerA, equipmentId, "Kettle");

        await using (var scope = this.CreateScopedSession(ownerA))
        {
            var occ = await scope
                .ServiceProvider.GetRequiredService<IEquipmentOccupancyQueries>()
                .ListOccupancyAsync(new EquipmentOccupancyQuery());
            Assert.True(occ.IsSuccess);
            Assert.Single(occ.Value!.Items);

            var match = await scope
                .ServiceProvider.GetRequiredService<IEquipmentMatchingQueries>()
                .MatchEquipmentAsync(
                    new EquipmentMatchQuery(
                        Kind: "Kettle",
                        PreBoilMl: 24000m,
                        MinimumPowerWatts: 2000
                    )
                );
            Assert.True(match.IsSuccess);
            var candidate = Assert.Single(match.Value!.Candidates);
            Assert.Equal(EquipmentMatchSuitability.SuitableWithWarnings, candidate.Suitability);
        }

        await using (var scope = this.CreateScopedSession(ownerA))
        {
            var archived = await scope
                .ServiceProvider.GetRequiredService<IEquipmentCommands>()
                .ArchiveEquipmentAsync(
                    new ArchiveEquipmentCommand(
                        "eq-pg-arch",
                        equipmentId,
                        updated.Equipment.ConcurrencyVersion,
                        "Done"
                    )
                );
            Assert.True(archived.IsSuccess, $"Unexpected error: {archived.Error}");
            Assert.Single(archived.Value!.ActiveOccupancies);
        }

        // 6. Owner B isolation
        await using (var scopeB = this.CreateScopedSession(ownerB))
        {
            var foreignUpdate = await scopeB
                .ServiceProvider.GetRequiredService<IEquipmentCommands>()
                .UpdateEquipmentAsync(
                    new UpdateEquipmentCommand(
                        "eq-pg-foreign",
                        equipmentId,
                        updated.Equipment.ConcurrencyVersion + 1L,
                        Name: EquipmentFieldPatch<string>.Set("Hijacked")
                    )
                );
            Assert.Equal(
                new CommandError(CommandFailureKind.NotFound, "EquipmentId"),
                foreignUpdate.Error
            );
        }
    }

    private async Task AssertOwnedDatabaseIdentityAsync()
    {
        await using var conn = await this.fixture.Lease.RuntimeDataSource.OpenConnectionAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT current_database(), current_user";
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(this.fixture.Lease.DatabaseName, reader.GetString(0));
        Assert.Equal(this.fixture.Lease.RoleName, reader.GetString(1));
    }

    private async Task SeedOwnerAsync(Guid ownerId)
    {
        var now = DateTimeOffset.UtcNow;
        await using var context = this.fixture.CreateRuntimeContext();
        context.AppUsers.Add(
            new AppUserRow
            {
                Id = ownerId,
                DisplayName = "Brewer",
                IsAdmin = false,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            }
        );
        await context.SaveChangesAsync();
    }

    private async Task SeedOpenUseAsync(Guid ownerId, Guid equipmentId, string role)
    {
        var now = DateTimeOffset.UtcNow;
        var operationId = Guid.NewGuid();
        var recipeId = Guid.NewGuid();
        var recipeVersionId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        var planRevisionId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();

        await using var context = this.fixture.CreateRuntimeContext();
        await using var tx = await context.Database.BeginTransactionAsync();

        context
            .Set<DomainOperationRow>()
            .Add(
                new DomainOperationRow
                {
                    Id = operationId,
                    UserId = ownerId,
                    Kind = "SeedEquipmentUse",
                    IdempotencyKey = $"seed-{operationId:N}",
                    RequestHash = new string('a', 64),
                    Status = "Committed",
                    CommittedAt = now,
                    CreatedAt = now,
                    UpdatedAt = now,
                    ConcurrencyVersion = 1L,
                }
            );
        context
            .Set<RecipeRow>()
            .Add(
                new RecipeRow
                {
                    Id = recipeId,
                    UserId = ownerId,
                    Name = "Test Recipe",
                    State = "Proposed",
                    Visibility = "Private",
                    CreatedAt = now,
                    UpdatedAt = now,
                    ConcurrencyVersion = 1L,
                }
            );
        context
            .Set<RecipeVersionRow>()
            .Add(
                new RecipeVersionRow
                {
                    Id = recipeVersionId,
                    UserId = ownerId,
                    RecipeId = recipeId,
                    RevisionNumber = 1,
                    NameSnapshot = "Test Recipe v1",
                    SourceKind = "Manual",
                    ProposalOperationId = operationId,
                    AcceptedAt = now,
                    CreatedAt = now,
                }
            );
        var plan = new BrewPlanRow
        {
            Id = planId,
            UserId = ownerId,
            SourceRecipeVersionId = recipeVersionId,
            SourceRecipeName = "Test Recipe",
            Name = "Test Plan",
            Status = "Started",
            SchedulePrecision = "Unscheduled",
            CurrentRevisionId = planRevisionId,
            FrozenRevisionId = planRevisionId,
            FrozenAt = now,
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1L,
        };
        context.BrewPlans.Add(plan);
        context
            .Set<BrewPlanRevisionRow>()
            .Add(
                new BrewPlanRevisionRow
                {
                    Id = planRevisionId,
                    UserId = ownerId,
                    BrewPlanId = planId,
                    SourceRecipeVersionId = recipeVersionId,
                    RevisionNumber = 1,
                    NameSnapshot = "Test Plan v1",
                    OperationId = operationId,
                    CreatedAt = now,
                }
            );
        context
            .Set<BrewSessionRow>()
            .Add(
                new BrewSessionRow
                {
                    Id = sessionId,
                    UserId = ownerId,
                    BrewPlanId = planId,
                    PlanRevisionId = planRevisionId,
                    Name = "Test Session",
                    Status = "Brewing",
                    StartedAt = now,
                    CreatedAt = now,
                    UpdatedAt = now,
                    ConcurrencyVersion = 1L,
                }
            );
        context
            .Set<BrewEquipmentUseRow>()
            .Add(
                new BrewEquipmentUseRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    BrewSessionId = sessionId,
                    BrewPlanId = planId,
                    PlanRevisionId = planRevisionId,
                    EquipmentId = equipmentId,
                    Role = role,
                    NameSnapshot = role,
                    StartedAt = now,
                    CreatedAt = now,
                    UpdatedAt = now,
                    ConcurrencyVersion = 1L,
                }
            );
        await context.SaveChangesAsync();
        await tx.CommitAsync();
    }

    private ScopedSession CreateScopedSession(Guid ownerId, TimeProvider? timeProvider = null)
    {
        var context = new BrewBotDbContext(
            new DbContextOptionsBuilder<BrewBotDbContext>()
                .UseNpgsql(this.fixture.Lease.RuntimeDataSource)
                .Options,
            timeProvider
        );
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
        services.AddScoped<IBrewPlanRepository, BrewPlanRepository>();
        services.AddScoped<IBrewPlanResourcesRepository, BrewPlanResourcesRepository>();
        services.AddScoped<IBrewSessionRepository, BrewSessionRepository>();
        services.AddScoped<IBrewMeasurementRepository, BrewMeasurementRepository>();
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
}
