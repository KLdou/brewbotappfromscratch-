using System.Data.Common;
using System.Text;
using BrewBotApp.Application.Account;
using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewPlans;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.Canonical;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Equipment;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Balances;
using BrewBotApp.Application.Inventory.Mapping;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Inventory.Packages;
using BrewBotApp.Application.Inventory.Queries;
using BrewBotApp.Application.Inventory.Receipts;
using BrewBotApp.Application.Inventory.Waste;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Application.Recipes;
using BrewBotApp.Application.WaterChemistry;
using BrewBotApp.Infrastructure;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.Postgres.IntegrationTests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Postgres.IntegrationTests.Commands;

public sealed class InventoryPackageUpdateDatabaseTests(OwnedPersistenceFixture fixture)
    : IClassFixture<OwnedPersistenceFixture>
{
    private readonly OwnedPersistenceFixture fixture = fixture;

    [Fact]
    public async Task Update_lifecycle_covers_properties_opening_milling_basis_replay_and_errors()
    {
        await AssertOwnedDatabaseIdentityAsync();

        var ownerA = Guid.NewGuid();
        var ownerB = Guid.NewGuid();
        var canonicalId = Guid.NewGuid();
        await SeedOwnerAndCanonicalAsync(ownerA, canonicalId, $"malt.{canonicalId:N}");
        await SeedOwnerOnlyAsync(ownerB);

        var packageId = await SeedPackageAsync(ownerA, canonicalId, 1000m, "g", "Sealed");
        var foreignPkg = await SeedPackageAsync(ownerB, canonicalId, 500m, "g", "Sealed");

        // 1. Update properties + promote Sealed -> Open + Whole -> Milled
        var clock1 = new DateTimeOffset(
            2026,
            12,
            6,
            10,
            15,
            30,
            123,
            TimeSpan.FromHours(3)
        ).AddTicks(4567);
        var expectedCommitted1 = TruncateToUtcMicroseconds(clock1);
        var openedDate = new DateOnly(2026, 12, 5);
        var milledDate = new DateOnly(2026, 12, 6);

        UpdateInventoryPackageResult res1;
        await using (var scope = this.CreateScopedSession(ownerA, new FixedTimeProvider(clock1)))
        {
            var result = await scope
                .ServiceProvider.GetRequiredService<IInventoryPackageCommands>()
                .UpdatePackageAsync(
                    new UpdateInventoryPackageCommand(
                        "upd-props-1",
                        packageId,
                        1L,
                        OriginalName: InventoryFieldPatch<string>.Set("  Weyermann Pilsner  "),
                        ManufacturerName: InventoryFieldPatch<string>.Set("Weyermann"),
                        CountryOfOrigin: InventoryFieldPatch<string>.Set("DE"),
                        Form: InventoryFieldPatch<string>.Set("Kernel"),
                        CropYear: InventoryFieldPatch<int?>.Set(2025),
                        ColorEbc: InventoryFieldPatch<decimal?>.Set(3.8m),
                        ExtractPercent: InventoryFieldPatch<decimal?>.Set(81.5m),
                        ExtractBasis: InventoryFieldPatch<string>.Set("drybasis"),
                        MoisturePercent: InventoryFieldPatch<decimal?>.Set(4.2m),
                        OpenedOn: InventoryFieldPatch<DateOnly?>.Set(openedDate),
                        MilledOn: InventoryFieldPatch<DateOnly?>.Set(milledDate),
                        StorageLocation: InventoryFieldPatch<string>.Set("Silo A"),
                        Notes: InventoryFieldPatch<string>.Set("Fresh bag")
                    )
                );
            Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
            res1 = result.Value!;
        }

        Assert.False(res1.WasReplayed);
        Assert.Equal(expectedCommitted1, res1.CommittedAt);
        Assert.Equal("Weyermann Pilsner", res1.Package.Package.OriginalName);
        Assert.Equal("Open", res1.Package.Package.PackageState);
        Assert.Equal(openedDate, res1.Package.Package.OpenedOn);
        Assert.Equal("Milled", res1.Package.GrainState);
        Assert.Equal(milledDate, res1.Package.MilledOn);
        Assert.Equal(2L, res1.Package.Package.ConcurrencyVersion);
        Assert.Equal(81.5m, res1.Package.ExtractPercent);
        Assert.Equal("DryBasis", res1.Package.ExtractBasis);

        // 2. Post-patch ExtractBasis Clear rejected while ExtractPercent remains set
        await using (var scope = this.CreateScopedSession(ownerA))
        {
            var bad = await scope
                .ServiceProvider.GetRequiredService<IInventoryPackageCommands>()
                .UpdatePackageAsync(
                    new UpdateInventoryPackageCommand(
                        "upd-bad-basis",
                        packageId,
                        2L,
                        ExtractBasis: InventoryFieldPatch<string>.Clear
                    )
                );
            Assert.Equal(
                new CommandError(CommandFailureKind.InvalidRequest, "ExtractBasis"),
                bad.Error
            );
        }

        // 3. Reseal to Sealed and revert GrainState to Whole -> clears OpenedOn and MilledOn, clears ManufacturerName
        UpdateInventoryPackageResult res2Value;
        await using (var scope = this.CreateScopedSession(ownerA))
        {
            var res2 = await scope
                .ServiceProvider.GetRequiredService<IInventoryPackageCommands>()
                .UpdatePackageAsync(
                    new UpdateInventoryPackageCommand(
                        "upd-revert-2",
                        packageId,
                        2L,
                        ManufacturerName: InventoryFieldPatch<string>.Clear,
                        PackageState: InventoryFieldPatch<string>.Set("Sealed"),
                        GrainState: InventoryFieldPatch<string>.Set("Whole")
                    )
                );
            Assert.True(res2.IsSuccess, $"Unexpected error: {res2.Error}");
            res2Value = res2.Value!;
            Assert.Equal("Sealed", res2Value.Package.Package.PackageState);
            Assert.Null(res2Value.Package.Package.OpenedOn);
            Assert.Equal("Whole", res2Value.Package.GrainState);
            Assert.Null(res2Value.Package.MilledOn);
            Assert.Null(res2Value.Package.ManufacturerName);
            Assert.Equal(3L, res2Value.Package.Package.ConcurrencyVersion);
            Assert.Equal(res2Value.CommittedAt, res2Value.Package.UpdatedAt);
        }

        await using (var verifyTime = this.fixture.CreateRuntimeContext())
        {
            var persisted = await verifyTime
                .InventoryItems.AsNoTracking()
                .SingleAsync(x => x.Id == packageId);
            Assert.Equal(res2Value.CommittedAt, persisted.UpdatedAt);
            Assert.Equal(res2Value.Package.UpdatedAt, persisted.UpdatedAt);
            Assert.Equal(3L, persisted.ConcurrencyVersion);
        }

        // 3b. No-op patch matching current values still increments ConcurrencyVersion and updates UpdatedAt
        var noopClock = res2Value.CommittedAt.AddMinutes(1);
        await using (var scope = this.CreateScopedSession(ownerA, new FixedTimeProvider(noopClock)))
        {
            var noop = await scope
                .ServiceProvider.GetRequiredService<IInventoryPackageCommands>()
                .UpdatePackageAsync(
                    new UpdateInventoryPackageCommand(
                        "upd-noop-3",
                        packageId,
                        3L,
                        Notes: InventoryFieldPatch<string>.Set("Fresh bag")
                    )
                );
            Assert.True(noop.IsSuccess, $"Unexpected error: {noop.Error}");
            Assert.Equal(4L, noop.Value!.Package.Package.ConcurrencyVersion);
            Assert.Equal(noopClock, noop.Value.CommittedAt);
            Assert.Equal(noopClock, noop.Value.Package.UpdatedAt);
        }

        // 4. Replay of first update returns original snapshot even after step 3 mutated the row
        await using (var scope = this.CreateScopedSession(ownerA))
        {
            var replay = await scope
                .ServiceProvider.GetRequiredService<IInventoryPackageCommands>()
                .UpdatePackageAsync(
                    new UpdateInventoryPackageCommand(
                        "upd-props-1",
                        packageId,
                        1L,
                        OriginalName: InventoryFieldPatch<string>.Set("Weyermann Pilsner"),
                        ManufacturerName: InventoryFieldPatch<string>.Set("Weyermann"),
                        CountryOfOrigin: InventoryFieldPatch<string>.Set("DE"),
                        Form: InventoryFieldPatch<string>.Set("Kernel"),
                        CropYear: InventoryFieldPatch<int?>.Set(2025),
                        ColorEbc: InventoryFieldPatch<decimal?>.Set(3.8m),
                        ExtractPercent: InventoryFieldPatch<decimal?>.Set(81.5m),
                        ExtractBasis: InventoryFieldPatch<string>.Set("DryBasis"),
                        MoisturePercent: InventoryFieldPatch<decimal?>.Set(4.2m),
                        OpenedOn: InventoryFieldPatch<DateOnly?>.Set(openedDate),
                        MilledOn: InventoryFieldPatch<DateOnly?>.Set(milledDate),
                        StorageLocation: InventoryFieldPatch<string>.Set("Silo A"),
                        Notes: InventoryFieldPatch<string>.Set("Fresh bag")
                    )
                );
            Assert.True(replay.IsSuccess);
            Assert.True(replay.Value!.WasReplayed);
            Assert.Equal(res1.OperationId, replay.Value.OperationId);
            Assert.Equal("Open", replay.Value.Package.Package.PackageState);
            Assert.Equal("Milled", replay.Value.Package.GrainState);
            Assert.Equal(2L, replay.Value.Package.Package.ConcurrencyVersion);
        }

        // 5. Foreign, stale, and idempotency hash mismatch checks
        await using (var scope = this.CreateScopedSession(ownerA))
        {
            var cmds = scope.ServiceProvider.GetRequiredService<IInventoryPackageCommands>();
            Assert.Equal(
                new CommandError(CommandFailureKind.NotFound, "PackageId"),
                (
                    await cmds.UpdatePackageAsync(
                        new UpdateInventoryPackageCommand(
                            "upd-foreign",
                            foreignPkg,
                            1L,
                            Notes: InventoryFieldPatch<string>.Set("x")
                        )
                    )
                ).Error
            );
        }

        await using (var scope = this.CreateScopedSession(ownerA))
        {
            var cmds = scope.ServiceProvider.GetRequiredService<IInventoryPackageCommands>();
            Assert.Equal(
                new CommandError(CommandFailureKind.Conflict, "ExpectedConcurrencyVersion"),
                (
                    await cmds.UpdatePackageAsync(
                        new UpdateInventoryPackageCommand(
                            "upd-stale",
                            packageId,
                            1L,
                            Notes: InventoryFieldPatch<string>.Set("x")
                        )
                    )
                ).Error
            );
        }

        await using (var scope = this.CreateScopedSession(ownerA))
        {
            Assert.Equal(
                new CommandError(CommandFailureKind.Conflict, "PackageId"),
                (
                    await scope
                        .ServiceProvider.GetRequiredService<IInventoryPackageCommands>()
                        .ArchivePackageAsync(
                            new ArchiveInventoryPackageCommand("arch-precheck", packageId, 4L)
                        )
                ).Error
            );
        }

        await using (var scope = this.CreateScopedSession(ownerA))
        {
            var cmds = scope.ServiceProvider.GetRequiredService<IInventoryPackageCommands>();
            Assert.Equal(
                new CommandError(CommandFailureKind.Conflict, "IdempotencyKey"),
                (
                    await cmds.UpdatePackageAsync(
                        new UpdateInventoryPackageCommand(
                            "upd-props-1",
                            packageId,
                            1L,
                            Notes: InventoryFieldPatch<string>.Set("Different")
                        )
                    )
                ).Error
            );
        }
    }

    [Fact]
    public async Task Archive_requires_zero_balance_and_no_active_reservation_and_replays_after_archive()
    {
        var ownerId = Guid.NewGuid();
        var canonicalId = Guid.NewGuid();
        var seed = await SeedOwnerAndCanonicalAsync(ownerId, canonicalId, $"hops.{canonicalId:N}");
        var packageId = await SeedPackageAsync(ownerId, canonicalId, 50m, "g", "Open");
        var reservationId = await SeedReservationAsync(
            seed,
            Guid.NewGuid(),
            canonicalId,
            packageId,
            50m,
            "g",
            "Active"
        );

        // 1. Non-zero CurrentAmount rejected
        await using (var scope = this.CreateScopedSession(ownerId))
        {
            var err = await scope
                .ServiceProvider.GetRequiredService<IInventoryPackageCommands>()
                .ArchivePackageAsync(new ArchiveInventoryPackageCommand("arch-1", packageId, 1L));
            Assert.Equal(new CommandError(CommandFailureKind.Conflict, "PackageId"), err.Error);
        }

        // 2. Zero balance via balance correction, but Active reservation still blocks archiving
        await using (var scope = this.CreateScopedSession(ownerId))
        {
            var bal = await scope
                .ServiceProvider.GetRequiredService<IInventoryBalanceCommands>()
                .CorrectPackageBalanceAsync(
                    new CorrectInventoryPackageBalanceCommand("zero-it", packageId, 0m, "g", 1L)
                );
            Assert.True(bal.IsSuccess);

            var err = await scope
                .ServiceProvider.GetRequiredService<IInventoryPackageCommands>()
                .ArchivePackageAsync(new ArchiveInventoryPackageCommand("arch-2", packageId, 2L));
            Assert.Equal(new CommandError(CommandFailureKind.Conflict, "PackageId"), err.Error);
        }

        // 3. Release reservation -> archiving succeeds and persists audit/operation
        await using (var mutateCtx = this.fixture.CreateRuntimeContext())
        {
            var res = await mutateCtx
                .Set<InventoryReservationRow>()
                .SingleAsync(r => r.Id == reservationId);
            res.Status = "Released";
            res.ReservedAmount = 0m;
            await mutateCtx.SaveChangesAsync();
        }

        ArchiveInventoryPackageResult archived;
        await using (var scope = this.CreateScopedSession(ownerId))
        {
            var res = await scope
                .ServiceProvider.GetRequiredService<IInventoryPackageCommands>()
                .ArchivePackageAsync(
                    new ArchiveInventoryPackageCommand(
                        "arch-ok",
                        packageId,
                        2L,
                        "  Finished batch  "
                    )
                );
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            archived = res.Value!;
        }

        Assert.False(archived.WasReplayed);
        Assert.Equal(3L, archived.PackageConcurrencyVersion);

        // 4. Subsequent update rejected as Conflict(PackageId), while archive replay succeeds
        await using (var scope = this.CreateScopedSession(ownerId))
        {
            var cmds = scope.ServiceProvider.GetRequiredService<IInventoryPackageCommands>();
            var updateArchived = await cmds.UpdatePackageAsync(
                new UpdateInventoryPackageCommand(
                    "upd-archived",
                    packageId,
                    3L,
                    Notes: InventoryFieldPatch<string>.Set("Late edit")
                )
            );
            Assert.Equal(
                new CommandError(CommandFailureKind.Conflict, "PackageId"),
                updateArchived.Error
            );
        }

        await using (var scope = this.CreateScopedSession(ownerId))
        {
            var cmds = scope.ServiceProvider.GetRequiredService<IInventoryPackageCommands>();
            var replay = await cmds.ArchivePackageAsync(
                new ArchiveInventoryPackageCommand("arch-ok", packageId, 2L, "Finished batch")
            );
            Assert.True(replay.IsSuccess);
            Assert.True(replay.Value!.WasReplayed);
            Assert.Equal(archived.OperationId, replay.Value.OperationId);
            Assert.Equal(archived.ArchivedAt, replay.Value.ArchivedAt);
        }
    }

    [Fact]
    public async Task Rollback_on_commit_failure_and_concurrent_same_key_serialize_cleanly()
    {
        var ownerId = Guid.NewGuid();
        var canonicalId = Guid.NewGuid();
        await SeedOwnerAndCanonicalAsync(ownerId, canonicalId, $"yeast.{canonicalId:N}");
        var pkg = await SeedPackageAsync(ownerId, canonicalId, 100m, "g", "Sealed");

        // Pre-cancelled token executes zero SQL
        var counter = new WriteCountingInterceptor();
        await using (var scope = this.CreateScopedSession(ownerId, interceptors: [counter]))
        {
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                scope
                    .ServiceProvider.GetRequiredService<IInventoryPackageCommands>()
                    .UpdatePackageAsync(
                        new UpdateInventoryPackageCommand(
                            "cancel-upd",
                            pkg,
                            1L,
                            Notes: InventoryFieldPatch<string>.Set("x")
                        ),
                        cts.Token
                    )
            );
            Assert.Equal(0, counter.TotalCommandsObserved);
        }

        // Pre-commit failure rolls back atomically; retry succeeds
        await using (
            var failScope = this.CreateScopedSession(
                ownerId,
                interceptor: new ThrowBeforeCommitInterceptor()
            )
        )
        {
            await Assert.ThrowsAsync<CommitOutcomeUnknownException>(() =>
                failScope
                    .ServiceProvider.GetRequiredService<IInventoryPackageCommands>()
                    .UpdatePackageAsync(
                        new UpdateInventoryPackageCommand(
                            "retry-upd",
                            pkg,
                            1L,
                            Notes: InventoryFieldPatch<string>.Set("Retried")
                        )
                    )
            );
        }

        await using (var retryScope = this.CreateScopedSession(ownerId))
        {
            var res = await retryScope
                .ServiceProvider.GetRequiredService<IInventoryPackageCommands>()
                .UpdatePackageAsync(
                    new UpdateInventoryPackageCommand(
                        "retry-upd",
                        pkg,
                        1L,
                        Notes: InventoryFieldPatch<string>.Set("Retried")
                    )
                );
            Assert.True(res.IsSuccess);
            Assert.False(res.Value!.WasReplayed);
            Assert.Equal(2L, res.Value.Package.Package.ConcurrencyVersion);
        }

        // Concurrent same-key calls serialize and replay
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var raceCts = new CancellationTokenSource(TimeSpan.FromSeconds(30));

        var first = Task.Run(
            async () =>
            {
                await using var scope = this.CreateScopedSession(
                    ownerId,
                    interceptor: new CommitBarrierInterceptor(ready, release.Task)
                );
                return await scope
                    .ServiceProvider.GetRequiredService<IInventoryPackageCommands>()
                    .UpdatePackageAsync(
                        new UpdateInventoryPackageCommand(
                            "race-upd",
                            pkg,
                            2L,
                            StorageLocation: InventoryFieldPatch<string>.Set("Cooler")
                        ),
                        raceCts.Token
                    );
            },
            raceCts.Token
        );

        await ready.Task.WaitAsync(raceCts.Token);

        var second = Task.Run(
            async () =>
            {
                await using var scope = this.CreateScopedSession(
                    ownerId,
                    interceptor: new LockAttemptObserverInterceptor(waiting)
                );
                return await scope
                    .ServiceProvider.GetRequiredService<IInventoryPackageCommands>()
                    .UpdatePackageAsync(
                        new UpdateInventoryPackageCommand(
                            "race-upd",
                            pkg,
                            2L,
                            StorageLocation: InventoryFieldPatch<string>.Set("Cooler")
                        ),
                        raceCts.Token
                    );
            },
            raceCts.Token
        );

        await waiting.Task.WaitAsync(raceCts.Token);
        release.TrySetResult();
        var results = await Task.WhenAll(first, second);
        Assert.True(results[0].IsSuccess);
        Assert.True(results[1].IsSuccess);
        Assert.False(results[0].Value!.WasReplayed);
        Assert.True(results[1].Value!.WasReplayed);
        Assert.Equal(results[0].Value!.OperationId, results[1].Value!.OperationId);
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

    private async Task SeedOwnerOnlyAsync(Guid ownerId)
    {
        var now = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        await using var context = this.fixture.CreateRuntimeContext();
        context.AppUsers.Add(
            new AppUserRow
            {
                Id = ownerId,
                DisplayName = $"User {ownerId:N}",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            }
        );
        await context.SaveChangesAsync();
    }

    private async Task<(
        Guid OwnerId,
        Guid RecipeVersionId,
        Guid OperationId
    )> SeedOwnerAndCanonicalAsync(Guid ownerId, Guid canonicalId, string canonicalKey)
    {
        var now = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var operationId = Guid.NewGuid();
        var recipeId = Guid.NewGuid();
        var recipeVersionId = Guid.NewGuid();

        await using var context = this.fixture.CreateRuntimeContext();
        context.AppUsers.Add(
            new AppUserRow
            {
                Id = ownerId,
                DisplayName = $"User {ownerId:N}",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            }
        );
        context.CanonicalIngredients.Add(
            new CanonicalIngredientRow
            {
                Id = canonicalId,
                CanonicalKey = canonicalKey,
                Kind = "Malt",
                Name = $"Canonical {canonicalId:N}",
                Aliases = [],
                IsActive = true,
                DefaultStockMode = "Tracked",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            }
        );
        context
            .Set<DomainOperationRow>()
            .Add(
                new DomainOperationRow
                {
                    Id = operationId,
                    UserId = ownerId,
                    Kind = "SeedPlanInfra",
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
                    Name = "Seed Recipe",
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
                    NameSnapshot = "Seed Recipe v1",
                    TargetVolumeMl = 20_000m,
                    TargetVolumeBasis = "IntoFermenter",
                    TargetOgBrix = 12m,
                    SourceKind = "Manual",
                    ProposalOperationId = operationId,
                    AcceptedAt = now,
                    CreatedAt = now,
                }
            );
        await context.SaveChangesAsync();
        return (ownerId, recipeVersionId, operationId);
    }

    private async Task<Guid> SeedPackageAsync(
        Guid ownerId,
        Guid? canonicalId,
        decimal amount,
        string unit,
        string packageState
    )
    {
        var now = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var packageId = Guid.NewGuid();
        await using var context = this.fixture.CreateRuntimeContext();
        context.InventoryItems.Add(
            new InventoryItemRow
            {
                Id = packageId,
                UserId = ownerId,
                CanonicalIngredientId = canonicalId,
                OriginalName = $"Package {packageId:N}",
                InitialAmount = amount,
                InitialUnit = unit,
                CurrentAmount = amount,
                IngredientKind = "Malt",
                PackageState = packageState,
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            }
        );
        await context.SaveChangesAsync();
        return packageId;
    }

    private async Task<Guid> SeedReservationAsync(
        (Guid OwnerId, Guid RecipeVersionId, Guid OperationId) seed,
        Guid brewPlanId,
        Guid? canonicalId,
        Guid? inventoryItemId,
        decimal reservedAmount,
        string unit,
        string status
    )
    {
        var now = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var revisionId = Guid.NewGuid();
        var planIngredientId = Guid.NewGuid();
        var reservationId = Guid.NewGuid();

        await using var context = this.fixture.CreateRuntimeContext();
        await using var tx = await context.Database.BeginTransactionAsync();
        var plan = new BrewPlanRow
        {
            Id = brewPlanId,
            UserId = seed.OwnerId,
            SourceRecipeVersionId = seed.RecipeVersionId,
            SourceRecipeName = "Seed Recipe",
            Name = $"Plan {brewPlanId:N}",
            Status = "Planned",
            ScheduledOn = new DateOnly(2026, 12, 15),
            ScheduleTimeZone = "UTC",
            SchedulePrecision = "Date",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1L,
        };
        context.BrewPlans.Add(plan);
        await context.SaveChangesAsync();

        context
            .Set<BrewPlanRevisionRow>()
            .Add(
                new BrewPlanRevisionRow
                {
                    Id = revisionId,
                    UserId = seed.OwnerId,
                    BrewPlanId = brewPlanId,
                    SourceRecipeVersionId = seed.RecipeVersionId,
                    RevisionNumber = 1,
                    NameSnapshot = $"Plan {brewPlanId:N} v1",
                    TargetVolumeMl = 20_000m,
                    TargetVolumeBasis = "IntoFermenter",
                    TargetOgBrix = 12m,
                    OperationId = seed.OperationId,
                    CreatedAt = now,
                }
            );
        await context.SaveChangesAsync();

        plan.CurrentRevisionId = revisionId;
        context
            .Set<BrewPlanIngredientRow>()
            .Add(
                new BrewPlanIngredientRow
                {
                    Id = planIngredientId,
                    UserId = seed.OwnerId,
                    BrewPlanId = brewPlanId,
                    SourceRecipeVersionId = seed.RecipeVersionId,
                    CanonicalIngredientId = canonicalId,
                    OriginalName = "Seeded Malt",
                    Amount = reservedAmount,
                    Unit = unit,
                    IngredientKind = "Malt",
                    PropertyBasis = "Recipe",
                    StockMode = "Tracked",
                    Position = 0,
                    Stage = "Mash",
                    CreatedAt = now,
                    PlanRevisionId = revisionId,
                }
            );
        context
            .Set<InventoryReservationRow>()
            .Add(
                new InventoryReservationRow
                {
                    Id = reservationId,
                    UserId = seed.OwnerId,
                    BrewPlanId = brewPlanId,
                    PlanIngredientId = planIngredientId,
                    CanonicalIngredientId = canonicalId,
                    InventoryItemId = inventoryItemId,
                    RequiredAmount = reservedAmount,
                    RequiredUnit = unit,
                    FulfilledAmount = 0m,
                    ReservedAmount = reservedAmount,
                    Status = status,
                    CreatedAt = now,
                    UpdatedAt = now,
                    ConcurrencyVersion = 1L,
                    PlanRevisionId = revisionId,
                }
            );
        await context.SaveChangesAsync();
        await tx.CommitAsync();
        return reservationId;
    }

    private static DateTimeOffset TruncateToUtcMicroseconds(DateTimeOffset value)
    {
        var utc = value.ToUniversalTime();
        var truncatedTicks = utc.UtcTicks - (utc.UtcTicks % 10L);
        return new DateTimeOffset(truncatedTicks, TimeSpan.Zero);
    }

    private ScopedSession CreateScopedSession(
        Guid ownerId,
        TimeProvider? timeProvider = null,
        IInterceptor? interceptor = null,
        IInterceptor[]? interceptors = null
    )
    {
        var optionsBuilder = new DbContextOptionsBuilder<BrewBotDbContext>().UseNpgsql(
            this.fixture.Lease.RuntimeDataSource
        );
        if (interceptor is not null)
        {
            optionsBuilder.AddInterceptors(interceptor);
        }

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

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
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
            Observe(command.CommandText);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default
        )
        {
            Observe(command.CommandText);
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

    private sealed class WriteCountingInterceptor : DbCommandInterceptor
    {
        public int TotalCommandsObserved { get; private set; }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            this.TotalCommandsObserved++;
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default
        )
        {
            this.TotalCommandsObserved++;
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
