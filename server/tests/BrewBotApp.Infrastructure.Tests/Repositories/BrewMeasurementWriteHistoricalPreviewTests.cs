using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.BrewingCalculations.Measurements;
using BrewBotApp.BrewingCalculations.Recipes;
using BrewBotApp.BrewingCalculations.Units;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewMeasurementWriteHistoricalPreviewTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid sessionId = Guid.Parse("88888888-8888-8888-8888-888888888801");
    private static readonly Guid planId = Guid.Parse("77777777-7777-7777-7777-777777777701");
    private static readonly Guid planRevisionId = Guid.Parse(
        "66666666-6666-6666-6666-666666666601"
    );
    private static readonly DateTimeOffset baseNow = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly observedDate = new(2026, 12, 20);

    [Fact]
    public async Task PostBoilVolume_ReviseAsync_rejects_unexpired_4eacf44_and_50fb8b2_previews_accepts_current_preview_and_replays_committed_4eacf44_operation()
    {
        var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
        var calcId = Guid.NewGuid();
        SeedSessionAndPostBoilVolume(
            uow,
            version: 5,
            calcId,
            out var volM,
            out var volR1,
            out var sel1,
            out _,
            out _
        );

        var replacement = new BrewObservationReplacement(
            Kind: "Volume",
            RawValue: 20.5m,
            ObservedOn: observedDate,
            RawUnit: "L",
            Method: "Volumetric",
            DeviceId: null,
            ObservedTimeZone: "UTC",
            ObservedAt: null,
            Stage: "PostBoil",
            StepId: null,
            FermentationContext: "Unknown",
            TemperatureC: null,
            Notes: "Adjusted post-boil volume"
        );
        var previousSnapshot = new BrewObservationSnapshot(
            "Volume",
            volR1.RawValue,
            volR1.RawUnit,
            volR1.Stage,
            volR1.StepId,
            volR1.Method,
            volR1.DeviceId,
            volR1.DeviceNameSnapshot,
            volR1.TemperatureC,
            volR1.ObservedOn,
            volR1.ObservedAt,
            volR1.ObservedTimeZone,
            volR1.TimePrecision,
            volR1.FermentationContext,
            volR1.InstrumentOffset,
            volR1.InstrumentOffsetUnit,
            volR1.CalibrationTemperatureC,
            volR1.WortCorrectionFactor,
            volR1.Notes
        );
        var proposedSnapshot = new BrewObservationSnapshot(
            "Volume",
            replacement.RawValue,
            replacement.RawUnit,
            replacement.Stage,
            replacement.StepId,
            replacement.Method,
            replacement.DeviceId,
            null,
            replacement.TemperatureC,
            replacement.ObservedOn,
            replacement.ObservedAt,
            replacement.ObservedTimeZone,
            "Date",
            replacement.FermentationContext,
            null,
            null,
            null,
            null,
            replacement.Notes
        );

        // Fixed facts, key, versions, and exact clock for legacy (4eacf44, 50fb8b2) and current preview hashes.
        var issuedAt = baseNow;
        var expiresAt = baseNow.AddMinutes(30);
        var baseReviseCmd = new ReviseBrewMeasurementCommand(
            "hist-rev-pbv",
            sessionId,
            ExpectedSessionConcurrencyVersion: 5,
            volM.Id,
            volR1.Id,
            replacement,
            ConfirmedPreviewHash: null
        );

        // Exact pre-50fb8b2 (commit 4eacf44) consequence codes in order for PostBoilVolume Revise:
        var old4eacf44Codes = new[]
        {
            "PreviousCorrectionsStayOnPreviousRevision",
            "SelectedRolesRetained",
            "CurrentCalculationCleared",
            "RoleVolumeCheckpointAffected:PostBoilVolume",
        };
        // Exact 50fb8b2 consequence codes = 4eacf44 + ONE appended code:
        var old50fb8b2Codes = new[]
        {
            "PreviousCorrectionsStayOnPreviousRevision",
            "SelectedRolesRetained",
            "CurrentCalculationCleared",
            "RoleVolumeCheckpointAffected:PostBoilVolume",
            "RolePostBoilVolumeAffectsIbu",
        };
        // Independent current codes: replaces CurrentCalculationCleared with CurrentCalculationReplaced
        var expectedCurrentCodes = new[]
        {
            "PreviousCorrectionsStayOnPreviousRevision",
            "SelectedRolesRetained",
            "CurrentCalculationReplaced",
            "RoleVolumeCheckpointAffected:PostBoilVolume",
            "RolePostBoilVolumeAffectsIbu",
        };
        var roleStates = new[]
        {
            new BrewMeasurementSelectedRoleState(
                "PostBoilVolume",
                sel1.Id,
                sel1.ConcurrencyVersion
            ),
        };
        var oldPreviewHash = BrewMeasurementRequestHash.ComputeRevisePreviewHash(
            ownerId,
            baseReviseCmd,
            5,
            volM.ConcurrencyVersion,
            volR1.Id,
            volR1.RevisionNumber,
            previousSnapshot,
            proposedSnapshot,
            roleStates,
            BrewMeasurementDependencyBinding.None(),
            calcId,
            old4eacf44Codes,
            issuedAt,
            expiresAt
        );
        var old50fb8b2PreviewHash = BrewMeasurementRequestHash.ComputeRevisePreviewHash(
            ownerId,
            baseReviseCmd,
            5,
            volM.ConcurrencyVersion,
            volR1.Id,
            volR1.RevisionNumber,
            previousSnapshot,
            proposedSnapshot,
            roleStates,
            BrewMeasurementDependencyBinding.None(),
            calcId,
            old50fb8b2Codes,
            issuedAt,
            expiresAt
        );
        var expectedNewPreviewHash = BrewMeasurementRequestHash.ComputeRevisePreviewHash(
            ownerId,
            baseReviseCmd,
            5,
            volM.ConcurrencyVersion,
            volR1.Id,
            volR1.RevisionNumber,
            previousSnapshot,
            proposedSnapshot,
            roleStates,
            BrewMeasurementDependencyBinding.None(),
            calcId,
            expectedCurrentCodes,
            issuedAt,
            expiresAt
        );
        Assert.NotEqual(oldPreviewHash, old50fb8b2PreviewHash);
        Assert.NotEqual(old50fb8b2PreviewHash, expectedNewPreviewHash);

        var conf = new StubConfirmationContext
        {
            Current = new BrewMeasurementConfirmation(
                ownerId,
                "BrewMeasurementRevise",
                "hist-rev-pbv",
                sessionId,
                volM.Id,
                oldPreviewHash,
                issuedAt,
                expiresAt,
                baseNow,
                null,
                Enumerable.Repeat((byte)0x51, 32).ToArray()
            ),
        };
        using var db = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(baseNow);
        var repo = CreateRepo(uow, db, conf, baseNow);

        // 1. Live preview at the same clock MUST equal independently computed expectedNewPreviewHash (proving only the single code differs)
        var freshPreview = await repo.ReviseAsync(ownerId, PrepareRevise(baseReviseCmd));
        Assert.True(freshPreview.IsSuccess && !freshPreview.Value!.Committed);
        Assert.Equal(expectedNewPreviewHash, freshPreview.Value.Preview!.PreviewHash);
        Assert.Equal(issuedAt, freshPreview.Value.Preview.IssuedAtUtc);
        Assert.Equal(expiresAt, freshPreview.Value.Preview.ExpiresAtUtc);
        Assert.Contains(
            freshPreview.Value.Preview.Consequences,
            c => c.Contains("Tinseth IBU", StringComparison.Ordinal)
        );

        // 2. Both unexpired 4eacf44 and 50fb8b2 preview hashes are rejected with Conflict("ConfirmedPreviewHash") and 0 writes
        var oldCmd = PrepareRevise(baseReviseCmd with { ConfirmedPreviewHash = oldPreviewHash });
        var rejected = await repo.ReviseAsync(ownerId, oldCmd);
        Assert.False(rejected.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, rejected.Error?.Kind);
        Assert.Equal("ConfirmedPreviewHash", rejected.Error?.Field);
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.True(uow.LastTransaction!.RolledBackCleanly);

        conf.Current = conf.Current! with { PreviewHash = old50fb8b2PreviewHash };
        var rejected50 = await repo.ReviseAsync(
            ownerId,
            PrepareRevise(baseReviseCmd with { ConfirmedPreviewHash = old50fb8b2PreviewHash })
        );
        Assert.False(rejected50.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, rejected50.Error?.Kind);
        Assert.Equal("ConfirmedPreviewHash", rejected50.Error?.Field);
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.True(uow.LastTransaction!.RolledBackCleanly);

        // 3. Current preview hash is accepted and commits
        conf.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementRevise",
            "hist-rev-pbv",
            sessionId,
            volM.Id,
            expectedNewPreviewHash,
            issuedAt,
            expiresAt,
            baseNow,
            null,
            Enumerable.Repeat((byte)0x52, 32).ToArray()
        );
        var committed = await repo.ReviseAsync(
            ownerId,
            PrepareRevise(baseReviseCmd with { ConfirmedPreviewHash = expectedNewPreviewHash })
        );
        Assert.True(
            committed.IsSuccess && committed.Value!.Committed,
            $"Revise commit failed: {committed.Error}"
        );
        Assert.Equal(6L, committed.Value.SessionConcurrencyVersion);

        // 4. Separate previously committed 4eacf44 operation with its own key replays original IDs/version with 0 writes and no provider
        var histUow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
        SeedSessionAndPostBoilVolume(
            histUow,
            version: 6,
            calcId,
            out var hVolM,
            out var hVolR1,
            out var hSel1,
            out _,
            out _
        );
        var hOpId = Guid.NewGuid();
        var hRev2Id = Guid.NewGuid();
        var hCommittedAt = baseNow.AddMinutes(2);
        var hBaseCmd = baseReviseCmd with
        {
            IdempotencyKey = "hist-rev-pbv-committed",
            MeasurementId = hVolM.Id,
            ExpectedCurrentRevisionId = hVolR1.Id,
        };
        var hOldHash = BrewMeasurementRequestHash.ComputeRevisePreviewHash(
            ownerId,
            hBaseCmd,
            5,
            hVolM.ConcurrencyVersion,
            hVolR1.Id,
            hVolR1.RevisionNumber,
            previousSnapshot,
            proposedSnapshot,
            [
                new BrewMeasurementSelectedRoleState(
                    "PostBoilVolume",
                    hSel1.Id,
                    hSel1.ConcurrencyVersion
                ),
            ],
            BrewMeasurementDependencyBinding.None(),
            calcId,
            old4eacf44Codes,
            issuedAt,
            expiresAt
        );
        var hPreparedOld = PrepareRevise(hBaseCmd with { ConfirmedPreviewHash = hOldHash });

        var hRev2 = new MeasurementRevisionRow
        {
            Id = hRev2Id,
            UserId = ownerId,
            MeasurementId = hVolM.Id,
            BrewSessionId = sessionId,
            RevisionNumber = 2,
            OperationId = hOpId,
            RawValue = replacement.RawValue,
            RawUnit = replacement.RawUnit,
            Stage = replacement.Stage,
            Method = replacement.Method,
            ObservedOn = replacement.ObservedOn,
            ObservedTimeZone = replacement.ObservedTimeZone,
            TimePrecision = "Date",
            FermentationContext = replacement.FermentationContext,
            Notes = replacement.Notes,
            IsVoid = false,
            CreatedAt = hCommittedAt,
        };
        histUow.Revisions.Add(hRev2);
        hVolM.CurrentRevisionId = hRev2Id;
        hVolM.ConcurrencyVersion = 2L;
        histUow.Operations.Add(
            new DomainOperationRow
            {
                Id = hOpId,
                UserId = ownerId,
                IdempotencyKey = hPreparedOld.Command.IdempotencyKey,
                Kind = "BrewMeasurementRevise",
                RequestHash = hPreparedOld.RequestHash,
                TargetSessionId = sessionId,
                Status = "Committed",
                CreatedAt = hCommittedAt,
                CommittedAt = hCommittedAt,
                ConfirmedPreviewHash = hOldHash,
                ConfirmedAt = baseNow.AddMinutes(1),
                ConfirmationSourceMessageId = Guid.NewGuid(),
            }
        );
        var hExpectedResult = new BrewMeasurementWriteResult(
            sessionId,
            hVolM.Id,
            6L,
            Committed: true,
            WasReplayed: false,
            OperationId: hOpId,
            RevisionId: hRev2Id,
            RevisionNumber: 2,
            CommittedAt: hCommittedAt,
            Observation: proposedSnapshot,
            Preview: null
        );
        var hAuditDoc = BrewMeasurementAuditSnapshots.CreateOperationAudit(
            hExpectedResult,
            confirmedPreviewHash: hOldHash
        );
        histUow.Add(
            new DomainAuditRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OperationId = hOpId,
                EntityKind = "BrewMeasurement",
                EntityId = hVolM.Id,
                Action = "BrewMeasurementRevise",
                Details = hAuditDoc,
                CreatedAt = hCommittedAt,
            }
        );

        using var replayDb = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(
            hCommittedAt.AddDays(10)
        );
        var replayRepo = CreateRepo(
            histUow,
            replayDb,
            new UnavailableBrewMeasurementConfirmationContext(),
            hCommittedAt.AddDays(10)
        );
        var replayed = await replayRepo.ReviseAsync(ownerId, hPreparedOld);
        Assert.True(
            replayed.IsSuccess && replayed.Value!.WasReplayed,
            $"Replay failed: {replayed.Error}"
        );
        Assert.Equal(hOpId, replayed.Value.OperationId);
        Assert.Equal(hRev2Id, replayed.Value.RevisionId);
        Assert.Equal(6L, replayed.Value.SessionConcurrencyVersion);
        Assert.Equal(0, histUow.SaveChangesCallCount);
        Assert.True(histUow.LastTransaction!.RolledBackCleanly);
    }

    [Fact]
    public async Task PostBoilVolume_ChangeSelectionAsync_rejects_unexpired_4eacf44_and_50fb8b2_previews_accepts_current_preview_and_replays_committed_4eacf44_operation()
    {
        var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
        var calcId = Guid.NewGuid();
        SeedSessionAndPostBoilVolume(
            uow,
            version: 5,
            calcId,
            out var vol1M,
            out var vol1R,
            out var sel1,
            out var vol2M,
            out var vol2R
        );

        var prevSnap = new BrewMeasurementSelectionSnapshot(
            vol1M.Id,
            vol1R.Id,
            1,
            "Volume",
            vol1R.RawValue,
            vol1R.RawUnit,
            vol1R.Method,
            vol1R.Stage,
            vol1R.FermentationContext
        );
        var propSnap = new BrewMeasurementSelectionSnapshot(
            vol2M.Id,
            vol2R.Id,
            1,
            "Volume",
            vol2R.RawValue,
            vol2R.RawUnit,
            vol2R.Method,
            vol2R.Stage,
            vol2R.FermentationContext
        );
        var issuedAt = baseNow;
        var expiresAt = baseNow.AddMinutes(30);
        var baseSelCmd = new ChangeBrewMeasurementSelectionCommand(
            "hist-sel-pbv",
            sessionId,
            5,
            "PostBoilVolume",
            "Set",
            vol2M.Id,
            vol2R.Id,
            ConfirmedPreviewHash: null
        );
        // Exact pre-50fb8b2 (commit 4eacf44) consequence codes in order for PostBoilVolume Set replacement:
        var old4eacf44Codes = new[]
        {
            "SelectionReplaced:PostBoilVolume",
            "HistoricalCorrectionsPreserved",
            "CurrentCalculationCleared",
            "RoleVolumeCheckpointAffected:PostBoilVolume",
        };
        var old50fb8b2Codes = new[]
        {
            "SelectionReplaced:PostBoilVolume",
            "HistoricalCorrectionsPreserved",
            "CurrentCalculationCleared",
            "RoleVolumeCheckpointAffected:PostBoilVolume",
            "RolePostBoilVolumeAffectsIbu",
        };
        var expectedCurrentCodes = new[]
        {
            "SelectionReplaced:PostBoilVolume",
            "HistoricalCorrectionsPreserved",
            "CurrentCalculationReplaced",
            "RoleVolumeCheckpointAffected:PostBoilVolume",
            "RolePostBoilVolumeAffectsIbu",
        };
        var oldPreviewHash = BrewMeasurementSelectionHash.ComputeSelectionPreviewHash(
            ownerId,
            baseSelCmd,
            5,
            sel1.Id,
            sel1.ConcurrencyVersion,
            vol1M.ConcurrencyVersion,
            prevSnap,
            vol2M.ConcurrencyVersion,
            propSnap,
            null,
            null,
            null,
            null,
            null,
            null,
            calcId,
            old4eacf44Codes,
            issuedAt,
            expiresAt
        );
        var old50fb8b2PreviewHash = BrewMeasurementSelectionHash.ComputeSelectionPreviewHash(
            ownerId,
            baseSelCmd,
            5,
            sel1.Id,
            sel1.ConcurrencyVersion,
            vol1M.ConcurrencyVersion,
            prevSnap,
            vol2M.ConcurrencyVersion,
            propSnap,
            null,
            null,
            null,
            null,
            null,
            null,
            calcId,
            old50fb8b2Codes,
            issuedAt,
            expiresAt
        );
        var expectedNewPreviewHash = BrewMeasurementSelectionHash.ComputeSelectionPreviewHash(
            ownerId,
            baseSelCmd,
            5,
            sel1.Id,
            sel1.ConcurrencyVersion,
            vol1M.ConcurrencyVersion,
            prevSnap,
            vol2M.ConcurrencyVersion,
            propSnap,
            null,
            null,
            null,
            null,
            null,
            null,
            calcId,
            expectedCurrentCodes,
            issuedAt,
            expiresAt
        );
        Assert.NotEqual(oldPreviewHash, old50fb8b2PreviewHash);
        Assert.NotEqual(old50fb8b2PreviewHash, expectedNewPreviewHash);

        var conf = new StubConfirmationContext
        {
            Current = new BrewMeasurementConfirmation(
                ownerId,
                "BrewMeasurementSelectionChange",
                "hist-sel-pbv",
                sessionId,
                vol2M.Id,
                oldPreviewHash,
                issuedAt,
                expiresAt,
                baseNow,
                null,
                Enumerable.Repeat((byte)0x51, 32).ToArray()
            ),
        };
        using var db = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(baseNow);
        var repo = CreateRepo(uow, db, conf, baseNow);

        // 1. Live preview at exact same clock MUST equal independently computed expectedNewPreviewHash
        var freshPreview = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "hist-sel-pbv",
                sessionId,
                5,
                "PostBoilVolume",
                "Set",
                vol2M.Id,
                vol2R.Id
            )
        );
        Assert.True(freshPreview.IsSuccess && !freshPreview.Value!.Committed);
        Assert.Equal(expectedNewPreviewHash, freshPreview.Value.Preview!.PreviewHash);
        Assert.Equal(issuedAt, freshPreview.Value.Preview.IssuedAtUtc);
        Assert.Equal(expiresAt, freshPreview.Value.Preview.ExpiresAtUtc);
        Assert.Contains(
            freshPreview.Value.Preview.Consequences,
            c => c.Contains("Tinseth IBU", StringComparison.Ordinal)
        );

        // 2. Both unexpired 4eacf44 and 50fb8b2 preview hashes -> Conflict("ConfirmedPreviewHash"), 0 writes
        var oldPrepared = BrewMeasurementWriteSelectionTests.PrepareSelection(
            "hist-sel-pbv",
            sessionId,
            5,
            "PostBoilVolume",
            "Set",
            vol2M.Id,
            vol2R.Id,
            oldPreviewHash
        );
        var rejected = await repo.ChangeSelectionAsync(ownerId, oldPrepared);
        Assert.False(rejected.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, rejected.Error?.Kind);
        Assert.Equal("ConfirmedPreviewHash", rejected.Error?.Field);
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.True(uow.LastTransaction!.RolledBackCleanly);

        conf.Current = conf.Current! with { PreviewHash = old50fb8b2PreviewHash };
        var rejected50 = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "hist-sel-pbv",
                sessionId,
                5,
                "PostBoilVolume",
                "Set",
                vol2M.Id,
                vol2R.Id,
                old50fb8b2PreviewHash
            )
        );
        Assert.False(rejected50.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, rejected50.Error?.Kind);
        Assert.Equal("ConfirmedPreviewHash", rejected50.Error?.Field);
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.True(uow.LastTransaction!.RolledBackCleanly);

        // 3. Current preview hash -> accepted and committed
        conf.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementSelectionChange",
            "hist-sel-pbv",
            sessionId,
            vol2M.Id,
            expectedNewPreviewHash,
            issuedAt,
            expiresAt,
            baseNow,
            null,
            Enumerable.Repeat((byte)0x52, 32).ToArray()
        );
        var committed = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "hist-sel-pbv",
                sessionId,
                5,
                "PostBoilVolume",
                "Set",
                vol2M.Id,
                vol2R.Id,
                expectedNewPreviewHash
            )
        );
        Assert.True(
            committed.IsSuccess && committed.Value!.Committed,
            $"Selection commit failed: {committed.Error}"
        );
        Assert.Equal(6L, committed.Value.SessionConcurrencyVersion);

        // 4. Separate previously committed 4eacf44 ChangeSelection fixture with its own key in ComputeSelectionPreviewHash
        var histUow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
        SeedSessionAndPostBoilVolume(
            histUow,
            version: 6,
            calcId,
            out var hVol1M,
            out var hVol1R,
            out var hSel1,
            out var hVol2M,
            out var hVol2R
        );
        var hPrevSnap = new BrewMeasurementSelectionSnapshot(
            hVol1M.Id,
            hVol1R.Id,
            1,
            "Volume",
            hVol1R.RawValue,
            hVol1R.RawUnit,
            hVol1R.Method,
            hVol1R.Stage,
            hVol1R.FermentationContext
        );
        var hPropSnap = new BrewMeasurementSelectionSnapshot(
            hVol2M.Id,
            hVol2R.Id,
            1,
            "Volume",
            hVol2R.RawValue,
            hVol2R.RawUnit,
            hVol2R.Method,
            hVol2R.Stage,
            hVol2R.FermentationContext
        );
        var hSelCmd = new ChangeBrewMeasurementSelectionCommand(
            "hist-sel-pbv-committed",
            sessionId,
            5,
            "PostBoilVolume",
            "Set",
            hVol2M.Id,
            hVol2R.Id,
            ConfirmedPreviewHash: null
        );
        var hOldSelHash = BrewMeasurementSelectionHash.ComputeSelectionPreviewHash(
            ownerId,
            hSelCmd,
            5,
            hSel1.Id,
            hSel1.ConcurrencyVersion,
            hVol1M.ConcurrencyVersion,
            hPrevSnap,
            hVol2M.ConcurrencyVersion,
            hPropSnap,
            null,
            null,
            null,
            null,
            null,
            null,
            calcId,
            old4eacf44Codes,
            issuedAt,
            expiresAt
        );
        var hOpId = Guid.NewGuid();
        var hCorrId = Guid.NewGuid();
        var hCommittedAt = baseNow.AddMinutes(2);
        var hPrepared = BrewMeasurementWriteSelectionTests.PrepareSelection(
            "hist-sel-pbv-committed",
            sessionId,
            5,
            "PostBoilVolume",
            "Set",
            hVol2M.Id,
            hVol2R.Id,
            hOldSelHash
        );
        histUow.Corrections.Add(
            new MeasurementCorrectionRow
            {
                Id = hCorrId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                MeasurementRevisionId = hVol2R.Id,
                FormulaKey = "unit_conversion_volume",
                FormulaVersion = "1.0.0",
                State = "Calculated",
                CorrectedValue = 20_000m,
                CorrectedUnit = "ml",
                CreatedAt = hCommittedAt,
            }
        );
        histUow.Operations.Add(
            new DomainOperationRow
            {
                Id = hOpId,
                UserId = ownerId,
                IdempotencyKey = "hist-sel-pbv-committed",
                Kind = "BrewMeasurementSelectionChange",
                RequestHash = hPrepared.RequestHash,
                TargetSessionId = sessionId,
                Status = "Committed",
                CreatedAt = hCommittedAt,
                CommittedAt = hCommittedAt,
                ConfirmedPreviewHash = hOldSelHash,
                ConfirmedAt = baseNow.AddMinutes(1),
                ConfirmationSourceMessageId = Guid.NewGuid(),
            }
        );
        var hCorrDto = new BrewMeasurementCorrection(
            hCorrId,
            hVol2R.Id,
            "unit_conversion_volume",
            "1.0.0",
            "Calculated",
            20_000m,
            "ml",
            null,
            null,
            null,
            hCommittedAt
        );
        var hResult = new BrewMeasurementSelectionResult(
            sessionId,
            6L,
            "PostBoilVolume",
            "Set",
            hVol2M.Id,
            hVol2R.Id,
            Committed: true,
            WasReplayed: false,
            OperationId: hOpId,
            CommittedAt: hCommittedAt,
            PreviousSelection: hPrevSnap,
            CurrentSelection: hPropSnap,
            Corrections: [hCorrDto],
            Preview: null
        );
        var hAuditDoc = BrewMeasurementSelectionAuditSnapshots.CreateSelectionAudit(
            hResult,
            createdCorrectionCount: 1,
            confirmedPreviewHash: hOldSelHash
        );
        histUow.Add(
            new DomainAuditRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OperationId = hOpId,
                EntityKind = "BrewMeasurement",
                EntityId = hVol2M.Id,
                Action = "BrewMeasurementSelectionChange",
                Details = hAuditDoc,
                CreatedAt = hCommittedAt,
            }
        );
        histUow.Add(
            new DomainAuditRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OperationId = hOpId,
                EntityKind = BrewMeasurementCorrectionAuditLinks.EntityKind,
                EntityId = hCorrId,
                Action = BrewMeasurementCorrectionAuditLinks.CreatedAction,
                Details = null,
                CreatedAt = hCommittedAt,
            }
        );

        using var replayDb = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(
            hCommittedAt.AddDays(10)
        );
        var replayRepo = CreateRepo(
            histUow,
            replayDb,
            new UnavailableBrewMeasurementConfirmationContext(),
            hCommittedAt.AddDays(10)
        );
        var replayed = await replayRepo.ChangeSelectionAsync(ownerId, hPrepared);
        Assert.True(
            replayed.IsSuccess && replayed.Value!.WasReplayed,
            $"Replay failed: {replayed.Error}"
        );
        Assert.Equal(hOpId, replayed.Value.OperationId);
        Assert.Equal(6L, replayed.Value.SessionConcurrencyVersion);
        Assert.Single(replayed.Value.Corrections);
        Assert.Equal(hCorrId, replayed.Value.Corrections[0].CorrectionId);
        Assert.Equal(0, histUow.SaveChangesCallCount);
        Assert.True(histUow.LastTransaction!.RolledBackCleanly);
    }

    private static PreparedReviseBrewMeasurement PrepareRevise(ReviseBrewMeasurementCommand cmd) =>
        new(cmd, BrewMeasurementRequestHash.ComputeReviseHash(cmd));

    private static BrewMeasurementWriteRepository CreateRepo(
        BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork uow,
        BrewBotDbContext db,
        IBrewMeasurementConfirmationContext confirmationContext,
        DateTimeOffset now
    )
    {
        var correctionService = new BrewMeasurementCorrectionService(
            new MeasurementCorrectionCalculator(),
            new UnitConversionCalculator()
        );
        var recalc = new BrewActualResultAutoRecalculator(
            uow,
            db,
            new BrewActualResultWriter(
                uow,
                new BrewActualResultCalculator(
                    correctionService,
                    new MeasurementCorrectionCalculator(),
                    new BrewRecipeAndBatchCalculator()
                )
            )
        );
        return new BrewMeasurementWriteRepository(
            uow,
            db,
            confirmationContext,
            correctionService,
            recalc,
            new FixedTimeProvider(now)
        );
    }

    private static void SeedSessionAndPostBoilVolume(
        BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork uow,
        long version,
        Guid calcId,
        out BrewMeasurementRow vol1M,
        out MeasurementRevisionRow vol1R,
        out BrewMeasurementSelectionRow sel1,
        out BrewMeasurementRow vol2M,
        out MeasurementRevisionRow vol2R
    )
    {
        uow.Plans.Add(
            new BrewPlanRow
            {
                Id = planId,
                UserId = ownerId,
                Name = "Plan",
                Status = "Started",
                CurrentRevisionId = planRevisionId,
                FrozenRevisionId = planRevisionId,
                SchedulePrecision = "Date",
                CreatedAt = baseNow.AddDays(-5),
                UpdatedAt = baseNow.AddDays(-5),
                ConcurrencyVersion = 2L,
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
                NameSnapshot = "Plan",
                TargetVolumeMl = 20_000m,
                CreatedAt = baseNow.AddDays(-5),
            }
        );
        uow.Calculations.Add(
            new BrewCalculationRow
            {
                Id = calcId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                BrewSessionId = sessionId,
                Scope = "ActualResult",
                PlanVersion = 2L,
                SessionVersion = version,
                EngineVersion = "1.0.0",
                EfficiencySource = "Unknown",
                MissingInputCodes = [],
                CreatedAt = baseNow.AddHours(-1),
            }
        );
        uow.Sessions.Add(
            new BrewSessionRow
            {
                Id = sessionId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                Status = "Brewing",
                CurrentCalculationId = calcId,
                StartedAt = baseNow.AddHours(-2),
                CreatedAt = baseNow.AddHours(-2),
                UpdatedAt = baseNow.AddHours(-1),
                ConcurrencyVersion = version,
            }
        );

        var m1Id = Guid.NewGuid();
        var r1Id = Guid.NewGuid();
        vol1M = new BrewMeasurementRow
        {
            Id = m1Id,
            UserId = ownerId,
            BrewSessionId = sessionId,
            Kind = "Volume",
            CurrentRevisionId = r1Id,
            CreatedAt = baseNow.AddHours(-1),
            UpdatedAt = baseNow.AddHours(-1),
            ConcurrencyVersion = 1L,
        };
        vol1R = new MeasurementRevisionRow
        {
            Id = r1Id,
            UserId = ownerId,
            MeasurementId = m1Id,
            BrewSessionId = sessionId,
            RevisionNumber = 1,
            OperationId = Guid.NewGuid(),
            RawValue = 21.0m,
            RawUnit = "L",
            Stage = "PostBoil",
            Method = "Volumetric",
            ObservedOn = observedDate,
            ObservedTimeZone = "UTC",
            TimePrecision = "Date",
            FermentationContext = "Unknown",
            IsVoid = false,
            CreatedAt = baseNow.AddHours(-1),
        };
        uow.Measurements.Add(vol1M);
        uow.Revisions.Add(vol1R);
        sel1 = new BrewMeasurementSelectionRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewSessionId = sessionId,
            Role = "PostBoilVolume",
            MeasurementId = m1Id,
            OperationId = Guid.NewGuid(),
            CreatedAt = baseNow.AddMinutes(-30),
            UpdatedAt = baseNow.AddMinutes(-30),
            ConcurrencyVersion = 1L,
        };
        uow.Selections.Add(sel1);

        var m2Id = Guid.NewGuid();
        var r2Id = Guid.NewGuid();
        vol2M = new BrewMeasurementRow
        {
            Id = m2Id,
            UserId = ownerId,
            BrewSessionId = sessionId,
            Kind = "Volume",
            CurrentRevisionId = r2Id,
            CreatedAt = baseNow.AddMinutes(-20),
            UpdatedAt = baseNow.AddMinutes(-20),
            ConcurrencyVersion = 1L,
        };
        vol2R = new MeasurementRevisionRow
        {
            Id = r2Id,
            UserId = ownerId,
            MeasurementId = m2Id,
            BrewSessionId = sessionId,
            RevisionNumber = 1,
            OperationId = Guid.NewGuid(),
            RawValue = 20.0m,
            RawUnit = "L",
            Stage = "PostBoil",
            Method = "Volumetric",
            ObservedOn = observedDate,
            ObservedTimeZone = "UTC",
            TimePrecision = "Date",
            FermentationContext = "Unknown",
            IsVoid = false,
            CreatedAt = baseNow.AddMinutes(-20),
        };
        uow.Measurements.Add(vol2M);
        uow.Revisions.Add(vol2R);
    }

    private sealed class StubConfirmationContext : IBrewMeasurementConfirmationContext
    {
        public BrewMeasurementConfirmation? Current { get; set; }

        public Task<BrewMeasurementConfirmation?> GetCurrentAsync(
            CancellationToken cancellationToken = default
        ) => Task.FromResult(this.Current);
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
