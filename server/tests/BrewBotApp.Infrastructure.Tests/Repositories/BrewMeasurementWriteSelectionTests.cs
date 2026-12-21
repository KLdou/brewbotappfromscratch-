using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Repositories;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewMeasurementWriteSelectionTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid otherOwnerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2");
    private static readonly Guid sessionId = Guid.Parse("88888888-8888-8888-8888-888888888801");
    private static readonly Guid calcId = Guid.Parse("55555555-5555-5555-5555-555555555501");
    private static readonly DateTimeOffset baseNow = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly observedDate = new(2026, 12, 13);

    internal static PreparedChangeBrewMeasurementSelection PrepareSelection(
        string key,
        Guid brewSessionId,
        long version,
        string role,
        string action,
        Guid measurementId,
        Guid expectedRevisionId,
        string? confirmedPreviewHash = null
    )
    {
        var cmd = new ChangeBrewMeasurementSelectionCommand(
            key,
            brewSessionId,
            version,
            role,
            action,
            measurementId,
            expectedRevisionId,
            confirmedPreviewHash
        );
        return new PreparedChangeBrewMeasurementSelection(
            cmd,
            BrewMeasurementSelectionHash.ComputeChangeSelectionHash(cmd)
        );
    }

    [Fact]
    public async Task ChangeSelectionAsync_sets_free_role_immediately_enforces_lock_order_and_rejects_duplicate_or_incompatible()
    {
        var capturedLocks = new List<long>();
        var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
        BrewMeasurementWriteRepositoryTests.SeedSession(
            uow,
            "Fermenting",
            version: 4,
            currentCalculationId: calcId
        );
        var db = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(baseNow, capturedLocks);
        var repo = new BrewMeasurementWriteRepository(
            uow,
            db,
            new UnavailableBrewMeasurementConfirmationContext(),
            BrewMeasurementWriteRepositoryTests.CreateRealCorrectionService(),
            BrewMeasurementWriteRepositoryTests.CreateRealAutoRecalculator(uow, db),
            new BrewMeasurementWriteRepositoryTests.FixedTimeProvider(baseNow)
        );

        var rec = await repo.RecordAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRecord(
                "sel-rec-1",
                sessionId,
                4,
                new BrewObservationInput(
                    "Density",
                    1.052m,
                    observedDate,
                    "SG",
                    "Hydrometer",
                    ObservedTimeZone: "UTC",
                    Stage: "PostBoil",
                    FermentationContext: "BeforeAlcohol",
                    TemperatureC: 20m
                )
            )
        );
        Assert.True(rec.IsSuccess);
        var m1Id = rec.Value!.MeasurementId;
        var r1Id = rec.Value.RevisionId!.Value;

        // Incompatible role (FG for PostBoil/BeforeAlcohol) -> Conflict(Role)
        var incompat = await repo.ChangeSelectionAsync(
            ownerId,
            PrepareSelection("sel-bad-role", sessionId, 5, "FG", "Set", m1Id, r1Id)
        );
        Assert.False(incompat.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, incompat.Error?.Kind);
        Assert.Equal("Role", incompat.Error?.Field);

        // Unexpected confirmation on free role -> Conflict(ConfirmedPreviewHash)
        var unexpectedConfirm = await repo.ChangeSelectionAsync(
            ownerId,
            PrepareSelection(
                "sel-unexp-conf",
                sessionId,
                5,
                "OG",
                "Set",
                m1Id,
                r1Id,
                new string('a', 64)
            )
        );
        Assert.False(unexpectedConfirm.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, unexpectedConfirm.Error?.Kind);
        Assert.Equal("ConfirmedPreviewHash", unexpectedConfirm.Error?.Field);

        // First Set of free role OG commits immediately, updates CurrentCalculationId, acquires Idempotency -> Session
        capturedLocks.Clear();
        var setRes = await repo.ChangeSelectionAsync(
            ownerId,
            PrepareSelection("sel-og-1", sessionId, 5, "OG", "Set", m1Id, r1Id)
        );
        Assert.True(setRes.IsSuccess, $"Unexpected error: {setRes.Error}");
        Assert.True(setRes.Value!.Committed);
        Assert.False(setRes.Value.WasReplayed);
        Assert.Equal(6L, setRes.Value.SessionConcurrencyVersion);
        Assert.Equal("OG", setRes.Value.Role);
        Assert.Equal("Set", setRes.Value.Action);
        Assert.Null(setRes.Value.PreviousSelection);
        Assert.Equal(m1Id, setRes.Value.CurrentSelection!.MeasurementId);
        Assert.Equal(r1Id, setRes.Value.CurrentSelection.RevisionId);
        Assert.NotNull(uow.Sessions[0].CurrentCalculationId);
        Assert.NotEqual(calcId, uow.Sessions[0].CurrentCalculationId);
        Assert.Contains(
            uow.Calculations,
            c =>
                c.Id == uow.Sessions[0].CurrentCalculationId
                && string.Equals(c.Scope, "ActualResult", StringComparison.Ordinal)
        );
        Assert.Single(uow.Selections);
        Assert.Equal(
            [
                InventoryWriteLocks.ComputeIdempotencyLockKey(ownerId, "sel-og-1"),
                BrewSessionWriteLocks.ComputeOwnerSessionLockKey(ownerId),
            ],
            capturedLocks
        );

        // Re-assigning the SAME measurement under a different key -> Conflict(MeasurementId)
        var duplicate = await repo.ChangeSelectionAsync(
            ownerId,
            PrepareSelection("sel-og-dup", sessionId, 6, "OG", "Set", m1Id, r1Id)
        );
        Assert.False(duplicate.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, duplicate.Error?.Kind);
        Assert.Equal("MeasurementId", duplicate.Error?.Field);

        // Cross-owner -> NotFound
        var crossOwner = await repo.ChangeSelectionAsync(
            otherOwnerId,
            PrepareSelection("sel-other-owner", sessionId, 6, "OG", "Clear", m1Id, r1Id)
        );
        Assert.Equal(CommandFailureKind.NotFound, crossOwner.Error?.Kind);
    }

    [Fact]
    public async Task ChangeSelectionAsync_replace_and_clear_require_preview_and_30_min_trusted_confirmation_and_fail_closed()
    {
        var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
        BrewMeasurementWriteRepositoryTests.SeedSession(uow, "Fermenting", version: 1);
        var confirmationContext = new TestBrewMeasurementConfirmationContext();
        var clock = new AdjustableTimeProvider(baseNow);
        var db = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(baseNow);
        var repo = new BrewMeasurementWriteRepository(
            uow,
            db,
            confirmationContext,
            BrewMeasurementWriteRepositoryTests.CreateRealCorrectionService(),
            BrewMeasurementWriteRepositoryTests.CreateRealAutoRecalculator(uow, db),
            clock
        );

        var obs = new BrewObservationInput(
            "Density",
            1.052m,
            observedDate,
            "SG",
            "Hydrometer",
            ObservedTimeZone: "UTC",
            Stage: "PostBoil",
            FermentationContext: "BeforeAlcohol",
            TemperatureC: 20m
        );
        var rec1 = await repo.RecordAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRecord("r1", sessionId, 1, obs)
        );
        var rec2 = await repo.RecordAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRecord(
                "r2",
                sessionId,
                2,
                obs with
                {
                    RawValue = 1.055m,
                }
            )
        );
        var m1 = rec1.Value!.MeasurementId;
        var r1 = rec1.Value.RevisionId!.Value;
        var m2 = rec2.Value!.MeasurementId;
        var r2 = rec2.Value.RevisionId!.Value;

        // Initial Set OG = M1 (v3 -> v4)
        var initialSet = await repo.ChangeSelectionAsync(
            ownerId,
            PrepareSelection("set-m1", sessionId, 3, "OG", "Set", m1, r1)
        );
        Assert.True(initialSet.IsSuccess);

        // Replace OG M1 -> M2 without confirmation returns Preview (no writes, v4 unchanged)
        var preview = await repo.ChangeSelectionAsync(
            ownerId,
            PrepareSelection("rep-m2", sessionId, 4, "OG", "Set", m2, r2)
        );
        Assert.True(preview.IsSuccess, $"Unexpected error: {preview.Error}");
        Assert.False(preview.Value!.Committed);
        Assert.Equal(4L, preview.Value.SessionConcurrencyVersion);
        Assert.Null(preview.Value.OperationId);
        Assert.Null(preview.Value.CommittedAt);
        Assert.Empty(preview.Value.Corrections);
        Assert.NotNull(preview.Value.Preview);
        Assert.Equal(m1, preview.Value.Preview!.CurrentSelection.MeasurementId);
        Assert.Equal(m2, preview.Value.Preview.ProposedSelection!.MeasurementId);
        Assert.Equal(baseNow, preview.Value.Preview.IssuedAtUtc);
        Assert.Equal(baseNow.AddMinutes(30), preview.Value.Preview.ExpiresAtUtc);
        Assert.True(uow.LastTransaction!.RolledBackCleanly);

        // Client hash WITHOUT trusted confirmation -> PermissionDenied
        var unverified = await repo.ChangeSelectionAsync(
            ownerId,
            PrepareSelection(
                "rep-m2",
                sessionId,
                4,
                "OG",
                "Set",
                m2,
                r2,
                preview.Value.Preview.PreviewHash
            )
        );
        Assert.Equal(CommandFailureKind.PermissionDenied, unverified.Error?.Kind);

        // Trusted confirmation via SourceMessageId commits replacement (v4 -> v5)
        var msgId = Guid.NewGuid();
        uow.Messages.Add(
            new ConversationMessageRow
            {
                Id = msgId,
                UserId = ownerId,
                ConversationId = Guid.NewGuid(),
                Role = "User",
                Kind = "Text",
                Text = "Replace OG",
                BrewSessionId = sessionId,
                CreatedAt = baseNow,
            }
        );
        confirmationContext.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementSelectionChange",
            "rep-m2",
            sessionId,
            m2,
            preview.Value.Preview.PreviewHash,
            preview.Value.Preview.IssuedAtUtc,
            preview.Value.Preview.ExpiresAtUtc,
            baseNow,
            SourceMessageId: msgId,
            CallbackDigest: null
        );
        var replaced = await repo.ChangeSelectionAsync(
            ownerId,
            PrepareSelection(
                "rep-m2",
                sessionId,
                4,
                "OG",
                "Set",
                m2,
                r2,
                preview.Value.Preview.PreviewHash
            )
        );
        Assert.True(replaced.IsSuccess, $"Unexpected error: {replaced.Error}");
        Assert.True(replaced.Value!.Committed);
        Assert.Equal(5L, replaced.Value.SessionConcurrencyVersion);
        Assert.Equal(m1, replaced.Value.PreviousSelection!.MeasurementId);
        Assert.Equal(m2, replaced.Value.CurrentSelection!.MeasurementId);
        Assert.Single(uow.Selections);
        Assert.Equal(m2, uow.Selections[0].MeasurementId);
        Assert.Equal(msgId, uow.Operations[^1].ConfirmationSourceMessageId);

        // Clear wrong measurement (M1 instead of M2) -> Conflict(MeasurementId)
        confirmationContext.Current = null;
        var clearWrong = await repo.ChangeSelectionAsync(
            ownerId,
            PrepareSelection("clr-wrong", sessionId, 5, "OG", "Clear", m1, r1)
        );
        Assert.Equal(CommandFailureKind.Conflict, clearWrong.Error?.Kind);
        Assert.Equal("MeasurementId", clearWrong.Error?.Field);

        // Clear M2 -> preview -> confirm with 32-byte callback digest -> selection removed
        var clearPreview = await repo.ChangeSelectionAsync(
            ownerId,
            PrepareSelection("clr-m2", sessionId, 5, "OG", "Clear", m2, r2)
        );
        Assert.True(clearPreview.IsSuccess);
        Assert.False(clearPreview.Value!.Committed);
        Assert.Null(clearPreview.Value.Preview!.ProposedSelection);

        var digest = Enumerable.Repeat((byte)0x5C, 32).ToArray();
        confirmationContext.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementSelectionChange",
            "clr-m2",
            sessionId,
            m2,
            clearPreview.Value.Preview.PreviewHash,
            clearPreview.Value.Preview.IssuedAtUtc,
            clearPreview.Value.Preview.ExpiresAtUtc,
            baseNow,
            SourceMessageId: null,
            CallbackDigest: digest
        );
        var cleared = await repo.ChangeSelectionAsync(
            ownerId,
            PrepareSelection(
                "clr-m2",
                sessionId,
                5,
                "OG",
                "Clear",
                m2,
                r2,
                clearPreview.Value.Preview.PreviewHash
            )
        );
        Assert.True(cleared.IsSuccess, $"Unexpected error: {cleared.Error}");
        Assert.True(cleared.Value!.Committed);
        Assert.Empty(uow.Selections);
        Assert.Null(cleared.Value.CurrentSelection);
        Assert.Equal(m2, cleared.Value.PreviousSelection!.MeasurementId);
        Assert.Equal(digest, uow.Operations[^1].ConfirmationCallbackDigest);
    }

    [Theory]
    [InlineData("OG")]
    [InlineData("FG")]
    public async Task ChangeSelectionAsync_rejects_confirmation_when_related_revision_changed_even_with_same_session_version(
        string role
    )
    {
        var refDeviceId = Guid.Parse("66666666-6666-6666-6666-666666666602");
        var refEquipId = Guid.Parse("66666666-6666-6666-6666-666666666612");
        var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
        BrewMeasurementWriteRepositoryTests.SeedSession(uow, "Fermenting", version: 1);
        BrewMeasurementWriteRepositoryTests.SeedDevice(
            uow,
            refDeviceId,
            refEquipId,
            "Refractometer",
            "ATC Refractometer",
            wcf: 1.04m
        );
        var confirmationContext = new TestBrewMeasurementConfirmationContext();
        var clock = new AdjustableTimeProvider(baseNow);
        var db = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(baseNow);
        var repo = new BrewMeasurementWriteRepository(
            uow,
            db,
            confirmationContext,
            BrewMeasurementWriteRepositoryTests.CreateRealCorrectionService(),
            BrewMeasurementWriteRepositoryTests.CreateRealAutoRecalculator(uow, db),
            clock
        );

        var og1 = await repo.RecordAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRecord(
                "fgbind-og1",
                sessionId,
                1,
                new BrewObservationInput(
                    "Density",
                    13.0m,
                    observedDate,
                    "Brix",
                    "Refractometer",
                    DeviceId: refDeviceId,
                    ObservedTimeZone: "UTC",
                    Stage: "PostBoil",
                    FermentationContext: "BeforeAlcohol"
                )
            )
        );
        var replacement = await repo.RecordAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRecord(
                "fgbind-replacement",
                sessionId,
                2,
                new BrewObservationInput(
                    "Density",
                    role == "OG" ? 13.52m : 6.01m,
                    observedDate,
                    "Brix",
                    "Refractometer",
                    DeviceId: refDeviceId,
                    ObservedTimeZone: "UTC",
                    Stage: role == "OG" ? "PostBoil" : "Fermentation",
                    FermentationContext: role == "OG" ? "BeforeAlcohol" : "AlcoholPresent"
                )
            )
        );
        var fg = await repo.RecordAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRecord(
                "fgbind-fg",
                sessionId,
                3,
                new BrewObservationInput(
                    "Density",
                    6.24m,
                    observedDate,
                    "Brix",
                    "Refractometer",
                    DeviceId: refDeviceId,
                    ObservedTimeZone: "UTC",
                    Stage: "Fermentation",
                    FermentationContext: "AlcoholPresent"
                )
            )
        );

        await repo.ChangeSelectionAsync(
            ownerId,
            PrepareSelection(
                "fgbind-set-og1",
                sessionId,
                4,
                "OG",
                "Set",
                og1.Value!.MeasurementId,
                og1.Value.RevisionId!.Value
            )
        );
        await repo.ChangeSelectionAsync(
            ownerId,
            PrepareSelection(
                "fgbind-set-fg",
                sessionId,
                5,
                "FG",
                "Set",
                fg.Value!.MeasurementId,
                fg.Value.RevisionId!.Value
            )
        );

        // Preview the replacement at session v6.
        var preview = await repo.ChangeSelectionAsync(
            ownerId,
            PrepareSelection(
                "fgbind-replace",
                sessionId,
                6,
                role,
                "Set",
                replacement.Value!.MeasurementId,
                replacement.Value.RevisionId!.Value
            )
        );
        Assert.True(preview.IsSuccess);
        var p = preview.Value!.Preview!;

        // Change only the other selected input without advancing the session.
        var related = role == "OG" ? fg.Value! : og1.Value!;
        var newRelatedRevisionId = Guid.NewGuid();
        var relatedRevision = uow.Revisions.Single(r => r.Id == related.RevisionId!.Value);
        uow.Revisions.Add(
            new BrewBotApp.Infrastructure.Persistence.Models.Brewing.MeasurementRevisionRow
            {
                Id = newRelatedRevisionId,
                UserId = ownerId,
                MeasurementId = related.MeasurementId,
                BrewSessionId = sessionId,
                RevisionNumber = 2,
                OperationId = relatedRevision.OperationId,
                RawValue = role == "OG" ? 6.00m : 13.2m,
                RawUnit = "Brix",
                Stage = relatedRevision.Stage,
                Method = "Refractometer",
                DeviceId = refDeviceId,
                WortCorrectionFactor = 1.04m,
                ObservedOn = observedDate,
                ObservedTimeZone = "UTC",
                TimePrecision = "Date",
                FermentationContext = relatedRevision.FermentationContext,
                IsVoid = false,
                CreatedAt = baseNow,
            }
        );
        uow.Measurements.Single(m => m.Id == related.MeasurementId).CurrentRevisionId =
            newRelatedRevisionId;

        confirmationContext.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementSelectionChange",
            "fgbind-replace",
            sessionId,
            replacement.Value.MeasurementId,
            p.PreviewHash,
            p.IssuedAtUtc,
            p.ExpiresAtUtc,
            baseNow,
            SourceMessageId: null,
            CallbackDigest: Enumerable.Repeat((byte)0x88, 32).ToArray()
        );
        var staleConfirm = await repo.ChangeSelectionAsync(
            ownerId,
            PrepareSelection(
                "fgbind-replace",
                sessionId,
                6,
                role,
                "Set",
                replacement.Value.MeasurementId,
                replacement.Value.RevisionId.Value,
                p.PreviewHash
            )
        );
        Assert.False(staleConfirm.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, staleConfirm.Error?.Kind);
        Assert.Equal("ConfirmedPreviewHash", staleConfirm.Error?.Field);
    }

    [Fact]
    public async Task ChangeSelectionAsync_enforces_expiry_replay_after_expiry_lifecycle_guards_and_role_compatibility()
    {
        var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
        BrewMeasurementWriteRepositoryTests.SeedSession(uow, "Completed", version: 1);
        var confirmationContext = new TestBrewMeasurementConfirmationContext();
        var clock = new AdjustableTimeProvider(baseNow);
        var db = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(baseNow);
        var repo = new BrewMeasurementWriteRepository(
            uow,
            db,
            confirmationContext,
            BrewMeasurementWriteRepositoryTests.CreateRealCorrectionService(),
            BrewMeasurementWriteRepositoryTests.CreateRealAutoRecalculator(uow, db),
            clock
        );

        var volRec = await repo.RecordAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRecord(
                "guard-vol",
                sessionId,
                1,
                new BrewObservationInput(
                    "Volume",
                    20m,
                    observedDate,
                    "L",
                    "Volumetric",
                    ObservedTimeZone: "UTC",
                    Stage: "PostBoil"
                )
            )
        );
        var fgUnknownRec = await repo.RecordAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRecord(
                "guard-fg-unk",
                sessionId,
                2,
                new BrewObservationInput(
                    "Density",
                    1.012m,
                    observedDate,
                    "SG",
                    "Hydrometer",
                    ObservedTimeZone: "UTC",
                    Stage: "Fermentation",
                    FermentationContext: "Unknown"
                )
            )
        );
        var volMId = volRec.Value!.MeasurementId;
        var volR1Id = volRec.Value.RevisionId!.Value;
        var fgMId = fgUnknownRec.Value!.MeasurementId;
        var fgR1Id = fgUnknownRec.Value.RevisionId!.Value;

        // Invalid volume stage (PreBoilVolume for PostBoil) and FG with Unknown context -> Conflict(Role), 0 writes
        var badVolRole = await repo.ChangeSelectionAsync(
            ownerId,
            PrepareSelection("g-bad-vol", sessionId, 3, "PreBoilVolume", "Set", volMId, volR1Id)
        );
        Assert.Equal(CommandFailureKind.Conflict, badVolRole.Error?.Kind);
        Assert.Equal("Role", badVolRole.Error?.Field);

        var badFgRole = await repo.ChangeSelectionAsync(
            ownerId,
            PrepareSelection("g-bad-fg", sessionId, 3, "FG", "Set", fgMId, fgR1Id)
        );
        Assert.Equal(CommandFailureKind.Conflict, badFgRole.Error?.Kind);
        Assert.Equal("Role", badFgRole.Error?.Field);

        // Stale session version & stale revision ID -> Conflict
        Assert.Equal(
            "ExpectedSessionConcurrencyVersion",
            (
                await repo.ChangeSelectionAsync(
                    ownerId,
                    PrepareSelection(
                        "g-stale-v",
                        sessionId,
                        99,
                        "PostBoilVolume",
                        "Set",
                        volMId,
                        volR1Id
                    )
                )
            )
                .Error
                ?.Field
        );
        Assert.Equal(
            "ExpectedCurrentRevisionId",
            (
                await repo.ChangeSelectionAsync(
                    ownerId,
                    PrepareSelection(
                        "g-stale-r",
                        sessionId,
                        3,
                        "PostBoilVolume",
                        "Set",
                        volMId,
                        Guid.NewGuid()
                    )
                )
            )
                .Error
                ?.Field
        );

        // Void target -> Conflict(MeasurementId)
        uow.Revisions.Single(r => r.Id == volR1Id).IsVoid = true;
        Assert.Equal(
            "MeasurementId",
            (
                await repo.ChangeSelectionAsync(
                    ownerId,
                    PrepareSelection(
                        "g-void",
                        sessionId,
                        3,
                        "PostBoilVolume",
                        "Set",
                        volMId,
                        volR1Id
                    )
                )
            )
                .Error
                ?.Field
        );
        uow.Revisions.Single(r => r.Id == volR1Id).IsVoid = false;

        // Archived, Cancelled, and ConcurrencyVersion == long.MaxValue -> Conflict
        uow.Sessions[0].ArchivedAt = baseNow;
        Assert.Equal(
            CommandFailureKind.Conflict,
            (
                await repo.ChangeSelectionAsync(
                    ownerId,
                    PrepareSelection(
                        "g-arch",
                        sessionId,
                        3,
                        "PostBoilVolume",
                        "Set",
                        volMId,
                        volR1Id
                    )
                )
            )
                .Error
                ?.Kind
        );
        uow.Sessions[0].ArchivedAt = null;
        uow.Sessions[0].Status = "Cancelled";
        Assert.Equal(
            CommandFailureKind.Conflict,
            (
                await repo.ChangeSelectionAsync(
                    ownerId,
                    PrepareSelection(
                        "g-cancel",
                        sessionId,
                        3,
                        "PostBoilVolume",
                        "Set",
                        volMId,
                        volR1Id
                    )
                )
            )
                .Error
                ?.Kind
        );
        uow.Sessions[0].Status = "Completed";
        uow.Sessions[0].ConcurrencyVersion = long.MaxValue;
        Assert.Equal(
            "ExpectedSessionConcurrencyVersion",
            (
                await repo.ChangeSelectionAsync(
                    ownerId,
                    PrepareSelection(
                        "g-overflow",
                        sessionId,
                        long.MaxValue,
                        "PostBoilVolume",
                        "Set",
                        volMId,
                        volR1Id
                    )
                )
            )
                .Error
                ?.Field
        );
        uow.Sessions[0].ConcurrencyVersion = 3L;
        Assert.Empty(uow.Selections);

        // Completed session allows Set, then Clear preview -> exact 30-min expiry fails, fresh preview + confirm succeeds, replay after expiry succeeds
        var setOk = await repo.ChangeSelectionAsync(
            ownerId,
            PrepareSelection("g-set-ok", sessionId, 3, "PostBoilVolume", "Set", volMId, volR1Id)
        );
        Assert.True(setOk.IsSuccess, $"Unexpected error: {setOk.Error}");

        uow.Selections.Single().Role = "PreBoilVolume";
        var incompatibleClear = await repo.ChangeSelectionAsync(
            ownerId,
            PrepareSelection("g-broken", sessionId, 4, "PreBoilVolume", "Clear", volMId, volR1Id)
        );
        Assert.Equal(CommandFailureKind.InvalidData, incompatibleClear.Error?.Kind);
        Assert.Equal("Selections", incompatibleClear.Error?.Field);
        uow.Selections.Single().Role = "PostBoilVolume";

        var clearPrev = await repo.ChangeSelectionAsync(
            ownerId,
            PrepareSelection("g-clr", sessionId, 4, "PostBoilVolume", "Clear", volMId, volR1Id)
        );
        var p1 = clearPrev.Value!.Preview!;
        clock.UtcNow = baseNow.AddMinutes(30);
        confirmationContext.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementSelectionChange",
            "g-clr",
            sessionId,
            volMId,
            p1.PreviewHash,
            p1.IssuedAtUtc,
            p1.ExpiresAtUtc,
            baseNow.AddMinutes(5),
            SourceMessageId: null,
            CallbackDigest: Enumerable.Repeat((byte)0x31, 32).ToArray()
        );
        var expired = await repo.ChangeSelectionAsync(
            ownerId,
            PrepareSelection(
                "g-clr",
                sessionId,
                4,
                "PostBoilVolume",
                "Clear",
                volMId,
                volR1Id,
                p1.PreviewHash
            )
        );
        Assert.Equal(CommandFailureKind.Conflict, expired.Error?.Kind);
        Assert.Equal("ConfirmedPreviewHash", expired.Error?.Field);

        // Fresh preview at +30 min, confirm, then advance +2 hours and replay without context -> WasReplayed = true
        confirmationContext.Current = null;
        var clearPrev2 = await repo.ChangeSelectionAsync(
            ownerId,
            PrepareSelection("g-clr", sessionId, 4, "PostBoilVolume", "Clear", volMId, volR1Id)
        );
        var p2 = clearPrev2.Value!.Preview!;
        confirmationContext.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementSelectionChange",
            "g-clr",
            sessionId,
            volMId,
            p2.PreviewHash,
            p2.IssuedAtUtc,
            p2.ExpiresAtUtc,
            clock.UtcNow,
            SourceMessageId: null,
            CallbackDigest: Enumerable.Repeat((byte)0x32, 32).ToArray()
        );
        var clearCmd = PrepareSelection(
            "g-clr",
            sessionId,
            4,
            "PostBoilVolume",
            "Clear",
            volMId,
            volR1Id,
            p2.PreviewHash
        );
        var cleared = await repo.ChangeSelectionAsync(ownerId, clearCmd);
        Assert.True(cleared.IsSuccess, $"Unexpected error: {cleared.Error}");

        clock.UtcNow = baseNow.AddHours(3);
        confirmationContext.Current = null;
        var replayAfterExpiry = await repo.ChangeSelectionAsync(ownerId, clearCmd);
        Assert.True(replayAfterExpiry.IsSuccess, $"Unexpected error: {replayAfterExpiry.Error}");
        Assert.True(replayAfterExpiry.Value!.WasReplayed);
    }

    private sealed class AdjustableTimeProvider(DateTimeOffset initialUtcNow) : TimeProvider
    {
        public DateTimeOffset UtcNow { get; set; } = initialUtcNow;

        public override DateTimeOffset GetUtcNow() => this.UtcNow;
    }
}
