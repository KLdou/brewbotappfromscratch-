using System.Text.Json;
using System.Text.Json.Nodes;
using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Repositories;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewMeasurementWriteCorrectionTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid sessionId = Guid.Parse("88888888-8888-8888-8888-888888888801");
    private static readonly Guid refDeviceId = Guid.Parse("66666666-6666-6666-6666-666666666602");
    private static readonly Guid refEquipId = Guid.Parse("66666666-6666-6666-6666-666666666612");
    private static readonly Guid calcId = Guid.Parse("55555555-5555-5555-5555-555555555501");
    private static readonly DateTimeOffset baseNow = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly observedDate = new(2026, 12, 13);

    internal static PreparedCorrectBrewMeasurement PrepareCorrect(
        string key,
        Guid brewSessionId,
        long version,
        Guid measurementId,
        Guid expectedRevisionId
    )
    {
        var cmd = new CorrectBrewMeasurementCommand(
            key,
            brewSessionId,
            version,
            measurementId,
            expectedRevisionId
        );
        return new PreparedCorrectBrewMeasurement(
            cmd,
            BrewMeasurementSelectionHash.ComputeCorrectHash(cmd)
        );
    }

    [Theory]
    [InlineData(6.24, false)]
    [InlineData(10.00, true)]
    public async Task OG_set_revise_and_clear_automatically_update_dependent_FG_refractometer_correction_while_preserving_history(
        decimal fgBrix,
        bool expectEarlyWarning
    )
    {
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
        var db = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(baseNow);
        var repo = new BrewMeasurementWriteRepository(
            uow,
            db,
            confirmationContext,
            BrewMeasurementWriteRepositoryTests.CreateRealCorrectionService(),
            BrewMeasurementWriteRepositoryTests.CreateRealAutoRecalculator(uow, db),
            new BrewMeasurementWriteRepositoryTests.FixedTimeProvider(baseNow)
        );

        // 1. Record FG (6.24 Brix, AlcoholPresent) and OG (13.0 Brix, BeforeAlcohol) — ordinary Record creates ZERO corrections
        var fgRec = await repo.RecordAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRecord(
                "rec-fg",
                sessionId,
                1,
                new BrewObservationInput(
                    "Density",
                    fgBrix,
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
        var ogRec = await repo.RecordAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRecord(
                "rec-og",
                sessionId,
                2,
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
        Assert.Empty(uow.Corrections);
        var fgMId = fgRec.Value!.MeasurementId;
        var fgR1Id = fgRec.Value.RevisionId!.Value;
        var ogMId = ogRec.Value!.MeasurementId;
        var ogR1Id = ogRec.Value.RevisionId!.Value;

        // 2. Select FG before OG exists -> FG correction persisted as Unavailable (MissingSelectedOriginalGravity)
        var setFg = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "set-fg",
                sessionId,
                3,
                "FG",
                "Set",
                fgMId,
                fgR1Id
            )
        );
        Assert.True(setFg.IsSuccess, $"Unexpected error: {setFg.Error}");
        Assert.Single(setFg.Value!.Corrections);
        Assert.Equal("Unavailable", setFg.Value.Corrections[0].State);
        Assert.Equal("refractometer_terrill_cubic", setFg.Value.Corrections[0].FormulaKey);
        Assert.Null(setFg.Value.Corrections[0].OriginalExtractRevisionId);

        // 3. Select OG -> computes OG (12.500 Brix) and recomputes early-fermentation FG with its warning.
        var setOg = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "set-og",
                sessionId,
                4,
                "OG",
                "Set",
                ogMId,
                ogR1Id
            )
        );
        Assert.True(setOg.IsSuccess, $"Unexpected error: {setOg.Error}");
        Assert.Equal(2, setOg.Value!.Corrections.Count);
        var ogCorr1 = Assert.Single(
            setOg.Value.Corrections,
            c => c.MeasurementRevisionId == ogR1Id
        );
        Assert.Equal("Calculated", ogCorr1.State);
        Assert.Equal(12.500m, ogCorr1.CorrectedValue);
        Assert.Equal("Brix", ogCorr1.CorrectedUnit);

        var fgCorr2 = Assert.Single(
            setOg.Value.Corrections,
            c => c.MeasurementRevisionId == fgR1Id
        );
        Assert.Equal("Calculated", fgCorr2.State);
        if (expectEarlyWarning)
        {
            Assert.NotNull(fgCorr2.CorrectedValue);
            Assert.Contains("RefractometerEarlyFermentationAccuracyWarning", fgCorr2.WarningCodes);
        }
        else
        {
            Assert.Equal(1.01117m, fgCorr2.CorrectedValue);
            Assert.Empty(fgCorr2.WarningCodes);
        }
        Assert.Equal("SG", fgCorr2.CorrectedUnit);
        Assert.Equal(ogR1Id, fgCorr2.OriginalExtractRevisionId);
        Assert.Equal(12.500m, fgCorr2.OriginalExtractBrix);
        var setOgAudit = uow.Audits.Single(a =>
            a.OperationId == setOg.Value.OperationId && a.EntityKind == "BrewMeasurement"
        );
        var setOgAuditJson = setOgAudit.Details!.RootElement.GetRawText();
        var auditNode = JsonNode.Parse(setOgAuditJson)!;
        var fgAuditCorrection = auditNode["corrections"]!
            .AsArray()
            .Single(item =>
                item!["correctionId"]!.GetValue<string>() == fgCorr2.CorrectionId.ToString("D")
            )!;
        var replayWithWarnings = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "set-og",
                sessionId,
                4,
                "OG",
                "Set",
                ogMId,
                ogR1Id
            )
        );
        Assert.True(
            replayWithWarnings.IsSuccess,
            $"Warning-bearing replay failed: {replayWithWarnings.Error}"
        );
        var replayedFg = Assert.Single(
            replayWithWarnings.Value!.Corrections,
            c => c.MeasurementRevisionId == fgR1Id
        );
        if (expectEarlyWarning)
        {
            Assert.Contains(
                "RefractometerEarlyFermentationAccuracyWarning",
                replayedFg.WarningCodes
            );
        }
        else
        {
            Assert.Empty(replayedFg.WarningCodes);
        }
        var auditWarningCodes = fgAuditCorrection["warningCodes"]!
            .AsArray()
            .Select(n => n!.GetValue<string>())
            .ToArray();
        if (expectEarlyWarning)
        {
            Assert.Contains("RefractometerEarlyFermentationAccuracyWarning", auditWarningCodes);
        }
        else
        {
            Assert.Empty(auditWarningCodes);
        }
        fgAuditCorrection.AsObject().Remove("warningCodes");
        setOgAudit.Details = JsonDocument.Parse(auditNode.ToJsonString());
        var legacyReplay = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "set-og",
                sessionId,
                4,
                "OG",
                "Set",
                ogMId,
                ogR1Id
            )
        );
        Assert.True(
            legacyReplay.IsSuccess,
            $"Legacy warning-free replay failed: {legacyReplay.Error}"
        );
        Assert.Empty(
            Assert
                .Single(legacyReplay.Value!.Corrections, c => c.MeasurementRevisionId == fgR1Id)
                .WarningCodes
        );

        setOgAudit.Details = JsonDocument.Parse(setOgAuditJson);
        var malformedNode = JsonNode.Parse(setOgAuditJson)!;
        malformedNode["corrections"]!
            .AsArray()
            .Single(item =>
                item!["correctionId"]!.GetValue<string>() == fgCorr2.CorrectionId.ToString("D")
            )!["warningCodes"] = "not-an-array";
        setOgAudit.Details = JsonDocument.Parse(malformedNode.ToJsonString());
        var malformedReplay = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "set-og",
                sessionId,
                4,
                "OG",
                "Set",
                ogMId,
                ogR1Id
            )
        );
        Assert.Equal(CommandFailureKind.InvalidData, malformedReplay.Error?.Kind);
        Assert.Equal("IdempotencyKey", malformedReplay.Error?.Field);
        setOgAudit.Details = JsonDocument.Parse(setOgAuditJson);
        // Historical FG correction row #1 still preserved!
        Assert.Equal(3, uow.Corrections.Count);

        // 4. Confirmed Revise of selected OG (13.0 -> 13.52 Brix, WCF 1.04 => 13.000 Brix) creates OG R2 correction AND new FG correction referencing OG R2
        var ogRevObs = new BrewObservationReplacement(
            "Density",
            13.52m,
            observedDate,
            "Brix",
            "Refractometer",
            refDeviceId,
            "UTC",
            null,
            "PostBoil",
            null,
            "BeforeAlcohol",
            null,
            null
        );
        var ogRevPreview = await repo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "rev-og-r2",
                sessionId,
                5,
                ogMId,
                ogR1Id,
                ogRevObs
            )
        );
        Assert.True(ogRevPreview.IsSuccess);
        confirmationContext.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementRevise",
            "rev-og-r2",
            sessionId,
            ogMId,
            ogRevPreview.Value!.Preview!.PreviewHash,
            ogRevPreview.Value.Preview.IssuedAtUtc,
            ogRevPreview.Value.Preview.ExpiresAtUtc,
            baseNow,
            SourceMessageId: null,
            CallbackDigest: Enumerable.Repeat((byte)0x91, 32).ToArray()
        );
        var ogRev2 = await repo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "rev-og-r2",
                sessionId,
                5,
                ogMId,
                ogR1Id,
                ogRevObs,
                ogRevPreview.Value.Preview.PreviewHash
            )
        );
        Assert.True(ogRev2.IsSuccess, $"Unexpected error: {ogRev2.Error}");
        var ogR2Id = ogRev2.Value!.RevisionId!.Value;
        Assert.Equal(5, uow.Corrections.Count);
        Assert.Contains(
            uow.Corrections,
            c => c.MeasurementRevisionId == ogR2Id && c.CorrectedValue == 13.000m
        );
        Assert.Contains(
            uow.Corrections,
            c =>
                c.MeasurementRevisionId == fgR1Id
                && c.OriginalExtractRevisionId == ogR2Id
                && c.OriginalExtractBrix == 13.000m
                && c.State == "Calculated"
        );

        // 5. Clear OG -> dependent FG automatically transitions back to Unavailable while keeping old corrections in history
        confirmationContext.Current = null;
        var clearPreview = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "clr-og",
                sessionId,
                6,
                "OG",
                "Clear",
                ogMId,
                ogR2Id
            )
        );
        Assert.True(clearPreview.IsSuccess);
        confirmationContext.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementSelectionChange",
            "clr-og",
            sessionId,
            ogMId,
            clearPreview.Value!.Preview!.PreviewHash,
            clearPreview.Value.Preview.IssuedAtUtc,
            clearPreview.Value.Preview.ExpiresAtUtc,
            baseNow,
            SourceMessageId: null,
            CallbackDigest: Enumerable.Repeat((byte)0x92, 32).ToArray()
        );
        var clearedOg = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "clr-og",
                sessionId,
                6,
                "OG",
                "Clear",
                ogMId,
                ogR2Id,
                clearPreview.Value.Preview.PreviewHash
            )
        );
        Assert.True(clearedOg.IsSuccess, $"Unexpected error: {clearedOg.Error}");
        Assert.Single(clearedOg.Value!.Corrections);
        Assert.Equal(fgR1Id, clearedOg.Value.Corrections[0].MeasurementRevisionId);
        Assert.Equal("Unavailable", clearedOg.Value.Corrections[0].State);
        Assert.Null(clearedOg.Value.Corrections[0].OriginalExtractRevisionId);
        Assert.Equal(6, uow.Corrections.Count);
    }

    [Fact]
    public async Task CorrectAsync_computes_correction_for_unselected_volume_without_changing_roles_or_clearing_CurrentCalculationId()
    {
        var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
        BrewMeasurementWriteRepositoryTests.SeedSession(
            uow,
            "Fermenting",
            version: 1,
            currentCalculationId: calcId
        );
        var db = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(baseNow);
        var repo = new BrewMeasurementWriteRepository(
            uow,
            db,
            new UnavailableBrewMeasurementConfirmationContext(),
            BrewMeasurementWriteRepositoryTests.CreateRealCorrectionService(),
            BrewMeasurementWriteRepositoryTests.CreateRealAutoRecalculator(uow, db),
            new BrewMeasurementWriteRepositoryTests.FixedTimeProvider(baseNow)
        );

        var volRec = await repo.RecordAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRecord(
                "rec-vol",
                sessionId,
                1,
                new BrewObservationInput(
                    "Volume",
                    21.45m,
                    observedDate,
                    "L",
                    "Volumetric",
                    ObservedTimeZone: "UTC",
                    Stage: "PostBoil"
                )
            )
        );
        Assert.True(volRec.IsSuccess);
        var mId = volRec.Value!.MeasurementId;
        var r1Id = volRec.Value.RevisionId!.Value;

        var cor = await repo.CorrectAsync(
            ownerId,
            PrepareCorrect("cor-vol-1", sessionId, 2, mId, r1Id)
        );
        Assert.True(cor.IsSuccess, $"Unexpected error: {cor.Error}");
        Assert.True(cor.Value!.Committed);
        Assert.False(cor.Value.WasReplayed);
        Assert.Equal(3L, cor.Value.SessionConcurrencyVersion);
        Assert.Single(cor.Value.Corrections);
        var dto = cor.Value.Corrections[0];
        Assert.Equal("Calculated", dto.State);
        Assert.Equal("unit_conversion_volume", dto.FormulaKey);
        Assert.Equal(21450.00m, dto.CorrectedValue);
        Assert.Equal("ml", dto.CorrectedUnit);
        var corrRow = Assert.Single(uow.Corrections);
        Assert.Equal(dto.CorrectionId, corrRow.Id);
        Assert.Equal(ownerId, corrRow.UserId);
        Assert.Equal(sessionId, corrRow.BrewSessionId);
        Assert.Equal(r1Id, corrRow.MeasurementRevisionId);
        Assert.Equal("unit_conversion_volume", corrRow.FormulaKey);
        Assert.Equal(dto.FormulaVersion, corrRow.FormulaVersion);
        Assert.Equal("Calculated", corrRow.State);
        Assert.Equal(21450.00m, corrRow.CorrectedValue);
        Assert.Equal("ml", corrRow.CorrectedUnit);
        Assert.Null(corrRow.OriginalExtractRevisionId);
        Assert.Null(corrRow.OriginalExtractBrix);
        Assert.Null(corrRow.UnavailableReason);
        Assert.Equal(baseNow, corrRow.CreatedAt);
        Assert.Empty(uow.Selections);
        Assert.Equal(calcId, uow.Sessions[0].CurrentCalculationId);
    }

    [Fact]
    public async Task CorrectAsync_persists_and_replays_calculator_warning_codes_and_fails_closed_on_malformed_codes()
    {
        var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
        BrewMeasurementWriteRepositoryTests.SeedSession(uow, "Fermenting", version: 1);
        var deviceId = Guid.Parse("66666666-6666-6666-6666-666666666671");
        var equipmentId = Guid.Parse("66666666-6666-6666-6666-666666666672");
        BrewMeasurementWriteRepositoryTests.SeedDevice(
            uow,
            deviceId,
            equipmentId,
            "Hydrometer",
            "Warning Hydrometer",
            calTempC: 20m
        );
        var db = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(baseNow);
        var repo = new BrewMeasurementWriteRepository(
            uow,
            db,
            new UnavailableBrewMeasurementConfirmationContext(),
            BrewMeasurementWriteRepositoryTests.CreateRealCorrectionService(),
            BrewMeasurementWriteRepositoryTests.CreateRealAutoRecalculator(uow, db),
            new BrewMeasurementWriteRepositoryTests.FixedTimeProvider(baseNow)
        );
        var record = await repo.RecordAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRecord(
                "warn-rec",
                sessionId,
                1,
                new BrewObservationInput(
                    "Density",
                    1.050m,
                    observedDate,
                    "SG",
                    "Hydrometer",
                    DeviceId: deviceId,
                    ObservedTimeZone: "UTC",
                    Stage: "PostBoil",
                    TemperatureC: 60m
                )
            )
        );
        Assert.True(record.IsSuccess, $"Record failed: {record.Error}");

        var command = PrepareCorrect(
            "warn-cor",
            sessionId,
            2,
            record.Value!.MeasurementId,
            record.Value.RevisionId!.Value
        );
        var fresh = await repo.CorrectAsync(ownerId, command);
        Assert.True(fresh.IsSuccess, $"Correction failed: {fresh.Error}");
        Assert.Contains(
            "HighSampleTemperatureWarning",
            Assert.Single(fresh.Value!.Corrections).WarningCodes
        );

        var audit = uow.Audits.Single(a =>
            a.OperationId == fresh.Value.OperationId && a.EntityKind == "BrewMeasurement"
        );
        var validAuditJson = audit.Details!.RootElement.GetRawText();
        var replay = await repo.CorrectAsync(ownerId, command);
        Assert.True(replay.IsSuccess, $"Replay failed: {replay.Error}");
        Assert.True(replay.Value!.WasReplayed);
        Assert.Contains(
            "HighSampleTemperatureWarning",
            Assert.Single(replay.Value.Corrections).WarningCodes
        );

        var legacyNode = JsonNode.Parse(validAuditJson)!;
        legacyNode["corrections"]![0]!.AsObject().Remove("warningCodes");
        legacyNode["schemaVersion"] = 1;
        legacyNode.AsObject().Remove("createdCorrectionCount");
        uow.Audits.RemoveAll(a =>
            a.OperationId == fresh.Value.OperationId && a.EntityKind != "BrewMeasurement"
        );
        audit.Details = JsonDocument.Parse(legacyNode.ToJsonString());
        var legacyReplay = await repo.CorrectAsync(ownerId, command);
        Assert.True(legacyReplay.IsSuccess, $"Legacy replay failed: {legacyReplay.Error}");
        Assert.Empty(Assert.Single(legacyReplay.Value!.Corrections).WarningCodes);

        var malformedNode = JsonNode.Parse(legacyNode.ToJsonString())!;
        malformedNode["corrections"]![0]!["warningCodes"] = new JsonArray(1);
        audit.Details = JsonDocument.Parse(malformedNode.ToJsonString());
        var malformedReplay = await repo.CorrectAsync(ownerId, command);
        Assert.Equal(CommandFailureKind.InvalidData, malformedReplay.Error?.Kind);
        Assert.Equal("IdempotencyKey", malformedReplay.Error?.Field);
    }

    [Fact]
    public async Task Dependent_void_or_incompatible_selected_OG_returns_InvalidData_Selections_without_writes()
    {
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
        var db = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(baseNow);
        var repo = new BrewMeasurementWriteRepository(
            uow,
            db,
            new UnavailableBrewMeasurementConfirmationContext(),
            BrewMeasurementWriteRepositoryTests.CreateRealCorrectionService(),
            BrewMeasurementWriteRepositoryTests.CreateRealAutoRecalculator(uow, db),
            new BrewMeasurementWriteRepositoryTests.FixedTimeProvider(baseNow)
        );

        var ogRec = await repo.RecordAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRecord(
                "dep-og",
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
        var fgRec = await repo.RecordAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRecord(
                "dep-fg",
                sessionId,
                2,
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
        var ogMId = ogRec.Value!.MeasurementId;
        var ogR1Id = ogRec.Value.RevisionId!.Value;
        var fgMId = fgRec.Value!.MeasurementId;
        var fgR1Id = fgRec.Value.RevisionId!.Value;

        var setOg = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "dep-set-og",
                sessionId,
                3,
                "OG",
                "Set",
                ogMId,
                ogR1Id
            )
        );
        Assert.True(setOg.IsSuccess);
        var correctionsBefore = uow.Corrections.Count;
        var operationsBefore = uow.Operations.Count;

        // Corrupt selected OG revision by marking it void -> CorrectAsync on dependent FG must fail with InvalidData(Selections)
        var ogRev = uow.Revisions.Single(r => r.Id == ogR1Id);
        ogRev.IsVoid = true;

        var voidOgCorrect = await repo.CorrectAsync(
            ownerId,
            PrepareCorrect("dep-cor-void-og", sessionId, 4, fgMId, fgR1Id)
        );
        Assert.False(voidOgCorrect.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, voidOgCorrect.Error?.Kind);
        Assert.Equal("Selections", voidOgCorrect.Error?.Field);
        Assert.Equal(correctionsBefore, uow.Corrections.Count);
        Assert.Equal(operationsBefore, uow.Operations.Count);

        // Restore non-void, corrupt selected OG stage to incompatible "Fermentation" -> InvalidData(Selections)
        ogRev.IsVoid = false;
        ogRev.Stage = "Fermentation";

        var incompatOgSelectFg = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "dep-set-fg-bad-og",
                sessionId,
                4,
                "FG",
                "Set",
                fgMId,
                fgR1Id
            )
        );
        Assert.False(incompatOgSelectFg.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, incompatOgSelectFg.Error?.Kind);
        Assert.Equal("Selections", incompatOgSelectFg.Error?.Field);
        Assert.Equal(correctionsBefore, uow.Corrections.Count);
        Assert.Equal(operationsBefore, uow.Operations.Count);
    }

    [Fact]
    public async Task OG_replacement_recomputes_dependent_refractometer_FG_but_does_not_add_correction_for_independent_hydrometer_FG()
    {
        var hydroDeviceId = Guid.Parse("66666666-6666-6666-6666-666666666601");
        var hydroEquipId = Guid.Parse("66666666-6666-6666-6666-666666666611");
        var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
        BrewMeasurementWriteRepositoryTests.SeedSession(uow, "Fermenting", version: 1);
        BrewMeasurementWriteRepositoryTests.SeedDevice(
            uow,
            hydroDeviceId,
            hydroEquipId,
            "Hydrometer",
            "Glass Hydrometer",
            calTempC: 20m
        );
        BrewMeasurementWriteRepositoryTests.SeedDevice(
            uow,
            refDeviceId,
            refEquipId,
            "Refractometer",
            "ATC Refractometer",
            wcf: 1.04m
        );
        var confirmationContext = new TestBrewMeasurementConfirmationContext();
        var db = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(baseNow);
        var repo = new BrewMeasurementWriteRepository(
            uow,
            db,
            confirmationContext,
            BrewMeasurementWriteRepositoryTests.CreateRealCorrectionService(),
            BrewMeasurementWriteRepositoryTests.CreateRealAutoRecalculator(uow, db),
            new BrewMeasurementWriteRepositoryTests.FixedTimeProvider(baseNow)
        );

        var og1 = await repo.RecordAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRecord(
                "ind-og1",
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
        var og2 = await repo.RecordAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRecord(
                "ind-og2",
                sessionId,
                2,
                new BrewObservationInput(
                    "Density",
                    13.52m,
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
        var fgHydro = await repo.RecordAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRecord(
                "ind-fg-hydro",
                sessionId,
                3,
                new BrewObservationInput(
                    "Density",
                    1.012m,
                    observedDate,
                    "SG",
                    "Hydrometer",
                    DeviceId: hydroDeviceId,
                    ObservedTimeZone: "UTC",
                    Stage: "Fermentation",
                    FermentationContext: "AlcoholPresent",
                    TemperatureC: 20m
                )
            )
        );

        await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "ind-set-og1",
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
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "ind-set-fg",
                sessionId,
                5,
                "FG",
                "Set",
                fgHydro.Value!.MeasurementId,
                fgHydro.Value.RevisionId!.Value
            )
        );

        // Replace OG1 -> OG2 with independent hydrometer FG -> ONLY OG2 correction added (1 correction, NOT 2)
        var repPrev = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "ind-rep-og",
                sessionId,
                6,
                "OG",
                "Set",
                og2.Value!.MeasurementId,
                og2.Value.RevisionId!.Value
            )
        );
        var p = repPrev.Value!.Preview!;
        confirmationContext.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementSelectionChange",
            "ind-rep-og",
            sessionId,
            og2.Value.MeasurementId,
            p.PreviewHash,
            p.IssuedAtUtc,
            p.ExpiresAtUtc,
            baseNow,
            SourceMessageId: null,
            CallbackDigest: Enumerable.Repeat((byte)0x44, 32).ToArray()
        );
        var replaced = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "ind-rep-og",
                sessionId,
                6,
                "OG",
                "Set",
                og2.Value.MeasurementId,
                og2.Value.RevisionId.Value,
                p.PreviewHash
            )
        );
        Assert.True(replaced.IsSuccess, $"Unexpected error: {replaced.Error}");
        Assert.Single(replaced.Value!.Corrections);
        Assert.Equal(
            og2.Value.RevisionId.Value,
            replaced.Value.Corrections[0].MeasurementRevisionId
        );
    }
}
