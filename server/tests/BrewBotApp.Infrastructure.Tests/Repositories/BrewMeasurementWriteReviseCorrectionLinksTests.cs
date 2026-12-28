using System.Text.Json;
using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewMeasurementWriteReviseCorrectionLinksTests
{
    private static readonly Guid ownerId = Guid.Parse("77777777-7777-7777-7777-777777777701");
    private static readonly Guid sessionId = Guid.Parse("77777777-7777-7777-7777-777777777702");
    private static readonly DateTimeOffset baseNow = new(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly observedDate = new(2026, 12, 27);

    [Fact]
    public async Task ReviseAsync_selected_OG_with_dependent_FG_persists_exact_two_correction_links_isolates_same_clock_CorrectAsync_and_replays_without_new_writes()
    {
        var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
        SeedSession(uow, version: 5);
        var (ogM, ogR1) = SeedRefractometer(uow, 13.0m, "PostBoil", "BeforeAlcohol");
        var (fgM, fgR1) = SeedRefractometer(uow, 6.24m, "Fermentation", "AlcoholPresent");
        SeedSelection(uow, "OG", ogM.Id);
        SeedSelection(uow, "FG", fgM.Id);

        var conf = new TestBrewMeasurementConfirmationContext();
        var repo = CreateRepo(uow, conf);

        var ogR2Obs = new BrewObservationReplacement(
            "Density",
            13.6m,
            observedDate,
            "Brix",
            "Refractometer",
            null,
            "UTC",
            null,
            "PostBoil",
            null,
            "BeforeAlcohol",
            20m,
            "Revised OG reading"
        );

        var previewCmd = BrewMeasurementWriteRepositoryTests.PrepareRevise(
            "rev-og-dep-fg-1",
            sessionId,
            5,
            ogM.Id,
            ogR1.Id,
            ogR2Obs
        );
        var preview = await repo.ReviseAsync(ownerId, previewCmd);
        Assert.True(preview.IsSuccess, $"Preview failed: {preview.Error}");
        Assert.False(preview.Value!.Committed);
        Assert.NotNull(preview.Value.Preview);
        Assert.Empty(uow.Audits);
        Assert.Empty(uow.Corrections);

        var p = preview.Value.Preview!;
        conf.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementRevise",
            "rev-og-dep-fg-1",
            sessionId,
            ogM.Id,
            p.PreviewHash,
            p.IssuedAtUtc,
            p.ExpiresAtUtc,
            baseNow,
            SourceMessageId: null,
            CallbackDigest: Enumerable.Repeat((byte)0x51, 32).ToArray()
        );

        var confirmCmd = BrewMeasurementWriteRepositoryTests.PrepareRevise(
            "rev-og-dep-fg-1",
            sessionId,
            5,
            ogM.Id,
            ogR1.Id,
            ogR2Obs,
            p.PreviewHash
        );
        var revised = await repo.ReviseAsync(ownerId, confirmCmd);
        Assert.True(revised.IsSuccess, $"Confirmed revise failed: {revised.Error}");
        Assert.True(revised.Value!.Committed);
        Assert.False(revised.Value.WasReplayed);
        Assert.Equal(2, revised.Value.RevisionNumber);
        Assert.Equal(baseNow, revised.Value.CommittedAt);
        var reviseOpId = revised.Value.OperationId!.Value;
        var ogR2Id = revised.Value.RevisionId!.Value;

        // Exact two new corrections: OG R2 + dependent FG R1 (referencing OG R2)
        Assert.Equal(2, uow.Corrections.Count);
        var ogCorr = Assert.Single(uow.Corrections, c => c.MeasurementRevisionId == ogR2Id);
        var fgCorr = Assert.Single(uow.Corrections, c => c.MeasurementRevisionId == fgR1.Id);
        Assert.Null(ogCorr.OriginalExtractRevisionId);
        Assert.Equal(ogR2Id, fgCorr.OriginalExtractRevisionId);
        Assert.Equal(baseNow, ogCorr.CreatedAt);
        Assert.Equal(baseNow, fgCorr.CreatedAt);

        // Primary audit remains schema v1
        var primaryAudit = Assert.Single(
            uow.Audits,
            a => a.OperationId == reviseOpId && a.EntityKind == "BrewMeasurement"
        );
        Assert.Equal("BrewMeasurementRevise", primaryAudit.Action);
        Assert.Equal(ogM.Id, primaryAudit.EntityId);
        Assert.Equal(baseNow, primaryAudit.CreatedAt);
        Assert.Equal(1, primaryAudit.Details!.RootElement.GetProperty("schemaVersion").GetInt32());

        // Exact two correction audit link rows for Revise operation
        var reviseLinks = uow
            .Audits.Where(a =>
                a.OperationId == reviseOpId
                && a.EntityKind == BrewMeasurementCorrectionAuditLinks.EntityKind
            )
            .ToList();
        Assert.Equal(2, reviseLinks.Count);
        Assert.All(
            reviseLinks,
            link =>
            {
                Assert.Equal(ownerId, link.UserId);
                Assert.Equal(reviseOpId, link.OperationId);
                Assert.Equal(BrewMeasurementCorrectionAuditLinks.EntityKind, link.EntityKind);
                Assert.Equal(BrewMeasurementCorrectionAuditLinks.CreatedAction, link.Action);
                Assert.Null(link.Details);
                Assert.Equal(baseNow, link.CreatedAt);
            }
        );
        Assert.Equal(
            new HashSet<Guid> { ogCorr.Id, fgCorr.Id },
            reviseLinks.Select(l => l.EntityId).ToHashSet()
        );

        // Separate explicit CorrectAsync on FG with the EXACT SAME fixed clock and inputs
        conf.Current = null;
        var correctFg = await repo.CorrectAsync(
            ownerId,
            BrewMeasurementWriteCorrectionTests.PrepareCorrect(
                "correct-fg-same-clock-1",
                sessionId,
                6,
                fgM.Id,
                fgR1.Id
            )
        );
        Assert.True(correctFg.IsSuccess, $"CorrectAsync failed: {correctFg.Error}");
        var correctOpId = correctFg.Value!.OperationId!.Value;
        Assert.NotEqual(reviseOpId, correctOpId);
        var fgCorr2Id = Assert.Single(correctFg.Value.Corrections).CorrectionId;
        Assert.NotEqual(fgCorr.Id, fgCorr2Id);
        Assert.Equal(3, uow.Corrections.Count);
        var fgCorr2 = Assert.Single(uow.Corrections, c => c.Id == fgCorr2Id);
        Assert.Equal(fgR1.Id, fgCorr2.MeasurementRevisionId);
        Assert.Equal(ogR2Id, fgCorr2.OriginalExtractRevisionId);
        Assert.Equal(baseNow, fgCorr2.CreatedAt);

        // Operation isolation: Revise links still point ONLY to its 2 corrections; Correct links ONLY to its 1
        var reviseLinksAfter = uow
            .Audits.Where(a =>
                a.OperationId == reviseOpId
                && a.EntityKind == BrewMeasurementCorrectionAuditLinks.EntityKind
            )
            .ToList();
        Assert.Equal(
            new HashSet<Guid> { ogCorr.Id, fgCorr.Id },
            reviseLinksAfter.Select(l => l.EntityId).ToHashSet()
        );
        Assert.DoesNotContain(reviseLinksAfter, l => l.EntityId == fgCorr2Id);

        var correctLinks = uow
            .Audits.Where(a =>
                a.OperationId == correctOpId
                && a.EntityKind == BrewMeasurementCorrectionAuditLinks.EntityKind
            )
            .ToList();
        var correctLink = Assert.Single(correctLinks);
        Assert.Equal(fgCorr2Id, correctLink.EntityId);
        Assert.Equal(ownerId, correctLink.UserId);
        Assert.Equal(baseNow, correctLink.CreatedAt);

        // Replay original ReviseAsync -> zero new writes, replay query stays narrowed to BrewMeasurement
        var opsBefore = uow.Operations.Count;
        var revsBefore = uow.Revisions.Count;
        var corrsBefore = uow.Corrections.Count;
        var eventsBefore = uow.Events.Count;
        var auditsBefore = uow.Audits.Count;
        var calcsBefore = uow.Calculations.Count;

        var replayed = await repo.ReviseAsync(ownerId, confirmCmd);
        Assert.True(replayed.IsSuccess, $"Replay failed: {replayed.Error}");
        Assert.True(replayed.Value!.Committed);
        Assert.True(replayed.Value.WasReplayed);
        Assert.Equal(reviseOpId, replayed.Value.OperationId);
        Assert.Equal(ogR2Id, replayed.Value.RevisionId);
        Assert.Equal(2, replayed.Value.RevisionNumber);
        Assert.Equal(baseNow, replayed.Value.CommittedAt);
        Assert.Equal(opsBefore, uow.Operations.Count);
        Assert.Equal(revsBefore, uow.Revisions.Count);
        Assert.Equal(corrsBefore, uow.Corrections.Count);
        Assert.Equal(eventsBefore, uow.Events.Count);
        Assert.Equal(auditsBefore, uow.Audits.Count);
        Assert.Equal(calcsBefore, uow.Calculations.Count);
    }

    [Fact]
    public async Task ReviseAsync_selected_OG_with_independent_FG_and_unselected_measurement_write_exact_link_counts()
    {
        var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
        SeedSession(uow, version: 5);
        var (ogM, ogR1) = SeedRefractometer(uow, 13.0m, "PostBoil", "BeforeAlcohol");
        var (indFgM, indFgR1) = SeedHydrometer(uow, 1.012m, "Fermentation", "AlcoholPresent");
        var (unselectedM, unselectedR1) = SeedHydrometer(uow, 1.040m, "PreBoil", "BeforeAlcohol");
        SeedSelection(uow, "OG", ogM.Id);
        SeedSelection(uow, "FG", indFgM.Id);
        var priorFgOutcome = BrewMeasurementWriteRepositoryTests
            .CreateRealCorrectionService()
            .ComputeCorrection(
                new BrewMeasurementCorrectionInput(
                    indFgR1.Id,
                    "Density",
                    indFgR1.RawValue,
                    indFgR1.RawUnit,
                    indFgR1.Method,
                    indFgR1.Stage,
                    indFgR1.FermentationContext,
                    indFgR1.TemperatureC,
                    indFgR1.InstrumentOffset,
                    indFgR1.InstrumentOffsetUnit,
                    indFgR1.CalibrationTemperatureC,
                    indFgR1.WortCorrectionFactor
                ),
                null
            );
        uow.Corrections.Add(
            new MeasurementCorrectionRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                MeasurementRevisionId = indFgR1.Id,
                FormulaKey = priorFgOutcome.FormulaKey,
                FormulaVersion = priorFgOutcome.FormulaVersion,
                State = priorFgOutcome.State,
                CorrectedValue = priorFgOutcome.CorrectedValue,
                CorrectedUnit = priorFgOutcome.CorrectedUnit,
                UnavailableReason = priorFgOutcome.UnavailableReason,
                CreatedAt = baseNow.AddHours(-1),
            }
        );

        var conf = new TestBrewMeasurementConfirmationContext();
        var repo = CreateRepo(uow, conf);

        // 1. Revise selected OG when FG is independent (Hydrometer) -> only 1 correction (OG R2) and 1 link row
        var ogR2Obs = new BrewObservationReplacement(
            "Density",
            13.4m,
            observedDate,
            "Brix",
            "Refractometer",
            null,
            "UTC",
            null,
            "PostBoil",
            null,
            "BeforeAlcohol",
            20m,
            null
        );
        var preview = await repo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "rev-og-ind-fg",
                sessionId,
                5,
                ogM.Id,
                ogR1.Id,
                ogR2Obs
            )
        );
        Assert.True(preview.IsSuccess);
        var p = preview.Value!.Preview!;
        conf.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementRevise",
            "rev-og-ind-fg",
            sessionId,
            ogM.Id,
            p.PreviewHash,
            p.IssuedAtUtc,
            p.ExpiresAtUtc,
            baseNow,
            SourceMessageId: null,
            CallbackDigest: Enumerable.Repeat((byte)0x52, 32).ToArray()
        );
        var revOg = await repo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "rev-og-ind-fg",
                sessionId,
                5,
                ogM.Id,
                ogR1.Id,
                ogR2Obs,
                p.PreviewHash
            )
        );
        Assert.True(revOg.IsSuccess, $"OG revise failed: {revOg.Error}");
        var revOgOpId = revOg.Value!.OperationId!.Value;
        var newCorrections = uow.Corrections.Where(c => c.CreatedAt == baseNow).ToList();
        var ogCorr = Assert.Single(newCorrections);
        Assert.Equal(revOg.Value.RevisionId, ogCorr.MeasurementRevisionId);
        Assert.DoesNotContain(newCorrections, c => c.MeasurementRevisionId == indFgR1.Id);
        Assert.Equal(2, uow.Corrections.Count); // prior independent FG correction + new OG R2 correction

        var ogLinks = uow
            .Audits.Where(a =>
                a.OperationId == revOgOpId
                && a.EntityKind == BrewMeasurementCorrectionAuditLinks.EntityKind
            )
            .ToList();
        var ogLink = Assert.Single(ogLinks);
        Assert.Equal(ownerId, ogLink.UserId);
        Assert.Equal(ogCorr.Id, ogLink.EntityId);
        Assert.Equal(BrewMeasurementCorrectionAuditLinks.CreatedAction, ogLink.Action);
        Assert.Null(ogLink.Details);
        Assert.Equal(baseNow, ogLink.CreatedAt);

        // 2. Revise unselected measurement -> 0 new corrections and 0 link rows
        conf.Current = null;
        var unselR2Obs = new BrewObservationReplacement(
            "Density",
            1.042m,
            observedDate,
            "SG",
            "Hydrometer",
            null,
            "UTC",
            null,
            "PreBoil",
            null,
            "BeforeAlcohol",
            20m,
            null
        );
        var revUnsel = await repo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "rev-unselected",
                sessionId,
                6,
                unselectedM.Id,
                unselectedR1.Id,
                unselR2Obs
            )
        );
        Assert.True(revUnsel.IsSuccess, $"Unselected revise failed: {revUnsel.Error}");
        var unselOpId = revUnsel.Value!.OperationId!.Value;
        Assert.Equal(2, uow.Corrections.Count); // still only prior FG + OG R2 corrections
        Assert.DoesNotContain(
            uow.Audits,
            a =>
                a.OperationId == unselOpId
                && a.EntityKind == BrewMeasurementCorrectionAuditLinks.EntityKind
        );
        Assert.Single(
            uow.Audits,
            a => a.OperationId == unselOpId && a.EntityKind == "BrewMeasurement"
        );
    }

    [Fact]
    public async Task ReviseAsync_preserves_legacy_v1_selected_OG_replay_without_correction_links()
    {
        var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
        SeedSession(uow, version: 6);
        var (ogM, ogR1) = SeedRefractometer(uow, 13.0m, "PostBoil", "BeforeAlcohol");
        SeedSelection(uow, "OG", ogM.Id);

        var legacyOpId = Guid.NewGuid();
        var ogR2Id = Guid.NewGuid();
        var legacyPreviewHash = new string('a', 64);
        var ogR2Obs = new BrewObservationReplacement(
            "Density",
            13.5m,
            observedDate,
            "Brix",
            "Refractometer",
            null,
            "UTC",
            null,
            "PostBoil",
            null,
            "BeforeAlcohol",
            20m,
            null
        );
        var prepared = BrewMeasurementWriteRepositoryTests.PrepareRevise(
            "legacy-v1-rev-og",
            sessionId,
            5,
            ogM.Id,
            ogR1.Id,
            ogR2Obs,
            legacyPreviewHash
        );
        var snapshot = new BrewObservationSnapshot(
            "Density",
            13.5m,
            "Brix",
            "PostBoil",
            null,
            "Refractometer",
            null,
            null,
            20m,
            observedDate,
            null,
            "UTC",
            "Date",
            "BeforeAlcohol",
            null,
            null,
            null,
            null,
            null
        );
        var expectedResult = new BrewMeasurementWriteResult(
            sessionId,
            ogM.Id,
            6L,
            Committed: true,
            WasReplayed: false,
            OperationId: legacyOpId,
            RevisionId: ogR2Id,
            RevisionNumber: 2,
            CommittedAt: baseNow,
            Observation: snapshot,
            Preview: null
        );

        uow.Revisions.Add(
            new MeasurementRevisionRow
            {
                Id = ogR2Id,
                UserId = ownerId,
                MeasurementId = ogM.Id,
                BrewSessionId = sessionId,
                RevisionNumber = 2,
                OperationId = legacyOpId,
                RawValue = 13.5m,
                RawUnit = "Brix",
                Stage = "PostBoil",
                Method = "Refractometer",
                TemperatureC = 20m,
                ObservedOn = observedDate,
                ObservedTimeZone = "UTC",
                TimePrecision = "Date",
                FermentationContext = "BeforeAlcohol",
                IsVoid = false,
                CreatedAt = baseNow,
            }
        );
        ogM.CurrentRevisionId = ogR2Id;
        ogM.ConcurrencyVersion = 2L;
        uow.Operations.Add(
            new DomainOperationRow
            {
                Id = legacyOpId,
                UserId = ownerId,
                Kind = "BrewMeasurementRevise",
                IdempotencyKey = "legacy-v1-rev-og",
                RequestHash = prepared.RequestHash,
                Status = "Committed",
                TargetSessionId = sessionId,
                CommittedAt = baseNow,
                ConfirmedAt = baseNow,
                ConfirmedPreviewHash = legacyPreviewHash,
                ConfirmationCallbackDigest = Enumerable.Repeat((byte)0x53, 32).ToArray(),
                CreatedAt = baseNow,
            }
        );
        // Primary v1 audit ONLY — ZERO MeasurementCorrection link rows
        uow.Audits.Add(
            new DomainAuditRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OperationId = legacyOpId,
                EntityKind = "BrewMeasurement",
                EntityId = ogM.Id,
                Action = "BrewMeasurementRevise",
                Details = BrewMeasurementAuditSnapshots.CreateOperationAudit(
                    expectedResult,
                    legacyPreviewHash
                ),
                CreatedAt = baseNow,
            }
        );

        var repo = CreateRepo(uow, new UnavailableBrewMeasurementConfirmationContext());
        var replayed = await repo.ReviseAsync(ownerId, prepared);

        Assert.True(replayed.IsSuccess, $"Legacy v1 replay failed: {replayed.Error}");
        Assert.True(replayed.Value!.Committed);
        Assert.True(replayed.Value.WasReplayed);
        Assert.Equal(legacyOpId, replayed.Value.OperationId);
        Assert.Equal(ogR2Id, replayed.Value.RevisionId);
        Assert.Equal(2, replayed.Value.RevisionNumber);
        Assert.Single(uow.Audits);
        Assert.DoesNotContain(
            uow.Audits,
            a => a.EntityKind == BrewMeasurementCorrectionAuditLinks.EntityKind
        );
    }

    [Fact]
    public async Task ReviseAsync_selected_OG_with_dependent_FG_rollback_leaves_zero_committed_correction_links()
    {
        var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
        SeedSession(uow, version: 5);
        var (ogM, ogR1) = SeedRefractometer(uow, 13.0m, "PostBoil", "BeforeAlcohol");
        var (fgM, fgR1) = SeedRefractometer(uow, 6.24m, "Fermentation", "AlcoholPresent");
        SeedSelection(uow, "OG", ogM.Id);
        SeedSelection(uow, "FG", fgM.Id);

        var conf = new TestBrewMeasurementConfirmationContext();
        var repo = CreateRepo(uow, conf);

        var ogR2Obs = new BrewObservationReplacement(
            "Density",
            13.6m,
            observedDate,
            "Brix",
            "Refractometer",
            null,
            "UTC",
            null,
            "PostBoil",
            null,
            "BeforeAlcohol",
            20m,
            null
        );
        var preview = await repo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "rev-rollback-links",
                sessionId,
                5,
                ogM.Id,
                ogR1.Id,
                ogR2Obs
            )
        );
        Assert.True(preview.IsSuccess);
        var p = preview.Value!.Preview!;
        conf.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementRevise",
            "rev-rollback-links",
            sessionId,
            ogM.Id,
            p.PreviewHash,
            p.IssuedAtUtc,
            p.ExpiresAtUtc,
            baseNow,
            SourceMessageId: null,
            CallbackDigest: Enumerable.Repeat((byte)0x54, 32).ToArray()
        );

        // Fail at first flush -> DbUpdateConcurrencyException mapped to Conflict, transaction not committed
        uow.OnSaveChanges = call =>
        {
            if (call == 1)
            {
                throw new DbUpdateConcurrencyException("simulated phase 1 concurrency conflict");
            }
        };

        var failed = await repo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "rev-rollback-links",
                sessionId,
                5,
                ogM.Id,
                ogR1.Id,
                ogR2Obs,
                p.PreviewHash
            )
        );

        Assert.False(failed.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, failed.Error?.Kind);
        Assert.Equal("ExpectedSessionConcurrencyVersion", failed.Error?.Field);
        Assert.NotNull(uow.LastTransaction);
        Assert.False(uow.LastTransaction!.Committed);
        // Verify links WERE staged before first flush (so they share the exact same transaction)
        Assert.Equal(
            2,
            uow.Audits.Count(a => a.EntityKind == BrewMeasurementCorrectionAuditLinks.EntityKind)
        );
        Assert.Equal(ogR1.Id, ogM.CurrentRevisionId);
    }

    private static BrewMeasurementWriteRepository CreateRepo(
        BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork uow,
        IBrewMeasurementConfirmationContext confirmationContext
    )
    {
        var db = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(baseNow);
        return new BrewMeasurementWriteRepository(
            uow,
            db,
            confirmationContext,
            BrewMeasurementWriteRepositoryTests.CreateRealCorrectionService(),
            BrewMeasurementWriteRepositoryTests.CreateRealAutoRecalculator(uow, db),
            new BrewMeasurementWriteRepositoryTests.FixedTimeProvider(baseNow)
        );
    }

    private static void SeedSession(
        BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork uow,
        long version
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
                SourceRecipeName = "Revise Audit Link Test Recipe",
                SchedulePrecision = "Date",
                CurrentRevisionId = planRevisionId,
                FrozenRevisionId = planRevisionId,
                Name = "Revise Audit Link Test Plan",
                Status = "Confirmed",
                CreatedAt = baseNow.AddDays(-2),
                UpdatedAt = baseNow.AddDays(-2),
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
                NameSnapshot = "Revise Audit Link Test Plan",
                TargetVolumeMl = 20_000m,
                CreatedAt = baseNow.AddDays(-2),
            }
        );
        uow.Sessions.Add(
            new BrewSessionRow
            {
                Id = sessionId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                Status = "Fermenting",
                StartedAt = baseNow.AddDays(-2),
                CreatedAt = baseNow.AddDays(-2),
                UpdatedAt = baseNow.AddDays(-1),
                ConcurrencyVersion = version,
            }
        );
    }

    private static (
        BrewMeasurementRow Measurement,
        MeasurementRevisionRow Revision
    ) SeedRefractometer(
        BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork uow,
        decimal brix,
        string stage,
        string fermentationContext
    )
    {
        var mId = Guid.NewGuid();
        var rId = Guid.NewGuid();
        var m = new BrewMeasurementRow
        {
            Id = mId,
            UserId = ownerId,
            BrewSessionId = sessionId,
            Kind = "Density",
            CurrentRevisionId = rId,
            CreatedAt = baseNow.AddHours(-2),
            UpdatedAt = baseNow.AddHours(-2),
            ConcurrencyVersion = 1L,
        };
        var r = new MeasurementRevisionRow
        {
            Id = rId,
            UserId = ownerId,
            MeasurementId = mId,
            BrewSessionId = sessionId,
            RevisionNumber = 1,
            OperationId = Guid.NewGuid(),
            RawValue = brix,
            RawUnit = "Brix",
            Stage = stage,
            Method = "Refractometer",
            TemperatureC = 20m,
            ObservedOn = observedDate,
            ObservedTimeZone = "UTC",
            TimePrecision = "Date",
            FermentationContext = fermentationContext,
            IsVoid = false,
            CreatedAt = baseNow.AddHours(-2),
        };
        uow.Measurements.Add(m);
        uow.Revisions.Add(r);
        return (m, r);
    }

    private static (BrewMeasurementRow Measurement, MeasurementRevisionRow Revision) SeedHydrometer(
        BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork uow,
        decimal sg,
        string stage,
        string fermentationContext
    )
    {
        var mId = Guid.NewGuid();
        var rId = Guid.NewGuid();
        var m = new BrewMeasurementRow
        {
            Id = mId,
            UserId = ownerId,
            BrewSessionId = sessionId,
            Kind = "Density",
            CurrentRevisionId = rId,
            CreatedAt = baseNow.AddHours(-2),
            UpdatedAt = baseNow.AddHours(-2),
            ConcurrencyVersion = 1L,
        };
        var r = new MeasurementRevisionRow
        {
            Id = rId,
            UserId = ownerId,
            MeasurementId = mId,
            BrewSessionId = sessionId,
            RevisionNumber = 1,
            OperationId = Guid.NewGuid(),
            RawValue = sg,
            RawUnit = "SG",
            Stage = stage,
            Method = "Hydrometer",
            TemperatureC = 20m,
            ObservedOn = observedDate,
            ObservedTimeZone = "UTC",
            TimePrecision = "Date",
            FermentationContext = fermentationContext,
            IsVoid = false,
            CreatedAt = baseNow.AddHours(-2),
        };
        uow.Measurements.Add(m);
        uow.Revisions.Add(r);
        return (m, r);
    }

    private static void SeedSelection(
        BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork uow,
        string role,
        Guid measurementId
    )
    {
        uow.Selections.Add(
            new BrewMeasurementSelectionRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                Role = role,
                MeasurementId = measurementId,
                OperationId = Guid.NewGuid(),
                CreatedAt = baseNow.AddHours(-1),
                UpdatedAt = baseNow.AddHours(-1),
                ConcurrencyVersion = 1L,
            }
        );
    }
}
