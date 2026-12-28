using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewMeasurementWriteReplayTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid sessionId = Guid.Parse("88888888-8888-8888-8888-888888888801");
    private static readonly DateTimeOffset fixedNow = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly observedDate = new(2026, 12, 13);

    [Fact]
    public async Task Boundary_guards_reject_null_dependencies_empty_owner_null_command_and_cancellation()
    {
        var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
        var db = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(fixedNow);
        var confirmation = new UnavailableBrewMeasurementConfirmationContext();
        var correction = BrewMeasurementWriteRepositoryTests.CreateRealCorrectionService();
        var recalculator = BrewMeasurementWriteRepositoryTests.CreateRealAutoRecalculator(uow, db);
        var time = new BrewMeasurementWriteRepositoryTests.FixedTimeProvider(fixedNow);

        Assert.Throws<ArgumentNullException>(() =>
            new BrewMeasurementWriteRepository(
                null!,
                db,
                confirmation,
                correction,
                recalculator,
                time
            )
        );
        Assert.Throws<ArgumentNullException>(() =>
            new BrewMeasurementWriteRepository(
                uow,
                null!,
                confirmation,
                correction,
                recalculator,
                time
            )
        );
        Assert.Throws<ArgumentNullException>(() =>
            new BrewMeasurementWriteRepository(uow, db, null!, correction, recalculator, time)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new BrewMeasurementWriteRepository(uow, db, confirmation, null!, recalculator, time)
        );
        Assert.Throws<ArgumentNullException>(() =>
            new BrewMeasurementWriteRepository(uow, db, confirmation, correction, null!, time)
        );

        var repo = new BrewMeasurementWriteRepository(
            uow,
            db,
            confirmation,
            correction,
            recalculator,
            time
        );
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var cmd = BrewMeasurementWriteRepositoryTests.PrepareRecord(
            "k1",
            sessionId,
            1,
            new BrewObservationInput("Density", 1.020m, observedDate, "SG", "Hydrometer")
        );

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.RecordAsync(ownerId, cmd, cts.Token)
        );
        await Assert.ThrowsAsync<ArgumentException>(() => repo.RecordAsync(Guid.Empty, cmd));
        await Assert.ThrowsAsync<ArgumentNullException>(() => repo.RecordAsync(ownerId, null!));
    }

    [Fact]
    public async Task RecordAsync_enforces_lock_order_replays_after_session_cancelled_and_rejects_different_intent_or_corrupt_audit()
    {
        var capturedLocks = new List<long>();
        var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
        BrewMeasurementWriteRepositoryTests.SeedSession(uow, "Brewing", version: 4);
        BrewMeasurementWriteRepositoryTests.SeedSettings(
            uow,
            "Europe/Minsk",
            "SG",
            "Hydrometer",
            null
        );

        var db = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(fixedNow, capturedLocks);
        var repo = new BrewMeasurementWriteRepository(
            uow,
            db,
            new UnavailableBrewMeasurementConfirmationContext(),
            BrewMeasurementWriteRepositoryTests.CreateRealCorrectionService(),
            BrewMeasurementWriteRepositoryTests.CreateRealAutoRecalculator(uow, db),
            new BrewMeasurementWriteRepositoryTests.FixedTimeProvider(fixedNow)
        );

        var obs = new BrewObservationInput("Density", 1.020m, observedDate, "SG", "Hydrometer");
        var prepared = BrewMeasurementWriteRepositoryTests.PrepareRecord(
            "rec-1",
            sessionId,
            4,
            obs
        );

        var first = await repo.RecordAsync(ownerId, prepared);
        Assert.True(first.IsSuccess, $"Unexpected error: {first.Error}");
        Assert.False(first.Value!.WasReplayed);
        // Omitted ObservedTimeZone reads UserSettings -> acquires Idempotency -> Account -> Session
        var expectedAccountLockKey = BinaryPrimitives.ReadInt64BigEndian(
            SHA256.HashData(Encoding.UTF8.GetBytes($"brewbot:account:v1:{ownerId:N}"))
        );
        Assert.Equal(
            [
                InventoryWriteLocks.ComputeIdempotencyLockKey(ownerId, "rec-1"),
                expectedAccountLockKey,
                BrewSessionWriteLocks.ComputeOwnerSessionLockKey(ownerId),
            ],
            capturedLocks
        );

        // Cancel session and change settings; replay must still return original response before session/settings checks
        uow.Sessions[0].Status = "Cancelled";
        uow.Settings[0].TimeZone = "UTC";
        capturedLocks.Clear();

        var replay = await repo.RecordAsync(ownerId, prepared);
        Assert.True(replay.IsSuccess, $"Unexpected error: {replay.Error}");
        Assert.True(replay.Value!.WasReplayed);
        Assert.Equal(
            [InventoryWriteLocks.ComputeIdempotencyLockKey(ownerId, "rec-1")],
            capturedLocks
        );
        Assert.Equal(first.Value.OperationId, replay.Value.OperationId);
        Assert.Equal(first.Value.MeasurementId, replay.Value.MeasurementId);
        Assert.Equal(first.Value.RevisionId, replay.Value.RevisionId);
        Assert.Equal(5, replay.Value.SessionConcurrencyVersion);
        Assert.Equal("Europe/Minsk", replay.Value.Observation.ObservedTimeZone);
        Assert.Single(uow.Measurements);

        // Different value with same committed key -> Conflict(IdempotencyKey)
        var differentIntent = BrewMeasurementWriteRepositoryTests.PrepareRecord(
            "rec-1",
            sessionId,
            4,
            obs with
            {
                RawValue = 1.018m,
            }
        );
        var conflict = await repo.RecordAsync(ownerId, differentIntent);
        Assert.False(conflict.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, conflict.Error?.Kind);
        Assert.Equal("IdempotencyKey", conflict.Error?.Field);
        Assert.True(uow.LastTransaction!.RolledBackCleanly);

        // Corrupt audit snapshot -> InvalidData(IdempotencyKey)
        uow.Audits[0].Details = JsonDocument.Parse("{\"schemaVersion\":999}");
        var corrupt = await repo.RecordAsync(ownerId, prepared);
        Assert.False(corrupt.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, corrupt.Error?.Kind);
        Assert.Equal("IdempotencyKey", corrupt.Error?.Field);
        Assert.True(uow.LastTransaction!.RolledBackCleanly);
    }

    [Fact]
    public async Task RecordAsync_maps_concurrency_exception_and_rolls_back_on_phase2_failure()
    {
        var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
        BrewMeasurementWriteRepositoryTests.SeedSession(uow, "Brewing", version: 4);
        BrewMeasurementWriteRepositoryTests.SeedSettings(uow, "UTC", "SG", "Hydrometer", null);

        var db = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(fixedNow);
        var repo = new BrewMeasurementWriteRepository(
            uow,
            db,
            new UnavailableBrewMeasurementConfirmationContext(),
            BrewMeasurementWriteRepositoryTests.CreateRealCorrectionService(),
            BrewMeasurementWriteRepositoryTests.CreateRealAutoRecalculator(uow, db),
            new BrewMeasurementWriteRepositoryTests.FixedTimeProvider(fixedNow)
        );

        // Concurrency exception on commit -> Conflict(ExpectedSessionConcurrencyVersion)
        uow.OnCommitException = () => new DbUpdateConcurrencyException("race");
        var race = await repo.RecordAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRecord(
                "rec-race",
                sessionId,
                4,
                new BrewObservationInput("Density", 1.020m, observedDate, "SG", "Hydrometer")
            )
        );
        Assert.False(race.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, race.Error?.Kind);
        Assert.Equal("ExpectedSessionConcurrencyVersion", race.Error?.Field);

        // Exception between Phase 1 and Phase 2 -> propagates and rolls back cleanly
        uow.OnCommitException = null;
        uow.Sessions[0].ConcurrencyVersion = 4;
        uow.Operations.Clear();
        uow.OnSaveChanges = call =>
        {
            if (call == 4)
            {
                throw new InvalidOperationException("Simulated phase 2 failure");
            }
        };

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repo.RecordAsync(
                ownerId,
                BrewMeasurementWriteRepositoryTests.PrepareRecord(
                    "rec-phase2-fail",
                    sessionId,
                    4,
                    new BrewObservationInput("Density", 1.020m, observedDate, "SG", "Hydrometer")
                )
            )
        );
    }

    [Fact]
    public async Task Replay_rejects_corrupted_entity_id_session_version_revision_number_confirmation_precision_and_tampered_value()
    {
        var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
        BrewMeasurementWriteRepositoryTests.SeedSession(uow, "Fermenting", version: 4);
        BrewMeasurementWriteRepositoryTests.SeedSettings(
            uow,
            "Europe/Minsk",
            "SG",
            "Hydrometer",
            null
        );

        var db = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(fixedNow);
        var repo = new BrewMeasurementWriteRepository(
            uow,
            db,
            new UnavailableBrewMeasurementConfirmationContext(),
            BrewMeasurementWriteRepositoryTests.CreateRealCorrectionService(),
            BrewMeasurementWriteRepositoryTests.CreateRealAutoRecalculator(uow, db),
            new BrewMeasurementWriteRepositoryTests.FixedTimeProvider(fixedNow)
        );

        var obs = new BrewObservationInput(
            "Density",
            1.052m,
            observedDate,
            "SG",
            "Hydrometer",
            ObservedTimeZone: "Europe/Minsk",
            Stage: "PostBoil",
            FermentationContext: "BeforeAlcohol"
        );
        var prepared = BrewMeasurementWriteRepositoryTests.PrepareRecord(
            "rec-int",
            sessionId,
            4,
            obs
        );
        var rec = await repo.RecordAsync(ownerId, prepared);
        Assert.True(rec.IsSuccess);

        var validAuditJson = uow.Audits[0].Details!.RootElement.GetRawText();
        var originalEntityId = uow.Audits[0].EntityId;

        // 1. EntityId mismatch
        uow.Audits[0].EntityId = Guid.NewGuid();
        var badEntity = await repo.RecordAsync(ownerId, prepared);
        Assert.Equal(CommandFailureKind.InvalidData, badEntity.Error?.Kind);
        Assert.Equal("IdempotencyKey", badEntity.Error?.Field);
        uow.Audits[0].EntityId = originalEntityId;

        // 2. SessionConcurrencyVersion != expected + 1 (e.g., 99 instead of 5)
        uow.Audits[0].Details = JsonDocument.Parse(
            validAuditJson.Replace(
                "\"sessionConcurrencyVersion\":5",
                "\"sessionConcurrencyVersion\":99",
                StringComparison.Ordinal
            )
        );
        var badVer = await repo.RecordAsync(ownerId, prepared);
        Assert.Equal(CommandFailureKind.InvalidData, badVer.Error?.Kind);

        // 3. RevisionNumber != 1 for Record
        uow.Audits[0].Details = JsonDocument.Parse(
            validAuditJson.Replace(
                "\"revisionNumber\":1",
                "\"revisionNumber\":2",
                StringComparison.Ordinal
            )
        );
        var badRevNum = await repo.RecordAsync(ownerId, prepared);
        Assert.Equal(CommandFailureKind.InvalidData, badRevNum.Error?.Kind);

        // 4. Unexpected wasConfirmed=true for Record
        uow.Audits[0].Details = JsonDocument.Parse(
            validAuditJson.Replace(
                "\"wasConfirmed\":false",
                "\"wasConfirmed\":true",
                StringComparison.Ordinal
            )
        );
        var badConfirm = await repo.RecordAsync(ownerId, prepared);
        Assert.Equal(CommandFailureKind.InvalidData, badConfirm.Error?.Kind);

        // 5. TimePrecision=Instant with ObservedAt=null
        uow.Audits[0].Details = JsonDocument.Parse(
            validAuditJson.Replace(
                "\"timePrecision\":\"Date\"",
                "\"timePrecision\":\"Instant\"",
                StringComparison.Ordinal
            )
        );
        var badPrecision = await repo.RecordAsync(ownerId, prepared);
        Assert.Equal(CommandFailureKind.InvalidData, badPrecision.Error?.Kind);

        // 6. Tampered explicit RawValue (1.099 instead of 1.052)
        uow.Audits[0].Details = JsonDocument.Parse(
            validAuditJson.Replace(
                "\"rawValue\":\"1.052\"",
                "\"rawValue\":\"1.099\"",
                StringComparison.Ordinal
            )
        );
        var tamperedValue = await repo.RecordAsync(ownerId, prepared);
        Assert.Equal(CommandFailureKind.InvalidData, tamperedValue.Error?.Kind);

        // 7. Incompatible kind/unit
        uow.Audits[0].Details = JsonDocument.Parse(
            validAuditJson.Replace(
                "\"rawUnit\":\"SG\"",
                "\"rawUnit\":\"pH\"",
                StringComparison.Ordinal
            )
        );
        var badUnit = await repo.RecordAsync(ownerId, prepared);
        Assert.Equal(CommandFailureKind.InvalidData, badUnit.Error?.Kind);

        // Restore valid audit -> replay succeeds again
        uow.Audits[0].Details = JsonDocument.Parse(validAuditJson);
        var restored = await repo.RecordAsync(ownerId, prepared);
        Assert.True(restored.IsSuccess);
        Assert.True(restored.Value!.WasReplayed);
    }

    [Fact]
    public async Task Confirmed_revise_replays_after_subsequent_revision_and_stale_preview_allows_fresh_preview()
    {
        var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
        BrewMeasurementWriteRepositoryTests.SeedSession(uow, "Fermenting", version: 4);
        BrewMeasurementWriteRepositoryTests.SeedSettings(
            uow,
            "Europe/Minsk",
            "SG",
            "Hydrometer",
            null
        );
        var db = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(fixedNow);
        var confirmationContext = new TestBrewMeasurementConfirmationContext();
        var repo = new BrewMeasurementWriteRepository(
            uow,
            db,
            confirmationContext,
            BrewMeasurementWriteRepositoryTests.CreateRealCorrectionService(),
            BrewMeasurementWriteRepositoryTests.CreateRealAutoRecalculator(uow, db),
            new BrewMeasurementWriteRepositoryTests.FixedTimeProvider(fixedNow)
        );

        var obs1 = new BrewObservationInput(
            "Density",
            1.052m,
            observedDate,
            "SG",
            "Hydrometer",
            ObservedTimeZone: "Europe/Minsk",
            Stage: "PostBoil",
            FermentationContext: "BeforeAlcohol"
        );
        var rec = await repo.RecordAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRecord("rec-1", sessionId, 4, obs1)
        );
        var mId = rec.Value!.MeasurementId;
        var r1Id = rec.Value.RevisionId!.Value;

        uow.Selections.Add(
            new BrewBotApp.Infrastructure.Persistence.Models.Brewing.BrewMeasurementSelectionRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                Role = "OG",
                MeasurementId = mId,
                OperationId = rec.Value.OperationId!.Value,
                CreatedAt = fixedNow,
                UpdatedAt = fixedNow,
                ConcurrencyVersion = 1L,
            }
        );

        // Preview for 1.050
        var obs2 = BrewMeasurementWriteRepositoryTests.ToReplacement(
            obs1 with
            {
                RawValue = 1.050m,
            }
        );
        var prev = await repo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "rev-og",
                sessionId,
                5,
                mId,
                r1Id,
                obs2
            )
        );
        var oldPreviewHash = prev.Value!.Preview!.PreviewHash;

        // Stale preview: changed value (1.048) with same key and oldPreviewHash -> Conflict(ConfirmedPreviewHash), 0 writes
        var obs2Modified = obs2 with
        {
            RawValue = 1.048m,
        };
        confirmationContext.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementRevise",
            "rev-og",
            sessionId,
            mId,
            oldPreviewHash,
            prev.Value.Preview.IssuedAtUtc,
            prev.Value.Preview.ExpiresAtUtc,
            fixedNow,
            SourceMessageId: null,
            CallbackDigest: Enumerable.Repeat((byte)0x11, 32).ToArray()
        );
        var stale = await repo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "rev-og",
                sessionId,
                5,
                mId,
                r1Id,
                obs2Modified,
                oldPreviewHash
            )
        );
        Assert.Equal(CommandFailureKind.Conflict, stale.Error?.Kind);
        Assert.Equal("ConfirmedPreviewHash", stale.Error?.Field);
        Assert.Single(uow.Revisions);

        // Fresh preview for 1.048 succeeds, then confirm succeeds (R2)
        confirmationContext.Current = null;
        var freshPrev = await repo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "rev-og",
                sessionId,
                5,
                mId,
                r1Id,
                obs2Modified
            )
        );
        Assert.True(freshPrev.IsSuccess);
        confirmationContext.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementRevise",
            "rev-og",
            sessionId,
            mId,
            freshPrev.Value!.Preview!.PreviewHash,
            freshPrev.Value.Preview.IssuedAtUtc,
            freshPrev.Value.Preview.ExpiresAtUtc,
            fixedNow,
            SourceMessageId: null,
            CallbackDigest: Enumerable.Repeat((byte)0x22, 32).ToArray()
        );
        var confirmCmd = BrewMeasurementWriteRepositoryTests.PrepareRevise(
            "rev-og",
            sessionId,
            5,
            mId,
            r1Id,
            obs2Modified,
            freshPrev.Value.Preview.PreviewHash
        );
        var confirmedR2 = await repo.ReviseAsync(ownerId, confirmCmd);
        Assert.True(confirmedR2.IsSuccess);
        Assert.Equal(2, confirmedR2.Value!.RevisionNumber);

        // Apply a subsequent R3 revision
        var obs3 = obs2 with
        {
            RawValue = 1.047m,
        };
        confirmationContext.Current = null;
        var prevR3 = await repo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "rev-og-3",
                sessionId,
                6,
                mId,
                confirmedR2.Value.RevisionId!.Value,
                obs3
            )
        );
        confirmationContext.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementRevise",
            "rev-og-3",
            sessionId,
            mId,
            prevR3.Value!.Preview!.PreviewHash,
            prevR3.Value.Preview.IssuedAtUtc,
            prevR3.Value.Preview.ExpiresAtUtc,
            fixedNow,
            SourceMessageId: null,
            CallbackDigest: Enumerable.Repeat((byte)0x33, 32).ToArray()
        );
        var confirmedR3 = await repo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "rev-og-3",
                sessionId,
                6,
                mId,
                confirmedR2.Value.RevisionId.Value,
                obs3,
                prevR3.Value.Preview.PreviewHash
            )
        );
        Assert.True(confirmedR3.IsSuccess);
        Assert.Equal(3, confirmedR3.Value!.RevisionNumber);

        // Capture raw audit JSON before replay (in-memory fake shares the JsonDocument reference)
        var r2Audit = uow.Audits.Single(a =>
            a.OperationId == confirmedR2.Value.OperationId && a.EntityKind == "BrewMeasurement"
        );
        var r2AuditJson = r2Audit.Details!.RootElement.GetRawText();

        // Replay exact confirmed R2 request after R3 WITHOUT active confirmation context -> returns R2 with WasReplayed=true
        confirmationContext.Current = null;
        var replayR2 = await repo.ReviseAsync(ownerId, confirmCmd);
        Assert.True(replayR2.IsSuccess, $"Unexpected error: {replayR2.Error}");
        Assert.True(replayR2.Value!.WasReplayed);
        Assert.Equal(confirmedR2.Value.RevisionId, replayR2.Value.RevisionId);
        Assert.Equal(2, replayR2.Value.RevisionNumber);
        Assert.Equal(6, replayR2.Value.SessionConcurrencyVersion);

        // Corrupt confirmedPreviewHash on R2 audit -> InvalidData(IdempotencyKey)
        r2Audit.Details = JsonDocument.Parse(
            r2AuditJson.Replace(
                freshPrev.Value.Preview.PreviewHash,
                new string('0', 64),
                StringComparison.Ordinal
            )
        );
        var corruptedConfirmReplay = await repo.ReviseAsync(ownerId, confirmCmd);
        Assert.Equal(CommandFailureKind.InvalidData, corruptedConfirmReplay.Error?.Kind);
        Assert.Equal("IdempotencyKey", corruptedConfirmReplay.Error?.Field);
    }
}
