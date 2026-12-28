using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Persistence;
using BrewBotApp.BrewingCalculations.Measurements;
using BrewBotApp.BrewingCalculations.Recipes;
using BrewBotApp.BrewingCalculations.Units;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewMeasurementWriteRepositoryTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid otherOwnerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2");
    private static readonly Guid sessionId = Guid.Parse("88888888-8888-8888-8888-888888888801");
    private static readonly Guid otherSessionId = Guid.Parse(
        "88888888-8888-8888-8888-888888888802"
    );
    private static readonly Guid stepId = Guid.Parse("77777777-7777-7777-7777-777777777701");
    private static readonly Guid hydroDeviceId = Guid.Parse("66666666-6666-6666-6666-666666666601");
    private static readonly Guid hydroEquipId = Guid.Parse("66666666-6666-6666-6666-666666666611");
    private static readonly Guid refDeviceId = Guid.Parse("66666666-6666-6666-6666-666666666602");
    private static readonly Guid refEquipId = Guid.Parse("66666666-6666-6666-6666-666666666612");
    private static readonly Guid calcId = Guid.Parse("55555555-5555-5555-5555-555555555501");
    private static readonly DateTimeOffset fixedNow = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly observedDate = new(2026, 12, 13);

    [Fact]
    public async Task RecordAsync_resolves_explicit_sg_and_hydrometer_over_brix_refractometer_settings_and_uses_two_phase_fk()
    {
        var uow = new MeasurementCapturingUnitOfWork();
        SeedSession(uow, "Fermenting", version: 4, updatedAt: fixedNow);
        SeedSettings(uow, "Europe/Minsk", "Brix", "Refractometer", refDeviceId);
        SeedDevice(uow, refDeviceId, refEquipId, "Refractometer", "ATC Refractometer", wcf: 1.04m);

        var db = CreateDummyDbContext(fixedNow);
        var repo = new BrewMeasurementWriteRepository(
            uow,
            db,
            new UnavailableBrewMeasurementConfirmationContext(),
            CreateRealCorrectionService(),
            CreateRealAutoRecalculator(uow, db),
            new FixedTimeProvider(fixedNow)
        );

        var obs = new BrewObservationInput("Density", 1.020m, observedDate, "SG", "Hydrometer");
        var res = await repo.RecordAsync(ownerId, PrepareRecord("rec-1", sessionId, 4, obs));

        Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
        Assert.True(res.Value!.Committed);
        Assert.False(res.Value.WasReplayed);
        Assert.Equal(5, res.Value.SessionConcurrencyVersion);
        Assert.Equal(1, res.Value.RevisionNumber);
        Assert.Equal("SG", res.Value.Observation.RawUnit);
        Assert.Equal("Hydrometer", res.Value.Observation.Method);
        Assert.Null(res.Value.Observation.DeviceId);
        Assert.Null(res.Value.Observation.DeviceNameSnapshot);
        Assert.Equal("Europe/Minsk", res.Value.Observation.ObservedTimeZone);
        Assert.Equal("Date", res.Value.Observation.TimePrecision);
        Assert.Null(res.Value.Observation.ObservedAt);
        Assert.Null(res.Value.Preview);

        // Two-phase insert: phase 1 saves measurement with null CurrentRevisionId, phase 2 sets it
        Assert.Equal(2, uow.SaveChangesCallCount);
        Assert.Null(uow.MeasurementCurrentRevisionOnFirstSave);
        Assert.Single(uow.Measurements);
        Assert.Equal(res.Value.RevisionId, uow.Measurements[0].CurrentRevisionId);
        Assert.Single(uow.Revisions);
        Assert.Equal(res.Value.OperationId, uow.Revisions[0].OperationId);
        Assert.Single(uow.Events);
        Assert.Equal("MeasurementRecorded", uow.Events[0].Kind);
        Assert.Null(uow.Events[0].OccurredAt);
        Assert.Single(uow.Operations);
        Assert.Equal("BrewMeasurementRecord", uow.Operations[0].Kind);
        Assert.Null(uow.Operations[0].CandidateMeasurementRevisionId);
        Assert.Null(uow.Operations[0].ConfirmedPreviewHash);
        Assert.Null(uow.Operations[0].ConfirmedAt);
    }

    [Fact]
    public async Task RecordAsync_uses_consistent_default_density_device_preserves_7_brix_alcohol_present_and_rejects_conflicts()
    {
        var uow = new MeasurementCapturingUnitOfWork();
        SeedSession(uow, "Fermenting", version: 1);
        SeedSettings(uow, "Europe/Minsk", "Brix", "Refractometer", refDeviceId);
        SeedDevice(uow, refDeviceId, refEquipId, "Refractometer", "ATC Refractometer", wcf: 1.04m);

        var db = CreateDummyDbContext(fixedNow);
        var repo = new BrewMeasurementWriteRepository(
            uow,
            db,
            new UnavailableBrewMeasurementConfirmationContext(),
            CreateRealCorrectionService(),
            CreateRealAutoRecalculator(uow, db),
            new FixedTimeProvider(fixedNow)
        );

        // Omitted unit, method, deviceId, timezone -> resolved from settings & DefaultDensityDeviceId
        var obs = new BrewObservationInput(
            "Density",
            7m,
            observedDate,
            Stage: "Fermentation",
            FermentationContext: "AlcoholPresent"
        );
        var res = await repo.RecordAsync(ownerId, PrepareRecord("rec-brix", sessionId, 1, obs));

        Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
        Assert.Equal(7m, res.Value!.Observation.RawValue);
        Assert.Equal("Brix", res.Value.Observation.RawUnit);
        Assert.Equal("Refractometer", res.Value.Observation.Method);
        Assert.Equal(refDeviceId, res.Value.Observation.DeviceId);
        Assert.Equal("ATC Refractometer", res.Value.Observation.DeviceNameSnapshot);
        Assert.Equal(1.04m, res.Value.Observation.WortCorrectionFactor);

        // Explicit conflicting method vs explicit device
        var mismatch = await repo.RecordAsync(
            ownerId,
            PrepareRecord(
                "rec-conflict",
                sessionId,
                2,
                new BrewObservationInput(
                    "Density",
                    1.020m,
                    observedDate,
                    "SG",
                    "Hydrometer",
                    DeviceId: refDeviceId
                )
            )
        );
        Assert.False(mismatch.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidRequest, mismatch.Error?.Kind);
        Assert.Equal("Method", mismatch.Error?.Field);
        Assert.True(uow.LastTransaction!.RolledBackCleanly);
    }

    [Fact]
    public async Task RecordAsync_rejects_cancelled_archived_other_owner_missing_timezone_and_missing_method()
    {
        var uow = new MeasurementCapturingUnitOfWork();
        SeedSession(uow, "Cancelled", version: 1);
        var db = CreateDummyDbContext(fixedNow);
        var repo = new BrewMeasurementWriteRepository(
            uow,
            db,
            new UnavailableBrewMeasurementConfirmationContext(),
            CreateRealCorrectionService(),
            CreateRealAutoRecalculator(uow, db),
            new FixedTimeProvider(fixedNow)
        );

        var obs = new BrewObservationInput(
            "Density",
            1.020m,
            observedDate,
            "SG",
            "Hydrometer",
            ObservedTimeZone: "UTC"
        );

        var cancelled = await repo.RecordAsync(
            ownerId,
            PrepareRecord("k-cancel", sessionId, 1, obs)
        );
        Assert.Equal(CommandFailureKind.Conflict, cancelled.Error?.Kind);
        Assert.Equal("BrewSessionId", cancelled.Error?.Field);

        var otherOwner = await repo.RecordAsync(
            otherOwnerId,
            PrepareRecord("k-other", sessionId, 1, obs)
        );
        Assert.Equal(CommandFailureKind.NotFound, otherOwner.Error?.Kind);

        uow.Sessions[0].Status = "Completed";
        uow.Sessions[0].ArchivedAt = fixedNow;
        var archived = await repo.RecordAsync(ownerId, PrepareRecord("k-arch", sessionId, 1, obs));
        Assert.Equal(CommandFailureKind.Conflict, archived.Error?.Kind);

        // Active Completed session (late entry allowed!), but no UserSettings and missing timezone
        uow.Sessions[0].ArchivedAt = null;
        var missingTz = await repo.RecordAsync(
            ownerId,
            PrepareRecord(
                "k-notz",
                sessionId,
                1,
                new BrewObservationInput("Density", 1.020m, observedDate, "SG", "Hydrometer")
            )
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, missingTz.Error?.Kind);
        Assert.Equal("ObservedTimeZone", missingTz.Error?.Field);

        // Settings with timezone only, no density method -> missing method
        SeedSettings(uow, "Europe/Minsk", "SG", null, null);
        var missingMethod = await repo.RecordAsync(
            ownerId,
            PrepareRecord(
                "k-nomethod",
                sessionId,
                1,
                new BrewObservationInput("Density", 1.020m, observedDate, "SG")
            )
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, missingMethod.Error?.Kind);
        Assert.Equal("Method", missingMethod.Error?.Field);

        // Completed session with complete inputs succeeds (late entry)
        var lateEntry = await repo.RecordAsync(ownerId, PrepareRecord("k-late", sessionId, 1, obs));
        Assert.True(lateEntry.IsSuccess, $"Unexpected error: {lateEntry.Error}");
    }

    [Fact]
    public async Task ReviseAsync_selected_OG_requires_preview_rolls_back_cleanly_then_commits_on_confirmed_hash_and_retains_role()
    {
        var uow = new MeasurementCapturingUnitOfWork();
        SeedSession(uow, "Fermenting", version: 4, currentCalculationId: calcId);
        SeedSettings(uow, "Europe/Minsk", "SG", "Hydrometer", hydroDeviceId);
        SeedDevice(
            uow,
            hydroDeviceId,
            hydroEquipId,
            "Hydrometer",
            "Glass Hydrometer",
            rawOffset: -0.002m,
            offsetUnit: "SG",
            calTempC: 20m
        );

        var db = CreateDummyDbContext(fixedNow);
        var confirmationContext = new TestBrewMeasurementConfirmationContext();
        var repo = new BrewMeasurementWriteRepository(
            uow,
            db,
            confirmationContext,
            CreateRealCorrectionService(),
            CreateRealAutoRecalculator(uow, db),
            new FixedTimeProvider(fixedNow)
        );

        // 1. Record M1/R1 (v4 -> v5)
        var recObs = new BrewObservationInput(
            "Density",
            1.052m,
            observedDate,
            "SG",
            "Hydrometer",
            DeviceId: hydroDeviceId,
            ObservedTimeZone: "Europe/Minsk",
            Stage: "PostBoil",
            FermentationContext: "BeforeAlcohol"
        );
        var rec = await repo.RecordAsync(ownerId, PrepareRecord("rec-og", sessionId, 4, recObs));
        Assert.True(rec.IsSuccess);
        var m1Id = rec.Value!.MeasurementId;
        var r1Id = rec.Value.RevisionId!.Value;

        // Select M1 as OG, and archive/recalibrate the device afterwards to verify snapshot preservation!
        uow.Selections.Add(
            new BrewMeasurementSelectionRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                Role = "OG",
                MeasurementId = m1Id,
                OperationId = rec.Value.OperationId!.Value,
                CreatedAt = fixedNow,
                UpdatedAt = fixedNow,
                ConcurrencyVersion = 1L,
            }
        );
        uow.Devices[0].ArchivedAt = fixedNow;
        uow.Devices[0].RawOffset = 0.009m;
        uow.Equipment[0].Name = "Renamed Hydrometer";

        // 2. Revise without ConfirmedPreviewHash -> Preview, zero new writes, session stays v5
        var revObs = ToReplacement(recObs with { RawValue = 1.050m, Notes = "Corrected reading" });
        var previewRes = await repo.ReviseAsync(
            ownerId,
            PrepareRevise("rev-og", sessionId, 5, m1Id, r1Id, revObs)
        );
        Assert.True(previewRes.IsSuccess, $"Unexpected error: {previewRes.Error}");
        Assert.False(previewRes.Value!.Committed);
        Assert.False(previewRes.Value.WasReplayed);
        Assert.Equal(5, previewRes.Value.SessionConcurrencyVersion);
        Assert.Null(previewRes.Value.OperationId);
        Assert.Null(previewRes.Value.RevisionId);
        Assert.Null(previewRes.Value.RevisionNumber);
        Assert.Null(previewRes.Value.CommittedAt);
        Assert.NotNull(previewRes.Value.Preview);
        Assert.Equal(r1Id, previewRes.Value.Preview!.CurrentRevisionId);
        Assert.Equal(["OG"], previewRes.Value.Preview.AffectedRoles);
        Assert.Equal(calcId, previewRes.Value.Preview.CurrentCalculationId);
        Assert.Equal(fixedNow, previewRes.Value.Preview.IssuedAtUtc);
        Assert.Equal(fixedNow.AddMinutes(30), previewRes.Value.Preview.ExpiresAtUtc);
        Assert.DoesNotContain(
            previewRes.Value.Preview.Consequences,
            c =>
                c.Contains("refractometer", StringComparison.OrdinalIgnoreCase)
                || c.Contains("IBU", StringComparison.OrdinalIgnoreCase)
                || c.Contains("efficiency", StringComparison.OrdinalIgnoreCase)
        );
        Assert.Contains(
            previewRes.Value.Preview.Consequences,
            c => c.Contains("ABV", StringComparison.OrdinalIgnoreCase)
        );
        Assert.Equal("Glass Hydrometer", previewRes.Value.Observation.DeviceNameSnapshot);
        Assert.Equal(-0.002m, previewRes.Value.Observation.InstrumentOffset);
        Assert.True(uow.LastTransaction!.RolledBackCleanly);
        Assert.Single(uow.Revisions);
        Assert.Single(uow.Operations);

        // 3. Wrong preview hash with trusted context -> Conflict(ConfirmedPreviewHash), zero writes
        var digest = Enumerable.Repeat((byte)0xAB, 32).ToArray();
        confirmationContext.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementRevise",
            "rev-og",
            sessionId,
            m1Id,
            previewRes.Value.Preview.PreviewHash,
            previewRes.Value.Preview.IssuedAtUtc,
            previewRes.Value.Preview.ExpiresAtUtc,
            fixedNow,
            SourceMessageId: null,
            CallbackDigest: digest
        );
        var wrongHash = await repo.ReviseAsync(
            ownerId,
            PrepareRevise("rev-og", sessionId, 5, m1Id, r1Id, revObs, new string('0', 64))
        );
        Assert.False(wrongHash.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, wrongHash.Error?.Kind);
        Assert.Equal("ConfirmedPreviewHash", wrongHash.Error?.Field);
        Assert.True(uow.LastTransaction!.RolledBackCleanly);

        // 4. Confirm with exact PreviewHash + trusted confirmation -> commits R2, session v6, role retained, CurrentCalculationId updated
        var confirmed = await repo.ReviseAsync(
            ownerId,
            PrepareRevise(
                "rev-og",
                sessionId,
                5,
                m1Id,
                r1Id,
                revObs,
                previewRes.Value.Preview.PreviewHash
            )
        );
        Assert.True(confirmed.IsSuccess, $"Unexpected error: {confirmed.Error}");
        Assert.True(confirmed.Value!.Committed);
        Assert.Equal(6, confirmed.Value.SessionConcurrencyVersion);
        Assert.Equal(2, confirmed.Value.RevisionNumber);
        Assert.Null(confirmed.Value.Preview);
        Assert.Equal(2, uow.Revisions.Count);
        Assert.Equal(confirmed.Value.RevisionId, uow.Measurements[0].CurrentRevisionId);
        Assert.Single(uow.Selections);
        Assert.Equal("OG", uow.Selections[0].Role);
        Assert.NotNull(uow.Sessions[0].CurrentCalculationId);
        Assert.NotEqual(calcId, uow.Sessions[0].CurrentCalculationId);
        Assert.Contains(
            uow.Calculations,
            c =>
                c.Id == uow.Sessions[0].CurrentCalculationId
                && string.Equals(c.Scope, "ActualResult", StringComparison.Ordinal)
        );
        Assert.Equal("MeasurementRevised", uow.Events[^1].Kind);
        Assert.Equal(previewRes.Value.Preview.PreviewHash, uow.Operations[^1].ConfirmedPreviewHash);
        Assert.Equal(fixedNow, uow.Operations[^1].ConfirmedAt);
        Assert.Null(uow.Operations[^1].ConfirmationSourceMessageId);
        Assert.Equal(digest, uow.Operations[^1].ConfirmationCallbackDigest);
        Assert.NotSame(digest, uow.Operations[^1].ConfirmationCallbackDigest);
    }

    [Fact]
    public async Task ReviseAsync_rejects_incompatible_selected_role_noop_kind_change_void_and_unexpected_confirmation()
    {
        var uow = new MeasurementCapturingUnitOfWork();
        SeedSession(uow, "Fermenting", version: 4);
        var db = CreateDummyDbContext(fixedNow);
        var repo = new BrewMeasurementWriteRepository(
            uow,
            db,
            new UnavailableBrewMeasurementConfirmationContext(),
            CreateRealCorrectionService(),
            CreateRealAutoRecalculator(uow, db),
            new FixedTimeProvider(fixedNow)
        );

        var recObs = new BrewObservationInput(
            "Density",
            1.052m,
            observedDate,
            "SG",
            "Hydrometer",
            ObservedTimeZone: "UTC",
            Stage: "PostBoil",
            FermentationContext: "BeforeAlcohol"
        );
        var rec = await repo.RecordAsync(ownerId, PrepareRecord("rec-1", sessionId, 4, recObs));
        var m1Id = rec.Value!.MeasurementId;
        var r1Id = rec.Value.RevisionId!.Value;

        // No-op revise -> Conflict(Observation)
        var noop = await repo.ReviseAsync(
            ownerId,
            PrepareRevise("rev-noop", sessionId, 5, m1Id, r1Id, ToReplacement(recObs))
        );
        Assert.Equal(CommandFailureKind.Conflict, noop.Error?.Kind);
        Assert.Equal("Observation", noop.Error?.Field);

        // Kind change -> Conflict(Kind)
        var kindChange = await repo.ReviseAsync(
            ownerId,
            PrepareRevise(
                "rev-kind",
                sessionId,
                5,
                m1Id,
                r1Id,
                new BrewObservationReplacement(
                    "PH",
                    5.3m,
                    observedDate,
                    "pH",
                    "PhMeter",
                    null,
                    "UTC",
                    null,
                    "Mash",
                    null,
                    "Unknown",
                    null,
                    null
                )
            )
        );
        Assert.Equal(CommandFailureKind.Conflict, kindChange.Error?.Kind);
        Assert.Equal("Kind", kindChange.Error?.Field);

        // Unexpected confirmation on unselected measurement -> Conflict(ConfirmedPreviewHash)
        var unexpectedConfirm = await repo.ReviseAsync(
            ownerId,
            PrepareRevise(
                "rev-unexp",
                sessionId,
                5,
                m1Id,
                r1Id,
                ToReplacement(recObs with { RawValue = 1.050m }),
                new string('a', 64)
            )
        );
        Assert.Equal(CommandFailureKind.Conflict, unexpectedConfirm.Error?.Kind);
        Assert.Equal("ConfirmedPreviewHash", unexpectedConfirm.Error?.Field);

        // Select as OG, then try incompatible stage (Fermentation) -> Conflict(Selections)
        uow.Selections.Add(
            new BrewMeasurementSelectionRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                Role = "OG",
                MeasurementId = m1Id,
                OperationId = rec.Value.OperationId!.Value,
                CreatedAt = fixedNow,
                UpdatedAt = fixedNow,
                ConcurrencyVersion = 1L,
            }
        );
        var incompatibleRole = await repo.ReviseAsync(
            ownerId,
            PrepareRevise(
                "rev-incompat",
                sessionId,
                5,
                m1Id,
                r1Id,
                ToReplacement(recObs with { Stage = "Fermentation" })
            )
        );
        Assert.Equal(CommandFailureKind.Conflict, incompatibleRole.Error?.Kind);
        Assert.Equal("Selections", incompatibleRole.Error?.Field);

        // Void revision -> Conflict(MeasurementId)
        uow.Revisions[0].IsVoid = true;
        var voidRev = await repo.ReviseAsync(
            ownerId,
            PrepareRevise(
                "rev-void",
                sessionId,
                5,
                m1Id,
                r1Id,
                ToReplacement(recObs with { RawValue = 1.049m })
            )
        );
        Assert.Equal(CommandFailureKind.Conflict, voidRev.Error?.Kind);
        Assert.Equal("MeasurementId", voidRev.Error?.Field);
    }

    [Fact]
    public async Task ReviseAsync_device_switch_takes_new_snapshot_and_clearing_device_nulls_snapshot_while_corrupt_pointer_returns_InvalidData()
    {
        var uow = new MeasurementCapturingUnitOfWork();
        SeedSession(uow, "Fermenting", version: 1);
        SeedDevice(
            uow,
            hydroDeviceId,
            hydroEquipId,
            "Hydrometer",
            "Glass Hydrometer",
            rawOffset: -0.001m,
            offsetUnit: "SG",
            calTempC: 20m
        );
        SeedDevice(uow, refDeviceId, refEquipId, "Refractometer", "ATC Refractometer", wcf: 1.04m);

        var db = CreateDummyDbContext(fixedNow);
        var repo = new BrewMeasurementWriteRepository(
            uow,
            db,
            new UnavailableBrewMeasurementConfirmationContext(),
            CreateRealCorrectionService(),
            CreateRealAutoRecalculator(uow, db),
            new FixedTimeProvider(fixedNow)
        );

        var rec = await repo.RecordAsync(
            ownerId,
            PrepareRecord(
                "rec-dev",
                sessionId,
                1,
                new BrewObservationInput(
                    "Density",
                    1.050m,
                    observedDate,
                    "SG",
                    "Hydrometer",
                    DeviceId: hydroDeviceId,
                    ObservedTimeZone: "UTC"
                )
            )
        );
        Assert.True(rec.IsSuccess);
        var mId = rec.Value!.MeasurementId;
        var r1Id = rec.Value.RevisionId!.Value;

        // Switch to Refractometer -> new snapshot, R1 snapshot untouched
        var switched = await repo.ReviseAsync(
            ownerId,
            PrepareRevise(
                "rev-switch",
                sessionId,
                2,
                mId,
                r1Id,
                new BrewObservationReplacement(
                    "Density",
                    12.5m,
                    observedDate,
                    "Brix",
                    "Refractometer",
                    refDeviceId,
                    "UTC",
                    null,
                    "Unknown",
                    null,
                    "Unknown",
                    null,
                    null
                )
            )
        );
        Assert.True(switched.IsSuccess, $"Unexpected error: {switched.Error}");
        Assert.Equal("ATC Refractometer", switched.Value!.Observation.DeviceNameSnapshot);
        Assert.Equal(1.04m, switched.Value.Observation.WortCorrectionFactor);
        Assert.Equal("Glass Hydrometer", uow.Revisions[0].DeviceNameSnapshot);

        // Clear DeviceId -> all snapshot fields become null
        var cleared = await repo.ReviseAsync(
            ownerId,
            PrepareRevise(
                "rev-clear",
                sessionId,
                3,
                mId,
                switched.Value.RevisionId!.Value,
                new BrewObservationReplacement(
                    "Density",
                    12.4m,
                    observedDate,
                    "Brix",
                    "Refractometer",
                    null,
                    "UTC",
                    null,
                    "Unknown",
                    null,
                    "Unknown",
                    null,
                    null
                )
            )
        );
        Assert.True(cleared.IsSuccess, $"Unexpected error: {cleared.Error}");
        Assert.Null(cleared.Value!.Observation.DeviceId);
        Assert.Null(cleared.Value.Observation.DeviceNameSnapshot);
        Assert.Null(cleared.Value.Observation.WortCorrectionFactor);

        // Corrupt CurrentRevisionId -> InvalidData(CurrentRevisionId)
        uow.Measurements[0].CurrentRevisionId = Guid.NewGuid();
        var corrupt = await repo.ReviseAsync(
            ownerId,
            PrepareRevise(
                "rev-corrupt",
                sessionId,
                4,
                mId,
                cleared.Value.RevisionId!.Value,
                new BrewObservationReplacement(
                    "Density",
                    12.3m,
                    observedDate,
                    "Brix",
                    "Refractometer",
                    null,
                    "UTC",
                    null,
                    "Unknown",
                    null,
                    "Unknown",
                    null,
                    null
                )
            )
        );
        Assert.Equal(CommandFailureKind.InvalidData, corrupt.Error?.Kind);
        Assert.Equal("CurrentRevisionId", corrupt.Error?.Field);
    }

    [Fact]
    public async Task ReviseAsync_rejects_cancelled_allows_completed_and_enforces_step_and_device_ownership_and_archived_parent()
    {
        var uow = new MeasurementCapturingUnitOfWork();
        SeedSession(uow, "Completed", version: 1);
        SeedDevice(uow, hydroDeviceId, hydroEquipId, "Hydrometer", "Glass Hydrometer");
        // Other owner's device
        var otherDevId = Guid.NewGuid();
        var otherEquipId = Guid.NewGuid();
        uow.Equipment.Add(
            new EquipmentRow
            {
                Id = otherEquipId,
                UserId = otherOwnerId,
                Name = "Other Hydrometer",
                Kind = "MeasuringDevice",
                CreatedAt = fixedNow.AddDays(-5),
                UpdatedAt = fixedNow.AddDays(-5),
                ConcurrencyVersion = 1L,
            }
        );
        uow.Devices.Add(
            new MeasurementDeviceRow
            {
                Id = otherDevId,
                UserId = otherOwnerId,
                EquipmentId = otherEquipId,
                Kind = "Hydrometer",
                CreatedAt = fixedNow.AddDays(-5),
                UpdatedAt = fixedNow.AddDays(-5),
                ConcurrencyVersion = 1L,
            }
        );
        // Step belonging to another session
        uow.Steps.Add(
            new BrewSessionStepRow
            {
                Id = stepId,
                UserId = ownerId,
                BrewSessionId = otherSessionId,
                BrewPlanId = Guid.NewGuid(),
                PlanRevisionId = Guid.NewGuid(),
                Kind = "Measurement",
                NameSnapshot = "Other session step",
                Position = 0,
                Status = "Pending",
                CreatedAt = fixedNow,
                UpdatedAt = fixedNow,
                ConcurrencyVersion = 1L,
            }
        );

        var db = CreateDummyDbContext(fixedNow);
        var repo = new BrewMeasurementWriteRepository(
            uow,
            db,
            new UnavailableBrewMeasurementConfirmationContext(),
            CreateRealCorrectionService(),
            CreateRealAutoRecalculator(uow, db),
            new FixedTimeProvider(fixedNow)
        );

        // Cross-session step -> NotFound(StepId)
        var crossStep = await repo.RecordAsync(
            ownerId,
            PrepareRecord(
                "rec-bad-step",
                sessionId,
                1,
                new BrewObservationInput(
                    "Density",
                    1.050m,
                    observedDate,
                    "SG",
                    "Hydrometer",
                    ObservedTimeZone: "UTC",
                    StepId: stepId
                )
            )
        );
        Assert.Equal(CommandFailureKind.NotFound, crossStep.Error?.Kind);
        Assert.Equal("StepId", crossStep.Error?.Field);

        // Other owner device -> NotFound(DeviceId)
        var otherDev = await repo.RecordAsync(
            ownerId,
            PrepareRecord(
                "rec-other-dev",
                sessionId,
                1,
                new BrewObservationInput(
                    "Density",
                    1.050m,
                    observedDate,
                    "SG",
                    "Hydrometer",
                    DeviceId: otherDevId,
                    ObservedTimeZone: "UTC"
                )
            )
        );
        Assert.Equal(CommandFailureKind.NotFound, otherDev.Error?.Kind);
        Assert.Equal("DeviceId", otherDev.Error?.Field);

        // Archived parent equipment while device itself is active -> Conflict(DeviceId)
        uow.Equipment[0].ArchivedAt = fixedNow;
        var archParent = await repo.RecordAsync(
            ownerId,
            PrepareRecord(
                "rec-arch-parent",
                sessionId,
                1,
                new BrewObservationInput(
                    "Density",
                    1.050m,
                    observedDate,
                    "SG",
                    "Hydrometer",
                    DeviceId: hydroDeviceId,
                    ObservedTimeZone: "UTC"
                )
            )
        );
        Assert.Equal(CommandFailureKind.Conflict, archParent.Error?.Kind);
        Assert.Equal("DeviceId", archParent.Error?.Field);
        uow.Equipment[0].ArchivedAt = null;

        // Record & late Revise in Completed session succeeds
        var rec = await repo.RecordAsync(
            ownerId,
            PrepareRecord(
                "rec-comp",
                sessionId,
                1,
                new BrewObservationInput(
                    "Density",
                    1.050m,
                    observedDate,
                    "SG",
                    "Hydrometer",
                    ObservedTimeZone: "UTC"
                )
            )
        );
        Assert.True(rec.IsSuccess);

        var revComp = await repo.ReviseAsync(
            ownerId,
            PrepareRevise(
                "rev-comp",
                sessionId,
                2,
                rec.Value!.MeasurementId,
                rec.Value.RevisionId!.Value,
                new BrewObservationReplacement(
                    "Density",
                    1.049m,
                    observedDate,
                    "SG",
                    "Hydrometer",
                    null,
                    "UTC",
                    null,
                    "Unknown",
                    null,
                    "Unknown",
                    null,
                    null
                )
            )
        );
        Assert.True(revComp.IsSuccess, $"Unexpected error: {revComp.Error}");

        // Cancelled session rejects ReviseAsync -> Conflict(BrewSessionId)
        uow.Sessions[0].Status = "Cancelled";
        var revCancel = await repo.ReviseAsync(
            ownerId,
            PrepareRevise(
                "rev-cancel",
                sessionId,
                3,
                rec.Value.MeasurementId,
                revComp.Value!.RevisionId!.Value,
                new BrewObservationReplacement(
                    "Density",
                    1.048m,
                    observedDate,
                    "SG",
                    "Hydrometer",
                    null,
                    "UTC",
                    null,
                    "Unknown",
                    null,
                    "Unknown",
                    null,
                    null
                )
            )
        );
        Assert.Equal(CommandFailureKind.Conflict, revCancel.Error?.Kind);
        Assert.Equal("BrewSessionId", revCancel.Error?.Field);
    }

    [Fact]
    public async Task ReviseAsync_full_observation_preserves_all_fields_and_historical_device_snapshot_and_clears_only_device_when_null()
    {
        var uow = new MeasurementCapturingUnitOfWork();
        SeedSession(uow, "Fermenting", version: 4);
        SeedDevice(
            uow,
            hydroDeviceId,
            hydroEquipId,
            "Hydrometer",
            "Glass Hydrometer v1",
            rawOffset: -0.002m,
            offsetUnit: "SG",
            calTempC: 20m
        );
        uow.Steps.Add(
            new BrewSessionStepRow
            {
                Id = stepId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = Guid.NewGuid(),
                PlanRevisionId = Guid.NewGuid(),
                Kind = "Measurement",
                NameSnapshot = "Post-boil OG step",
                Position = 0,
                Status = "Pending",
                CreatedAt = fixedNow,
                UpdatedAt = fixedNow,
                ConcurrencyVersion = 1L,
            }
        );

        var db = CreateDummyDbContext(fixedNow);
        var repo = new BrewMeasurementWriteRepository(
            uow,
            db,
            new UnavailableBrewMeasurementConfirmationContext(),
            CreateRealCorrectionService(),
            CreateRealAutoRecalculator(uow, db),
            new FixedTimeProvider(fixedNow)
        );

        var observedAt = new DateTimeOffset(2026, 12, 13, 10, 15, 30, TimeSpan.Zero);
        var fullInput = new BrewObservationInput(
            "Density",
            1.052m,
            observedDate,
            "SG",
            "Hydrometer",
            DeviceId: hydroDeviceId,
            ObservedTimeZone: "Europe/Minsk",
            ObservedAt: observedAt,
            Stage: "PostBoil",
            StepId: stepId,
            FermentationContext: "BeforeAlcohol",
            TemperatureC: 21.5m,
            Notes: "Original full observation"
        );

        // Record at v4 -> R1 and v5, no automatic selection
        var rec = await repo.RecordAsync(
            ownerId,
            PrepareRecord("full-rec-1", sessionId, 4, fullInput)
        );
        Assert.True(rec.IsSuccess, $"Unexpected error: {rec.Error}");
        Assert.Equal(5L, rec.Value!.SessionConcurrencyVersion);
        Assert.Equal(1, rec.Value.RevisionNumber);
        Assert.Empty(uow.Selections);
        var mId = rec.Value.MeasurementId;
        var r1Id = rec.Value.RevisionId!.Value;

        // Rename & recalibrate the same device after recording
        uow.Equipment[0].Name = "Glass Hydrometer v2 Renamed";
        uow.Devices[0].RawOffset = 0.005m;
        uow.Devices[0].CalibrationTemperatureC = 15m;

        // Ordinary revise (unselected) changing only RawValue -> R2 and v6 without preview, preserving historical snapshot and all fields
        var r2Replacement = new BrewObservationReplacement(
            "Density",
            1.050m,
            observedDate,
            "SG",
            "Hydrometer",
            hydroDeviceId,
            "Europe/Minsk",
            observedAt,
            "PostBoil",
            stepId,
            "BeforeAlcohol",
            21.5m,
            "Original full observation"
        );
        var rev2 = await repo.ReviseAsync(
            ownerId,
            PrepareRevise("full-rev-2", sessionId, 5, mId, r1Id, r2Replacement)
        );
        Assert.True(rev2.IsSuccess, $"Unexpected error: {rev2.Error}");
        Assert.True(rev2.Value!.Committed);
        Assert.Null(rev2.Value.Preview);
        Assert.Equal(6L, rev2.Value.SessionConcurrencyVersion);
        Assert.Equal(2, rev2.Value.RevisionNumber);
        Assert.Equal("Glass Hydrometer v1", rev2.Value.Observation.DeviceNameSnapshot);
        Assert.Equal(-0.002m, rev2.Value.Observation.InstrumentOffset);
        Assert.Equal(20m, rev2.Value.Observation.CalibrationTemperatureC);
        Assert.Equal("Hydrometer", rev2.Value.Observation.Method);
        Assert.Equal(observedAt, rev2.Value.Observation.ObservedAt);
        Assert.Equal("Europe/Minsk", rev2.Value.Observation.ObservedTimeZone);
        Assert.Equal("Instant", rev2.Value.Observation.TimePrecision);
        Assert.Equal(21.5m, rev2.Value.Observation.TemperatureC);
        Assert.Equal(stepId, rev2.Value.Observation.StepId);
        Assert.Equal("Original full observation", rev2.Value.Observation.Notes);
        // R1 untouched
        Assert.Equal(1.052m, uow.Revisions[0].RawValue);
        Assert.Equal("Glass Hydrometer v1", uow.Revisions[0].DeviceNameSnapshot);

        // Explicitly clearing DeviceId clears ONLY device fields, keeping everything else intact
        var r3Replacement = r2Replacement with
        {
            DeviceId = null,
        };
        var rev3 = await repo.ReviseAsync(
            ownerId,
            PrepareRevise(
                "full-rev-3",
                sessionId,
                6,
                mId,
                rev2.Value.RevisionId!.Value,
                r3Replacement
            )
        );
        Assert.True(rev3.IsSuccess, $"Unexpected error: {rev3.Error}");
        Assert.Null(rev3.Value!.Observation.DeviceId);
        Assert.Null(rev3.Value.Observation.DeviceNameSnapshot);
        Assert.Null(rev3.Value.Observation.InstrumentOffset);
        Assert.Null(rev3.Value.Observation.InstrumentOffsetUnit);
        Assert.Null(rev3.Value.Observation.CalibrationTemperatureC);
        Assert.Null(rev3.Value.Observation.WortCorrectionFactor);
        Assert.Equal("Hydrometer", rev3.Value.Observation.Method);
        Assert.Equal(observedAt, rev3.Value.Observation.ObservedAt);
        Assert.Equal("Europe/Minsk", rev3.Value.Observation.ObservedTimeZone);
        Assert.Equal("Instant", rev3.Value.Observation.TimePrecision);
        Assert.Equal(21.5m, rev3.Value.Observation.TemperatureC);
        Assert.Equal(stepId, rev3.Value.Observation.StepId);
        Assert.Equal("Original full observation", rev3.Value.Observation.Notes);
    }

    internal static BrewObservationReplacement ToReplacement(BrewObservationInput input) =>
        new(
            input.Kind,
            input.RawValue,
            input.ObservedOn,
            input.RawUnit ?? throw new ArgumentException("RawUnit required.", nameof(input)),
            input.Method ?? throw new ArgumentException("Method required.", nameof(input)),
            input.DeviceId,
            input.ObservedTimeZone
                ?? throw new ArgumentException("ObservedTimeZone required.", nameof(input)),
            input.ObservedAt,
            input.Stage,
            input.StepId,
            input.FermentationContext,
            input.TemperatureC,
            input.Notes
        );

    internal static PreparedRecordBrewMeasurement PrepareRecord(
        string key,
        Guid brewSessionId,
        long version,
        BrewObservationInput observation
    )
    {
        var cmd = new RecordBrewMeasurementCommand(key, brewSessionId, version, observation);
        return new PreparedRecordBrewMeasurement(
            cmd,
            BrewMeasurementRequestHash.ComputeRecordHash(cmd)
        );
    }

    internal static PreparedReviseBrewMeasurement PrepareRevise(
        string key,
        Guid brewSessionId,
        long version,
        Guid measurementId,
        Guid expectedCurrentRevisionId,
        BrewObservationReplacement observation,
        string? confirmedPreviewHash = null
    )
    {
        var cmd = new ReviseBrewMeasurementCommand(
            key,
            brewSessionId,
            version,
            measurementId,
            expectedCurrentRevisionId,
            observation,
            confirmedPreviewHash
        );
        return new PreparedReviseBrewMeasurement(
            cmd,
            BrewMeasurementRequestHash.ComputeReviseHash(cmd)
        );
    }

    internal static void SeedSession(
        MeasurementCapturingUnitOfWork uow,
        string status,
        long version = 1,
        Guid? currentCalculationId = null,
        DateTimeOffset? updatedAt = null
    )
    {
        var planId = Guid.NewGuid();
        var planRevisionId = Guid.NewGuid();
        uow.Plans.Add(
            new BrewPlanRow
            {
                Id = planId,
                UserId = ownerId,
                SourceRecipeVersionId = Guid.NewGuid(),
                SourceRecipeName = "Test Recipe",
                SchedulePrecision = "Date",
                CurrentRevisionId = planRevisionId,
                FrozenRevisionId = planRevisionId,
                Name = "Test Plan",
                Status = "Confirmed",
                CreatedAt = fixedNow.AddDays(-2),
                UpdatedAt = fixedNow.AddDays(-2),
                ConcurrencyVersion = 1L,
            }
        );
        uow.PlanRevisions.Add(
            new BrewPlanRevisionRow
            {
                Id = planRevisionId,
                UserId = ownerId,
                BrewPlanId = planId,
                SourceRecipeVersionId = Guid.NewGuid(),
                RevisionNumber = 1,
                NameSnapshot = "Test Plan",
                TargetVolumeMl = 20_000m,
                CreatedAt = fixedNow.AddDays(-2),
            }
        );
        uow.Sessions.Add(
            new BrewSessionRow
            {
                Id = sessionId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                Status = status,
                StartedAt = fixedNow.AddDays(-2),
                CurrentCalculationId = currentCalculationId,
                CreatedAt = fixedNow.AddDays(-2),
                UpdatedAt = updatedAt ?? fixedNow.AddDays(-1),
                ConcurrencyVersion = version,
            }
        );
        if (currentCalculationId.HasValue)
        {
            uow.Calculations.Add(
                new BrewCalculationRow
                {
                    Id = currentCalculationId.Value,
                    UserId = ownerId,
                    BrewPlanId = planId,
                    PlanRevisionId = planRevisionId,
                    BrewSessionId = sessionId,
                    Scope = "ActualForecast",
                    PlanVersion = 1L,
                    SessionVersion = version,
                    EngineVersion = "1.0.0",
                    EfficiencySource = "Unknown",
                    MissingInputCodes = [],
                    CreatedAt = fixedNow.AddDays(-1),
                }
            );
        }
    }

    internal static void SeedSettings(
        MeasurementCapturingUnitOfWork uow,
        string timeZone,
        string densityUnit,
        string? densityMethod,
        Guid? defaultDeviceId
    )
    {
        uow.Settings.Clear();
        uow.Settings.Add(
            new UserSettingsRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                TimeZone = timeZone,
                Language = "ru",
                UnitSystem = "Metric",
                DensityUnit = densityUnit,
                DensityMethod = densityMethod,
                DefaultDensityDeviceId = defaultDeviceId,
                RepeatSeconds = 300,
                CreatedAt = fixedNow.AddDays(-10),
                UpdatedAt = fixedNow.AddDays(-10),
                ConcurrencyVersion = 1L,
            }
        );
    }

    internal static void SeedDevice(
        MeasurementCapturingUnitOfWork uow,
        Guid devId,
        Guid equipId,
        string kind,
        string name,
        decimal? rawOffset = null,
        string? offsetUnit = null,
        decimal? calTempC = null,
        decimal? wcf = null
    )
    {
        uow.Equipment.Add(
            new EquipmentRow
            {
                Id = equipId,
                UserId = ownerId,
                Name = name,
                Kind = "MeasurementDevice",
                CreatedAt = fixedNow.AddDays(-10),
                UpdatedAt = fixedNow.AddDays(-10),
                ConcurrencyVersion = 1L,
            }
        );
        uow.Devices.Add(
            new MeasurementDeviceRow
            {
                Id = devId,
                UserId = ownerId,
                EquipmentId = equipId,
                Kind = kind,
                RawOffset = rawOffset,
                OffsetUnit = offsetUnit,
                CalibrationTemperatureC = calTempC,
                WortCorrectionFactor = wcf,
                CreatedAt = fixedNow.AddDays(-10),
                UpdatedAt = fixedNow.AddDays(-10),
                ConcurrencyVersion = 1L,
            }
        );
    }

    internal static BrewMeasurementCorrectionService CreateRealCorrectionService() =>
        new(new MeasurementCorrectionCalculator(), new UnitConversionCalculator());

    internal static IBrewActualResultAutoRecalculator CreateRealAutoRecalculator(
        IUnitOfWork uow,
        BrewBotDbContext db
    ) =>
        new BrewActualResultAutoRecalculator(
            uow,
            db,
            new BrewActualResultWriter(
                uow,
                new BrewActualResultCalculator(
                    CreateRealCorrectionService(),
                    new MeasurementCorrectionCalculator(),
                    new BrewRecipeAndBatchCalculator()
                )
            )
        );

    internal static BrewBotDbContext CreateDummyDbContext(
        DateTimeOffset now,
        List<long>? capturedLocks = null
    )
    {
        var conn = new SuppressDbConnection();
        var builder = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(conn)
            .AddInterceptors(new LockCaptureInterceptor(capturedLocks));
        return OfflineAdvisoryLockTestFixture.AttachOfflineTransaction(
            new BrewBotDbContext(builder.Options, new FixedTimeProvider(now))
        );
    }

    internal sealed class MeasurementCapturingUnitOfWork : IUnitOfWork
    {
        public List<DomainOperationRow> Operations { get; } = [];
        public List<DomainAuditRow> Audits { get; } = [];
        public List<BrewSessionRow> Sessions { get; } = [];
        public List<BrewSessionStepRow> Steps { get; } = [];
        public List<BrewPlanRow> Plans { get; } = [];
        public List<BrewPlanRevisionRow> PlanRevisions { get; } = [];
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

        public int SaveChangesCallCount { get; private set; }
        public Guid? MeasurementCurrentRevisionOnFirstSave { get; private set; }
        public Action<int>? OnSaveChanges { get; set; }
        public Func<Exception?>? OnCommitException { get; set; }
        public FakeTransaction? LastTransaction { get; private set; }

        public IRepository<TEntity> GetRepository<TEntity>()
            where TEntity : class => throw new NotSupportedException();

        public IQueryable<TEntity> GetTable<TEntity>()
            where TEntity : class
        {
            if (typeof(TEntity) == typeof(DomainOperationRow))
            {
                return (IQueryable<TEntity>)
                    new TestAsyncEnumerable<DomainOperationRow>(this.Operations);
            }

            if (typeof(TEntity) == typeof(DomainAuditRow))
            {
                return (IQueryable<TEntity>)new TestAsyncEnumerable<DomainAuditRow>(this.Audits);
            }

            if (typeof(TEntity) == typeof(BrewSessionRow))
            {
                return (IQueryable<TEntity>)new TestAsyncEnumerable<BrewSessionRow>(this.Sessions);
            }

            if (typeof(TEntity) == typeof(BrewSessionStepRow))
            {
                return (IQueryable<TEntity>)new TestAsyncEnumerable<BrewSessionStepRow>(this.Steps);
            }

            if (typeof(TEntity) == typeof(BrewPlanRow))
            {
                return (IQueryable<TEntity>)new TestAsyncEnumerable<BrewPlanRow>(this.Plans);
            }

            if (typeof(TEntity) == typeof(BrewPlanRevisionRow))
            {
                return (IQueryable<TEntity>)
                    new TestAsyncEnumerable<BrewPlanRevisionRow>(this.PlanRevisions);
            }

            if (typeof(TEntity) == typeof(BrewIngredientUsageRow))
            {
                return (IQueryable<TEntity>)
                    new TestAsyncEnumerable<BrewIngredientUsageRow>(this.Usages);
            }

            if (typeof(TEntity) == typeof(BrewUsageRevisionRow))
            {
                return (IQueryable<TEntity>)
                    new TestAsyncEnumerable<BrewUsageRevisionRow>(this.UsageRevisions);
            }

            if (typeof(TEntity) == typeof(BrewCalculationRow))
            {
                return (IQueryable<TEntity>)
                    new TestAsyncEnumerable<BrewCalculationRow>(this.Calculations);
            }

            if (typeof(TEntity) == typeof(CalculationMeasurementInputRow))
            {
                return (IQueryable<TEntity>)
                    new TestAsyncEnumerable<CalculationMeasurementInputRow>(
                        this.CalculationMeasurementInputs
                    );
            }

            if (typeof(TEntity) == typeof(CalculationUsageInputRow))
            {
                return (IQueryable<TEntity>)
                    new TestAsyncEnumerable<CalculationUsageInputRow>(this.CalculationUsageInputs);
            }

            if (typeof(TEntity) == typeof(UserSettingsRow))
            {
                return (IQueryable<TEntity>)new TestAsyncEnumerable<UserSettingsRow>(this.Settings);
            }

            if (typeof(TEntity) == typeof(MeasurementDeviceRow))
            {
                return (IQueryable<TEntity>)
                    new TestAsyncEnumerable<MeasurementDeviceRow>(this.Devices);
            }

            if (typeof(TEntity) == typeof(EquipmentRow))
            {
                return (IQueryable<TEntity>)new TestAsyncEnumerable<EquipmentRow>(this.Equipment);
            }

            if (typeof(TEntity) == typeof(BrewMeasurementRow))
            {
                return (IQueryable<TEntity>)
                    new TestAsyncEnumerable<BrewMeasurementRow>(this.Measurements);
            }

            if (typeof(TEntity) == typeof(MeasurementRevisionRow))
            {
                return (IQueryable<TEntity>)
                    new TestAsyncEnumerable<MeasurementRevisionRow>(this.Revisions);
            }

            if (typeof(TEntity) == typeof(BrewMeasurementSelectionRow))
            {
                return (IQueryable<TEntity>)
                    new TestAsyncEnumerable<BrewMeasurementSelectionRow>(this.Selections);
            }

            if (typeof(TEntity) == typeof(MeasurementCorrectionRow))
            {
                return (IQueryable<TEntity>)
                    new TestAsyncEnumerable<MeasurementCorrectionRow>(this.Corrections);
            }

            if (typeof(TEntity) == typeof(BrewEventRow))
            {
                return (IQueryable<TEntity>)new TestAsyncEnumerable<BrewEventRow>(this.Events);
            }

            if (typeof(TEntity) == typeof(ConversationMessageRow))
            {
                return (IQueryable<TEntity>)
                    new TestAsyncEnumerable<ConversationMessageRow>(this.Messages);
            }

            throw new NotSupportedException($"Unexpected table {typeof(TEntity).Name}");
        }

        public void Add<TEntity>(TEntity entity)
            where TEntity : class
        {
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
                    throw new NotSupportedException($"Unexpected Add {typeof(TEntity).Name}");
            }
        }

        public void AddRange<TEntity>(IEnumerable<TEntity> entities)
            where TEntity : class
        {
            foreach (var entity in entities)
            {
                this.Add(entity);
            }
        }

        public void Remove<TEntity>(TEntity entity)
            where TEntity : class
        {
            switch (entity)
            {
                case BrewMeasurementSelectionRow sel:
                    this.Selections.Remove(sel);
                    break;
                default:
                    throw new NotSupportedException($"Unexpected Remove {typeof(TEntity).Name}");
            }
        }

        public void RemoveRange<TEntity>(IEnumerable<TEntity> entities)
            where TEntity : class => throw new NotSupportedException();

        public Task SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            this.SaveChangesCallCount++;
            if (this.SaveChangesCallCount == 1 && this.Measurements.Count > 0)
            {
                this.MeasurementCurrentRevisionOnFirstSave = this.Measurements[
                    ^1
                ].CurrentRevisionId;
            }

            this.OnSaveChanges?.Invoke(this.SaveChangesCallCount);
            return Task.CompletedTask;
        }

        public Task<TResult> ExecuteAsync<TResult>(
            Func<IUnitOfWorkScope, CancellationToken, Task<TResult>> action,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<IUnitOfWorkTransaction> BeginTransactionAsync(
            CancellationToken cancellationToken = default
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            this.LastTransaction = new FakeTransaction(this);
            return Task.FromResult<IUnitOfWorkTransaction>(this.LastTransaction);
        }

        public void ClearChangeTracker() { }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    internal sealed class FakeTransaction(MeasurementCapturingUnitOfWork uow)
        : IUnitOfWorkTransaction
    {
        public bool Committed { get; private set; }
        public bool RolledBackCleanly { get; private set; }
        public bool SessionVersionBumped { get; set; }

        public Task CommitAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var ex = uow.OnCommitException?.Invoke();
            if (ex is not null)
            {
                throw ex;
            }

            this.Committed = true;
            return Task.CompletedTask;
        }

        public Task RollbackAsync(CancellationToken cancellationToken = default)
        {
            this.RolledBackCleanly = true;
            return Task.CompletedTask;
        }

        public Task RollbackCleanAsync(CancellationToken cancellationToken = default)
        {
            this.RolledBackCleanly = true;
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class LockCaptureInterceptor(List<long>? capturedLocks) : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            if (
                capturedLocks is not null
                && command.CommandText.Contains("pg_advisory_xact_lock", StringComparison.Ordinal)
                && command.Parameters.Count > 0
                && command.Parameters[0].Value is long lockKey
            )
            {
                capturedLocks.Add(lockKey);
            }

            return ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(0));
        }
    }

    private sealed class SuppressDbConnection : DbConnection
    {
        [AllowNull]
        public override string ConnectionString { get; set; } = string.Empty;
        public override string Database => "dummy";
        public override string DataSource => "dummy";
        public override string ServerVersion => "18.6";
        public override System.Data.ConnectionState State => System.Data.ConnectionState.Open;

        public override void ChangeDatabase(string databaseName) { }

        public override void Close() { }

        public override void Open() { }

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

    internal sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
