using System.Text.Json;
using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewMeasurementWriteScopeTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid otherOwnerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2");
    private static readonly Guid sessionId = Guid.Parse("88888888-8888-8888-8888-888888888801");
    private static readonly Guid otherSessionId = Guid.Parse(
        "88888888-8888-8888-8888-888888888802"
    );
    private static readonly Guid meas1Id = Guid.Parse("99999999-9999-9999-9999-999999999901");
    private static readonly Guid meas2Id = Guid.Parse("99999999-9999-9999-9999-999999999902");
    private static readonly Guid meas3Id = Guid.Parse("99999999-9999-9999-9999-999999999903");
    private static readonly Guid rev1Id = Guid.Parse("99999999-9999-9999-9999-999999999911");
    private static readonly Guid rev2Id = Guid.Parse("99999999-9999-9999-9999-999999999912");
    private static readonly Guid rev3Id = Guid.Parse("99999999-9999-9999-9999-999999999913");
    private static readonly Guid rev1bId = Guid.Parse("99999999-9999-9999-9999-999999999921");
    private static readonly Guid calc1Id = Guid.Parse("55555555-5555-5555-5555-555555555501");
    private static readonly Guid calc2Id = Guid.Parse("55555555-5555-5555-5555-555555555502");
    private static readonly DateTimeOffset fixedNow = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly observedDate = new(2026, 12, 20);

    [Fact]
    public async Task Replay_of_all_four_commands_with_real_EfUnitOfWork_uses_clean_rollback_without_flush_commit_or_session_lock_and_keeps_scope_usable()
    {
        var locks = new List<long>();
        var db = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(fixedNow, locks);
        var session = CreateSeededSession(db);
        var uow = new EfUnitOfWork(session, new FixedTimeProvider(fixedNow));
        var confirmation = new TestBrewMeasurementConfirmationContext();
        var repo = new BrewMeasurementWriteRepository(
            uow,
            db,
            confirmation,
            BrewMeasurementWriteRepositoryTests.CreateRealCorrectionService(),
            BrewMeasurementWriteRepositoryTests.CreateRealAutoRecalculator(uow, db),
            new FixedTimeProvider(fixedNow)
        );

        // 1. RecordAsync initial commit + replay
        var recordCmd = BrewMeasurementWriteRepositoryTests.PrepareRecord(
            "scope-replay-rec",
            sessionId,
            4,
            new BrewObservationInput("Density", 1.048m, observedDate, "SG", "Hydrometer")
        );
        var rec1 = await repo.RecordAsync(ownerId, recordCmd);
        Assert.True(rec1.IsSuccess, $"Record failed: {rec1.Error}");
        session.Sessions[0].ConcurrencyVersion = 5;

        session.ResetCounters();
        locks.Clear();
        var recReplay = await repo.RecordAsync(ownerId, recordCmd);
        Assert.True(recReplay.IsSuccess, $"Record replay failed: {recReplay.Error}");
        Assert.True(recReplay.Value!.WasReplayed);
        Assert.Equal(rec1.Value!.OperationId, recReplay.Value.OperationId);
        Assert.Equal(
            rec1.Value.SessionConcurrencyVersion,
            recReplay.Value.SessionConcurrencyVersion
        );
        Assert.Equal(0, session.FlushCount);
        Assert.Equal(0, session.CommitCount);
        Assert.Equal(1, session.RollbackCount);
        Assert.Equal(0, session.AddCount);
        Assert.Equal(
            InventoryWriteLocks.ComputeIdempotencyLockKey(ownerId, "scope-replay-rec"),
            Assert.Single(locks)
        );

        // 2. ReviseAsync initial commit + replay (same EfUnitOfWork still works!)
        var revObs = new BrewObservationReplacement(
            "Density",
            1.051m,
            observedDate,
            "SG",
            "Hydrometer",
            null,
            "UTC",
            null,
            "PostBoil",
            null,
            "BeforeAlcohol",
            20m,
            null
        );
        var reviseCmd = BrewMeasurementWriteRepositoryTests.PrepareRevise(
            "scope-replay-rev",
            sessionId,
            5,
            meas1Id,
            rev1Id,
            revObs
        );
        var rev1 = await repo.ReviseAsync(ownerId, reviseCmd);
        Assert.True(rev1.IsSuccess, $"Revise failed: {rev1.Error}");
        session.Sessions[0].ConcurrencyVersion = 6;

        session.ResetCounters();
        locks.Clear();
        var revReplay = await repo.ReviseAsync(ownerId, reviseCmd);
        Assert.True(revReplay.IsSuccess, $"Revise replay failed: {revReplay.Error}");
        Assert.True(revReplay.Value!.WasReplayed);
        Assert.Equal(rev1.Value!.OperationId, revReplay.Value.OperationId);
        Assert.Equal(
            rev1.Value.SessionConcurrencyVersion,
            revReplay.Value.SessionConcurrencyVersion
        );
        Assert.Equal(0, session.FlushCount);
        Assert.Equal(0, session.CommitCount);
        Assert.Equal(1, session.RollbackCount);
        Assert.Equal(0, session.AddCount);
        Assert.Equal(
            InventoryWriteLocks.ComputeIdempotencyLockKey(ownerId, "scope-replay-rev"),
            Assert.Single(locks)
        );

        // 3. ChangeSelectionAsync initial commit + replay
        var selCmd = BrewMeasurementWriteSelectionTests.PrepareSelection(
            "scope-replay-sel",
            sessionId,
            6,
            "OG",
            "Set",
            meas2Id,
            rev2Id
        );
        var sel1 = await repo.ChangeSelectionAsync(ownerId, selCmd);
        Assert.True(sel1.IsSuccess, $"Selection failed: {sel1.Error}");
        session.Sessions[0].ConcurrencyVersion = 7;

        session.ResetCounters();
        locks.Clear();
        var selReplay = await repo.ChangeSelectionAsync(ownerId, selCmd);
        Assert.True(selReplay.IsSuccess, $"Selection replay failed: {selReplay.Error}");
        Assert.True(selReplay.Value!.WasReplayed);
        Assert.Equal(sel1.Value!.OperationId, selReplay.Value.OperationId);
        Assert.Equal(
            sel1.Value.SessionConcurrencyVersion,
            selReplay.Value.SessionConcurrencyVersion
        );
        Assert.Equal(0, session.FlushCount);
        Assert.Equal(0, session.CommitCount);
        Assert.Equal(1, session.RollbackCount);
        Assert.Equal(0, session.AddCount);
        Assert.Equal(
            InventoryWriteLocks.ComputeIdempotencyLockKey(ownerId, "scope-replay-sel"),
            Assert.Single(locks)
        );

        // 4. CorrectAsync initial commit + replay
        var corrCmd = BrewMeasurementWriteCorrectionTests.PrepareCorrect(
            "scope-replay-corr",
            sessionId,
            7,
            meas2Id,
            rev2Id
        );
        var corr1 = await repo.CorrectAsync(ownerId, corrCmd);
        Assert.True(corr1.IsSuccess, $"Correct failed: {corr1.Error}");
        session.Sessions[0].ConcurrencyVersion = 8;

        session.ResetCounters();
        locks.Clear();
        var corrReplay = await repo.CorrectAsync(ownerId, corrCmd);
        Assert.True(corrReplay.IsSuccess, $"Correct replay failed: {corrReplay.Error}");
        Assert.True(corrReplay.Value!.WasReplayed);
        Assert.Equal(corr1.Value!.OperationId, corrReplay.Value.OperationId);
        Assert.Equal(
            corr1.Value.SessionConcurrencyVersion,
            corrReplay.Value.SessionConcurrencyVersion
        );
        Assert.Equal(0, session.FlushCount);
        Assert.Equal(0, session.CommitCount);
        Assert.Equal(1, session.RollbackCount);
        Assert.Equal(0, session.AddCount);
        Assert.Equal(
            InventoryWriteLocks.ComputeIdempotencyLockKey(ownerId, "scope-replay-corr"),
            Assert.Single(locks)
        );

        // 5. Subsequent normal write in the same EfUnitOfWork still succeeds!
        var followUp = await repo.RecordAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRecord(
                "scope-replay-followup",
                sessionId,
                8,
                new BrewObservationInput("Density", 1.012m, observedDate, "SG", "Hydrometer")
            )
        );
        Assert.True(followUp.IsSuccess, $"Follow-up write failed: {followUp.Error}");
        Assert.Equal(1, session.CommitCount);

        session.Sessions[0].ConcurrencyVersion = 9;
        session.ResetCounters();
        locks.Clear();
        var afterLaterWrites = await repo.RecordAsync(ownerId, recordCmd);
        Assert.True(afterLaterWrites.IsSuccess);
        Assert.Equal(rec1.Value with { WasReplayed = true }, afterLaterWrites.Value);
        Assert.Equal(0, session.FlushCount);
        Assert.Equal(0, session.CommitCount);
        Assert.Equal(1, session.RollbackCount);
        Assert.Equal(0, session.AddCount);
        Assert.Equal(
            InventoryWriteLocks.ComputeIdempotencyLockKey(ownerId, "scope-replay-rec"),
            Assert.Single(locks)
        );
    }

    [Theory]
    [InlineData("Added")]
    [InlineData("ModifiedProperty")]
    [InlineData("Deleted")]
    public async Task Dirty_change_tracker_rejects_all_four_commands_before_begin_preserves_state_honors_cancellation_and_recovers(
        string dirtyKind
    )
    {
        var locks = new List<long>();
        var db = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(fixedNow, locks);
        var session = CreateSeededSession(db);
        var uow = new EfUnitOfWork(session, new FixedTimeProvider(fixedNow));
        var repo = new BrewMeasurementWriteRepository(
            uow,
            db,
            new UnavailableBrewMeasurementConfirmationContext(),
            BrewMeasurementWriteRepositoryTests.CreateRealCorrectionService(),
            BrewMeasurementWriteRepositoryTests.CreateRealAutoRecalculator(uow, db),
            new FixedTimeProvider(fixedNow)
        );

        var unrelatedEquip = new EquipmentRow
        {
            Id = Guid.NewGuid(),
            UserId = otherOwnerId,
            Kind = "Kettle",
            Name = "Original Kettle",
            OperationalStatus = "Serviceable",
            CreatedAt = fixedNow,
            UpdatedAt = fixedNow,
            ConcurrencyVersion = 1L,
        };

        if (dirtyKind == "Added")
        {
            db.Set<EquipmentRow>().Add(unrelatedEquip);
        }
        else if (dirtyKind == "ModifiedProperty")
        {
            db.Attach(unrelatedEquip);
            unrelatedEquip.Name = "Mutated Without Explicit State";
        }
        else
        {
            db.Attach(unrelatedEquip);
            db.Remove(unrelatedEquip);
        }

        var recordCmd = BrewMeasurementWriteRepositoryTests.PrepareRecord(
            "dirty-rec",
            sessionId,
            4,
            new BrewObservationInput("Density", 1.048m, observedDate, "SG", "Hydrometer")
        );
        var reviseCmd = BrewMeasurementWriteRepositoryTests.PrepareRevise(
            "dirty-rev",
            sessionId,
            4,
            meas1Id,
            rev1Id,
            new BrewObservationReplacement(
                "Density",
                1.051m,
                observedDate,
                "SG",
                "Hydrometer",
                null,
                "UTC",
                null,
                "PostBoil",
                null,
                "BeforeAlcohol",
                20m,
                null
            )
        );
        var selCmd = BrewMeasurementWriteSelectionTests.PrepareSelection(
            "dirty-sel",
            sessionId,
            4,
            "OG",
            "Set",
            meas2Id,
            rev2Id
        );
        var corrCmd = BrewMeasurementWriteCorrectionTests.PrepareCorrect(
            "dirty-corr",
            sessionId,
            4,
            meas2Id,
            rev2Id
        );

        // Cancellation takes priority over dirty context
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.RecordAsync(ownerId, recordCmd, cts.Token)
        );

        // All four commands throw InvalidOperationException before BeginTransactionAsync/locks/flush
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repo.RecordAsync(ownerId, recordCmd)
        );
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repo.ReviseAsync(ownerId, reviseCmd)
        );
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repo.ChangeSelectionAsync(ownerId, selCmd)
        );
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repo.CorrectAsync(ownerId, corrCmd)
        );

        Assert.Equal(0, session.BeginCount);
        Assert.Equal(0, session.FlushCount);
        Assert.Equal(0, session.CommitCount);
        Assert.Empty(locks);

        // Unrelated pending entity was NOT cleared, lost, or altered
        var entry = db.Entry(unrelatedEquip);
        var expectedState = dirtyKind switch
        {
            "Added" => EntityState.Added,
            "ModifiedProperty" => EntityState.Modified,
            "Deleted" => EntityState.Deleted,
            _ => throw new ArgumentOutOfRangeException(nameof(dirtyKind)),
        };
        Assert.Equal(expectedState, entry.State);
        if (dirtyKind == "ModifiedProperty")
        {
            Assert.Equal("Mutated Without Explicit State", unrelatedEquip.Name);
        }

        // Once caller resolves its own pending changes, the SAME UoW/DbContext continues working
        entry.State = EntityState.Detached;
        var ok = await repo.RecordAsync(ownerId, recordCmd);
        Assert.True(ok.IsSuccess, $"Expected success after cleaning caller changes: {ok.Error}");
        Assert.Equal(1, session.CommitCount);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Dirty_attached_clr_mutation_runs_single_change_detection_pass_at_entry_for_auto_enabled_and_disabled(
        bool autoDetectChangesEnabled
    )
    {
        var locks = new List<long>();
        var db = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(fixedNow, locks);
        var session = CreateSeededSession(db);
        var uow = new EfUnitOfWork(session, new FixedTimeProvider(fixedNow));
        var repo = new BrewMeasurementWriteRepository(
            uow,
            db,
            new UnavailableBrewMeasurementConfirmationContext(),
            BrewMeasurementWriteRepositoryTests.CreateRealCorrectionService(),
            BrewMeasurementWriteRepositoryTests.CreateRealAutoRecalculator(uow, db),
            new FixedTimeProvider(fixedNow)
        );

        var unrelatedEquip = new EquipmentRow
        {
            Id = Guid.NewGuid(),
            UserId = otherOwnerId,
            Kind = "Kettle",
            Name = "Original Kettle",
            OperationalStatus = "Serviceable",
            CreatedAt = fixedNow,
            UpdatedAt = fixedNow,
            ConcurrencyVersion = 1L,
        };

        db.Attach(unrelatedEquip);
        db.ChangeTracker.AutoDetectChangesEnabled = autoDetectChangesEnabled;
        unrelatedEquip.Name = "Mutated Ordinary CLR Property";

        var recordCmd = BrewMeasurementWriteRepositoryTests.PrepareRecord(
            "dirty-detect-rec",
            sessionId,
            4,
            new BrewObservationInput("Density", 1.048m, observedDate, "SG", "Hydrometer")
        );
        var reviseCmd = BrewMeasurementWriteRepositoryTests.PrepareRevise(
            "dirty-detect-rev",
            sessionId,
            4,
            meas1Id,
            rev1Id,
            new BrewObservationReplacement(
                "Density",
                1.051m,
                observedDate,
                "SG",
                "Hydrometer",
                null,
                "UTC",
                null,
                "PostBoil",
                null,
                "BeforeAlcohol",
                20m,
                null
            )
        );
        var selCmd = BrewMeasurementWriteSelectionTests.PrepareSelection(
            "dirty-detect-sel",
            sessionId,
            4,
            "OG",
            "Set",
            meas2Id,
            rev2Id
        );
        var corrCmd = BrewMeasurementWriteCorrectionTests.PrepareCorrect(
            "dirty-detect-corr",
            sessionId,
            4,
            meas2Id,
            rev2Id
        );

        async Task AssertSingleDetectionRejectsAsync(Func<Task> action)
        {
            var detectCount = 0;
            EventHandler<DetectChangesEventArgs> onDetecting = (_, _) => detectCount++;

            db.ChangeTracker.DetectingAllChanges += onDetecting;
            try
            {
                await Assert.ThrowsAsync<InvalidOperationException>(action);
            }
            finally
            {
                db.ChangeTracker.DetectingAllChanges -= onDetecting;
            }

            Assert.Equal(1, detectCount);
            Assert.Equal(autoDetectChangesEnabled, db.ChangeTracker.AutoDetectChangesEnabled);
        }

        await AssertSingleDetectionRejectsAsync(() => repo.RecordAsync(ownerId, recordCmd));
        await AssertSingleDetectionRejectsAsync(() => repo.ReviseAsync(ownerId, reviseCmd));
        await AssertSingleDetectionRejectsAsync(() => repo.ChangeSelectionAsync(ownerId, selCmd));
        await AssertSingleDetectionRejectsAsync(() => repo.CorrectAsync(ownerId, corrCmd));

        Assert.Equal(0, session.BeginCount);
        Assert.Equal(0, session.FlushCount);
        Assert.Equal(0, session.CommitCount);
        Assert.Empty(locks);

        var entry = db.Entry(unrelatedEquip);
        Assert.Equal(EntityState.Modified, entry.State);
        Assert.Equal("Mutated Ordinary CLR Property", unrelatedEquip.Name);

        // Recovery after caller clears its own pending change
        entry.State = EntityState.Detached;
        var ok = await repo.RecordAsync(ownerId, recordCmd);
        Assert.True(ok.IsSuccess, $"Expected success after cleaning caller changes: {ok.Error}");
        Assert.Equal(1, session.CommitCount);
        Assert.Equal(autoDetectChangesEnabled, db.ChangeTracker.AutoDetectChangesEnabled);
    }

    [Fact]
    public async Task Stale_identity_map_entries_for_session_selections_and_measurement_are_refreshed_without_detaching_unrelated_entities()
    {
        var locks = new List<long>();
        var db = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(fixedNow, locks);
        var session = CreateSeededSession(db, ogMeasurementId: meas1Id, currentCalcId: calc1Id);
        var uow = new EfUnitOfWork(session, new FixedTimeProvider(fixedNow));
        var confirmation = new TestBrewMeasurementConfirmationContext();
        var repo = new BrewMeasurementWriteRepository(
            uow,
            db,
            confirmation,
            BrewMeasurementWriteRepositoryTests.CreateRealCorrectionService(),
            BrewMeasurementWriteRepositoryTests.CreateRealAutoRecalculator(uow, db),
            new FixedTimeProvider(fixedNow)
        );

        // Track unrelated owner's session and same owner's other session as Unchanged
        var foreignSession = new BrewSessionRow
        {
            Id = Guid.NewGuid(),
            UserId = otherOwnerId,
            BrewPlanId = Guid.NewGuid(),
            PlanRevisionId = Guid.NewGuid(),
            Status = "Fermenting",
            StartedAt = fixedNow.AddDays(-1),
            CreatedAt = fixedNow.AddDays(-1),
            UpdatedAt = fixedNow.AddDays(-1),
            ConcurrencyVersion = 2L,
        };
        var otherOwnedSession = new BrewSessionRow
        {
            Id = otherSessionId,
            UserId = ownerId,
            BrewPlanId = Guid.NewGuid(),
            PlanRevisionId = Guid.NewGuid(),
            Status = "Fermenting",
            StartedAt = fixedNow.AddDays(-1),
            CreatedAt = fixedNow.AddDays(-1),
            UpdatedAt = fixedNow.AddDays(-1),
            ConcurrencyVersion = 3L,
        };
        db.Attach(foreignSession);
        db.Attach(otherOwnedSession);

        // 1. Scope A preview for ChangeSelection (OG: meas1 -> meas3) loads Session v4 and OG selection(meas1) into ChangeTracker
        var previewA1 = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "stale-sel-1",
                sessionId,
                4,
                "OG",
                "Set",
                meas3Id,
                rev3Id
            )
        );
        Assert.True(previewA1.IsSuccess, $"Preview A1 failed: {previewA1.Error}");
        Assert.False(previewA1.Value!.Committed);
        Assert.Equal(meas1Id, previewA1.Value.PreviousSelection!.MeasurementId);
        Assert.Equal(calc1Id, previewA1.Value.Preview!.CurrentCalculationId);

        // 2. Scope B updates backing DB: Session v4 -> v5, CurrentCalculationId calc1 -> calc2, OG selection meas1 -> meas2 (v1 -> v2)
        session.Sessions[0].ConcurrencyVersion = 5;
        session.Sessions[0].CurrentCalculationId = calc2Id;
        session.Selections[0].MeasurementId = meas2Id;
        session.Selections[0].ConcurrencyVersion = 2;

        // 3. Scope A retries with STALE version 4 -> MUST get Conflict (proves fresh v5 was read, not stale tracked v4)
        var staleConflict = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "stale-sel-2",
                sessionId,
                4,
                "OG",
                "Set",
                meas3Id,
                rev3Id
            )
        );
        Assert.False(staleConflict.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, staleConflict.Error!.Kind);
        Assert.Equal("ExpectedSessionConcurrencyVersion", staleConflict.Error.Field);

        // 4. Scope A retries preview with FRESH version 5 -> MUST see new OG=meas2 and calc2Id, no duplicate key error
        var previewA2 = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "stale-sel-3",
                sessionId,
                5,
                "OG",
                "Set",
                meas3Id,
                rev3Id
            )
        );
        Assert.True(previewA2.IsSuccess, $"Preview A2 failed: {previewA2.Error}");
        Assert.False(previewA2.Value!.Committed);
        Assert.Equal(meas2Id, previewA2.Value.PreviousSelection!.MeasurementId);
        Assert.Equal(calc2Id, previewA2.Value.Preview!.CurrentCalculationId);
        Assert.Equal(0, session.FlushCount);
        Assert.Equal(0, session.CommitCount);
        Assert.Equal(0, session.AddCount);
        Assert.Equal(3, session.RollbackCount);
        Assert.False(db.ChangeTracker.HasChanges());
        Assert.Equal(
            5L,
            db.ChangeTracker.Entries<BrewSessionRow>()
                .Single(e => e.Entity.Id == sessionId)
                .OriginalValues.GetValue<long>(nameof(BrewSessionRow.ConcurrencyVersion))
        );

        // 5. Scope A confirms previewA2 -> commits cleanly with single version advance (5 -> 6) and accepted token (6)
        confirmation.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementSelectionChange",
            "stale-sel-3",
            sessionId,
            meas3Id,
            previewA2.Value.Preview.PreviewHash,
            previewA2.Value.Preview.IssuedAtUtc,
            previewA2.Value.Preview.ExpiresAtUtc,
            fixedNow,
            SourceMessageId: null,
            CallbackDigest: Enumerable.Repeat((byte)0x33, 32).ToArray()
        );
        var confirmed = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "stale-sel-3",
                sessionId,
                5,
                "OG",
                "Set",
                meas3Id,
                rev3Id,
                previewA2.Value.Preview.PreviewHash
            )
        );
        Assert.True(confirmed.IsSuccess, $"Confirmed selection failed: {confirmed.Error}");
        Assert.True(confirmed.Value!.Committed);
        Assert.Equal(6, confirmed.Value.SessionConcurrencyVersion);
        Assert.Equal(1, session.CommitCount);
        var selectionEntry = Assert.Single(db.ChangeTracker.Entries<BrewMeasurementSelectionRow>());
        Assert.Equal(
            2L,
            selectionEntry.OriginalValues.GetValue<long>(
                nameof(BrewMeasurementSelectionRow.ConcurrencyVersion)
            )
        );
        var trackedSessionEntry = db
            .ChangeTracker.Entries<BrewSessionRow>()
            .Single(e => e.Entity.Id == sessionId);
        Assert.Equal(
            6L,
            trackedSessionEntry.OriginalValues.GetValue<long>(
                nameof(BrewSessionRow.ConcurrencyVersion)
            )
        );

        // Unrelated owner/session entities were NOT detached!
        Assert.Equal(EntityState.Unchanged, db.Entry(foreignSession).State);
        Assert.Equal(EntityState.Unchanged, db.Entry(otherOwnedSession).State);
    }

    [Fact]
    public async Task ReviseAsync_refreshes_stale_tracked_measurement_and_detects_updated_current_revision_id()
    {
        var locks = new List<long>();
        var db = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(fixedNow, locks);
        var session = CreateSeededSession(db, ogMeasurementId: meas1Id, currentCalcId: calc1Id);
        var uow = new EfUnitOfWork(session, new FixedTimeProvider(fixedNow));
        var repo = new BrewMeasurementWriteRepository(
            uow,
            db,
            new UnavailableBrewMeasurementConfirmationContext(),
            BrewMeasurementWriteRepositoryTests.CreateRealCorrectionService(),
            BrewMeasurementWriteRepositoryTests.CreateRealAutoRecalculator(uow, db),
            new FixedTimeProvider(fixedNow)
        );

        var revObs = new BrewObservationReplacement(
            "Density",
            1.055m,
            observedDate,
            "SG",
            "Hydrometer",
            null,
            "UTC",
            null,
            "PostBoil",
            null,
            "BeforeAlcohol",
            20m,
            null
        );

        // 1. Scope A runs ReviseAsync preview on meas1 (rev1Id) -> loads meas1 (rev1Id, v1) into ChangeTracker
        var preview = await repo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "stale-rev-1",
                sessionId,
                4,
                meas1Id,
                rev1Id,
                revObs
            )
        );
        Assert.True(preview.IsSuccess, $"Revise preview failed: {preview.Error}");
        Assert.False(preview.Value!.Committed);

        // 2. Scope B revises meas1 in backing DB: CurrentRevisionId rev1Id -> rev1bId, Measurement v1 -> v2, Session v4 -> v5
        session.Sessions[0].ConcurrencyVersion = 5;
        session.Measurements[0].CurrentRevisionId = rev1bId;
        session.Measurements[0].ConcurrencyVersion = 2;
        session.Revisions.Add(
            new MeasurementRevisionRow
            {
                Id = rev1bId,
                UserId = ownerId,
                MeasurementId = meas1Id,
                BrewSessionId = sessionId,
                RevisionNumber = 2,
                OperationId = Guid.NewGuid(),
                RawValue = 1.053m,
                RawUnit = "SG",
                Stage = "PostBoil",
                Method = "Hydrometer",
                TemperatureC = 20m,
                CalibrationTemperatureC = 20m,
                ObservedOn = observedDate,
                ObservedTimeZone = "UTC",
                TimePrecision = "Date",
                FermentationContext = "BeforeAlcohol",
                IsVoid = false,
                CreatedAt = fixedNow.AddMinutes(-5),
            }
        );

        // 3. Scope A retries ReviseAsync with fresh session v5 but STALE ExpectedCurrentRevisionId=rev1Id -> MUST get Conflict
        var staleRev = await repo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "stale-rev-2",
                sessionId,
                5,
                meas1Id,
                rev1Id,
                revObs
            )
        );
        Assert.False(staleRev.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, staleRev.Error!.Kind);
        Assert.Equal("ExpectedCurrentRevisionId", staleRev.Error.Field);
        var measurementEntry = db
            .ChangeTracker.Entries<BrewMeasurementRow>()
            .Single(e => e.Entity.Id == meas1Id);
        Assert.Equal(rev1bId, measurementEntry.Entity.CurrentRevisionId);
        Assert.Equal(
            2L,
            measurementEntry.OriginalValues.GetValue<long>(
                nameof(BrewMeasurementRow.ConcurrencyVersion)
            )
        );
        Assert.Equal(0, session.FlushCount);
        Assert.Equal(0, session.CommitCount);
        Assert.Equal(0, session.AddCount);
        Assert.False(db.ChangeTracker.HasChanges());
    }

    [Fact]
    public async Task ChangeSelectionAsync_in_shared_identity_map_refreshes_dependent_role_changed_by_scope_B_and_preserves_foreign_tracked_entity()
    {
        var db = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(fixedNow);
        var session = CreateSeededSession(db, ogMeasurementId: meas1Id, currentCalcId: calc1Id);
        var fg1Id = meas2Id;
        var fg1RevId = rev2Id;
        var fg2Id = meas3Id;
        var fg2RevId = rev3Id;
        var og2Id = Guid.NewGuid();
        var og2RevId = Guid.NewGuid();

        var og1Rev = session.Revisions.Single(r => r.Id == rev1Id);
        og1Rev.Method = "Refractometer";
        og1Rev.RawValue = 12.0m;
        og1Rev.RawUnit = "Brix";
        og1Rev.WortCorrectionFactor = 1.04m;
        og1Rev.Stage = "PostBoil";
        og1Rev.FermentationContext = "BeforeAlcohol";

        var fg1Rev = session.Revisions.Single(r => r.Id == fg1RevId);
        fg1Rev.Method = "Refractometer";
        fg1Rev.RawValue = 6.24m;
        fg1Rev.RawUnit = "Brix";
        fg1Rev.WortCorrectionFactor = 1.04m;
        fg1Rev.Stage = "Fermentation";
        fg1Rev.FermentationContext = "AlcoholPresent";

        var fg2Rev = session.Revisions.Single(r => r.Id == fg2RevId);
        fg2Rev.Method = "Refractometer";
        fg2Rev.RawValue = 5.20m;
        fg2Rev.RawUnit = "Brix";
        fg2Rev.WortCorrectionFactor = 1.04m;
        fg2Rev.Stage = "Fermentation";
        fg2Rev.FermentationContext = "AlcoholPresent";

        session.Measurements.Add(
            new BrewMeasurementRow
            {
                Id = og2Id,
                UserId = ownerId,
                BrewSessionId = sessionId,
                Kind = "Density",
                CurrentRevisionId = og2RevId,
                CreatedAt = fixedNow.AddMinutes(-10),
                UpdatedAt = fixedNow.AddMinutes(-10),
                ConcurrencyVersion = 1L,
            }
        );
        session.Revisions.Add(
            new MeasurementRevisionRow
            {
                Id = og2RevId,
                UserId = ownerId,
                MeasurementId = og2Id,
                BrewSessionId = sessionId,
                RevisionNumber = 1,
                OperationId = Guid.NewGuid(),
                RawValue = 13.0m,
                RawUnit = "Brix",
                Stage = "PostBoil",
                Method = "Refractometer",
                WortCorrectionFactor = 1.04m,
                ObservedOn = observedDate,
                ObservedTimeZone = "UTC",
                TimePrecision = "Date",
                FermentationContext = "BeforeAlcohol",
                IsVoid = false,
                CreatedAt = fixedNow.AddMinutes(-10),
            }
        );

        session.Selections.Add(
            new BrewMeasurementSelectionRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                Role = "FG",
                MeasurementId = fg1Id,
                OperationId = Guid.NewGuid(),
                CreatedAt = fixedNow.AddMinutes(-15),
                UpdatedAt = fixedNow.AddMinutes(-15),
                ConcurrencyVersion = 1L,
            }
        );

        var foreignSession = new BrewSessionRow
        {
            Id = otherSessionId,
            UserId = otherOwnerId,
            BrewPlanId = Guid.NewGuid(),
            PlanRevisionId = Guid.NewGuid(),
            Name = "Foreign Unchanged",
            Status = "Brewing",
            CreatedAt = fixedNow.AddDays(-1),
            UpdatedAt = fixedNow.AddDays(-1),
            ConcurrencyVersion = 1L,
        };
        db.Attach(foreignSession);

        var uow = new EfUnitOfWork(session, new FixedTimeProvider(fixedNow));
        var conf = new TestBrewMeasurementConfirmationContext();
        var repo = new BrewMeasurementWriteRepository(
            uow,
            db,
            conf,
            BrewMeasurementWriteRepositoryTests.CreateRealCorrectionService(),
            BrewMeasurementWriteRepositoryTests.CreateRealAutoRecalculator(uow, db),
            new FixedTimeProvider(fixedNow)
        );

        // 1. Scope A runs OG replacement preview -> loads both OG and FG selections into ChangeTracker
        var prev1 = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "scope-og-rep",
                sessionId,
                4,
                "OG",
                "Set",
                og2Id,
                og2RevId
            )
        );
        Assert.True(prev1.IsSuccess && !prev1.Value!.Committed);

        // 2. Scope B updates ONLY dependent FG selection (fg1Id -> fg2Id, v1 -> v2) and bumps session v4 -> v5
        session.Selections.Single(s => s.Role == "FG").MeasurementId = fg2Id;
        session.Selections.Single(s => s.Role == "FG").ConcurrencyVersion = 2L;
        session.Sessions[0].ConcurrencyVersion = 5L;

        // 3. Scope A repeats preview with v5 and confirms -> recalculates fresh dependent fg2RevId, NOT stale tracked fg1RevId
        var prev2 = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "scope-og-rep-2",
                sessionId,
                5,
                "OG",
                "Set",
                og2Id,
                og2RevId
            )
        );
        Assert.True(prev2.IsSuccess && !prev2.Value!.Committed);
        conf.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementSelectionChange",
            "scope-og-rep-2",
            sessionId,
            og2Id,
            prev2.Value.Preview!.PreviewHash,
            prev2.Value.Preview.IssuedAtUtc,
            prev2.Value.Preview.ExpiresAtUtc,
            fixedNow,
            null,
            Enumerable.Repeat((byte)0x61, 32).ToArray()
        );
        var commitOg = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "scope-og-rep-2",
                sessionId,
                5,
                "OG",
                "Set",
                og2Id,
                og2RevId,
                prev2.Value.Preview.PreviewHash
            )
        );
        Assert.True(commitOg.IsSuccess, $"OG confirm failed: {commitOg.Error}");
        Assert.Equal(2, commitOg.Value!.Corrections.Count);
        Assert.Equal(og2RevId, commitOg.Value.Corrections[0].MeasurementRevisionId);
        Assert.Equal(fg2RevId, commitOg.Value.Corrections[1].MeasurementRevisionId);
        Assert.Equal(og2RevId, commitOg.Value.Corrections[1].OriginalExtractRevisionId);
        Assert.Equal(12.5m, commitOg.Value.Corrections[1].OriginalExtractBrix);

        // 4. Scope B updates ONLY OG selection back to meas1 (rev1Id) and bumps session v6 -> v7;
        //    Scope A previews and confirms replacing FG (fg2Id -> fg1Id) -> links to fresh OG (rev1Id), not stale tracked og2RevId
        session.Sessions[0].ConcurrencyVersion = 7L;
        session.Selections.Single(s => s.Role == "OG").MeasurementId = meas1Id;
        session.Selections.Single(s => s.Role == "OG").ConcurrencyVersion = 3L;

        var fgPrev = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "scope-fg-rep",
                sessionId,
                7,
                "FG",
                "Set",
                fg1Id,
                fg1RevId
            )
        );
        Assert.True(fgPrev.IsSuccess && !fgPrev.Value!.Committed);
        conf.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementSelectionChange",
            "scope-fg-rep",
            sessionId,
            fg1Id,
            fgPrev.Value.Preview!.PreviewHash,
            fgPrev.Value.Preview.IssuedAtUtc,
            fgPrev.Value.Preview.ExpiresAtUtc,
            fixedNow,
            null,
            Enumerable.Repeat((byte)0x62, 32).ToArray()
        );
        var commitFg = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "scope-fg-rep",
                sessionId,
                7,
                "FG",
                "Set",
                fg1Id,
                fg1RevId,
                fgPrev.Value.Preview.PreviewHash
            )
        );
        Assert.True(commitFg.IsSuccess, $"FG confirm failed: {commitFg.Error}");
        var fgCorr = Assert.Single(commitFg.Value!.Corrections);
        Assert.Equal(fg1RevId, fgCorr.MeasurementRevisionId);
        Assert.Equal(rev1Id, fgCorr.OriginalExtractRevisionId);

        // Foreign tracked entity MUST still be tracked and unchanged in ChangeTracker
        Assert.Contains(
            db.ChangeTracker.Entries<BrewSessionRow>(),
            e => e.Entity.Id == otherSessionId && e.State == EntityState.Unchanged
        );
    }

    [Fact]
    public async Task RecordAsync_with_disabled_AutoDetectChanges_marks_CurrentRevisionId_modified_at_pointer_flush_before_fake_detection()
    {
        var db = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(fixedNow);
        var session = CreateSeededSession(db);
        session.TrackAddedMeasurements = true;
        var uow = new EfUnitOfWork(session, new FixedTimeProvider(fixedNow));
        var repo = new BrewMeasurementWriteRepository(
            uow,
            db,
            new UnavailableBrewMeasurementConfirmationContext(),
            BrewMeasurementWriteRepositoryTests.CreateRealCorrectionService(),
            BrewMeasurementWriteRepositoryTests.CreateRealAutoRecalculator(uow, db),
            new FixedTimeProvider(fixedNow)
        );

        var unrelatedEquip = new EquipmentRow
        {
            Id = Guid.NewGuid(),
            UserId = otherOwnerId,
            Kind = "Kettle",
            Name = "Unrelated Clean Kettle",
            OperationalStatus = "Serviceable",
            CreatedAt = fixedNow,
            UpdatedAt = fixedNow,
            ConcurrencyVersion = 1L,
        };
        db.Attach(unrelatedEquip);
        db.ChangeTracker.AutoDetectChangesEnabled = false;

        var probeDetectEvents = 0;
        var inProbe = false;
        EventHandler<DetectChangesEventArgs> countProbeDetect = (_, _) =>
        {
            if (inProbe)
            {
                probeDetectEvents++;
            }
        };
        db.ChangeTracker.DetectingAllChanges += countProbeDetect;

        var observations = new List<RecordFlushObservation>();
        session.OnBeforeFlushDetect = flushNum =>
        {
            inProbe = true;
            try
            {
                var sessionEntry = db
                    .ChangeTracker.Entries<BrewSessionRow>()
                    .Single(e => e.Entity.Id == sessionId);
                var measEntry = db.ChangeTracker.Entries<BrewMeasurementRow>().SingleOrDefault();
                var revProp = measEntry?.Property(m => m.CurrentRevisionId);
                observations.Add(
                    new RecordFlushObservation(
                        FlushNumber: flushNum,
                        SessionState: sessionEntry.State,
                        SessionUpdatedAtModified: sessionEntry
                            .Property(s => s.UpdatedAt)
                            .IsModified,
                        SessionVersion: sessionEntry.Entity.ConcurrencyVersion,
                        MeasurementState: measEntry?.State,
                        MeasurementRevIdModified: revProp?.IsModified ?? false,
                        MeasurementRevIdOriginal: revProp?.OriginalValue,
                        MeasurementRevIdCurrent: revProp?.CurrentValue
                    )
                );
            }
            finally
            {
                inProbe = false;
            }
        };

        CommandResult<BrewBotApp.Application.BrewMeasurements.Models.Results.BrewMeasurementWriteResult> rec;
        try
        {
            rec = await repo.RecordAsync(
                ownerId,
                BrewMeasurementWriteRepositoryTests.PrepareRecord(
                    "autodetect-rec-pointer",
                    sessionId,
                    4,
                    new BrewObservationInput("Density", 1.048m, observedDate, "SG", "Hydrometer")
                )
            );
        }
        finally
        {
            db.ChangeTracker.DetectingAllChanges -= countProbeDetect;
        }

        Assert.True(rec.IsSuccess && rec.Value!.Committed, $"Record failed: {rec.Error}");
        Assert.Equal(0, probeDetectEvents);
        Assert.False(db.ChangeTracker.AutoDetectChangesEnabled);
        Assert.Equal(3, observations.Count);

        var flush1 = observations[0];
        Assert.Equal(1, flush1.FlushNumber);
        Assert.Equal(EntityState.Modified, flush1.SessionState);
        Assert.True(flush1.SessionUpdatedAtModified);
        Assert.Equal(EntityState.Added, flush1.MeasurementState);
        Assert.Null(flush1.MeasurementRevIdCurrent);

        var flush2 = observations[1];
        Assert.Equal(2, flush2.FlushNumber);
        Assert.Equal(EntityState.Modified, flush2.MeasurementState);
        Assert.True(flush2.MeasurementRevIdModified);
        Assert.Null(flush2.MeasurementRevIdOriginal);
        Assert.Equal(rec.Value.RevisionId!.Value, flush2.MeasurementRevIdCurrent);

        var flush3 = observations[2];
        Assert.Equal(3, flush3.FlushNumber);
        Assert.Equal(EntityState.Unchanged, flush3.MeasurementState);
        Assert.False(flush3.MeasurementRevIdModified);
        Assert.Equal(rec.Value.RevisionId!.Value, flush3.MeasurementRevIdCurrent);

        Assert.Equal(5L, session.Sessions[0].ConcurrencyVersion);
        Assert.Equal(1, session.CommitCount);
        Assert.Equal(EntityState.Unchanged, db.Entry(unrelatedEquip).State);
        Assert.Equal("Unrelated Clean Kettle", unrelatedEquip.Name);
    }

    [Fact]
    public async Task ChangeSelectionAsync_with_disabled_AutoDetectChanges_marks_CurrentCalculationId_modified_at_pointer_flush_before_fake_detection()
    {
        var db = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(fixedNow);
        var session = CreateSeededSession(db, ogMeasurementId: null, currentCalcId: null);
        var uow = new EfUnitOfWork(session, new FixedTimeProvider(fixedNow));
        var repo = new BrewMeasurementWriteRepository(
            uow,
            db,
            new UnavailableBrewMeasurementConfirmationContext(),
            BrewMeasurementWriteRepositoryTests.CreateRealCorrectionService(),
            BrewMeasurementWriteRepositoryTests.CreateRealAutoRecalculator(uow, db),
            new FixedTimeProvider(fixedNow)
        );

        var unrelatedEquip = new EquipmentRow
        {
            Id = Guid.NewGuid(),
            UserId = otherOwnerId,
            Kind = "Kettle",
            Name = "Unrelated Clean Kettle",
            OperationalStatus = "Serviceable",
            CreatedAt = fixedNow,
            UpdatedAt = fixedNow,
            ConcurrencyVersion = 1L,
        };
        db.Attach(unrelatedEquip);
        db.ChangeTracker.AutoDetectChangesEnabled = false;

        var probeDetectEvents = 0;
        var inProbe = false;
        EventHandler<DetectChangesEventArgs> countProbeDetect = (_, _) =>
        {
            if (inProbe)
            {
                probeDetectEvents++;
            }
        };
        db.ChangeTracker.DetectingAllChanges += countProbeDetect;

        var observations = new List<SelectionFlushObservation>();
        session.OnBeforeFlushDetect = flushNum =>
        {
            inProbe = true;
            try
            {
                var sessionEntry = db
                    .ChangeTracker.Entries<BrewSessionRow>()
                    .Single(e => e.Entity.Id == sessionId);
                var calcProp = sessionEntry.Property(s => s.CurrentCalculationId);
                var actualResultIds = session
                    .Calculations.Where(c =>
                        string.Equals(c.Scope, "ActualResult", StringComparison.Ordinal)
                    )
                    .Select(c => c.Id)
                    .ToArray();
                observations.Add(
                    new SelectionFlushObservation(
                        FlushNumber: flushNum,
                        SessionState: sessionEntry.State,
                        SessionUpdatedAtModified: sessionEntry
                            .Property(s => s.UpdatedAt)
                            .IsModified,
                        SessionVersion: sessionEntry.Entity.ConcurrencyVersion,
                        CalcIdModified: calcProp.IsModified,
                        CalcIdOriginal: calcProp.OriginalValue,
                        CalcIdCurrent: calcProp.CurrentValue,
                        ActualResultIds: actualResultIds
                    )
                );
            }
            finally
            {
                inProbe = false;
            }
        };

        CommandResult<BrewBotApp.Application.BrewMeasurements.Models.Results.BrewMeasurementSelectionResult> sel;
        try
        {
            sel = await repo.ChangeSelectionAsync(
                ownerId,
                BrewMeasurementWriteSelectionTests.PrepareSelection(
                    "autodetect-sel-og-pointer",
                    sessionId,
                    4,
                    "OG",
                    "Set",
                    meas1Id,
                    rev1Id
                )
            );
        }
        finally
        {
            db.ChangeTracker.DetectingAllChanges -= countProbeDetect;
        }

        Assert.True(sel.IsSuccess && sel.Value!.Committed, $"Selection failed: {sel.Error}");
        Assert.Equal(5, sel.Value.SessionConcurrencyVersion);
        Assert.Equal(0, probeDetectEvents);
        Assert.False(db.ChangeTracker.AutoDetectChangesEnabled);
        Assert.Equal(4, observations.Count);

        var flush1 = observations[0];
        Assert.Equal(1, flush1.FlushNumber);
        Assert.Equal(EntityState.Modified, flush1.SessionState);
        Assert.True(flush1.SessionUpdatedAtModified);
        Assert.False(flush1.CalcIdModified);
        Assert.Null(flush1.CalcIdCurrent);
        Assert.Empty(flush1.ActualResultIds);

        var flush2 = observations[1];
        Assert.Equal(2, flush2.FlushNumber);
        Assert.False(flush2.CalcIdModified);
        Assert.Null(flush2.CalcIdCurrent);
        var newCalcId = Assert.Single(flush2.ActualResultIds);

        var flush3 = observations[2];
        Assert.Equal(3, flush3.FlushNumber);
        Assert.Equal(EntityState.Modified, flush3.SessionState);
        Assert.True(flush3.CalcIdModified);
        Assert.Null(flush3.CalcIdOriginal);
        Assert.Equal(newCalcId, flush3.CalcIdCurrent);
        Assert.Equal(5L, flush3.SessionVersion);

        var flush4 = observations[3];
        Assert.Equal(4, flush4.FlushNumber);
        Assert.Equal(EntityState.Unchanged, flush4.SessionState);
        Assert.False(flush4.CalcIdModified);
        Assert.Equal(newCalcId, flush4.CalcIdCurrent);
        Assert.Equal(5L, flush4.SessionVersion);

        Assert.Equal(5L, session.Sessions[0].ConcurrencyVersion);
        Assert.Equal(newCalcId, session.Sessions[0].CurrentCalculationId);
        Assert.Equal(1, session.CommitCount);
        Assert.Equal(EntityState.Unchanged, db.Entry(unrelatedEquip).State);
        Assert.Equal("Unrelated Clean Kettle", unrelatedEquip.Name);
    }

    private sealed record RecordFlushObservation(
        int FlushNumber,
        EntityState SessionState,
        bool SessionUpdatedAtModified,
        long SessionVersion,
        EntityState? MeasurementState,
        bool MeasurementRevIdModified,
        Guid? MeasurementRevIdOriginal,
        Guid? MeasurementRevIdCurrent
    );

    private sealed record SelectionFlushObservation(
        int FlushNumber,
        EntityState SessionState,
        bool SessionUpdatedAtModified,
        long SessionVersion,
        bool CalcIdModified,
        Guid? CalcIdOriginal,
        Guid? CalcIdCurrent,
        Guid[] ActualResultIds
    );

    private static IdentityMapUnitOfWorkSession CreateSeededSession(
        BrewBotDbContext db,
        Guid? ogMeasurementId = null,
        Guid? currentCalcId = null
    )
    {
        var s = new IdentityMapUnitOfWorkSession(db);
        var opId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        var planRevisionId = Guid.NewGuid();
        s.Plans.Add(
            new BrewPlanRow
            {
                Id = planId,
                UserId = ownerId,
                SourceRecipeVersionId = Guid.NewGuid(),
                SourceRecipeName = "Scope Test Recipe",
                SchedulePrecision = "Date",
                CurrentRevisionId = planRevisionId,
                FrozenRevisionId = planRevisionId,
                Name = "Scope Test Plan",
                Status = "Confirmed",
                CreatedAt = fixedNow.AddDays(-2),
                UpdatedAt = fixedNow.AddDays(-2),
                ConcurrencyVersion = 1L,
            }
        );
        s.PlanRevisions.Add(
            new BrewPlanRevisionRow
            {
                Id = planRevisionId,
                UserId = ownerId,
                BrewPlanId = planId,
                SourceRecipeVersionId = Guid.NewGuid(),
                RevisionNumber = 1,
                NameSnapshot = "Scope Test Plan",
                TargetVolumeMl = 20_000m,
                CreatedAt = fixedNow.AddDays(-2),
            }
        );
        foreach (var cId in new[] { calc1Id, calc2Id })
        {
            s.Calculations.Add(
                new BrewCalculationRow
                {
                    Id = cId,
                    UserId = ownerId,
                    BrewPlanId = planId,
                    PlanRevisionId = planRevisionId,
                    BrewSessionId = sessionId,
                    Scope = "ActualForecast",
                    PlanVersion = 1L,
                    SessionVersion = 4L,
                    EngineVersion = "1.0.0",
                    EfficiencySource = "Unknown",
                    MissingInputCodes = [],
                    CreatedAt = fixedNow.AddDays(-1),
                }
            );
        }

        s.Sessions.Add(
            new BrewSessionRow
            {
                Id = sessionId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                Status = "Fermenting",
                StartedAt = fixedNow.AddDays(-2),
                CurrentCalculationId = currentCalcId,
                CreatedAt = fixedNow.AddDays(-2),
                UpdatedAt = fixedNow.AddDays(-1),
                ConcurrencyVersion = 4L,
            }
        );
        s.Settings.Add(
            new UserSettingsRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                TimeZone = "UTC",
                Language = "en",
                UnitSystem = "Metric",
                DensityUnit = "SG",
                DensityMethod = "Hydrometer",
                RepeatSeconds = 300,
                CreatedAt = fixedNow.AddDays(-10),
                UpdatedAt = fixedNow.AddDays(-10),
                ConcurrencyVersion = 1L,
            }
        );

        void AddDensity(Guid mId, Guid rId, decimal rawSg)
        {
            s.Measurements.Add(
                new BrewMeasurementRow
                {
                    Id = mId,
                    UserId = ownerId,
                    BrewSessionId = sessionId,
                    Kind = "Density",
                    CurrentRevisionId = rId,
                    CreatedAt = fixedNow.AddHours(-2),
                    UpdatedAt = fixedNow.AddHours(-2),
                    ConcurrencyVersion = 1L,
                }
            );
            s.Revisions.Add(
                new MeasurementRevisionRow
                {
                    Id = rId,
                    UserId = ownerId,
                    MeasurementId = mId,
                    BrewSessionId = sessionId,
                    RevisionNumber = 1,
                    OperationId = opId,
                    RawValue = rawSg,
                    RawUnit = "SG",
                    Stage = "PostBoil",
                    Method = "Hydrometer",
                    TemperatureC = 20m,
                    CalibrationTemperatureC = 20m,
                    ObservedOn = observedDate,
                    ObservedTimeZone = "UTC",
                    TimePrecision = "Date",
                    FermentationContext = "BeforeAlcohol",
                    IsVoid = false,
                    CreatedAt = fixedNow.AddHours(-2),
                }
            );
        }

        AddDensity(meas1Id, rev1Id, 1.050m);
        AddDensity(meas2Id, rev2Id, 1.052m);
        AddDensity(meas3Id, rev3Id, 1.054m);

        if (ogMeasurementId.HasValue)
        {
            s.Selections.Add(
                new BrewMeasurementSelectionRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    BrewSessionId = sessionId,
                    Role = "OG",
                    MeasurementId = ogMeasurementId.Value,
                    OperationId = opId,
                    CreatedAt = fixedNow.AddHours(-2),
                    UpdatedAt = fixedNow.AddHours(-2),
                    ConcurrencyVersion = 1L,
                }
            );
        }

        return s;
    }

    private sealed class IdentityMapUnitOfWorkSession(BrewBotDbContext db) : IUnitOfWorkSession
    {
        private readonly List<JsonDocument> materializedDocuments = [];

        public List<DomainOperationRow> Operations { get; } = [];
        public List<DomainAuditRow> Audits { get; } = [];
        public List<BrewSessionRow> Sessions { get; } = [];
        public List<BrewPlanRow> Plans { get; } = [];
        public List<BrewPlanRevisionRow> PlanRevisions { get; } = [];
        public List<BrewSessionStepRow> Steps { get; } = [];
        public List<BrewIngredientUsageRow> Usages { get; } = [];
        public List<BrewUsageRevisionRow> UsageRevisions { get; } = [];
        public List<BrewCalculationRow> Calculations { get; } = [];
        public List<CalculationMeasurementInputRow> CalculationMeasurementInputs { get; } = [];
        public List<CalculationUsageInputRow> CalculationUsageInputs { get; } = [];
        public List<UserSettingsRow> Settings { get; } = [];
        public List<MeasurementDeviceRow> Devices { get; } = [];
        public List<EquipmentRow> Equipment { get; } = [];
        public List<BrewMeasurementRow> Measurements { get; } = [];
        public List<MeasurementRevisionRow> Revisions { get; } = [];
        public List<BrewMeasurementSelectionRow> Selections { get; } = [];
        public List<MeasurementCorrectionRow> Corrections { get; } = [];
        public List<BrewEventRow> Events { get; } = [];
        public List<ConversationMessageRow> Messages { get; } = [];

        public bool HasQueryFault { get; set; }
        public bool HasPendingChanges { get; private set; }
        public bool TrackAddedMeasurements { get; set; }
        public Action<int>? OnBeforeFlushDetect { get; set; }
        public int BeginCount { get; private set; }
        public int FlushCount { get; private set; }
        public int CommitCount { get; private set; }
        public int RollbackCount { get; private set; }
        public int AddCount { get; private set; }

        public void ResetCounters()
        {
            this.BeginCount = 0;
            this.FlushCount = 0;
            this.CommitCount = 0;
            this.RollbackCount = 0;
            this.AddCount = 0;
        }

        public IQueryable<T> GetTable<T>()
            where T : class
        {
            if (typeof(T) == typeof(BrewSessionRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewSessionRow>(this.ResolveTrackedSessions());
            }

            if (typeof(T) == typeof(BrewMeasurementRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewMeasurementRow>(this.ResolveTrackedMeasurements());
            }

            if (typeof(T) == typeof(BrewMeasurementSelectionRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewMeasurementSelectionRow>(
                        this.ResolveTrackedSelections()
                    );
            }

            if (typeof(T) == typeof(DomainOperationRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<DomainOperationRow>(this.Operations);
            }

            if (typeof(T) == typeof(DomainAuditRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<DomainAuditRow>(
                        this.Audits.Select(this.MaterializeAudit)
                    );
            }

            if (typeof(T) == typeof(BrewSessionStepRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<BrewSessionStepRow>(this.Steps);
            }

            if (typeof(T) == typeof(BrewPlanRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<BrewPlanRow>(this.Plans);
            }

            if (typeof(T) == typeof(BrewPlanRevisionRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewPlanRevisionRow>(this.PlanRevisions);
            }

            if (typeof(T) == typeof(BrewIngredientUsageRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<BrewIngredientUsageRow>(this.Usages);
            }

            if (typeof(T) == typeof(BrewUsageRevisionRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewUsageRevisionRow>(this.UsageRevisions);
            }

            if (typeof(T) == typeof(BrewCalculationRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewCalculationRow>(this.Calculations);
            }

            if (typeof(T) == typeof(CalculationMeasurementInputRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<CalculationMeasurementInputRow>(
                        this.CalculationMeasurementInputs
                    );
            }

            if (typeof(T) == typeof(CalculationUsageInputRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<CalculationUsageInputRow>(this.CalculationUsageInputs);
            }

            if (typeof(T) == typeof(UserSettingsRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<UserSettingsRow>(this.Settings);
            }

            if (typeof(T) == typeof(MeasurementDeviceRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<MeasurementDeviceRow>(this.Devices);
            }

            if (typeof(T) == typeof(EquipmentRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<EquipmentRow>(this.Equipment);
            }

            if (typeof(T) == typeof(MeasurementRevisionRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<MeasurementRevisionRow>(this.Revisions);
            }

            if (typeof(T) == typeof(MeasurementCorrectionRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<MeasurementCorrectionRow>(this.Corrections);
            }

            if (typeof(T) == typeof(BrewEventRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<BrewEventRow>(this.Events);
            }

            if (typeof(T) == typeof(ConversationMessageRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<ConversationMessageRow>(this.Messages);
            }

            throw new NotSupportedException($"Unexpected table {typeof(T).Name}");
        }

        // AsNoTracking materializes fresh JSON per query. Disposing a projection must
        // not invalidate the backing audit or any subsequent replay.
        private DomainAuditRow MaterializeAudit(DomainAuditRow row)
        {
            var details = row.Details is null
                ? null
                : JsonDocument.Parse(row.Details.RootElement.GetRawText());
            if (details is not null)
            {
                this.materializedDocuments.Add(details);
            }

            return new DomainAuditRow
            {
                Id = row.Id,
                UserId = row.UserId,
                OperationId = row.OperationId,
                EntityKind = row.EntityKind,
                EntityId = row.EntityId,
                Action = row.Action,
                Details = details,
                CreatedAt = row.CreatedAt,
            };
        }

        private List<BrewSessionRow> ResolveTrackedSessions()
        {
            var result = new List<BrewSessionRow>(this.Sessions.Count);
            foreach (var row in this.Sessions)
            {
                var existing = db
                    .ChangeTracker.Entries<BrewSessionRow>()
                    .FirstOrDefault(e => e.Entity.Id == row.Id);
                if (existing is not null)
                {
                    result.Add(existing.Entity);
                }
                else
                {
                    var clone = new BrewSessionRow
                    {
                        Id = row.Id,
                        UserId = row.UserId,
                        BrewPlanId = row.BrewPlanId,
                        PlanRevisionId = row.PlanRevisionId,
                        Status = row.Status,
                        StartedAt = row.StartedAt,
                        CompletedAt = row.CompletedAt,
                        CancelledAt = row.CancelledAt,
                        CurrentCalculationId = row.CurrentCalculationId,
                        CreatedAt = row.CreatedAt,
                        UpdatedAt = row.UpdatedAt,
                        ConcurrencyVersion = row.ConcurrencyVersion,
                        ArchivedAt = row.ArchivedAt,
                        BoilStepId = row.BoilStepId,
                    };
                    db.Attach(clone);
                    result.Add(clone);
                }
            }

            return result;
        }

        private List<BrewMeasurementRow> ResolveTrackedMeasurements()
        {
            var result = new List<BrewMeasurementRow>(this.Measurements.Count);
            foreach (var row in this.Measurements)
            {
                var existing = db
                    .ChangeTracker.Entries<BrewMeasurementRow>()
                    .FirstOrDefault(e => e.Entity.Id == row.Id);
                if (existing is not null)
                {
                    result.Add(existing.Entity);
                }
                else
                {
                    var clone = new BrewMeasurementRow
                    {
                        Id = row.Id,
                        UserId = row.UserId,
                        BrewSessionId = row.BrewSessionId,
                        Kind = row.Kind,
                        CurrentRevisionId = row.CurrentRevisionId,
                        CreatedAt = row.CreatedAt,
                        UpdatedAt = row.UpdatedAt,
                        ConcurrencyVersion = row.ConcurrencyVersion,
                    };
                    db.Attach(clone);
                    result.Add(clone);
                }
            }

            return result;
        }

        private List<BrewMeasurementSelectionRow> ResolveTrackedSelections()
        {
            var result = new List<BrewMeasurementSelectionRow>(this.Selections.Count);
            foreach (var row in this.Selections)
            {
                var existing = db
                    .ChangeTracker.Entries<BrewMeasurementSelectionRow>()
                    .FirstOrDefault(e => e.Entity.Id == row.Id);
                if (existing is not null)
                {
                    result.Add(existing.Entity);
                }
                else
                {
                    var clone = new BrewMeasurementSelectionRow
                    {
                        Id = row.Id,
                        UserId = row.UserId,
                        BrewSessionId = row.BrewSessionId,
                        Role = row.Role,
                        MeasurementId = row.MeasurementId,
                        OperationId = row.OperationId,
                        CreatedAt = row.CreatedAt,
                        UpdatedAt = row.UpdatedAt,
                        ConcurrencyVersion = row.ConcurrencyVersion,
                    };
                    db.Attach(clone);
                    result.Add(clone);
                }
            }

            return result;
        }

        public void Add<T>(T entity)
            where T : class
        {
            this.HasPendingChanges = true;
            this.AddCount++;
            switch (entity)
            {
                case DomainOperationRow op:
                    this.Operations.Add(op);
                    break;
                case DomainAuditRow audit:
                    this.Audits.Add(audit);
                    break;
                case BrewMeasurementRow m:
                    this.Measurements.Add(m);
                    if (this.TrackAddedMeasurements)
                    {
                        db.Add(m);
                    }
                    break;
                case MeasurementRevisionRow rev:
                    this.Revisions.Add(rev);
                    break;
                case BrewMeasurementSelectionRow sel:
                    this.Selections.Add(sel);
                    break;
                case MeasurementCorrectionRow corr:
                    this.Corrections.Add(corr);
                    break;
                case BrewEventRow ev:
                    this.Events.Add(ev);
                    break;
                case BrewCalculationRow calc:
                    this.Calculations.Add(calc);
                    break;
                case CalculationMeasurementInputRow mi:
                    this.CalculationMeasurementInputs.Add(mi);
                    break;
                case CalculationUsageInputRow ui:
                    this.CalculationUsageInputs.Add(ui);
                    break;
                default:
                    throw new NotSupportedException($"Unexpected Add {typeof(T).Name}");
            }
        }

        public void AddRange<T>(IReadOnlyCollection<T> entities)
            where T : class
        {
            foreach (var e in entities)
            {
                this.Add(e);
            }
        }

        public void Remove<T>(T entity)
            where T : class
        {
            this.HasPendingChanges = true;
            if (entity is BrewMeasurementSelectionRow sel)
            {
                this.Selections.RemoveAll(x => x.Id == sel.Id);
                return;
            }

            throw new NotSupportedException($"Unexpected Remove {typeof(T).Name}");
        }

        public void RemoveRange<T>(IReadOnlyCollection<T> entities)
            where T : class => throw new NotSupportedException();

        public Task BeginAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            this.BeginCount++;
            return Task.CompletedTask;
        }

        public Task FlushAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            this.FlushCount++;
            this.HasPendingChanges = false;
            this.OnBeforeFlushDetect?.Invoke(this.FlushCount);
            db.ChangeTracker.DetectChanges();
            foreach (var entry in db.ChangeTracker.Entries().ToList())
            {
                if (
                    entry.Entity is BrewSessionRow trackedSession
                    && entry.State == EntityState.Modified
                )
                {
                    var backing = this.Sessions.FirstOrDefault(s => s.Id == trackedSession.Id);
                    if (entry.Property(nameof(BrewSessionRow.UpdatedAt)).IsModified)
                    {
                        trackedSession.ConcurrencyVersion++;
                        if (backing is not null)
                        {
                            backing.ConcurrencyVersion = trackedSession.ConcurrencyVersion;
                        }
                    }

                    if (
                        backing is not null
                        && entry.Property(nameof(BrewSessionRow.CurrentCalculationId)).IsModified
                    )
                    {
                        backing.CurrentCalculationId = trackedSession.CurrentCalculationId;
                    }
                }
            }

            db.ChangeTracker.AcceptAllChanges();

            return Task.CompletedTask;
        }

        public Task CommitAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            this.CommitCount++;
            return Task.CompletedTask;
        }

        public Task RollbackAsync(CancellationToken cancellationToken)
        {
            this.RollbackCount++;
            this.HasPendingChanges = false;
            return Task.CompletedTask;
        }

        public Task DisposeTransactionAsync(CancellationToken cancellationToken)
        {
            foreach (var document in this.materializedDocuments)
            {
                document.Dispose();
            }
            this.materializedDocuments.Clear();
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
