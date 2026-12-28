using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using BrewBotApp.Application.BrewPlans.Models.Commands;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Persistence;
using BrewBotApp.BrewingCalculations.Volumes;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewPlanLifecycleWriteReplayTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid otherOwnerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2");
    private static readonly Guid sourceRecipeVersionId = Guid.Parse(
        "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb1"
    );
    private static readonly Guid styleId = Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc1");
    private static readonly Guid maltCanonicalId = Guid.Parse(
        "eeeeeeee-eeee-eeee-eeee-eeeeeeeeeee1"
    );
    private static readonly Guid hopCanonicalId = Guid.Parse(
        "eeeeeeee-eeee-eeee-eeee-eeeeeeeeeee2"
    );
    private static readonly Guid yeastCanonicalId = Guid.Parse(
        "eeeeeeee-eeee-eeee-eeee-eeeeeeeeeee3"
    );
    private static readonly Guid kettleId = Guid.Parse("ffffffff-ffff-ffff-ffff-fffffffffff1");
    private static readonly Guid waterProfileId = Guid.Parse(
        "99999999-9999-9999-9999-999999999991"
    );
    private static readonly Guid planId = Guid.Parse("77777777-7777-7777-7777-777777777771");
    private static readonly Guid otherPlanId = Guid.Parse("77777777-7777-7777-7777-777777777799");
    private static readonly Guid revision1Id = Guid.Parse("77777777-7777-7777-7777-777777777772");
    private static readonly Guid sessionId = Guid.Parse("88888888-8888-8888-8888-888888888881");
    private static readonly DateTimeOffset fixedNow = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);
    private static readonly string validHash = new('a', 64);
    private static readonly string otherHash = new('b', 64);

    [Fact]
    public async Task Boundary_guards_reject_null_dependencies_cancelled_empty_owner_and_null_commands()
    {
        var uow = new CapturingUnitOfWork();
        var db = CreateDummyDbContext(fixedNow);
        var calc = new BrewVolumeAndEquipmentCalculator();
        var time = new FixedTimeProvider(fixedNow);

        Assert.Throws<ArgumentNullException>(() =>
            new BrewPlanLifecycleWriteRepository(null!, db, calc, time)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new BrewPlanLifecycleWriteRepository(uow, null!, calc, time)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new BrewPlanLifecycleWriteRepository(uow, db, null!, time)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new BrewPlanLifecycleWriteRepository(uow, db, calc, null!)
        );

        var repo = new BrewPlanLifecycleWriteRepository(uow, db, calc, time);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var schedule = new PreparedScheduleBrewPlan(
            "k1",
            validHash,
            planId,
            1L,
            "Date",
            new DateOnly(2026, 12, 20),
            null,
            null
        );
        var confirm = new PreparedConfirmBrewPlan("k2", validHash, planId, 1L);
        var cancel = new PreparedCancelBrewPlan("k3", validHash, planId, 1L, null);
        var retry = new PreparedRetryBrewPlan("k4", validHash, planId, null, null, false);
        var archive = new PreparedArchiveBrewPlan("k5", validHash, planId, 1L);

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.SchedulePlanAsync(ownerId, schedule, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.ConfirmPlanAsync(ownerId, confirm, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.CancelPlanAsync(ownerId, cancel, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.RetryPlanAsync(ownerId, retry, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.ArchivePlanAsync(ownerId, archive, cts.Token)
        );

        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.SchedulePlanAsync(Guid.Empty, schedule)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.ConfirmPlanAsync(Guid.Empty, confirm)
        );
        await Assert.ThrowsAsync<ArgumentException>(() => repo.CancelPlanAsync(Guid.Empty, cancel));
        await Assert.ThrowsAsync<ArgumentException>(() => repo.RetryPlanAsync(Guid.Empty, retry));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.ArchivePlanAsync(Guid.Empty, archive)
        );

        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repo.SchedulePlanAsync(ownerId, null!)
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repo.ConfirmPlanAsync(ownerId, null!)
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() => repo.CancelPlanAsync(ownerId, null!));
        await Assert.ThrowsAsync<ArgumentNullException>(() => repo.RetryPlanAsync(ownerId, null!));
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repo.ArchivePlanAsync(ownerId, null!)
        );
    }

    [Fact]
    public async Task SchedulePlanAsync_resolves_user_timezone_derives_local_date_reschedules_overdue_and_clears()
    {
        var uow = new CapturingUnitOfWork();
        var plan = SeedBasicPlan(uow, "Planned");
        plan.ScheduledOn = new DateOnly(2026, 10, 1); // Overdue
        plan.SchedulePrecision = "Date";
        plan.ScheduleTimeZone = "UTC";
        uow.RegisterTable([new UserSettingsRow { UserId = ownerId, TimeZone = "Europe/Minsk" }]);

        var repo = new BrewPlanLifecycleWriteRepository(
            uow,
            CreateDummyDbContext(fixedNow),
            new BrewVolumeAndEquipmentCalculator(),
            new FixedTimeProvider(fixedNow)
        );

        // 2026-12-15 22:30Z -> 2026-12-16 01:30 in Europe/Minsk (+3)
        var instantUtc = new DateTimeOffset(2026, 12, 15, 22, 30, 0, TimeSpan.Zero);
        var resInstant = await repo.SchedulePlanAsync(
            ownerId,
            new PreparedScheduleBrewPlan(
                "k-inst",
                validHash,
                planId,
                1L,
                "Instant",
                null,
                instantUtc,
                null
            )
        );
        Assert.True(resInstant.IsSuccess, $"Unexpected error: {resInstant.Error}");
        Assert.Equal("Planned", resInstant.Value!.PlanDetails.Metadata.Status);
        Assert.Equal(2L, resInstant.Value.PlanDetails.Metadata.ConcurrencyVersion);
        Assert.Equal("Instant", resInstant.Value.PlanDetails.Metadata.Schedule.SchedulePrecision);
        Assert.Equal(
            "Europe/Minsk",
            resInstant.Value.PlanDetails.Metadata.Schedule.ScheduleTimeZone
        );
        Assert.Equal(
            new DateOnly(2026, 12, 16),
            resInstant.Value.PlanDetails.Metadata.Schedule.ScheduledOn
        );
        Assert.Equal(instantUtc, resInstant.Value.PlanDetails.Metadata.Schedule.ScheduledAt);

        // Unscheduled clears all schedule fields
        var resClear = await repo.SchedulePlanAsync(
            ownerId,
            new PreparedScheduleBrewPlan(
                "k-clear",
                otherHash,
                planId,
                2L,
                "Unscheduled",
                null,
                null,
                null
            )
        );
        Assert.True(resClear.IsSuccess);
        Assert.Equal(
            "Unscheduled",
            resClear.Value!.PlanDetails.Metadata.Schedule.SchedulePrecision
        );
        Assert.Null(resClear.Value.PlanDetails.Metadata.Schedule.ScheduledOn);
        Assert.Null(resClear.Value.PlanDetails.Metadata.Schedule.ScheduledAt);
        Assert.Null(resClear.Value.PlanDetails.Metadata.Schedule.ScheduleTimeZone);
        Assert.Equal(3L, resClear.Value.PlanDetails.Metadata.ConcurrencyVersion);
    }

    [Fact]
    public async Task ConfirmPlanAsync_follows_unified_50g_and_20g_pool_rule_sequentially_for_two_40g_lines()
    {
        var now = fixedNow;
        var firstLineId = Guid.NewGuid();
        var secondLineId = Guid.NewGuid();
        var pkgA = Guid.NewGuid();
        var pkgB = Guid.NewGuid();
        var archivedPkgC = Guid.NewGuid();
        var remappedPkgD = Guid.NewGuid();
        var zeroNonArchivedPkg = Guid.NewGuid();
        var otherCanonicalId = Guid.NewGuid();
        var otherPlanId = Guid.NewGuid();

        foreach (
            var (unboundAmount, zeroPkgPinned, expCov1, expShort1, expCov2, expShort2) in new[]
            {
                (0m, 0m, 40m, 0m, 10m, 30m),
                (30m, 0m, 20m, 20m, 0m, 40m),
                (0m, 10m, 40m, 0m, 0m, 40m),
            }
        )
        {
            var uow = new CapturingUnitOfWork();
            SeedBasicPlan(uow, "Draft");
            uow.RegisterTable([
                new CanonicalIngredientRow
                {
                    Id = hopCanonicalId,
                    Kind = "Hop",
                    Name = "Cascade",
                    IsActive = true,
                },
            ]);
            uow.RegisterTable([
                new BrewPlanIngredientRow
                {
                    Id = firstLineId,
                    UserId = ownerId,
                    BrewPlanId = planId,
                    PlanRevisionId = revision1Id,
                    SourceRecipeVersionId = sourceRecipeVersionId,
                    CanonicalIngredientId = hopCanonicalId,
                    IngredientKind = "Hop",
                    OriginalName = "Cascade 1",
                    Amount = 40m,
                    Unit = "g",
                    Position = 0,
                    Stage = "Boil",
                    PropertyBasis = "Unknown",
                    StockMode = "Tracked",
                    CreatedAt = now,
                },
                new BrewPlanIngredientRow
                {
                    Id = secondLineId,
                    UserId = ownerId,
                    BrewPlanId = planId,
                    PlanRevisionId = revision1Id,
                    SourceRecipeVersionId = sourceRecipeVersionId,
                    CanonicalIngredientId = hopCanonicalId,
                    IngredientKind = "Hop",
                    OriginalName = "Cascade 2",
                    Amount = 40m,
                    Unit = "g",
                    Position = 1,
                    Stage = "Boil",
                    PropertyBasis = "Unknown",
                    StockMode = "Tracked",
                    CreatedAt = now,
                },
            ]);
            uow.RegisterTable([
                new InventoryItemRow
                {
                    Id = pkgA,
                    UserId = ownerId,
                    CanonicalIngredientId = hopCanonicalId,
                    OriginalName = "Cascade A",
                    InitialAmount = 100m,
                    CurrentAmount = 50m,
                    InitialUnit = "g",
                    PackageState = "Open",
                    CreatedAt = now,
                    UpdatedAt = now,
                    ConcurrencyVersion = 1L,
                },
                new InventoryItemRow
                {
                    Id = pkgB,
                    UserId = ownerId,
                    CanonicalIngredientId = hopCanonicalId,
                    OriginalName = "Cascade B",
                    InitialAmount = 100m,
                    CurrentAmount = 100m,
                    InitialUnit = "g",
                    PackageState = "Sealed",
                    CreatedAt = now,
                    UpdatedAt = now,
                    ConcurrencyVersion = 1L,
                },
                new InventoryItemRow
                {
                    Id = archivedPkgC,
                    UserId = ownerId,
                    CanonicalIngredientId = hopCanonicalId,
                    OriginalName = "Cascade Archived C",
                    InitialAmount = 100m,
                    CurrentAmount = 0m,
                    InitialUnit = "g",
                    PackageState = "Empty",
                    ArchivedAt = now,
                    CreatedAt = now,
                    UpdatedAt = now,
                    ConcurrencyVersion = 1L,
                },
                new InventoryItemRow
                {
                    Id = remappedPkgD,
                    UserId = ownerId,
                    CanonicalIngredientId = otherCanonicalId,
                    OriginalName = "Remapped Other Hop",
                    InitialAmount = 100m,
                    CurrentAmount = 100m,
                    InitialUnit = "g",
                    PackageState = "Sealed",
                    CreatedAt = now,
                    UpdatedAt = now,
                    ConcurrencyVersion = 1L,
                },
                new InventoryItemRow
                {
                    Id = zeroNonArchivedPkg,
                    UserId = ownerId,
                    CanonicalIngredientId = hopCanonicalId,
                    OriginalName = "Cascade Zero Non-Archived",
                    InitialAmount = 50m,
                    CurrentAmount = 0m,
                    InitialUnit = "g",
                    PackageState = "Empty",
                    CreatedAt = now,
                    UpdatedAt = now,
                    ConcurrencyVersion = 1L,
                },
            ]);
            var existingReservations = new List<InventoryReservationRow>
            {
                new()
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    BrewPlanId = otherPlanId,
                    PlanRevisionId = Guid.NewGuid(),
                    PlanIngredientId = Guid.NewGuid(),
                    InventoryItemId = pkgA,
                    CanonicalIngredientId = hopCanonicalId,
                    RequiredAmount = 100m,
                    ReservedAmount = 100m,
                    RequiredUnit = "g",
                    Status = "Active",
                    CreatedAt = now,
                    UpdatedAt = now,
                    ConcurrencyVersion = 1L,
                },
                // Archived package C with BOTH IDs set -> must NOT reduce canonical pool
                new()
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    BrewPlanId = otherPlanId,
                    PlanRevisionId = Guid.NewGuid(),
                    PlanIngredientId = Guid.NewGuid(),
                    InventoryItemId = archivedPkgC,
                    CanonicalIngredientId = hopCanonicalId,
                    RequiredAmount = 75m,
                    ReservedAmount = 75m,
                    RequiredUnit = "g",
                    Status = "Active",
                    CreatedAt = now,
                    UpdatedAt = now,
                    ConcurrencyVersion = 1L,
                },
                // Pinned to remappedPkgD (actual canonical = otherCanonicalId) with stale CanonicalIngredientId = hopCanonicalId -> must NOT reduce hopCanonicalId pool
                new()
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    BrewPlanId = otherPlanId,
                    PlanRevisionId = Guid.NewGuid(),
                    PlanIngredientId = Guid.NewGuid(),
                    InventoryItemId = remappedPkgD,
                    CanonicalIngredientId = hopCanonicalId,
                    RequiredAmount = 25m,
                    ReservedAmount = 25m,
                    RequiredUnit = "g",
                    Status = "Active",
                    CreatedAt = now,
                    UpdatedAt = now,
                    ConcurrencyVersion = 1L,
                },
            };
            if (unboundAmount > 0m)
            {
                existingReservations.Add(
                    new InventoryReservationRow
                    {
                        Id = Guid.NewGuid(),
                        UserId = ownerId,
                        BrewPlanId = otherPlanId,
                        PlanRevisionId = Guid.NewGuid(),
                        PlanIngredientId = Guid.NewGuid(),
                        InventoryItemId = null,
                        CanonicalIngredientId = hopCanonicalId,
                        RequiredAmount = unboundAmount,
                        ReservedAmount = unboundAmount,
                        RequiredUnit = "g",
                        Status = "Active",
                        CreatedAt = now,
                        UpdatedAt = now,
                        ConcurrencyVersion = 1L,
                    }
                );
            }

            if (zeroPkgPinned > 0m)
            {
                existingReservations.Add(
                    new InventoryReservationRow
                    {
                        Id = Guid.NewGuid(),
                        UserId = ownerId,
                        BrewPlanId = otherPlanId,
                        PlanRevisionId = Guid.NewGuid(),
                        PlanIngredientId = Guid.NewGuid(),
                        InventoryItemId = zeroNonArchivedPkg,
                        CanonicalIngredientId = null,
                        RequiredAmount = zeroPkgPinned,
                        ReservedAmount = zeroPkgPinned,
                        RequiredUnit = "g",
                        Status = "Active",
                        CreatedAt = now,
                        UpdatedAt = now,
                        ConcurrencyVersion = 1L,
                    }
                );
            }

            uow.RegisterTable(existingReservations);
            var repo = new BrewPlanLifecycleWriteRepository(
                uow,
                CreateDummyDbContext(fixedNow),
                new BrewBotApp.BrewingCalculations.Volumes.BrewVolumeAndEquipmentCalculator(),
                new FixedTimeProvider(fixedNow)
            );
            var res = await repo.ConfirmPlanAsync(
                ownerId,
                new PreparedConfirmBrewPlan(
                    $"k-confirm-{unboundAmount}-{zeroPkgPinned}",
                    validHash,
                    planId,
                    1L
                )
            );
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            var createdRes = uow.AddedEntities.OfType<InventoryReservationRow>().ToList();
            Assert.Equal(2, createdRes.Count);
            Assert.Equal(
                expCov1,
                Assert.Single(createdRes, r => r.PlanIngredientId == firstLineId).ReservedAmount
            );
            Assert.Equal(
                expCov2,
                Assert.Single(createdRes, r => r.PlanIngredientId == secondLineId).ReservedAmount
            );
            Assert.Equal(expShort1, res.Value!.Coverage.Lines[0].ShortfallAmount);
            Assert.Equal(expShort2, res.Value.Coverage.Lines[1].ShortfallAmount);
        }
    }

    [Fact]
    public async Task ConfirmPlanAsync_allocates_canonical_unmapped_each_handles_shortfalls_and_skips_assumed()
    {
        var uow = new CapturingUnitOfWork();
        var plan = SeedBasicPlan(uow, "Draft");
        var unmappedPkgId = Guid.NewGuid();
        var ing1Id = Guid.NewGuid(); // Canonical malt: 5000g (available 3000g -> partial 3000, shortfall 2000)
        var ing2Id = Guid.NewGuid(); // Duplicate canonical malt: 1000g (remaining 0g -> 0 reserved, shortfall 1000)
        var ing3Id = Guid.NewGuid(); // Canonical yeast: 2 each (available 2.5 each on package or 2 -> 2)
        var ing4Id = Guid.NewGuid(); // Unmapped package (later mapped via INV-13 to hopCanonicalId!): 50g
        var ing5Id = Guid.NewGuid(); // AssumedAvailable: 5g -> NO reservation row created!

        uow.RegisterTable([
            new CanonicalIngredientRow
            {
                Id = maltCanonicalId,
                Kind = "Malt",
                Name = "Pilsner",
                IsActive = true,
            },
            new CanonicalIngredientRow
            {
                Id = hopCanonicalId,
                Kind = "Hop",
                Name = "Saaz",
                IsActive = true,
            },
            new CanonicalIngredientRow
            {
                Id = yeastCanonicalId,
                Kind = "Yeast",
                Name = "US-05",
                IsActive = true,
            },
        ]);
        uow.RegisterTable([
            new BrewPlanIngredientRow
            {
                Id = ing1Id,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revision1Id,
                SourceRecipeVersionId = sourceRecipeVersionId,
                CanonicalIngredientId = maltCanonicalId,
                OriginalName = "Pilsner Base",
                Amount = 5000m,
                Unit = "g",
                Position = 0,
                Stage = "Mash",
                PropertyBasis = "Recipe",
                StockMode = "Tracked",
            },
            new BrewPlanIngredientRow
            {
                Id = ing2Id,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revision1Id,
                SourceRecipeVersionId = sourceRecipeVersionId,
                CanonicalIngredientId = maltCanonicalId,
                OriginalName = "Pilsner Topup",
                Amount = 1000m,
                Unit = "g",
                Position = 1,
                Stage = "Mash",
                PropertyBasis = "Recipe",
                StockMode = "Tracked",
            },
            new BrewPlanIngredientRow
            {
                Id = ing3Id,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revision1Id,
                SourceRecipeVersionId = sourceRecipeVersionId,
                CanonicalIngredientId = yeastCanonicalId,
                OriginalName = "US-05 Pack",
                Amount = 2m,
                Unit = "each",
                Position = 2,
                Stage = "Fermentation",
                PropertyBasis = "Recipe",
                StockMode = "Tracked",
            },
            new BrewPlanIngredientRow
            {
                Id = ing4Id,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revision1Id,
                SourceRecipeVersionId = sourceRecipeVersionId,
                CanonicalIngredientId = null,
                UnmappedPackageId = unmappedPkgId,
                IngredientKind = "Hop",
                OriginalName = "Special Hop",
                Amount = 50m,
                Unit = "g",
                Position = 3,
                Stage = "Boil",
                PropertyBasis = "Package",
                StockMode = "Tracked",
            },
            new BrewPlanIngredientRow
            {
                Id = ing5Id,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revision1Id,
                SourceRecipeVersionId = sourceRecipeVersionId,
                CanonicalIngredientId = null,
                OriginalName = "Table Salt",
                IngredientKind = "WaterAddition",
                Amount = 5m,
                Unit = "g",
                Position = 4,
                Stage = "WaterTreatment",
                PropertyBasis = "Explicit",
                StockMode = "AssumedAvailable",
            },
        ]);

        var maltPkg = new InventoryItemRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            CanonicalIngredientId = maltCanonicalId,
            OriginalName = "Pilsner Sack",
            InitialUnit = "g",
            CurrentAmount = 4000m, // 1000g reserved by otherPlan -> 3000g free
        };
        var yeastPkg = new InventoryItemRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            CanonicalIngredientId = yeastCanonicalId,
            OriginalName = "US-05",
            InitialUnit = "each",
            CurrentAmount = 2m,
        };
        var unmappedHopPkg = new InventoryItemRow
        {
            Id = unmappedPkgId,
            UserId = ownerId,
            CanonicalIngredientId = hopCanonicalId, // Later mapped via INV-13!
            OriginalName = "Special Hop Bag",
            InitialUnit = "g",
            CurrentAmount = 100m,
        };
        uow.RegisterTable([maltPkg, yeastPkg, unmappedHopPkg]);
        uow.RegisterTable([
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = otherPlanId,
                PlanRevisionId = Guid.NewGuid(),
                PlanIngredientId = Guid.NewGuid(),
                CanonicalIngredientId = maltCanonicalId,
                RequiredAmount = 1000m,
                ReservedAmount = 1000m,
                RequiredUnit = "g",
                Status = "Active",
            },
            // Another plan holds 70g unbound canonical reservation on hopCanonicalId -> only 30g free on unmappedHopPkg!
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = otherPlanId,
                PlanRevisionId = Guid.NewGuid(),
                PlanIngredientId = Guid.NewGuid(),
                CanonicalIngredientId = hopCanonicalId,
                InventoryItemId = null,
                RequiredAmount = 70m,
                ReservedAmount = 70m,
                RequiredUnit = "g",
                Status = "Active",
            },
        ]);

        var repo = new BrewPlanLifecycleWriteRepository(
            uow,
            CreateDummyDbContext(fixedNow),
            new BrewVolumeAndEquipmentCalculator(),
            new FixedTimeProvider(fixedNow)
        );

        var res = await repo.ConfirmPlanAsync(
            ownerId,
            new PreparedConfirmBrewPlan("k-conf", validHash, planId, 1L)
        );

        Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
        var val = res.Value!;
        Assert.Equal("Planned", val.PlanDetails.Metadata.Status);
        Assert.Null(val.PlanDetails.Metadata.FrozenRevisionId);
        Assert.Equal(2L, val.PlanDetails.Metadata.ConcurrencyVersion);

        // 4 tracked lines -> 4 reservation rows; AssumedAvailable skipped!
        Assert.Equal(4, val.Reservations.Count);
        var addedRes = uow.AddedEntities.OfType<InventoryReservationRow>().ToList();
        Assert.Equal(4, addedRes.Count);
        var addedEvents = uow.AddedEntities.OfType<ReservationEventRow>().ToList();
        Assert.Equal(4, addedEvents.Count);

        // Line 1: 3000g allocated, 2000g shortfall
        Assert.Equal(3000m, val.Reservations[0].ReservedAmount);
        Assert.Equal(2000m, val.Reservations[0].DeficitAmount);
        Assert.Null(val.Reservations[0].InventoryItemId);
        Assert.Equal("PlanConfirmed", val.Reservations[0].Events[0].Reason);

        // Line 2 (duplicate malt): 0g allocated, 1000g shortfall
        Assert.Equal(0m, val.Reservations[1].ReservedAmount);
        Assert.Equal(1000m, val.Reservations[1].DeficitAmount);
        Assert.Equal("PlanConfirmedShortfall", val.Reservations[1].Events[0].Reason);

        // Line 3 (each): 2 allocated, 0 deficit
        Assert.Equal(2m, val.Reservations[2].ReservedAmount);
        Assert.Equal(0m, val.Reservations[2].DeficitAmount);

        // Line 4 (unmapped package mapped via INV-13): capped by canonical pool free (100 - 70 = 30g)!
        Assert.Equal(unmappedPkgId, val.Reservations[3].InventoryItemId);
        Assert.Equal(30m, val.Reservations[3].ReservedAmount);
        Assert.Equal(20m, val.Reservations[3].DeficitAmount);

        // Coverage lines reflect post-allocation free stock and INV-13 competing canonical reservations consistently
        Assert.Equal(0m, val.Coverage.Lines[0].FreeStockAmount);
        Assert.Equal(0m, val.Coverage.Lines[1].FreeStockAmount);
        Assert.Equal(0m, val.Coverage.Lines[2].FreeStockAmount);
        Assert.Equal(70m, val.Coverage.Lines[3].ReservedByOtherPlansAmount);
        Assert.Equal(0m, val.Coverage.Lines[3].FreeStockAmount);

        // Physical stock balances are NEVER modified by reservation
        Assert.Equal(4000m, maltPkg.CurrentAmount);
        Assert.Equal(2m, yeastPkg.CurrentAmount);
        Assert.Equal(100m, unmappedHopPkg.CurrentAmount);
    }

    [Fact]
    public async Task CancelPlanAsync_releases_active_reservations_and_records_negative_delta_events()
    {
        var uow = new CapturingUnitOfWork();
        SeedBasicPlan(uow, "Planned");
        var ing1Id = Guid.NewGuid();
        var ing2Id = Guid.NewGuid();
        uow.RegisterTable([
            new BrewPlanIngredientRow
            {
                Id = ing1Id,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revision1Id,
                SourceRecipeVersionId = sourceRecipeVersionId,
                CanonicalIngredientId = maltCanonicalId,
                OriginalName = "Pilsner",
                Amount = 4000m,
                Unit = "g",
                Position = 0,
                Stage = "Mash",
                PropertyBasis = "Recipe",
                StockMode = "Tracked",
            },
            new BrewPlanIngredientRow
            {
                Id = ing2Id,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revision1Id,
                SourceRecipeVersionId = sourceRecipeVersionId,
                CanonicalIngredientId = hopCanonicalId,
                OriginalName = "Saaz",
                Amount = 50m,
                Unit = "g",
                Position = 1,
                Stage = "Boil",
                PropertyBasis = "Recipe",
                StockMode = "Tracked",
            },
        ]);

        var res1 = new InventoryReservationRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = revision1Id,
            PlanIngredientId = ing1Id,
            CanonicalIngredientId = maltCanonicalId,
            RequiredAmount = 4000m,
            FulfilledAmount = 0m,
            ReservedAmount = 3500m,
            RequiredUnit = "g",
            Status = "Active",
            CreatedAt = fixedNow.AddDays(-1),
            UpdatedAt = fixedNow.AddDays(-1),
            ConcurrencyVersion = 1L,
        };
        var res2 = new InventoryReservationRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = revision1Id,
            PlanIngredientId = ing2Id,
            CanonicalIngredientId = hopCanonicalId,
            RequiredAmount = 50m,
            FulfilledAmount = 0m,
            ReservedAmount = 0m, // Shortfall line
            RequiredUnit = "g",
            Status = "Active",
            CreatedAt = fixedNow.AddDays(-1).AddMinutes(1),
            UpdatedAt = fixedNow.AddDays(-1).AddMinutes(1),
            ConcurrencyVersion = 1L,
        };
        uow.RegisterTable([res1, res2]);

        var repo = new BrewPlanLifecycleWriteRepository(
            uow,
            CreateDummyDbContext(fixedNow),
            new BrewVolumeAndEquipmentCalculator(),
            new FixedTimeProvider(fixedNow)
        );

        var result = await repo.CancelPlanAsync(
            ownerId,
            new PreparedCancelBrewPlan("k-cancel", validHash, planId, 1L, "Rain check")
        );

        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        Assert.Equal("Cancelled", result.Value!.PlanDetails.Metadata.Status);
        Assert.Null(result.Value.PlanDetails.Metadata.FrozenRevisionId);
        Assert.Equal(2L, result.Value.PlanDetails.Metadata.ConcurrencyVersion);
        Assert.Equal(2, result.Value.ReleasedReservations.Count);

        Assert.Equal("Cancelled", res1.Status);
        Assert.Equal(0m, res1.ReservedAmount);
        Assert.Equal(2L, res1.ConcurrencyVersion);

        Assert.Equal("Cancelled", res2.Status);
        Assert.Equal(0m, res2.ReservedAmount);
        Assert.Equal(2L, res2.ConcurrencyVersion);

        var events = uow.AddedEntities.OfType<ReservationEventRow>().ToList();
        Assert.Equal(2, events.Count);
        Assert.Equal(-3500m, events[0].ReservedDelta);
        Assert.Equal("Rain check", events[0].Reason);
        Assert.Equal(0m, events[1].ReservedDelta);
    }

    [Fact]
    public async Task RetryPlanAsync_executes_5_phase_save_clones_hierarchy_and_emits_archived_equipment_warning()
    {
        var uow = new CapturingUnitOfWork();
        var sourcePlan = SeedBasicPlan(uow, "Cancelled");
        sourcePlan.ArchivedAt = fixedNow.AddDays(-1);
        sourcePlan.Notes = "Original notes";

        var ingId = Guid.NewGuid();
        var stepRootId = Guid.NewGuid();
        var stepChildId = Guid.NewGuid();
        var waterGroupId = Guid.NewGuid();

        uow.RegisterTable([
            new BrewPlanIngredientRow
            {
                Id = ingId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revision1Id,
                SourceRecipeVersionId = sourceRecipeVersionId,
                CanonicalIngredientId = maltCanonicalId,
                OriginalName = "Pilsner",
                Amount = 4000m,
                Unit = "g",
                Position = 0,
                Stage = "Mash",
                PropertyBasis = "Recipe",
                StockMode = "Tracked",
            },
        ]);
        uow.RegisterTable([
            new BrewPlanStepRow
            {
                Id = stepRootId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revision1Id,
                SourceRecipeVersionId = sourceRecipeVersionId,
                Kind = "Timed",
                Position = 0,
                Name = "Mash",
                DurationSeconds = 3600,
            },
            new BrewPlanStepRow
            {
                Id = stepChildId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revision1Id,
                SourceRecipeVersionId = sourceRecipeVersionId,
                ParentStepId = stepRootId,
                IngredientId = ingId,
                Kind = "Action",
                Position = 1,
                Name = "Dough in",
            },
        ]);
        uow.RegisterTable([
            new BrewPlanEquipmentRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revision1Id,
                EquipmentId = kettleId,
                Role = "Kettle",
                NameSnapshot = "Old Kettle",
                CapacityMl = 30000m,
            },
        ]);
        uow.RegisterTable([
            new EquipmentRow
            {
                Id = kettleId,
                UserId = ownerId,
                Kind = "Kettle",
                Name = "Old Kettle",
                OperationalStatus = "Serviceable",
                ArchivedAt = fixedNow.AddDays(-2),
            },
        ]);
        uow.RegisterTable([
            new BrewPlanWaterRow
            {
                Id = waterGroupId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revision1Id,
                Kind = "Mash",
                WaterProfileId = waterProfileId,
                SourceName = "Tap",
                VolumeMl = 18000m,
                TreatmentState = "UnknownSource",
            },
        ]);
        uow.RegisterTable([
            new BrewPlanWaterAdditionRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revision1Id,
                WaterGroupId = waterGroupId,
                IngredientId = ingId,
            },
        ]);

        var repo = new BrewPlanLifecycleWriteRepository(
            uow,
            CreateDummyDbContext(fixedNow),
            new BrewVolumeAndEquipmentCalculator(),
            new FixedTimeProvider(fixedNow)
        );

        // AllowArchivedSource = false -> Conflict("ArchivedAt")
        var blocked = await repo.RetryPlanAsync(
            ownerId,
            new PreparedRetryBrewPlan("k-retry-blocked", otherHash, planId, null, null, false)
        );
        Assert.False(blocked.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, blocked.Error!.Kind);
        Assert.Equal("ArchivedAt", blocked.Error.Field);

        // AllowArchivedSource = true -> succeeds with 5-phase save + EquipmentArchived warning
        var res = await repo.RetryPlanAsync(
            ownerId,
            new PreparedRetryBrewPlan("k-retry-ok", validHash, planId, null, null, true)
        );
        Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
        var val = res.Value!;
        Assert.NotEqual(planId, val.PlanDetails.Metadata.PlanId);
        Assert.Equal(planId, val.SourceBrewPlanId);
        Assert.Equal("Draft", val.PlanDetails.Metadata.Status);
        Assert.Equal("Test Plan (Retry)", val.PlanDetails.Metadata.Name);
        Assert.Equal(1L, val.PlanDetails.Metadata.ConcurrencyVersion);
        Assert.Single(val.PlanDetails.Ingredients);
        Assert.Equal(2, val.PlanDetails.Steps.Count);
        Assert.Single(val.Resources.Equipment);
        Assert.Single(val.Resources.WaterGroups);
        Assert.Single(val.Resources.WaterGroups[0].Additions);
        Assert.Contains(val.EquipmentWarnings, w => w.WarningCode == "EquipmentArchived");

        // Verify 5-phase sequence: Prepared -> BrewPlan -> Revision -> Step wave 0 -> Step wave 1 -> Committed
        Assert.Equal(6, uow.PhaseStates.Count);
        Assert.Equal("Prepared", uow.PhaseStates[0].OpStatus);
        Assert.Equal("Draft", uow.PhaseStates[1].PlanStatus);
        Assert.Equal(1, uow.PhaseStates[2].RevisionCount);
        Assert.Equal(1, uow.PhaseStates[3].StepCount);
        Assert.Equal(2, uow.PhaseStates[4].StepCount);
        Assert.Equal("Committed", uow.PhaseStates[5].OpStatus);
    }

    [Fact]
    public async Task ArchivePlanAsync_allows_Completed_preserving_SessionReference_and_rejects_Planned_and_Started()
    {
        var uow = new CapturingUnitOfWork();
        var plan = SeedBasicPlan(uow, "Planned");

        var repo = new BrewPlanLifecycleWriteRepository(
            uow,
            CreateDummyDbContext(fixedNow),
            new BrewVolumeAndEquipmentCalculator(),
            new FixedTimeProvider(fixedNow)
        );

        var plannedConflict = await repo.ArchivePlanAsync(
            ownerId,
            new PreparedArchiveBrewPlan("k-arch-planned", validHash, planId, 1L)
        );
        Assert.False(plannedConflict.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, plannedConflict.Error!.Kind);
        Assert.Equal("Status", plannedConflict.Error.Field);

        plan.Status = "Started";
        plan.FrozenRevisionId = revision1Id;
        plan.FrozenAt = fixedNow.AddHours(-2);
        var startedConflict = await repo.ArchivePlanAsync(
            ownerId,
            new PreparedArchiveBrewPlan("k-arch-started", validHash, planId, 1L)
        );
        Assert.False(startedConflict.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, startedConflict.Error!.Kind);
        Assert.Equal("Status", startedConflict.Error.Field);

        // Completed plan with BrewSession archives and retains SessionReference
        plan.Status = "Completed";
        uow.RegisterTable([
            new BrewSessionRow
            {
                Id = sessionId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revision1Id,
                Status = "Completed",
            },
        ]);
        var completedOk = await repo.ArchivePlanAsync(
            ownerId,
            new PreparedArchiveBrewPlan("k-arch-comp", validHash, planId, 1L)
        );
        Assert.True(completedOk.IsSuccess, $"Unexpected error: {completedOk.Error}");
        Assert.Equal(fixedNow, completedOk.Value!.PlanDetails.Metadata.ArchivedAt);
        Assert.Equal(2L, completedOk.Value.PlanDetails.Metadata.ConcurrencyVersion);
        Assert.NotNull(completedOk.Value.PlanDetails.SessionReference);
        Assert.Equal(sessionId, completedOk.Value.PlanDetails.SessionReference!.SessionId);
    }

    [Fact]
    public async Task All_five_commands_support_idempotent_replay_hash_mismatch_and_corrupt_audit_rejection()
    {
        var uow = new CapturingUnitOfWork();
        var plan = SeedBasicPlan(uow, "Cancelled");

        var repo = new BrewPlanLifecycleWriteRepository(
            uow,
            CreateDummyDbContext(fixedNow),
            new BrewVolumeAndEquipmentCalculator(),
            new FixedTimeProvider(fixedNow)
        );

        // Execute Retry first to capture a valid audit, then replay + conflict + corrupt
        var retryRes = await repo.RetryPlanAsync(
            ownerId,
            new PreparedRetryBrewPlan("k-r", validHash, planId, "Retry 1", null, false)
        );
        Assert.True(retryRes.IsSuccess);

        var commitsBeforeRetryReplay = uow.CommitCallCount;
        var rollbacksCleanBeforeRetryReplay = uow.RollbackCleanCallCount;
        var retryReplay = await repo.RetryPlanAsync(
            ownerId,
            new PreparedRetryBrewPlan("k-r", validHash, planId, "Retry 1", null, false)
        );
        Assert.True(retryReplay.IsSuccess);
        Assert.True(retryReplay.Value!.WasReplayed);
        Assert.Equal(commitsBeforeRetryReplay, uow.CommitCallCount);
        Assert.Equal(rollbacksCleanBeforeRetryReplay + 1, uow.RollbackCleanCallCount);
        Assert.Equal(
            retryRes.Value!.PlanDetails.Metadata.PlanId,
            retryReplay.Value.PlanDetails.Metadata.PlanId
        );

        var retryMismatch = await repo.RetryPlanAsync(
            ownerId,
            new PreparedRetryBrewPlan("k-r", otherHash, planId, "Retry 2", null, false)
        );
        Assert.False(retryMismatch.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, retryMismatch.Error!.Kind);
        Assert.Equal("IdempotencyKey", retryMismatch.Error.Field);

        // Reset plan to Draft and test Confirm/Schedule/Cancel/Archive replays
        plan.Status = "Draft";
        plan.ConcurrencyVersion = 1L;
        var schedRes = await repo.SchedulePlanAsync(
            ownerId,
            new PreparedScheduleBrewPlan(
                "k-s",
                validHash,
                planId,
                1L,
                "Date",
                new DateOnly(2026, 12, 25),
                null,
                "UTC"
            )
        );
        Assert.True(schedRes.IsSuccess);
        var commitsBeforeSchedReplay = uow.CommitCallCount;
        var rollbacksCleanBeforeSchedReplay = uow.RollbackCleanCallCount;
        var schedReplay = await repo.SchedulePlanAsync(
            ownerId,
            new PreparedScheduleBrewPlan(
                "k-s",
                validHash,
                planId,
                1L,
                "Date",
                new DateOnly(2026, 12, 25),
                null,
                "UTC"
            )
        );
        Assert.True(schedReplay.IsSuccess);
        Assert.True(schedReplay.Value!.WasReplayed);
        Assert.Equal(commitsBeforeSchedReplay, uow.CommitCallCount);
        Assert.Equal(rollbacksCleanBeforeSchedReplay + 1, uow.RollbackCleanCallCount);

        var confRes = await repo.ConfirmPlanAsync(
            ownerId,
            new PreparedConfirmBrewPlan("k-c", validHash, planId, 2L)
        );
        Assert.True(confRes.IsSuccess);
        var commitsBeforeConfReplay = uow.CommitCallCount;
        var rollbacksCleanBeforeConfReplay = uow.RollbackCleanCallCount;
        var confReplay = await repo.ConfirmPlanAsync(
            ownerId,
            new PreparedConfirmBrewPlan("k-c", validHash, planId, 2L)
        );
        Assert.True(confReplay.IsSuccess);
        Assert.True(confReplay.Value!.WasReplayed);
        Assert.Equal(commitsBeforeConfReplay, uow.CommitCallCount);
        Assert.Equal(rollbacksCleanBeforeConfReplay + 1, uow.RollbackCleanCallCount);

        var cancelRes = await repo.CancelPlanAsync(
            ownerId,
            new PreparedCancelBrewPlan("k-x", validHash, planId, 3L, null)
        );
        Assert.True(cancelRes.IsSuccess);
        var commitsBeforeCancelReplay = uow.CommitCallCount;
        var rollbacksCleanBeforeCancelReplay = uow.RollbackCleanCallCount;
        var cancelReplay = await repo.CancelPlanAsync(
            ownerId,
            new PreparedCancelBrewPlan("k-x", validHash, planId, 3L, null)
        );
        Assert.True(cancelReplay.IsSuccess);
        Assert.True(cancelReplay.Value!.WasReplayed);
        Assert.Equal(commitsBeforeCancelReplay, uow.CommitCallCount);
        Assert.Equal(rollbacksCleanBeforeCancelReplay + 1, uow.RollbackCleanCallCount);

        var archRes = await repo.ArchivePlanAsync(
            ownerId,
            new PreparedArchiveBrewPlan("k-a", validHash, planId, 4L)
        );
        Assert.True(archRes.IsSuccess);
        var commitsBeforeArchReplay = uow.CommitCallCount;
        var rollbacksCleanBeforeArchReplay = uow.RollbackCleanCallCount;
        var archReplay = await repo.ArchivePlanAsync(
            ownerId,
            new PreparedArchiveBrewPlan("k-a", validHash, planId, 4L)
        );
        Assert.True(archReplay.IsSuccess);
        Assert.True(archReplay.Value!.WasReplayed);
        Assert.Equal(commitsBeforeArchReplay, uow.CommitCallCount);
        Assert.Equal(rollbacksCleanBeforeArchReplay + 1, uow.RollbackCleanCallCount);

        // Corrupt audit document -> InvalidData("IdempotencyKey")
        var archAudit = uow
            .AddedEntities.OfType<DomainAuditRow>()
            .Last(a => a.Action == "BrewPlanArchived");
        uow.OverrideAuditJson(archAudit.Id, "{\"schemaVersion\":999}");
        var corruptReplay = await repo.ArchivePlanAsync(
            ownerId,
            new PreparedArchiveBrewPlan("k-a", validHash, planId, 4L)
        );
        Assert.False(corruptReplay.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, corruptReplay.Error!.Kind);
        Assert.Equal("IdempotencyKey", corruptReplay.Error.Field);
    }

    [Fact]
    public async Task Tracked_BrewBotDbContext_advances_ConcurrencyVersion_by_exact_plus_one_and_preserves_one_on_retry()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(new SuppressOpenDbConnection())
            .AddInterceptors(
                new SuppressSaveChangesInterceptor(),
                new SuppressLockCommandInterceptor()
            )
            .Options;

        await using var db = OfflineAdvisoryLockTestFixture.AttachOfflineTransaction(
            new BrewBotDbContext(options, new FixedTimeProvider(fixedNow))
        );
        var uow = new TrackedBrewPlanUnitOfWork(db);

        var planRow = new BrewPlanRow
        {
            Id = planId,
            UserId = ownerId,
            SourceRecipeVersionId = sourceRecipeVersionId,
            SourceRecipeName = "Source Recipe",
            Name = "Tracked Plan",
            Status = "Draft",
            SchedulePrecision = "Unscheduled",
            CurrentRevisionId = revision1Id,
            ConcurrencyVersion = 1L,
            CreatedAt = fixedNow.AddDays(-1),
            UpdatedAt = fixedNow.AddDays(-1),
        };
        var revRow = new BrewPlanRevisionRow
        {
            Id = revision1Id,
            UserId = ownerId,
            BrewPlanId = planId,
            SourceRecipeVersionId = sourceRecipeVersionId,
            RevisionNumber = 1,
            NameSnapshot = "Tracked Plan v1",
            OperationId = Guid.NewGuid(),
            CreatedAt = fixedNow.AddDays(-1),
        };
        var ingRow = new BrewPlanIngredientRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = revision1Id,
            SourceRecipeVersionId = sourceRecipeVersionId,
            CanonicalIngredientId = maltCanonicalId,
            OriginalName = "Pilsner",
            Amount = 1000m,
            Unit = "g",
            Position = 0,
            Stage = "Mash",
            PropertyBasis = "Recipe",
            StockMode = "Tracked",
        };
        var activeResRow = new InventoryReservationRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = revision1Id,
            PlanIngredientId = ingRow.Id,
            CanonicalIngredientId = maltCanonicalId,
            RequiredAmount = 1000m,
            ReservedAmount = 500m,
            FulfilledAmount = 0m,
            RequiredUnit = "g",
            Status = "Active",
            ConcurrencyVersion = 1L,
            CreatedAt = fixedNow.AddDays(-1),
            UpdatedAt = fixedNow.AddDays(-1),
        };

        db.Attach(planRow);
        db.Attach(revRow);
        db.Attach(ingRow);
        uow.RegisterTable([planRow]);
        uow.RegisterTable([revRow]);
        uow.RegisterTable([ingRow]);
        uow.RegisterTable([
            new CanonicalIngredientRow
            {
                Id = maltCanonicalId,
                Kind = "Malt",
                Name = "Pilsner",
                IsActive = true,
            },
        ]);

        var repo = new BrewPlanLifecycleWriteRepository(
            uow,
            db,
            new BrewVolumeAndEquipmentCalculator(),
            new FixedTimeProvider(fixedNow)
        );

        // Schedule: 1 -> 2
        var schedRes = await repo.SchedulePlanAsync(
            ownerId,
            new PreparedScheduleBrewPlan(
                "tk-1",
                validHash,
                planId,
                1L,
                "Date",
                new DateOnly(2026, 12, 20),
                null,
                "UTC"
            )
        );
        Assert.True(schedRes.IsSuccess);
        Assert.Equal(2L, planRow.ConcurrencyVersion);
        Assert.Equal(2L, schedRes.Value!.PlanDetails.Metadata.ConcurrencyVersion);

        // Confirm: 2 -> 3
        var confRes = await repo.ConfirmPlanAsync(
            ownerId,
            new PreparedConfirmBrewPlan("tk-2", validHash, planId, 2L)
        );
        Assert.True(confRes.IsSuccess);
        Assert.Equal(3L, planRow.ConcurrencyVersion);

        // Attach activeResRow to simulate Cancel advancing BOTH plan (3 -> 4) and reservation (1 -> 2)
        db.Attach(activeResRow);
        uow.RegisterTable([activeResRow]);
        var cancelRes = await repo.CancelPlanAsync(
            ownerId,
            new PreparedCancelBrewPlan("tk-3", validHash, planId, 3L, "Cancelled")
        );
        Assert.True(cancelRes.IsSuccess);
        Assert.Equal(4L, planRow.ConcurrencyVersion);
        Assert.Equal(2L, activeResRow.ConcurrencyVersion);

        // Retry: new plan stays ConcurrencyVersion == 1L (Phase 5 uses SuppressConcurrencyVersionAdvance)
        var retryRes = await repo.RetryPlanAsync(
            ownerId,
            new PreparedRetryBrewPlan("tk-4", validHash, planId, "Tracked Retry", null, false)
        );
        Assert.True(retryRes.IsSuccess);
        Assert.Equal(1L, retryRes.Value!.PlanDetails.Metadata.ConcurrencyVersion);

        // Archive: 4 -> 5
        var archRes = await repo.ArchivePlanAsync(
            ownerId,
            new PreparedArchiveBrewPlan("tk-5", validHash, planId, 4L)
        );
        Assert.True(archRes.IsSuccess);
        Assert.Equal(5L, planRow.ConcurrencyVersion);
    }

    [Fact]
    public async Task ConfirmPlanAsync_truncates_fractional_each_finalizes_duplicate_free_stock_handles_missing_package_and_empty_plan()
    {
        var uow = new CapturingUnitOfWork();
        var plan = SeedBasicPlan(uow, "Draft");
        var missingPkgId = Guid.NewGuid();
        var ingMalt1 = Guid.NewGuid();
        var ingMalt2 = Guid.NewGuid();
        var ingYeast = Guid.NewGuid();
        var ingMissing = Guid.NewGuid();

        uow.RegisterTable([
            new CanonicalIngredientRow
            {
                Id = maltCanonicalId,
                Kind = "Malt",
                Name = "Pilsner",
                IsActive = true,
            },
            new CanonicalIngredientRow
            {
                Id = yeastCanonicalId,
                Kind = "Yeast",
                Name = "US-05",
                IsActive = true,
            },
        ]);
        uow.RegisterTable([
            new BrewPlanIngredientRow
            {
                Id = ingMalt1,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revision1Id,
                SourceRecipeVersionId = sourceRecipeVersionId,
                CanonicalIngredientId = maltCanonicalId,
                OriginalName = "Pilsner 1",
                Amount = 3000m,
                Unit = "g",
                Position = 0,
                Stage = "Mash",
                PropertyBasis = "Recipe",
                StockMode = "Tracked",
            },
            new BrewPlanIngredientRow
            {
                Id = ingMalt2,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revision1Id,
                SourceRecipeVersionId = sourceRecipeVersionId,
                CanonicalIngredientId = maltCanonicalId,
                OriginalName = "Pilsner 2",
                Amount = 2000m,
                Unit = "g",
                Position = 1,
                Stage = "Mash",
                PropertyBasis = "Recipe",
                StockMode = "Tracked",
            },
            new BrewPlanIngredientRow
            {
                Id = ingYeast,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revision1Id,
                SourceRecipeVersionId = sourceRecipeVersionId,
                CanonicalIngredientId = yeastCanonicalId,
                OriginalName = "US-05",
                Amount = 3m,
                Unit = "each",
                Position = 2,
                Stage = "Fermentation",
                PropertyBasis = "Recipe",
                StockMode = "Tracked",
            },
            new BrewPlanIngredientRow
            {
                Id = ingMissing,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revision1Id,
                SourceRecipeVersionId = sourceRecipeVersionId,
                UnmappedPackageId = missingPkgId,
                IngredientKind = "Hop",
                OriginalName = "Archived Unmapped Hop",
                Amount = 40m,
                Unit = "g",
                Position = 3,
                Stage = "Boil",
                PropertyBasis = "Package",
                StockMode = "Tracked",
            },
        ]);
        uow.RegisterTable([
            new InventoryItemRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                CanonicalIngredientId = maltCanonicalId,
                OriginalName = "Pilsner Sack",
                InitialUnit = "g",
                CurrentAmount = 10000m,
            },
            new InventoryItemRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                CanonicalIngredientId = yeastCanonicalId,
                OriginalName = "US-05 Packs",
                InitialUnit = "each",
                CurrentAmount = 2.5m, // Fractional each -> Math.Truncate(2.5m) = 2m
            },
            new InventoryItemRow
            {
                Id = missingPkgId,
                UserId = ownerId,
                OriginalName = "Archived Unmapped Hop",
                InitialUnit = "g",
                CurrentAmount = 100m,
                ArchivedAt = fixedNow.AddDays(-1),
            },
        ]);

        var repo = new BrewPlanLifecycleWriteRepository(
            uow,
            CreateDummyDbContext(fixedNow),
            new BrewVolumeAndEquipmentCalculator(),
            new FixedTimeProvider(fixedNow)
        );

        var res = await repo.ConfirmPlanAsync(
            ownerId,
            new PreparedConfirmBrewPlan("k-dup-each", validHash, planId, 1L)
        );
        Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
        var cov = res.Value!.Coverage;

        // Both duplicate malt lines must report final post-confirmation FreeStockAmount = 5000m (10000 - 3000 - 2000)
        Assert.Equal(5000m, cov.Lines[0].FreeStockAmount);
        Assert.Equal(5000m, cov.Lines[1].FreeStockAmount);

        // Fractional "each" stock (2.5) truncated to whole integer 2 -> deficit 1
        Assert.Equal(2m, res.Value.Reservations[2].ReservedAmount);
        Assert.Equal(1m, res.Value.Reservations[2].DeficitAmount);
        Assert.Equal("PartialShortfall", cov.Lines[2].CoverageStatus);

        // Archived unmapped package -> 0 allocated, PackageMissingOrArchived
        Assert.Equal(0m, res.Value.Reservations[3].ReservedAmount);
        Assert.Equal(40m, res.Value.Reservations[3].DeficitAmount);
        Assert.Equal("PackageMissingOrArchived", cov.Lines[3].CoverageStatus);

        // Zero-ingredient Draft plan confirms cleanly with 0 reservations
        var emptyUow = new CapturingUnitOfWork();
        SeedBasicPlan(emptyUow, "Draft");
        var emptyRepo = new BrewPlanLifecycleWriteRepository(
            emptyUow,
            CreateDummyDbContext(fixedNow),
            new BrewVolumeAndEquipmentCalculator(),
            new FixedTimeProvider(fixedNow)
        );
        var emptyRes = await emptyRepo.ConfirmPlanAsync(
            ownerId,
            new PreparedConfirmBrewPlan("k-empty", validHash, planId, 1L)
        );
        Assert.True(emptyRes.IsSuccess);
        Assert.Empty(emptyRes.Value!.Reservations);
        Assert.Empty(emptyRes.Value.Coverage.Lines);
    }

    [Fact]
    public async Task All_five_commands_enforce_advisory_lock_order_and_status_concurrency_ownership_guards()
    {
        var capturedLocks = new List<long>();
        var uow = new CapturingUnitOfWork();
        var plan = SeedBasicPlan(uow, "Draft");

        var repo = new BrewPlanLifecycleWriteRepository(
            uow,
            CreateDummyDbContext(fixedNow, capturedLocks),
            new BrewVolumeAndEquipmentCalculator(),
            new FixedTimeProvider(fixedNow)
        );

        var expectedStockLock = InventoryWriteLocks.ComputeOwnerStockLockKey(ownerId);
        var expectedPlanLock = ComputeOwnerPlanLockKey(ownerId);

        // 1. Confirm lock order: Idempotency -> OwnerStock -> OwnerPlan
        var expectedConfirmIdem = InventoryWriteLocks.ComputeIdempotencyLockKey(ownerId, "lk-conf");
        var confOk = await repo.ConfirmPlanAsync(
            ownerId,
            new PreparedConfirmBrewPlan("lk-conf", validHash, planId, 1L)
        );
        Assert.True(confOk.IsSuccess);
        Assert.Equal([expectedConfirmIdem, expectedStockLock, expectedPlanLock], capturedLocks);

        // 2. Schedule lock order: Idempotency -> OwnerPlan (with missing UserSettings -> UTC fallback + DST check)
        capturedLocks.Clear();
        var expectedSchedIdem = InventoryWriteLocks.ComputeIdempotencyLockKey(ownerId, "lk-sched");
        var dstInstant = new DateTimeOffset(2026, 3, 8, 6, 30, 0, TimeSpan.Zero); // 01:30 EST -> 2026-03-08 in America/New_York
        var schedDst = await repo.SchedulePlanAsync(
            ownerId,
            new PreparedScheduleBrewPlan(
                "lk-sched",
                validHash,
                planId,
                2L,
                "Instant",
                null,
                dstInstant,
                "America/New_York"
            )
        );
        Assert.True(schedDst.IsSuccess);
        Assert.Equal([expectedSchedIdem, expectedPlanLock], capturedLocks);
        Assert.Equal(
            new DateOnly(2026, 3, 8),
            schedDst.Value!.PlanDetails.Metadata.Schedule.ScheduledOn
        );

        // Missing UserSettings falls back to UTC on Date
        var schedFallbackUtc = await repo.SchedulePlanAsync(
            ownerId,
            new PreparedScheduleBrewPlan(
                "lk-sched-utc",
                otherHash,
                planId,
                3L,
                "Date",
                new DateOnly(2026, 12, 22),
                null,
                null
            )
        );
        Assert.True(schedFallbackUtc.IsSuccess);
        Assert.Equal("UTC", schedFallbackUtc.Value!.PlanDetails.Metadata.Schedule.ScheduleTimeZone);

        // 3. Cancel lock order: Idempotency -> OwnerStock -> OwnerPlan
        capturedLocks.Clear();
        var expectedCancelIdem = InventoryWriteLocks.ComputeIdempotencyLockKey(ownerId, "lk-canc");
        var cancelOk = await repo.CancelPlanAsync(
            ownerId,
            new PreparedCancelBrewPlan("lk-canc", validHash, planId, 4L, null)
        );
        Assert.True(cancelOk.IsSuccess);
        Assert.Equal([expectedCancelIdem, expectedStockLock, expectedPlanLock], capturedLocks);

        // 4. Retry lock order: Idempotency -> OwnerPlan; also verify >200 char source name truncation & FrozenRevisionId cloning & immutability
        capturedLocks.Clear();
        plan.Name = new string('B', 200);
        plan.FrozenRevisionId = revision1Id;
        plan.FrozenAt = fixedNow.AddMinutes(-5);
        var expectedRetryIdem = InventoryWriteLocks.ComputeIdempotencyLockKey(ownerId, "lk-retry");
        var retryOk = await repo.RetryPlanAsync(
            ownerId,
            new PreparedRetryBrewPlan("lk-retry", validHash, planId, null, null, false)
        );
        Assert.True(retryOk.IsSuccess);
        Assert.Equal([expectedRetryIdem, expectedPlanLock], capturedLocks);
        Assert.Equal(200, retryOk.Value!.PlanDetails.Metadata.Name.Length);
        Assert.EndsWith(
            " (Retry)",
            retryOk.Value.PlanDetails.Metadata.Name,
            StringComparison.Ordinal
        );
        Assert.Equal("Cancelled", plan.Status);
        Assert.Empty(uow.AddedEntities.OfType<InventoryReservationRow>());

        // 5. Archive lock order: Idempotency -> OwnerPlan
        capturedLocks.Clear();
        var expectedArchIdem = InventoryWriteLocks.ComputeIdempotencyLockKey(ownerId, "lk-arch");
        var archOk = await repo.ArchivePlanAsync(
            ownerId,
            new PreparedArchiveBrewPlan("lk-arch", validHash, planId, 5L)
        );
        Assert.True(archOk.IsSuccess);
        Assert.Equal([expectedArchIdem, expectedPlanLock], capturedLocks);

        // Already archived -> Conflict("ArchivedAt") across Archive/Schedule/Confirm/Cancel
        Assert.Equal(
            CommandFailureKind.Conflict,
            (
                await repo.ArchivePlanAsync(
                    ownerId,
                    new PreparedArchiveBrewPlan("lk-arch-2", otherHash, planId, 6L)
                )
            )
                .Error!
                .Kind
        );
        Assert.Equal(
            "ArchivedAt",
            (
                await repo.SchedulePlanAsync(
                    ownerId,
                    new PreparedScheduleBrewPlan(
                        "lk-sched-arch",
                        otherHash,
                        planId,
                        6L,
                        "Unscheduled",
                        null,
                        null,
                        null
                    )
                )
            )
                .Error!
                .Field
        );

        // Cross-owner NotFound across all 5 commands
        Assert.Equal(
            CommandFailureKind.NotFound,
            (
                await repo.SchedulePlanAsync(
                    otherOwnerId,
                    new PreparedScheduleBrewPlan(
                        "xo-1",
                        validHash,
                        planId,
                        1L,
                        "Unscheduled",
                        null,
                        null,
                        null
                    )
                )
            )
                .Error!
                .Kind
        );
        Assert.Equal(
            CommandFailureKind.NotFound,
            (
                await repo.ConfirmPlanAsync(
                    otherOwnerId,
                    new PreparedConfirmBrewPlan("xo-2", validHash, planId, 1L)
                )
            )
                .Error!
                .Kind
        );
        Assert.Equal(
            CommandFailureKind.NotFound,
            (
                await repo.CancelPlanAsync(
                    otherOwnerId,
                    new PreparedCancelBrewPlan("xo-3", validHash, planId, 1L, null)
                )
            )
                .Error!
                .Kind
        );
        Assert.Equal(
            CommandFailureKind.NotFound,
            (
                await repo.RetryPlanAsync(
                    otherOwnerId,
                    new PreparedRetryBrewPlan("xo-4", validHash, planId, null, null, false)
                )
            )
                .Error!
                .Kind
        );
        Assert.Equal(
            CommandFailureKind.NotFound,
            (
                await repo.ArchivePlanAsync(
                    otherOwnerId,
                    new PreparedArchiveBrewPlan("xo-5", validHash, planId, 1L)
                )
            )
                .Error!
                .Kind
        );

        // Status, frozen, orphan-reservation, and stale concurrency guards
        var guardUow = new CapturingUnitOfWork();
        var guardPlan = SeedBasicPlan(guardUow, "Draft");
        var guardRepo = new BrewPlanLifecycleWriteRepository(
            guardUow,
            CreateDummyDbContext(fixedNow),
            new BrewVolumeAndEquipmentCalculator(),
            new FixedTimeProvider(fixedNow)
        );

        // Retry rejects non-Cancelled
        Assert.Equal(
            "Status",
            (
                await guardRepo.RetryPlanAsync(
                    ownerId,
                    new PreparedRetryBrewPlan("g-retry-draft", validHash, planId, null, null, false)
                )
            )
                .Error!
                .Field
        );

        // Cancel Draft with 0 reservations -> Cancelled; then Archive Draft works on a fresh Draft
        var cancelDraft = await guardRepo.CancelPlanAsync(
            ownerId,
            new PreparedCancelBrewPlan("g-cancel-draft", validHash, planId, 1L, "No time")
        );
        Assert.True(cancelDraft.IsSuccess);
        Assert.Empty(cancelDraft.Value!.ReleasedReservations);

        // Schedule & Cancel reject Cancelled; Confirm rejects non-Draft; stale version rejected
        Assert.Equal(
            "Status",
            (
                await guardRepo.SchedulePlanAsync(
                    ownerId,
                    new PreparedScheduleBrewPlan(
                        "g-sched-canc",
                        validHash,
                        planId,
                        2L,
                        "Unscheduled",
                        null,
                        null,
                        null
                    )
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "Status",
            (
                await guardRepo.ConfirmPlanAsync(
                    ownerId,
                    new PreparedConfirmBrewPlan("g-conf-canc", validHash, planId, 2L)
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "Status",
            (
                await guardRepo.CancelPlanAsync(
                    ownerId,
                    new PreparedCancelBrewPlan("g-canc-canc", validHash, planId, 2L, null)
                )
            )
                .Error!
                .Field
        );

        // Reset to Draft and test stale concurrency + orphan reservations -> InvalidData("Status") + Archive Draft
        guardPlan.Status = "Draft";
        Assert.Equal(
            "ExpectedConcurrencyVersion",
            (
                await guardRepo.SchedulePlanAsync(
                    ownerId,
                    new PreparedScheduleBrewPlan(
                        "g-stale",
                        validHash,
                        planId,
                        999L,
                        "Unscheduled",
                        null,
                        null,
                        null
                    )
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "ExpectedConcurrencyVersion",
            (
                await guardRepo.ConfirmPlanAsync(
                    ownerId,
                    new PreparedConfirmBrewPlan("g-stale-c", validHash, planId, 999L)
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "ExpectedConcurrencyVersion",
            (
                await guardRepo.CancelPlanAsync(
                    ownerId,
                    new PreparedCancelBrewPlan("g-stale-x", validHash, planId, 999L, null)
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "ExpectedConcurrencyVersion",
            (
                await guardRepo.ArchivePlanAsync(
                    ownerId,
                    new PreparedArchiveBrewPlan("g-stale-a", validHash, planId, 999L)
                )
            )
                .Error!
                .Field
        );

        // Started/frozen plan rejected by Schedule & Cancel
        guardPlan.Status = "Started";
        guardPlan.FrozenRevisionId = revision1Id;
        Assert.Equal(
            "Status",
            (
                await guardRepo.SchedulePlanAsync(
                    ownerId,
                    new PreparedScheduleBrewPlan(
                        "g-sched-start",
                        validHash,
                        planId,
                        2L,
                        "Unscheduled",
                        null,
                        null,
                        null
                    )
                )
            )
                .Error!
                .Field
        );
        Assert.Equal(
            "Status",
            (
                await guardRepo.CancelPlanAsync(
                    ownerId,
                    new PreparedCancelBrewPlan("g-canc-start", validHash, planId, 2L, null)
                )
            )
                .Error!
                .Field
        );

        // Draft with orphan reservation -> InvalidData("Status")
        guardPlan.Status = "Draft";
        guardPlan.FrozenRevisionId = null;
        guardUow.RegisterTable([
            new InventoryReservationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revision1Id,
                PlanIngredientId = Guid.NewGuid(),
                CanonicalIngredientId = maltCanonicalId,
                RequiredAmount = 100m,
                ReservedAmount = 0m,
                RequiredUnit = "g",
                Status = "Cancelled",
            },
        ]);
        var orphanErr = await guardRepo.ConfirmPlanAsync(
            ownerId,
            new PreparedConfirmBrewPlan("g-orphan", validHash, planId, 2L)
        );
        Assert.False(orphanErr.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, orphanErr.Error!.Kind);
        Assert.Equal("Status", orphanErr.Error.Field);

        // Archive Draft succeeds cleanly
        var archDraft = await guardRepo.ArchivePlanAsync(
            ownerId,
            new PreparedArchiveBrewPlan("g-arch-draft", validHash, planId, 2L)
        );
        Assert.True(archDraft.IsSuccess);
        Assert.Equal("Draft", archDraft.Value!.PlanDetails.Metadata.Status);
    }

    private static long ComputeOwnerPlanLockKey(Guid ownerId)
    {
        var hash = System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes($"brewbot:brew-plan:v1:{ownerId:N}")
        );
        return System.Buffers.Binary.BinaryPrimitives.ReadInt64BigEndian(hash);
    }

    private static BrewPlanRow SeedBasicPlan(CapturingUnitOfWork uow, string status)
    {
        var plan = new BrewPlanRow
        {
            Id = planId,
            UserId = ownerId,
            SourceRecipeVersionId = sourceRecipeVersionId,
            SourceRecipeName = "Source Recipe",
            Name = "Test Plan",
            Status = status,
            SchedulePrecision = "Unscheduled",
            CurrentRevisionId = revision1Id,
            ConcurrencyVersion = 1L,
            CreatedAt = fixedNow.AddDays(-1),
            UpdatedAt = fixedNow.AddDays(-1),
        };
        var rev = new BrewPlanRevisionRow
        {
            Id = revision1Id,
            UserId = ownerId,
            BrewPlanId = planId,
            SourceRecipeVersionId = sourceRecipeVersionId,
            RevisionNumber = 1,
            NameSnapshot = "Test Plan v1",
            TargetVolumeMl = 25000m,
            TargetVolumeBasis = "IntoFermenter",
            OperationId = Guid.NewGuid(),
            CreatedAt = fixedNow.AddDays(-1),
        };
        uow.RegisterTable([plan]);
        uow.RegisterTable([rev]);
        return plan;
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class CapturingUnitOfWork : IUnitOfWork
    {
        private readonly RepositoryTestUnitOfWork inner = new();
        private readonly Dictionary<Guid, string> capturedAuditJson = [];

        public List<(
            string? OpStatus,
            string? PlanStatus,
            int RevisionCount,
            int StepCount
        )> PhaseStates { get; } = [];

        public IReadOnlyList<object> AddedEntities => this.inner.AddedEntities;

        public void RegisterTable<T>(IEnumerable<T> rows)
            where T : class => this.inner.RegisterTable(rows);

        public IRepository<T> GetRepository<T>()
            where T : class => this.inner.GetRepository<T>();

        public IQueryable<T> GetTable<T>()
            where T : class
        {
            if (typeof(T) == typeof(DomainAuditRow))
            {
                this.RehydrateAudits();
            }

            var registered = this.inner.GetTable<T>().ToList();
            var added = this.inner.AddedEntities.OfType<T>();
            return registered.Concat(added).AsTestAsyncQueryable();
        }

        public void RehydrateAudits()
        {
            foreach (var audit in this.inner.AddedEntities.OfType<DomainAuditRow>())
            {
                if (this.capturedAuditJson.TryGetValue(audit.Id, out var json))
                {
                    audit.Details = JsonDocument.Parse(json);
                }
            }
        }

        public void OverrideAuditJson(Guid auditId, string json)
        {
            this.capturedAuditJson[auditId] = json;
            foreach (var audit in this.inner.AddedEntities.OfType<DomainAuditRow>())
            {
                if (audit.Id == auditId)
                {
                    audit.Details = JsonDocument.Parse(json);
                }
            }
        }

        public void Add<T>(T entity)
            where T : class => this.inner.Add(entity);

        public void AddRange<T>(IEnumerable<T> entities)
            where T : class => this.inner.AddRange(entities);

        public void Remove<T>(T entity)
            where T : class => this.inner.Remove(entity);

        public void RemoveRange<T>(IEnumerable<T> entities)
            where T : class => this.inner.RemoveRange(entities);

        public Task SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            var latestOp = this.inner.AddedEntities.OfType<DomainOperationRow>().LastOrDefault();
            var latestPlan = this.inner.AddedEntities.OfType<BrewPlanRow>().LastOrDefault();
            var revCount = this.inner.AddedEntities.OfType<BrewPlanRevisionRow>().Count();
            var stepCount = this.inner.AddedEntities.OfType<BrewPlanStepRow>().Count();
            this.PhaseStates.Add((latestOp?.Status, latestPlan?.Status, revCount, stepCount));

            foreach (var audit in this.inner.AddedEntities.OfType<DomainAuditRow>())
            {
                if (!this.capturedAuditJson.ContainsKey(audit.Id) && audit.Details is not null)
                {
                    var json = JsonSerializer.Serialize(audit.Details.RootElement);
                    this.capturedAuditJson[audit.Id] = json;
                }
            }

            return this.inner.SaveChangesAsync(cancellationToken);
        }

        public int CommitCallCount { get; private set; }
        public int RollbackCleanCallCount { get; private set; }

        public Task<IUnitOfWorkTransaction> BeginTransactionAsync(
            CancellationToken cancellationToken = default
        ) => Task.FromResult<IUnitOfWorkTransaction>(new CapturingTransaction(this));

        private sealed class CapturingTransaction(CapturingUnitOfWork owner)
            : IUnitOfWorkTransaction
        {
            public Task CommitAsync(CancellationToken cancellationToken = default)
            {
                owner.CommitCallCount++;
                return owner.SaveChangesAsync(cancellationToken);
            }

            public Task RollbackAsync(CancellationToken cancellationToken = default) =>
                Task.CompletedTask;

            public Task RollbackCleanAsync(CancellationToken cancellationToken = default)
            {
                owner.RollbackCleanCallCount++;
                return Task.CompletedTask;
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }

        public Task<T> ExecuteAsync<T>(
            Func<IUnitOfWorkScope, CancellationToken, Task<T>> action,
            CancellationToken cancellationToken = default
        ) => this.inner.ExecuteAsync(action, cancellationToken);

        public ValueTask DisposeAsync() => this.inner.DisposeAsync();
    }

    private sealed class TrackedBrewPlanUnitOfWork(BrewBotDbContext dbContext) : IUnitOfWork
    {
        private readonly Dictionary<Type, object> tables = new();

        public void RegisterTable<T>(IEnumerable<T> rows)
            where T : class => this.tables[typeof(T)] = rows.ToList();

        public IRepository<T> GetRepository<T>()
            where T : class => throw new NotSupportedException();

        public IQueryable<T> GetTable<T>()
            where T : class
        {
            if (this.tables.TryGetValue(typeof(T), out var table))
            {
                return ((List<T>)table).AsTestAsyncQueryable();
            }

            return Enumerable.Empty<T>().AsTestAsyncQueryable();
        }

        public void Add<T>(T entity)
            where T : class
        {
            dbContext.Add(entity);
            if (!this.tables.TryGetValue(typeof(T), out var obj))
            {
                var list = new List<T> { entity };
                this.tables[typeof(T)] = list;
            }
            else
            {
                ((List<T>)obj).Add(entity);
            }
        }

        public void AddRange<T>(IEnumerable<T> entities)
            where T : class
        {
            foreach (var e in entities)
            {
                this.Add(e);
            }
        }

        public void Remove<T>(T entity)
            where T : class => dbContext.Remove(entity);

        public void RemoveRange<T>(IEnumerable<T> entities)
            where T : class => dbContext.RemoveRange(entities);

        public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
            dbContext.SaveChangesAsync(cancellationToken);

        public Task<IUnitOfWorkTransaction> BeginTransactionAsync(
            CancellationToken cancellationToken = default
        ) => Task.FromResult<IUnitOfWorkTransaction>(new DummyTransaction(this));

        public Task<T> ExecuteAsync<T>(
            Func<IUnitOfWorkScope, CancellationToken, Task<T>> action,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        private sealed class DummyTransaction(TrackedBrewPlanUnitOfWork owner)
            : IUnitOfWorkTransaction
        {
            public Task CommitAsync(CancellationToken cancellationToken = default) =>
                owner.SaveChangesAsync(cancellationToken);

            public Task RollbackAsync(CancellationToken cancellationToken = default) =>
                Task.CompletedTask;

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    private sealed class SuppressSaveChangesInterceptor : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            eventData.Context!.ChangeTracker.AcceptAllChanges();
            return ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(1));
        }
    }

    private sealed class SuppressLockCommandInterceptor(List<long>? capturedLockKeys = null)
        : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            if (
                capturedLockKeys is not null
                && command.CommandText.Contains("pg_advisory_xact_lock", StringComparison.Ordinal)
                && command.Parameters.Count > 0
                && command.Parameters[0].Value is long lockKey
            )
            {
                capturedLockKeys.Add(lockKey);
            }

            return ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(0));
        }
    }

    private static BrewBotDbContext CreateDummyDbContext(
        DateTimeOffset now,
        List<long>? capturedLockKeys = null
    )
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(new SuppressOpenDbConnection())
            .AddInterceptors(new SuppressLockCommandInterceptor(capturedLockKeys))
            .Options;
        return OfflineAdvisoryLockTestFixture.AttachOfflineTransaction(
            new BrewBotDbContext(options, new FixedTimeProvider(now))
        );
    }

    private sealed class SuppressOpenDbConnection : DbConnection
    {
        [AllowNull]
        public override string ConnectionString { get; set; } =
            "Host=localhost;Database=unused;Username=unused;Password=synthetic";
        public override string Database => "unused";
        public override string DataSource => "localhost";
        public override string ServerVersion => "16.0";
        public override System.Data.ConnectionState State => System.Data.ConnectionState.Open;

        public override void ChangeDatabase(string databaseName) { }

        public override void Close() { }

        public override void Open() { }

        public override Task OpenAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        protected override DbTransaction BeginDbTransaction(
            System.Data.IsolationLevel isolationLevel
        ) => throw new NotSupportedException();

        protected override DbCommand CreateDbCommand() => new SuppressDbCommand(this);
    }

    private sealed class SuppressDbCommand(DbConnection connection) : DbCommand
    {
        private readonly SuppressParameterCollection parameters = new();

        [AllowNull]
        public override string CommandText { get; set; } = string.Empty;
        public override int CommandTimeout { get; set; }
        public override System.Data.CommandType CommandType { get; set; }
        public override bool DesignTimeVisible { get; set; }
        public override System.Data.UpdateRowSource UpdatedRowSource { get; set; }

        [AllowNull]
        protected override DbConnection DbConnection { get; set; } = connection;
        protected override DbParameterCollection DbParameterCollection => this.parameters;
        protected override DbTransaction? DbTransaction { get; set; }

        public override void Cancel() { }

        public override int ExecuteNonQuery() => 0;

        public override object? ExecuteScalar() => null;

        public override void Prepare() { }

        protected override DbParameter CreateDbParameter() => new SuppressDbParameter();

        protected override DbDataReader ExecuteDbDataReader(System.Data.CommandBehavior behavior) =>
            throw new NotSupportedException();
    }

    private sealed class SuppressDbParameter : DbParameter
    {
        public override System.Data.DbType DbType { get; set; }
        public override System.Data.ParameterDirection Direction { get; set; }
        public override bool IsNullable { get; set; }

        [AllowNull]
        public override string ParameterName { get; set; } = string.Empty;

        [AllowNull]
        public override string SourceColumn { get; set; } = string.Empty;
        public override object? Value { get; set; }
        public override bool SourceColumnNullMapping { get; set; }
        public override int Size { get; set; }

        public override void ResetDbType() { }
    }

    private sealed class SuppressParameterCollection : DbParameterCollection
    {
        private readonly List<object> items = [];
        public override int Count => this.items.Count;
        public override object SyncRoot => this.items;

        public override int Add(object value)
        {
            this.items.Add(value);
            return this.items.Count - 1;
        }

        public override void AddRange(Array values)
        {
            foreach (var v in values)
            {
                this.items.Add(v!);
            }
        }

        public override void Clear() => this.items.Clear();

        public override bool Contains(object value) => this.items.Contains(value);

        public override bool Contains(string value) => false;

        public override void CopyTo(Array array, int index) =>
            this.items.ToArray().CopyTo(array, index);

        public override System.Collections.IEnumerator GetEnumerator() =>
            this.items.GetEnumerator();

        public override int IndexOf(object value) => this.items.IndexOf(value);

        public override int IndexOf(string parameterName) => -1;

        public override void Insert(int index, object value) => this.items.Insert(index, value);

        public override void Remove(object value) => this.items.Remove(value);

        public override void RemoveAt(int index) => this.items.RemoveAt(index);

        public override void RemoveAt(string parameterName) { }

        protected override DbParameter GetParameter(int index) => (DbParameter)this.items[index];

        protected override DbParameter GetParameter(string parameterName) =>
            throw new NotSupportedException();

        protected override void SetParameter(int index, DbParameter value) =>
            this.items[index] = value;

        protected override void SetParameter(string parameterName, DbParameter value) { }
    }
}
