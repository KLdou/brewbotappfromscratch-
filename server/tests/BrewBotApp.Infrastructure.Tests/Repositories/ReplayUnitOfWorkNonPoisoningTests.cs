using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using BrewBotApp.Application.Account.Models.Commands;
using BrewBotApp.Application.Account.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Equipment.Models.Commands;
using BrewBotApp.Application.Equipment.Models.Results;
using BrewBotApp.Application.Inventory.Balances;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.WaterChemistry.Models.Commands;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class ReplayUnitOfWorkNonPoisoningTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid unrelatedUserId = Guid.Parse(
        "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa9"
    );
    private static readonly string validHash = new('a', 64);
    private static readonly DateTimeOffset fixedNow = new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Account_profile_replay_clean_scope_rolls_back_without_flush_and_keeps_uow_usable()
    {
        await using var db = CreateDummyDbContext();
        var session = new InMemorySession(db);
        var opId = Guid.NewGuid();
        using var auditDoc = RegisterAccountProfileReplay(session, opId);

        await using var uow = new EfUnitOfWork(session, TimeProvider.System);
        var repo = new AccountWriteRepository(uow, db, new FixedTimeProvider(fixedNow));

        var res = await repo.UpdateProfileAsync(
            ownerId,
            new PreparedAccountProfileUpdate(
                "k-prof",
                validHash,
                1L,
                AccountFieldPatch<string>.Set("Replayed")
            )
        );

        Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
        Assert.True(res.Value!.WasReplayed);
        Assert.Equal(opId, res.Value.OperationId);
        Assert.Equal("Replayed", res.Value.DisplayName);
        Assert.Equal(2L, res.Value.ProfileConcurrencyVersion);
        await AssertCleanRollbackAndUsableUowAsync(session, uow, db);
    }

    [Fact]
    public async Task Account_profile_replay_dirty_scope_rejects_without_flush_preserves_tracker_and_poisons_uow()
    {
        await using var db = CreateDummyDbContext();
        var unrelated = AttachModifiedUnrelatedUser(db, "Unsaved profile edit");
        var session = new InMemorySession(db);
        var opId = Guid.NewGuid();
        using var auditDoc = RegisterAccountProfileReplay(session, opId);

        await using var uow = new EfUnitOfWork(session, TimeProvider.System);
        var repo = new AccountWriteRepository(uow, db, new FixedTimeProvider(fixedNow));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repo.UpdateProfileAsync(
                ownerId,
                new PreparedAccountProfileUpdate(
                    "k-prof",
                    validHash,
                    1L,
                    AccountFieldPatch<string>.Set("Replayed")
                )
            )
        );

        await AssertDirtyRollbackPoisonedUowAsync(
            session,
            uow,
            db,
            unrelated,
            "Unsaved profile edit"
        );
    }

    [Fact]
    public async Task Account_profile_replay_clean_scope_allows_subsequent_repository_command_in_same_scope()
    {
        await using var db = CreateDummyDbContext();
        var session = new InMemorySession(db);
        var opId = Guid.NewGuid();
        using var auditDoc = RegisterAccountProfileReplay(session, opId);
        var ownerUser = new AppUserRow
        {
            Id = ownerId,
            DisplayName = "Replayed",
            CreatedAt = fixedNow.AddDays(-2),
            UpdatedAt = fixedNow.AddDays(-1),
            ConcurrencyVersion = 2L,
        };
        session.RegisterTable([ownerUser]);

        await using var uow = new EfUnitOfWork(session, TimeProvider.System);
        var repo = new AccountWriteRepository(uow, db, new FixedTimeProvider(fixedNow));

        var replayRes = await repo.UpdateProfileAsync(
            ownerId,
            new PreparedAccountProfileUpdate(
                "k-prof",
                validHash,
                1L,
                AccountFieldPatch<string>.Set("Replayed")
            )
        );

        Assert.True(replayRes.IsSuccess, $"Unexpected error: {replayRes.Error}");
        Assert.True(replayRes.Value!.WasReplayed);
        Assert.Equal(opId, replayRes.Value.OperationId);
        Assert.Equal(1, session.BeginCount);
        Assert.Equal(0, session.FlushCount);
        Assert.Equal(0, session.CommitCount);
        Assert.Equal(1, session.RollbackCount);

        // A real second repository write command in the same clean scope must succeed and commit.
        var secondRes = await repo.UpdateProfileAsync(
            ownerId,
            new PreparedAccountProfileUpdate(
                "k-prof-second",
                validHash,
                2L,
                AccountFieldPatch<string>.Set("Updated After Replay")
            )
        );

        Assert.True(secondRes.IsSuccess, $"Unexpected error: {secondRes.Error}");
        Assert.False(secondRes.Value!.WasReplayed);
        Assert.Equal("Updated After Replay", secondRes.Value.DisplayName);
        Assert.Equal(3L, secondRes.Value.ProfileConcurrencyVersion);
        Assert.Equal(2, session.BeginCount);
        Assert.Equal(1, session.FlushCount);
        Assert.Equal(1, session.CommitCount);
        Assert.Equal(1, session.RollbackCount);
        Assert.Equal("Updated After Replay", ownerUser.DisplayName);
        Assert.Equal(3L, ownerUser.ConcurrencyVersion);
    }

    [Fact]
    public async Task Account_profile_replay_dirty_scope_with_disabled_AutoDetectChanges_rejects_without_flush_preserves_setting_and_poisons_uow()
    {
        await using var db = CreateDummyDbContext();
        db.ChangeTracker.AutoDetectChangesEnabled = false;
        var unrelated = new AppUserRow
        {
            Id = unrelatedUserId,
            DisplayName = "Original Name",
            CreatedAt = fixedNow.AddDays(-2),
            UpdatedAt = fixedNow.AddDays(-2),
            ConcurrencyVersion = 1L,
        };
        db.Attach(unrelated);
        unrelated.DisplayName = "Hidden unsaved profile edit";

        var session = new InMemorySession(db);
        var opId = Guid.NewGuid();
        using var auditDoc = RegisterAccountProfileReplay(session, opId);

        await using var uow = new EfUnitOfWork(session, TimeProvider.System);
        var repo = new AccountWriteRepository(uow, db, new FixedTimeProvider(fixedNow));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repo.UpdateProfileAsync(
                ownerId,
                new PreparedAccountProfileUpdate(
                    "k-prof",
                    validHash,
                    1L,
                    AccountFieldPatch<string>.Set("Replayed")
                )
            )
        );

        Assert.Equal(
            "Cannot cleanly roll back a transaction with pending or flushed changes, or after a fault.",
            ex.Message
        );
        Assert.False(db.ChangeTracker.AutoDetectChangesEnabled);
        Assert.Equal(1, session.BeginCount);
        Assert.Equal(0, session.FlushCount);
        Assert.Equal(0, session.CommitCount);
        Assert.Equal(1, session.RollbackCount);
        Assert.Equal(1, session.DisposeTransactionCount);
        Assert.Empty(session.AddedEntities);
        Assert.Empty(session.RemovedEntities);

        // Pending tracker edit must be preserved without flushing or clearing.
        Assert.Equal("Hidden unsaved profile edit", unrelated.DisplayName);
        Assert.Equal(EntityState.Modified, db.Entry(unrelated).State);
        Assert.True(db.ChangeTracker.HasChanges());

        // Poisoned UoW rejects subsequent SaveChangesAsync and BeginTransactionAsync while disabled...
        var saveWhileDisabled = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            uow.SaveChangesAsync()
        );
        Assert.Equal(
            "The Unit of Work has failed and cannot be reused.",
            saveWhileDisabled.Message
        );
        var beginWhileDisabled = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            uow.BeginTransactionAsync()
        );
        Assert.Equal(
            "The Unit of Work has failed and cannot be reused.",
            beginWhileDisabled.Message
        );

        // ...and stays poisoned even after AutoDetectChangesEnabled is re-enabled.
        db.ChangeTracker.AutoDetectChangesEnabled = true;
        var saveAfterReenable = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            uow.SaveChangesAsync()
        );
        Assert.Equal(
            "The Unit of Work has failed and cannot be reused.",
            saveAfterReenable.Message
        );
        var beginAfterReenable = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            uow.BeginTransactionAsync()
        );
        Assert.Equal(
            "The Unit of Work has failed and cannot be reused.",
            beginAfterReenable.Message
        );
        Assert.Equal(0, session.FlushCount);
        Assert.Equal(0, session.CommitCount);
    }

    [Fact]
    public async Task Account_profile_replay_clean_scope_with_disabled_AutoDetectChanges_rolls_back_preserves_setting_and_keeps_uow_usable()
    {
        await using var db = CreateDummyDbContext();
        db.ChangeTracker.AutoDetectChangesEnabled = false;
        var unrelated = new AppUserRow
        {
            Id = unrelatedUserId,
            DisplayName = "Original Name",
            CreatedAt = fixedNow.AddDays(-2),
            UpdatedAt = fixedNow.AddDays(-2),
            ConcurrencyVersion = 1L,
        };
        db.Attach(unrelated);

        var session = new InMemorySession(db);
        var opId = Guid.NewGuid();
        using var auditDoc = RegisterAccountProfileReplay(session, opId);

        await using var uow = new EfUnitOfWork(session, TimeProvider.System);
        var repo = new AccountWriteRepository(uow, db, new FixedTimeProvider(fixedNow));

        var res = await repo.UpdateProfileAsync(
            ownerId,
            new PreparedAccountProfileUpdate(
                "k-prof",
                validHash,
                1L,
                AccountFieldPatch<string>.Set("Replayed")
            )
        );

        Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
        Assert.True(res.Value!.WasReplayed);
        Assert.Equal(opId, res.Value.OperationId);
        Assert.Equal("Replayed", res.Value.DisplayName);
        Assert.Equal(2L, res.Value.ProfileConcurrencyVersion);
        Assert.False(db.ChangeTracker.AutoDetectChangesEnabled);
        Assert.Equal(EntityState.Unchanged, db.Entry(unrelated).State);
        await AssertCleanRollbackAndUsableUowAsync(session, uow, db);
        Assert.False(db.ChangeTracker.AutoDetectChangesEnabled);
    }

    [Fact]
    public async Task Account_settings_replay_clean_scope_rolls_back_without_flush_and_keeps_uow_usable()
    {
        await using var db = CreateDummyDbContext();
        var session = new InMemorySession(db);
        var opId = Guid.NewGuid();
        var settingsId = Guid.NewGuid();
        using var auditDoc = RegisterAccountSettingsReplay(session, opId, settingsId);

        await using var uow = new EfUnitOfWork(session, TimeProvider.System);
        var repo = new AccountWriteRepository(uow, db, new FixedTimeProvider(fixedNow));

        var res = await repo.UpdateSettingsAsync(
            ownerId,
            CreatePreparedAccountSettingsUpdate("k-settings")
        );

        Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
        Assert.True(res.Value!.WasReplayed);
        Assert.Equal(opId, res.Value.OperationId);
        Assert.Equal(settingsId, res.Value.Settings.Id);
        await AssertCleanRollbackAndUsableUowAsync(session, uow, db);
    }

    [Fact]
    public async Task Account_settings_replay_dirty_scope_rejects_without_flush_preserves_tracker_and_poisons_uow()
    {
        await using var db = CreateDummyDbContext();
        var unrelated = AttachModifiedUnrelatedUser(db, "Unsaved settings edit");
        var session = new InMemorySession(db);
        var opId = Guid.NewGuid();
        var settingsId = Guid.NewGuid();
        using var auditDoc = RegisterAccountSettingsReplay(session, opId, settingsId);

        await using var uow = new EfUnitOfWork(session, TimeProvider.System);
        var repo = new AccountWriteRepository(uow, db, new FixedTimeProvider(fixedNow));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repo.UpdateSettingsAsync(ownerId, CreatePreparedAccountSettingsUpdate("k-settings"))
        );

        await AssertDirtyRollbackPoisonedUowAsync(
            session,
            uow,
            db,
            unrelated,
            "Unsaved settings edit"
        );
    }

    [Theory]
    [InlineData(0)]
    [InlineData(86401)]
    public async Task Account_settings_invalid_retained_repeat_seconds_clean_scope_rolls_back_and_allows_explicit_repair_on_same_uow(
        int retainedRepeatSeconds
    )
    {
        await using var db = CreateDummyDbContext();
        var session = new InMemorySession(db);
        var settings = RegisterAccountSettingsIntervalFixture(session, retainedRepeatSeconds);

        await using var uow = new EfUnitOfWork(session, TimeProvider.System);
        var repo = new AccountWriteRepository(uow, db, new FixedTimeProvider(fixedNow));

        var refusal = await repo.UpdateSettingsAsync(
            ownerId,
            CreatePreparedAccountSettingsUpdate("k-settings-invalid-retained")
        );

        Assert.False(refusal.IsSuccess);
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidData, "RepeatSeconds"),
            refusal.Error
        );
        Assert.Equal(retainedRepeatSeconds, settings.RepeatSeconds);
        Assert.Equal("ru", settings.Language);
        Assert.Equal(1L, settings.ConcurrencyVersion);
        Assert.Equal(1, session.BeginCount);
        Assert.Equal(0, session.FlushCount);
        Assert.Equal(0, session.CommitCount);
        Assert.Equal(1, session.RollbackCount);
        Assert.Equal(1, session.DisposeTransactionCount);
        Assert.Empty(session.AddedEntities);
        Assert.Empty(session.RemovedEntities);
        Assert.False(db.ChangeTracker.HasChanges());

        var repair = await repo.UpdateSettingsAsync(
            ownerId,
            CreatePreparedAccountSettingsUpdate(
                "k-settings-repair",
                AccountFieldPatch<int?>.Set(300)
            )
        );

        Assert.True(repair.IsSuccess, $"Unexpected error: {repair.Error}");
        Assert.False(repair.Value!.WasReplayed);
        Assert.False(repair.Value.WasCreated);
        Assert.Equal(300, repair.Value.Settings.RepeatSeconds);
        Assert.Equal("en", repair.Value.Settings.Language);
        Assert.Equal(2L, repair.Value.Settings.ConcurrencyVersion);
        Assert.Equal(300, settings.RepeatSeconds);
        Assert.Equal("en", settings.Language);
        Assert.Equal(2L, settings.ConcurrencyVersion);
        Assert.Equal(2, session.BeginCount);
        Assert.Equal(1, session.FlushCount);
        Assert.Equal(1, session.CommitCount);
        Assert.Equal(1, session.RollbackCount);
        Assert.Equal(2, session.DisposeTransactionCount);
        Assert.Single(session.AddedEntities.OfType<DomainOperationRow>());
        Assert.Single(session.AddedEntities.OfType<DomainAuditRow>());
        Assert.Empty(session.RemovedEntities);
    }

    [Fact]
    public async Task Account_settings_invalid_retained_repeat_seconds_dirty_scope_rejects_clean_rollback_preserves_tracker_and_poisons_uow()
    {
        await using var db = CreateDummyDbContext();
        var unrelated = AttachModifiedUnrelatedUser(db, "Unsaved interval edit");
        var session = new InMemorySession(db);
        var settings = RegisterAccountSettingsIntervalFixture(session, 0);

        await using var uow = new EfUnitOfWork(session, TimeProvider.System);
        var repo = new AccountWriteRepository(uow, db, new FixedTimeProvider(fixedNow));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repo.UpdateSettingsAsync(
                ownerId,
                CreatePreparedAccountSettingsUpdate("k-settings-invalid-dirty")
            )
        );

        Assert.Equal(
            "Cannot cleanly roll back a transaction with pending or flushed changes, or after a fault.",
            ex.Message
        );
        Assert.Equal(0, settings.RepeatSeconds);
        Assert.Equal("ru", settings.Language);
        Assert.Equal(1L, settings.ConcurrencyVersion);
        await AssertDirtyRollbackPoisonedUowAsync(
            session,
            uow,
            db,
            unrelated,
            "Unsaved interval edit"
        );
    }

    [Fact]
    public async Task Account_settings_invalid_retained_repeat_seconds_faulted_session_rejects_clean_rollback_and_poisons_uow()
    {
        await using var db = CreateDummyDbContext();
        var session = new InMemorySession(db) { FaultOnSettingsRead = true };
        var settings = RegisterAccountSettingsIntervalFixture(session, 0);

        await using var uow = new EfUnitOfWork(session, TimeProvider.System);
        var repo = new AccountWriteRepository(uow, db, new FixedTimeProvider(fixedNow));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repo.UpdateSettingsAsync(
                ownerId,
                CreatePreparedAccountSettingsUpdate("k-settings-invalid-fault")
            )
        );

        Assert.Equal("The Unit of Work has failed and cannot be reused.", ex.Message);
        Assert.Equal(0, settings.RepeatSeconds);
        Assert.Equal("ru", settings.Language);
        Assert.Equal(1L, settings.ConcurrencyVersion);
        Assert.Equal(1, session.BeginCount);
        Assert.Equal(0, session.FlushCount);
        Assert.Equal(0, session.CommitCount);
        Assert.Equal(1, session.RollbackCount);
        Assert.Equal(1, session.DisposeTransactionCount);
        Assert.Empty(session.AddedEntities);
        Assert.Empty(session.RemovedEntities);
        await Assert.ThrowsAsync<InvalidOperationException>(() => uow.SaveChangesAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => uow.BeginTransactionAsync());
        Assert.Equal(0, session.FlushCount);
        Assert.Equal(0, session.CommitCount);
    }

    [Fact]
    public async Task Account_settings_invalid_retained_repeat_seconds_rollback_failure_is_not_swallowed_and_poisons_uow()
    {
        await using var db = CreateDummyDbContext();
        var rollbackFailure = new InvalidOperationException("Simulated rollback failure");
        var session = new InMemorySession(db) { RollbackFailure = rollbackFailure };
        var settings = RegisterAccountSettingsIntervalFixture(session, 0);

        await using var uow = new EfUnitOfWork(session, TimeProvider.System);
        var repo = new AccountWriteRepository(uow, db, new FixedTimeProvider(fixedNow));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repo.UpdateSettingsAsync(
                ownerId,
                CreatePreparedAccountSettingsUpdate("k-settings-invalid-rollback-failure")
            )
        );

        Assert.Same(rollbackFailure, ex);
        Assert.Equal(0, settings.RepeatSeconds);
        Assert.Equal("ru", settings.Language);
        Assert.Equal(1L, settings.ConcurrencyVersion);
        Assert.Equal(1, session.BeginCount);
        Assert.Equal(0, session.FlushCount);
        Assert.Equal(0, session.CommitCount);
        Assert.Equal(1, session.RollbackCount);
        Assert.Equal(1, session.DisposeTransactionCount);
        Assert.Empty(session.AddedEntities);
        Assert.Empty(session.RemovedEntities);
        await Assert.ThrowsAsync<InvalidOperationException>(() => uow.SaveChangesAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => uow.BeginTransactionAsync());
        Assert.Equal(0, session.FlushCount);
        Assert.Equal(0, session.CommitCount);
    }

    [Fact]
    public async Task Equipment_create_replay_clean_scope_rolls_back_without_flush_and_keeps_uow_usable()
    {
        await using var db = CreateDummyDbContext();
        var session = new InMemorySession(db);
        var opId = Guid.NewGuid();
        var equipmentId = Guid.NewGuid();
        using var auditDoc = RegisterEquipmentCreateReplay(session, opId, equipmentId);

        await using var uow = new EfUnitOfWork(session, TimeProvider.System);
        var repo = new EquipmentWriteRepository(uow, db, new FixedTimeProvider(fixedNow));

        var res = await repo.CreateEquipmentAsync(ownerId, CreatePreparedEquipment("k-eq"));

        Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
        Assert.True(res.Value!.WasReplayed);
        Assert.Equal(opId, res.Value.OperationId);
        Assert.Equal(equipmentId, res.Value.Equipment.Equipment.EquipmentId);
        await AssertCleanRollbackAndUsableUowAsync(session, uow, db);
    }

    [Fact]
    public async Task Equipment_create_replay_dirty_scope_rejects_without_flush_preserves_tracker_and_poisons_uow()
    {
        await using var db = CreateDummyDbContext();
        var unrelated = AttachModifiedUnrelatedUser(db, "Unsaved equipment edit");
        var session = new InMemorySession(db);
        var opId = Guid.NewGuid();
        var equipmentId = Guid.NewGuid();
        using var auditDoc = RegisterEquipmentCreateReplay(session, opId, equipmentId);

        await using var uow = new EfUnitOfWork(session, TimeProvider.System);
        var repo = new EquipmentWriteRepository(uow, db, new FixedTimeProvider(fixedNow));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repo.CreateEquipmentAsync(ownerId, CreatePreparedEquipment("k-eq"))
        );

        await AssertDirtyRollbackPoisonedUowAsync(
            session,
            uow,
            db,
            unrelated,
            "Unsaved equipment edit"
        );
    }

    [Theory]
    [InlineData(RecordInventoryWasteStatus.InsufficientPhysicalStock)]
    [InlineData(RecordInventoryWasteStatus.ConfirmationRequired)]
    public async Task Inventory_waste_non_mutating_outcomes_clean_scope_roll_back_without_flush_and_keep_uow_usable(
        RecordInventoryWasteStatus expectedStatus
    )
    {
        await using var db = CreateDummyDbContext();
        var session = new InMemorySession(db);
        var item = RegisterWasteNonMutatingFixture(session, expectedStatus);

        await using var uow = new EfUnitOfWork(session, TimeProvider.System);
        var repo = new InventoryWasteRepository(uow, db, new FixedTimeProvider(fixedNow));

        var amount =
            expectedStatus == RecordInventoryWasteStatus.InsufficientPhysicalStock ? 80m : 20m;
        var res = await repo.RecordWasteAsync(
            ownerId,
            new PreparedInventoryWaste(
                "k-waste",
                validHash,
                item.Id,
                amount,
                "g",
                1L,
                InventoryWasteIntent.Requested,
                "Spoiled",
                OccurredAt: null
            )
        );

        Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
        Assert.Equal(expectedStatus, res.Value!.Status);
        Assert.Equal(50m, item.CurrentAmount);
        Assert.Equal(1L, item.ConcurrencyVersion);
        await AssertCleanRollbackAndUsableUowAsync(session, uow, db);
    }

    [Theory]
    [InlineData(RecordInventoryWasteStatus.InsufficientPhysicalStock)]
    [InlineData(RecordInventoryWasteStatus.ConfirmationRequired)]
    public async Task Inventory_waste_non_mutating_outcomes_dirty_scope_reject_without_flush_preserve_tracker_and_poison_uow(
        RecordInventoryWasteStatus expectedStatus
    )
    {
        await using var db = CreateDummyDbContext();
        var unrelated = AttachModifiedUnrelatedUser(db, "Unsaved waste non-mutating edit");
        var session = new InMemorySession(db);
        var item = RegisterWasteNonMutatingFixture(session, expectedStatus);

        await using var uow = new EfUnitOfWork(session, TimeProvider.System);
        var repo = new InventoryWasteRepository(uow, db, new FixedTimeProvider(fixedNow));

        var amount =
            expectedStatus == RecordInventoryWasteStatus.InsufficientPhysicalStock ? 80m : 20m;
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repo.RecordWasteAsync(
                ownerId,
                new PreparedInventoryWaste(
                    "k-waste",
                    validHash,
                    item.Id,
                    amount,
                    "g",
                    1L,
                    InventoryWasteIntent.Requested,
                    "Spoiled",
                    OccurredAt: null
                )
            )
        );

        Assert.Equal(50m, item.CurrentAmount);
        Assert.Equal(1L, item.ConcurrencyVersion);
        await AssertDirtyRollbackPoisonedUowAsync(
            session,
            uow,
            db,
            unrelated,
            "Unsaved waste non-mutating edit"
        );
    }

    [Fact]
    public async Task Inventory_waste_replay_clean_scope_rolls_back_without_flush_and_keeps_uow_usable()
    {
        await using var db = CreateDummyDbContext();
        var session = new InMemorySession(db);
        var opId = Guid.NewGuid();
        var packageId = Guid.NewGuid();
        using var auditDoc = RegisterWasteReplayFixture(session, opId, packageId, out var item);

        await using var uow = new EfUnitOfWork(session, TimeProvider.System);
        var repo = new InventoryWasteRepository(uow, db, new FixedTimeProvider(fixedNow));

        var res = await repo.RecordWasteAsync(
            ownerId,
            new PreparedInventoryWaste(
                "k-waste-replay",
                validHash,
                packageId,
                10m,
                "g",
                1L,
                InventoryWasteIntent.Requested,
                "Spoiled",
                OccurredAt: null
            )
        );

        Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
        Assert.True(res.Value!.WasReplayed);
        Assert.Equal(RecordInventoryWasteStatus.Committed, res.Value.Status);
        Assert.Equal(40m, item.CurrentAmount);
        Assert.Equal(2L, item.ConcurrencyVersion);
        await AssertCleanRollbackAndUsableUowAsync(session, uow, db);
    }

    [Fact]
    public async Task Inventory_waste_replay_dirty_scope_rejects_without_flush_preserves_tracker_and_poisons_uow()
    {
        await using var db = CreateDummyDbContext();
        var unrelated = AttachModifiedUnrelatedUser(db, "Unsaved waste replay edit");
        var session = new InMemorySession(db);
        var opId = Guid.NewGuid();
        var packageId = Guid.NewGuid();
        using var auditDoc = RegisterWasteReplayFixture(session, opId, packageId, out var item);

        await using var uow = new EfUnitOfWork(session, TimeProvider.System);
        var repo = new InventoryWasteRepository(uow, db, new FixedTimeProvider(fixedNow));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repo.RecordWasteAsync(
                ownerId,
                new PreparedInventoryWaste(
                    "k-waste-replay",
                    validHash,
                    packageId,
                    10m,
                    "g",
                    1L,
                    InventoryWasteIntent.Requested,
                    "Spoiled",
                    OccurredAt: null
                )
            )
        );

        Assert.Equal(40m, item.CurrentAmount);
        Assert.Equal(2L, item.ConcurrencyVersion);
        await AssertDirtyRollbackPoisonedUowAsync(
            session,
            uow,
            db,
            unrelated,
            "Unsaved waste replay edit"
        );
    }

    [Fact]
    public async Task Water_profile_archive_replay_clean_scope_rolls_back_without_flush_and_keeps_uow_usable()
    {
        await using var db = CreateDummyDbContext();
        var session = new InMemorySession(db);
        var opId = Guid.NewGuid();
        var profileId = Guid.NewGuid();
        using var auditDoc = RegisterWaterProfileArchiveReplay(session, opId, profileId);

        await using var uow = new EfUnitOfWork(session, TimeProvider.System);
        var repo = new WaterProfileWriteRepository(uow, db, new FixedTimeProvider(fixedNow));

        var res = await repo.ArchiveProfileAsync(
            ownerId,
            new PreparedArchiveWaterProfile("k-wp", validHash, profileId, 1L, null)
        );

        Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
        Assert.True(res.Value!.WasReplayed);
        Assert.Equal(opId, res.Value.OperationId);
        Assert.Equal(profileId, res.Value.WaterProfileId);
        await AssertCleanRollbackAndUsableUowAsync(session, uow, db);
    }

    [Fact]
    public async Task Inventory_receipt_replay_clean_scope_rolls_back_without_flush_and_keeps_uow_usable()
    {
        await using var db = CreateDummyDbContext();
        var session = new InMemorySession(db);
        var opId = Guid.NewGuid();
        var packageId = Guid.NewGuid();
        var txId = Guid.NewGuid();
        RegisterReceiptReplayFixture(session, opId, packageId, txId);

        await using var uow = new EfUnitOfWork(session, TimeProvider.System);
        var repo = new InventoryReceiptRepository(uow, db, new FixedTimeProvider(fixedNow));

        var res = await repo.RecordReceiptAsync(
            ownerId,
            new PreparedInventoryReceipt(
                "k-receipt",
                validHash,
                "Cascade",
                100m,
                "g",
                null,
                "Hop",
                null
            )
        );

        Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
        Assert.True(res.Value!.WasReplayed);
        Assert.Equal(opId, res.Value.OperationId);
        Assert.Equal(packageId, res.Value.InventoryItemId);
        Assert.Equal(txId, res.Value.InventoryTransactionId);
        await AssertCleanRollbackAndUsableUowAsync(session, uow, db);
    }

    private static AppUserRow AttachModifiedUnrelatedUser(
        BrewBotDbContext db,
        string modifiedDisplayName
    )
    {
        var unrelated = new AppUserRow
        {
            Id = unrelatedUserId,
            DisplayName = "Original Name",
            CreatedAt = fixedNow.AddDays(-2),
            UpdatedAt = fixedNow.AddDays(-2),
            ConcurrencyVersion = 1L,
        };
        db.Attach(unrelated);
        unrelated.DisplayName = modifiedDisplayName;
        Assert.Equal(EntityState.Modified, db.Entry(unrelated).State);
        Assert.True(db.ChangeTracker.HasChanges());
        return unrelated;
    }

    private static async Task AssertCleanRollbackAndUsableUowAsync(
        InMemorySession session,
        EfUnitOfWork uow,
        BrewBotDbContext db
    )
    {
        Assert.Equal(1, session.BeginCount);
        Assert.Equal(0, session.FlushCount);
        Assert.Equal(0, session.CommitCount);
        Assert.Equal(1, session.RollbackCount);
        Assert.Equal(1, session.DisposeTransactionCount);
        Assert.Empty(session.AddedEntities);
        Assert.Empty(session.RemovedEntities);
        Assert.False(db.ChangeTracker.HasChanges());

        // Subsequent SaveChangesAsync and transaction on the same scoped UoW must succeed.
        await uow.SaveChangesAsync();
        Assert.Equal(1, session.FlushCount);

        await using var nextTx = await uow.BeginTransactionAsync();
        await nextTx.CommitAsync();
        Assert.Equal(2, session.BeginCount);
        Assert.Equal(2, session.FlushCount);
        Assert.Equal(1, session.CommitCount);
    }

    private static async Task AssertDirtyRollbackPoisonedUowAsync(
        InMemorySession session,
        EfUnitOfWork uow,
        BrewBotDbContext db,
        AppUserRow unrelatedUser,
        string expectedDirtyName
    )
    {
        Assert.Equal(1, session.BeginCount);
        Assert.Equal(0, session.FlushCount);
        Assert.Equal(0, session.CommitCount);
        Assert.Equal(1, session.RollbackCount);
        Assert.Equal(1, session.DisposeTransactionCount);
        Assert.Empty(session.AddedEntities);
        Assert.Empty(session.RemovedEntities);

        // Pending changes in tracker must remain intact (not cleared or flushed).
        Assert.True(db.ChangeTracker.HasChanges());
        Assert.Equal(EntityState.Modified, db.Entry(unrelatedUser).State);
        Assert.Equal(expectedDirtyName, unrelatedUser.DisplayName);

        // UoW must be poisoned for subsequent SaveChangesAsync and BeginTransactionAsync.
        await Assert.ThrowsAsync<InvalidOperationException>(() => uow.SaveChangesAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => uow.BeginTransactionAsync());
        Assert.Equal(0, session.FlushCount);
        Assert.Equal(0, session.CommitCount);
    }

    private static JsonDocument RegisterAccountProfileReplay(InMemorySession session, Guid opId)
    {
        session.RegisterTable([
            new DomainOperationRow
            {
                Id = opId,
                UserId = ownerId,
                Kind = "UpdateAccountProfile",
                IdempotencyKey = "k-prof",
                RequestHash = validHash,
                Status = "Committed",
                CommittedAt = fixedNow,
                CreatedAt = fixedNow,
                UpdatedAt = fixedNow,
                ConcurrencyVersion = 1L,
            },
        ]);
        var auditDoc = AccountProfileAuditSnapshot.CreateAuditDetails(
            ownerId,
            "Replayed",
            2L,
            fixedNow
        );
        session.RegisterTable([
            new DomainAuditRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OperationId = opId,
                EntityKind = "AppUser",
                EntityId = ownerId,
                Action = "AccountProfileUpdated",
                Details = auditDoc,
                CreatedAt = fixedNow,
            },
        ]);
        return auditDoc;
    }

    private static JsonDocument RegisterAccountSettingsReplay(
        InMemorySession session,
        Guid opId,
        Guid settingsId
    )
    {
        session.RegisterTable([
            new DomainOperationRow
            {
                Id = opId,
                UserId = ownerId,
                Kind = "UpdateAccountSettings",
                IdempotencyKey = "k-settings",
                RequestHash = validHash,
                Status = "Committed",
                CommittedAt = fixedNow,
                CreatedAt = fixedNow,
                UpdatedAt = fixedNow,
                ConcurrencyVersion = 1L,
            },
        ]);
        var auditDoc = AccountSettingsAuditSnapshot.CreateAuditDetails(
            new AccountSettingsDetails(
                settingsId,
                "UTC",
                "en",
                "Metric",
                "SG",
                null,
                null,
                null,
                false,
                300,
                fixedNow,
                fixedNow,
                2L
            ),
            wasCreated: false
        );
        session.RegisterTable([
            new DomainAuditRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OperationId = opId,
                EntityKind = "UserSettings",
                EntityId = settingsId,
                Action = "AccountSettingsUpdated",
                Details = auditDoc,
                CreatedAt = fixedNow,
            },
        ]);
        return auditDoc;
    }

    private static UserSettingsRow RegisterAccountSettingsIntervalFixture(
        InMemorySession session,
        int repeatSeconds
    )
    {
        session.RegisterTable([
            new AppUserRow
            {
                Id = ownerId,
                DisplayName = "Brewer",
                CreatedAt = fixedNow.AddDays(-2),
                UpdatedAt = fixedNow.AddDays(-1),
                ConcurrencyVersion = 1L,
            },
        ]);
        var settings = new UserSettingsRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            TimeZone = "UTC",
            Language = "ru",
            UnitSystem = "Metric",
            DensityUnit = "SG",
            RemindersEnabled = true,
            RepeatSeconds = repeatSeconds,
            CreatedAt = fixedNow.AddDays(-2),
            UpdatedAt = fixedNow.AddDays(-1),
            ConcurrencyVersion = 1L,
        };
        session.RegisterTable([settings]);
        return settings;
    }

    private static PreparedAccountSettingsUpdate CreatePreparedAccountSettingsUpdate(
        string key,
        AccountFieldPatch<int?> repeatSeconds = default
    ) =>
        new(
            key,
            validHash,
            ExpectedConcurrencyVersion: 1L,
            TimeZone: default,
            Language: AccountFieldPatch<string>.Set("en"),
            UnitSystem: default,
            DensityUnit: default,
            DensityMethod: default,
            DefaultDensityDeviceId: default,
            RemindersEnabled: default,
            RepeatSeconds: repeatSeconds
        );

    private static JsonDocument RegisterEquipmentCreateReplay(
        InMemorySession session,
        Guid opId,
        Guid equipmentId
    )
    {
        session.RegisterTable([
            new DomainOperationRow
            {
                Id = opId,
                UserId = ownerId,
                Kind = "CreateEquipment",
                IdempotencyKey = "k-eq",
                RequestHash = validHash,
                Status = "Committed",
                CommittedAt = fixedNow,
                CreatedAt = fixedNow,
                UpdatedAt = fixedNow,
                ConcurrencyVersion = 1L,
            },
        ]);
        var auditDoc = EquipmentAuditSnapshots.CreateEquipmentDetailsAudit(
            new EquipmentDetails(
                new EquipmentSummary(
                    equipmentId,
                    "Kettle",
                    "Kettle",
                    "Unknown",
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    fixedNow,
                    fixedNow,
                    null
                ),
                null,
                null,
                1L,
                [],
                null
            )
        );
        session.RegisterTable([
            new DomainAuditRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OperationId = opId,
                EntityKind = "Equipment",
                Action = "EquipmentCreated",
                Details = auditDoc,
                CreatedAt = fixedNow,
            },
        ]);
        return auditDoc;
    }

    private static PreparedCreateEquipment CreatePreparedEquipment(string key) =>
        new(
            key,
            validHash,
            "Kettle",
            "Kettle",
            "Unknown",
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            []
        );

    private static InventoryItemRow RegisterWasteNonMutatingFixture(
        InMemorySession session,
        RecordInventoryWasteStatus expectedStatus
    )
    {
        var packageId = Guid.NewGuid();
        var canonicalId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        var item = new InventoryItemRow
        {
            Id = packageId,
            UserId = ownerId,
            CanonicalIngredientId = canonicalId,
            OriginalName = "Cascade",
            InitialAmount = 100m,
            CurrentAmount = 50m,
            InitialUnit = "g",
            PackageState = "Open",
            CreatedAt = fixedNow.AddDays(-1),
            UpdatedAt = fixedNow.AddDays(-1),
            ConcurrencyVersion = 1L,
        };
        session.RegisterTable([item]);

        if (expectedStatus == RecordInventoryWasteStatus.ConfirmationRequired)
        {
            session.RegisterTable([
                new InventoryReservationRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    BrewPlanId = planId,
                    InventoryItemId = packageId,
                    CanonicalIngredientId = canonicalId,
                    ReservedAmount = 40m,
                    RequiredUnit = "g",
                    Status = "Active",
                    CreatedAt = fixedNow.AddHours(-1),
                    UpdatedAt = fixedNow.AddHours(-1),
                    ConcurrencyVersion = 1L,
                },
            ]);
            session.RegisterTable([
                new BrewPlanRow
                {
                    Id = planId,
                    UserId = ownerId,
                    Name = "Test Plan",
                    Status = "Planned",
                    SourceRecipeVersionId = Guid.NewGuid(),
                    CurrentRevisionId = Guid.NewGuid(),
                    CreatedAt = fixedNow.AddHours(-1),
                    UpdatedAt = fixedNow.AddHours(-1),
                    ConcurrencyVersion = 1L,
                },
            ]);
        }

        return item;
    }

    private static JsonDocument RegisterWasteReplayFixture(
        InMemorySession session,
        Guid opId,
        Guid packageId,
        out InventoryItemRow item
    )
    {
        session.RegisterTable([
            new DomainOperationRow
            {
                Id = opId,
                UserId = ownerId,
                Kind = "RecordInventoryWaste",
                IdempotencyKey = "k-waste-replay",
                RequestHash = validHash,
                Status = "Committed",
                CommittedAt = fixedNow,
                CreatedAt = fixedNow,
                UpdatedAt = fixedNow,
                ConcurrencyVersion = 1L,
            },
        ]);
        item = new InventoryItemRow
        {
            Id = packageId,
            UserId = ownerId,
            OriginalName = "Cascade",
            InitialAmount = 50m,
            CurrentAmount = 40m,
            InitialUnit = "g",
            PackageState = "Open",
            CreatedAt = fixedNow,
            UpdatedAt = fixedNow,
            ConcurrencyVersion = 2L,
        };
        session.RegisterTable([item]);
        session.RegisterTable([
            new InventoryTransactionRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                InventoryItemId = packageId,
                OperationId = opId,
                LineNumber = 0,
                Kind = "Waste",
                AmountDelta = -10m,
                Reason = "Spoiled",
                CreatedAt = fixedNow,
            },
        ]);
        var auditDoc = JsonDocument.Parse(
            """{"schemaVersion":1,"previousAmount":50,"remainingAmount":40,"shortfalls":[]}"""
        );
        session.RegisterTable([
            new DomainAuditRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OperationId = opId,
                EntityKind = "InventoryItem",
                EntityId = packageId,
                Action = "InventoryWasteRecorded",
                Details = auditDoc,
                CreatedAt = fixedNow,
            },
        ]);
        return auditDoc;
    }

    private static JsonDocument RegisterWaterProfileArchiveReplay(
        InMemorySession session,
        Guid opId,
        Guid profileId
    )
    {
        session.RegisterTable([
            new DomainOperationRow
            {
                Id = opId,
                UserId = ownerId,
                Kind = "ArchiveWaterProfile",
                IdempotencyKey = "k-wp",
                RequestHash = validHash,
                Status = "Committed",
                CommittedAt = fixedNow,
                CreatedAt = fixedNow,
                UpdatedAt = fixedNow,
                ConcurrencyVersion = 1L,
            },
        ]);
        var auditDoc = WaterProfileAuditSnapshots.CreateArchiveAudit(
            profileId,
            "Tap",
            fixedNow,
            2L,
            null
        );
        session.RegisterTable([
            new DomainAuditRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OperationId = opId,
                EntityKind = "WaterProfile",
                EntityId = profileId,
                Action = "WaterProfileArchived",
                Details = auditDoc,
                CreatedAt = fixedNow,
            },
        ]);
        return auditDoc;
    }

    private static void RegisterReceiptReplayFixture(
        InMemorySession session,
        Guid opId,
        Guid packageId,
        Guid txId
    )
    {
        session.RegisterTable([
            new DomainOperationRow
            {
                Id = opId,
                UserId = ownerId,
                Kind = "RecordInventoryReceipt",
                IdempotencyKey = "k-receipt",
                RequestHash = validHash,
                Status = "Committed",
                CommittedAt = fixedNow,
                CreatedAt = fixedNow,
                UpdatedAt = fixedNow,
                ConcurrencyVersion = 1L,
            },
        ]);
        session.RegisterTable([
            new InventoryItemRow
            {
                Id = packageId,
                UserId = ownerId,
                OriginalName = "Cascade",
                InitialAmount = 100m,
                CurrentAmount = 100m,
                InitialUnit = "g",
                PackageState = "Unopened",
                CreatedAt = fixedNow,
                UpdatedAt = fixedNow,
                ConcurrencyVersion = 1L,
            },
        ]);
        session.RegisterTable([
            new InventoryTransactionRow
            {
                Id = txId,
                UserId = ownerId,
                InventoryItemId = packageId,
                OperationId = opId,
                LineNumber = 0,
                Kind = "Receipt",
                AmountDelta = 100m,
                CreatedAt = fixedNow,
            },
        ]);
    }

    private static BrewBotDbContext CreateDummyDbContext()
    {
        var dbOptions = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(new OfflineAdvisoryLockTestFixture.RecordingDbConnection())
            .AddInterceptors(new SuppressLockCommandInterceptor())
            .Options;
        return new BrewBotDbContext(dbOptions, new FixedTimeProvider(fixedNow));
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class InMemorySession(BrewBotDbContext context) : IUnitOfWorkSession
    {
        private readonly EfUnitOfWorkSession innerSession = new(context);
        private readonly Dictionary<Type, object> tables = new();
        private Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? efTransaction;
        public bool HasQueryFault { get; set; }
        public bool FaultOnSettingsRead { get; set; }
        public Exception? RollbackFailure { get; set; }
        public bool HasPendingChanges => this.innerSession.HasPendingChanges;
        public List<object> AddedEntities { get; } = [];
        public List<object> RemovedEntities { get; } = [];
        public int BeginCount { get; private set; }
        public int FlushCount { get; private set; }
        public int CommitCount { get; private set; }
        public int RollbackCount { get; private set; }
        public int DisposeTransactionCount { get; private set; }

        public void RegisterTable<T>(IEnumerable<T> rows)
            where T : class => this.tables[typeof(T)] = rows.ToList();

        public IQueryable<T> GetTable<T>()
            where T : class
        {
            if (this.FaultOnSettingsRead && typeof(T) == typeof(UserSettingsRow))
            {
                this.HasQueryFault = true;
            }

            return this.tables.TryGetValue(typeof(T), out var rows) && rows is IEnumerable<T> typed
                ? typed.AsTestAsyncQueryable()
                : Enumerable.Empty<T>().AsTestAsyncQueryable();
        }

        public void Add<T>(T entity)
            where T : class
        {
            this.AddedEntities.Add(entity);
            context.Set<T>().Add(entity);
        }

        public void AddRange<T>(IReadOnlyCollection<T> entities)
            where T : class
        {
            this.AddedEntities.AddRange(entities);
            context.Set<T>().AddRange(entities);
        }

        public void Remove<T>(T entity)
            where T : class
        {
            this.RemovedEntities.Add(entity);
            context.Set<T>().Remove(entity);
        }

        public void RemoveRange<T>(IReadOnlyCollection<T> entities)
            where T : class
        {
            this.RemovedEntities.AddRange(entities);
            context.Set<T>().RemoveRange(entities);
        }

        public async Task BeginAsync(CancellationToken cancellationToken)
        {
            this.BeginCount++;
            this.efTransaction = await context.Database.BeginTransactionAsync(cancellationToken);
        }

        public Task FlushAsync(CancellationToken cancellationToken)
        {
            this.FlushCount++;
            return Task.CompletedTask;
        }

        public async Task CommitAsync(CancellationToken cancellationToken)
        {
            this.CommitCount++;
            if (this.efTransaction is not null)
            {
                await this.efTransaction.CommitAsync(cancellationToken);
            }
        }

        public async Task RollbackAsync(CancellationToken cancellationToken)
        {
            this.RollbackCount++;
            if (this.RollbackFailure is not null)
            {
                throw this.RollbackFailure;
            }

            if (this.efTransaction is not null)
            {
                await this.efTransaction.RollbackAsync(cancellationToken);
            }
        }

        public async Task DisposeTransactionAsync(CancellationToken cancellationToken)
        {
            this.DisposeTransactionCount++;
            var tx = this.efTransaction;
            this.efTransaction = null;
            if (tx is not null)
            {
                await tx.DisposeAsync();
            }
        }

        public async ValueTask DisposeAsync()
        {
            var tx = this.efTransaction;
            this.efTransaction = null;
            if (tx is not null)
            {
                await tx.DisposeAsync();
            }
        }
    }

    private sealed class SuppressOpenDbConnection : DbConnection
    {
        [AllowNull]
        public override string ConnectionString { get; set; } = string.Empty;
        public override string Database => "unused";
        public override string DataSource => "unused";
        public override string ServerVersion => "18.0";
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
        private readonly DbParameterCollection parameters = new SuppressParameterCollection();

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

    private sealed class SuppressLockCommandInterceptor : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        ) => ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(0));
    }
}
