using System.Text.Json;
using System.Text.Json.Nodes;
using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewMeasurementWriteSelectionHistoryTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid otherOwnerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2");
    private static readonly Guid sessionId = Guid.Parse("88888888-8888-8888-8888-888888888801");
    private static readonly Guid otherSessionId = Guid.Parse(
        "88888888-8888-8888-8888-888888888802"
    );
    private static readonly DateTimeOffset baseNow = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly observedDate = new(2026, 12, 13);

    [Fact]
    public async Task New_ChangeSelection_and_Correct_write_schema_v2_with_exact_correction_audit_links_and_rollback_atomically()
    {
        // 1. Set OG with dependent refractometer FG -> schemaVersion=2, createdCorrectionCount=2, 2 link rows
        var uow = new SelectionAuditTestUnitOfWork();
        SeedSession(uow, version: 5);
        var (ogM, ogR1) = SeedRefractometer(uow, 13.0m, "PostBoil", "BeforeAlcohol");
        var (fgM, fgR1) = SeedRefractometer(uow, 6.24m, "Fermentation", "AlcoholPresent");
        var (volM, volR1) = SeedVolume(uow, 21.45m, "L", "PostBoil");
        var repo = CreateRepo(uow, new UnavailableBrewMeasurementConfirmationContext());

        var setFg = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "v2-set-fg",
                sessionId,
                5,
                "FG",
                "Set",
                fgM.Id,
                fgR1.Id
            )
        );
        Assert.True(setFg.IsSuccess);
        AssertMainAuditV2(
            uow,
            setFg.Value!.OperationId!.Value,
            "BrewMeasurementSelectionChange",
            1
        );
        AssertExactLinks(
            uow,
            setFg.Value.OperationId.Value,
            setFg.Value.CommittedAt!.Value,
            setFg.Value.Corrections.Select(c => c.CorrectionId)
        );

        var setOg = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "v2-set-og",
                sessionId,
                6,
                "OG",
                "Set",
                ogM.Id,
                ogR1.Id
            )
        );
        Assert.True(setOg.IsSuccess);
        Assert.Equal(2, setOg.Value!.Corrections.Count);
        Assert.Equal(ogR1.Id, setOg.Value.Corrections[0].MeasurementRevisionId);
        Assert.Equal(fgR1.Id, setOg.Value.Corrections[1].MeasurementRevisionId);
        AssertMainAuditV2(uow, setOg.Value.OperationId!.Value, "BrewMeasurementSelectionChange", 2);
        AssertExactLinks(
            uow,
            setOg.Value.OperationId.Value,
            setOg.Value.CommittedAt!.Value,
            setOg.Value.Corrections.Select(c => c.CorrectionId)
        );

        // 2. Explicit Correct (Volume 21.45 L -> 21450 ml) -> schemaVersion=2, createdCorrectionCount=1, 1 link row
        var cor = await repo.CorrectAsync(
            ownerId,
            BrewMeasurementWriteCorrectionTests.PrepareCorrect(
                "v2-cor-vol",
                sessionId,
                7,
                volM.Id,
                volR1.Id
            )
        );
        Assert.True(cor.IsSuccess);
        Assert.Equal(21450m, cor.Value!.Corrections[0].CorrectedValue);
        Assert.Equal("ml", cor.Value.Corrections[0].CorrectedUnit);
        AssertMainAuditV2(uow, cor.Value.OperationId!.Value, "BrewMeasurementCorrect", 1);
        AssertExactLinks(
            uow,
            cor.Value.OperationId.Value,
            cor.Value.CommittedAt!.Value,
            cor.Value.Corrections.Select(c => c.CorrectionId)
        );

        // 3. Clear OG WITH dependent FG -> schemaVersion=2, createdCorrectionCount=1 (Unavailable, no OG ID/Brix), 1 link row
        var conf = new TestBrewMeasurementConfirmationContext();
        var confRepo = CreateRepo(uow, conf);
        var clearPrev = await confRepo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "v2-clear-og-dep",
                sessionId,
                8,
                "OG",
                "Clear",
                ogM.Id,
                ogR1.Id
            )
        );
        Assert.True(clearPrev.IsSuccess);
        conf.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementSelectionChange",
            "v2-clear-og-dep",
            sessionId,
            ogM.Id,
            clearPrev.Value!.Preview!.PreviewHash,
            clearPrev.Value.Preview.IssuedAtUtc,
            clearPrev.Value.Preview.ExpiresAtUtc,
            baseNow,
            SourceMessageId: null,
            CallbackDigest: Enumerable.Repeat((byte)0x41, 32).ToArray()
        );
        var clearOg = await confRepo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "v2-clear-og-dep",
                sessionId,
                8,
                "OG",
                "Clear",
                ogM.Id,
                ogR1.Id,
                clearPrev.Value.Preview.PreviewHash
            )
        );
        Assert.True(clearOg.IsSuccess);
        Assert.Single(clearOg.Value!.Corrections);
        Assert.Equal("Unavailable", clearOg.Value.Corrections[0].State);
        Assert.Null(clearOg.Value.Corrections[0].OriginalExtractRevisionId);
        Assert.Null(clearOg.Value.Corrections[0].OriginalExtractBrix);
        AssertMainAuditV2(
            uow,
            clearOg.Value.OperationId!.Value,
            "BrewMeasurementSelectionChange",
            1
        );
        AssertExactLinks(
            uow,
            clearOg.Value.OperationId.Value,
            clearOg.Value.CommittedAt!.Value,
            clearOg.Value.Corrections.Select(c => c.CorrectionId)
        );

        // 4. Clear FG (no dependent) -> schemaVersion=2, createdCorrectionCount=0, 0 link rows
        conf.Current = null;
        var clearFgPrev = await confRepo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "v2-clear-fg",
                sessionId,
                9,
                "FG",
                "Clear",
                fgM.Id,
                fgR1.Id
            )
        );
        Assert.True(clearFgPrev.IsSuccess);
        conf.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementSelectionChange",
            "v2-clear-fg",
            sessionId,
            fgM.Id,
            clearFgPrev.Value!.Preview!.PreviewHash,
            clearFgPrev.Value.Preview.IssuedAtUtc,
            clearFgPrev.Value.Preview.ExpiresAtUtc,
            baseNow,
            SourceMessageId: null,
            CallbackDigest: Enumerable.Repeat((byte)0x42, 32).ToArray()
        );
        var clearFg = await confRepo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "v2-clear-fg",
                sessionId,
                9,
                "FG",
                "Clear",
                fgM.Id,
                fgR1.Id,
                clearFgPrev.Value.Preview.PreviewHash
            )
        );
        Assert.True(clearFg.IsSuccess);
        Assert.Empty(clearFg.Value!.Corrections);
        AssertMainAuditV2(
            uow,
            clearFg.Value.OperationId!.Value,
            "BrewMeasurementSelectionChange",
            0
        );
        AssertExactLinks(
            uow,
            clearFg.Value.OperationId.Value,
            clearFg.Value.CommittedAt!.Value,
            []
        );

        // 5. Transactional rollback via real EfUnitOfWork: flush failure leaves 0 committed main/link audits and 0 corrections
        var efSession = CreateTransactionalEfSession(version: 5);
        efSession.FlushFailureAt = 1;
        efSession.FlushFailure = new IOException("disk failure during selection");
        var efUow = new EfUnitOfWork(efSession, new FixedTimeProvider(baseNow));
        var efRepo = CreateRepo(efUow, new UnavailableBrewMeasurementConfirmationContext());
        var efVolM = efSession.CommittedMeasurements.Single();
        var efVolR = efSession.CommittedRevisions.Single();
        await Assert.ThrowsAsync<IOException>(() =>
            efRepo.ChangeSelectionAsync(
                ownerId,
                BrewMeasurementWriteSelectionTests.PrepareSelection(
                    "ef-rollback",
                    sessionId,
                    5,
                    "PostBoilVolume",
                    "Set",
                    efVolM.Id,
                    efVolR.Id
                )
            )
        );
        Assert.Equal(1, efSession.RollbackCount);
        Assert.Equal(0, efSession.CommitCount);
        Assert.Empty(efSession.CommittedAudits);
        Assert.Empty(efSession.CommittedCorrections);
        Assert.Empty(efSession.CommittedSelections);
        Assert.Equal(5L, efSession.CommittedSessions.Single().ConcurrencyVersion);
    }

    [Fact]
    public async Task V2_replay_detects_link_corruption_equivalent_swapped_correction_and_dropped_second_correction_even_with_decremented_count()
    {
        var uow = new SelectionAuditTestUnitOfWork();
        SeedSession(uow, version: 5);
        var (ogM, ogR1) = SeedRefractometer(uow, 13.0m, "PostBoil", "BeforeAlcohol");
        var (fgM, fgR1) = SeedRefractometer(uow, 6.24m, "Fermentation", "AlcoholPresent");
        var repo = CreateRepo(uow, new UnavailableBrewMeasurementConfirmationContext());

        await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "prep-fg",
                sessionId,
                5,
                "FG",
                "Set",
                fgM.Id,
                fgR1.Id
            )
        );
        var setOgCmd = BrewMeasurementWriteSelectionTests.PrepareSelection(
            "v2-og-2",
            sessionId,
            6,
            "OG",
            "Set",
            ogM.Id,
            ogR1.Id
        );
        var setOg = await repo.ChangeSelectionAsync(ownerId, setOgCmd);
        Assert.True(setOg.IsSuccess);
        var opId = setOg.Value!.OperationId!.Value;
        var origLinks = uow
            .Audits.Where(a => a.OperationId == opId && a.EntityKind == "MeasurementCorrection")
            .ToList();
        var origMain = uow.Audits.Single(a =>
            a.OperationId == opId && a.EntityKind == "BrewMeasurement"
        );
        var origMainJson = uow.GetRawAuditJson(origMain.Id)!;
        Assert.Equal(2, origLinks.Count);

        // Baseline replay succeeds twice in the SAME scope
        uow.ResetCounters();
        var r1 = await repo.ChangeSelectionAsync(ownerId, setOgCmd);
        var r2 = await repo.ChangeSelectionAsync(ownerId, setOgCmd);
        Assert.True(r1.IsSuccess && r1.Value!.WasReplayed);
        Assert.True(r2.IsSuccess && r2.Value!.WasReplayed);
        Assert.Equal(0, uow.SaveCalls);
        Assert.Equal(0, uow.CommitCalls);

        // 1. Missing link row -> InvalidData
        uow.Audits.Remove(origLinks[0]);
        uow.ResetCounters();
        AssertInvalidDataNoWrites(await repo.ChangeSelectionAsync(ownerId, setOgCmd), uow);
        uow.Audits.Add(origLinks[0]);

        // 2. Extra link row -> InvalidData
        var extraLink = CloneAuditLink(origLinks[0], Guid.NewGuid(), Guid.NewGuid());
        uow.Audits.Add(extraLink);
        uow.ResetCounters();
        AssertInvalidDataNoWrites(await repo.ChangeSelectionAsync(ownerId, setOgCmd), uow);
        uow.Audits.Remove(extraLink);

        // 3. Duplicate link row (same EntityId) -> InvalidData
        var dupLink = CloneAuditLink(origLinks[0], Guid.NewGuid(), origLinks[0].EntityId);
        uow.Audits.Add(dupLink);
        uow.ResetCounters();
        AssertInvalidDataNoWrites(await repo.ChangeSelectionAsync(ownerId, setOgCmd), uow);
        uow.Audits.Remove(dupLink);

        // 4. Link row with wrong Action / wrong CreatedAt / non-null Details -> InvalidData
        origLinks[0].Action = "Deleted";
        uow.ResetCounters();
        AssertInvalidDataNoWrites(await repo.ChangeSelectionAsync(ownerId, setOgCmd), uow);
        origLinks[0].Action = "Created";

        origLinks[0].CreatedAt = origLinks[0].CreatedAt.AddSeconds(1);
        uow.ResetCounters();
        AssertInvalidDataNoWrites(await repo.ChangeSelectionAsync(ownerId, setOgCmd), uow);
        origLinks[0].CreatedAt = setOg.Value.CommittedAt!.Value;

        uow.SetRawAuditJson(origLinks[0].Id, "{}");
        uow.ResetCounters();
        AssertInvalidDataNoWrites(await repo.ChangeSelectionAsync(ownerId, setOgCmd), uow);
        uow.SetRawAuditJson(origLinks[0].Id, null);

        // 5. Swap correctionId in JSON to an EQUIVALENT row with identical values and same CreatedAt -> caught by link EntityId!
        var origCorr = uow.Corrections.Single(c => c.Id == setOg.Value.Corrections[0].CorrectionId);
        var equivId = Guid.NewGuid();
        var equivRow = CloneCorrection(origCorr, equivId);
        uow.Corrections.Add(equivRow);
        var swappedNode = JsonNode.Parse(origMainJson)!.AsObject();
        swappedNode["corrections"]![0]!["correctionId"] = equivId.ToString("D");
        uow.SetRawAuditJson(origMain.Id, swappedNode.ToJsonString());
        uow.ResetCounters();
        AssertInvalidDataNoWrites(await repo.ChangeSelectionAsync(ownerId, setOgCmd), uow);
        uow.Corrections.Remove(equivRow);
        uow.SetRawAuditJson(origMain.Id, origMainJson);

        // 6. Drop second correction in main audit JSON EVEN WITH decremented createdCorrectionCount=1 -> caught by the 2 link rows!
        var droppedNode = JsonNode.Parse(origMainJson)!.AsObject();
        droppedNode["corrections"]!.AsArray().RemoveAt(1);
        droppedNode["createdCorrectionCount"] = 1;
        uow.SetRawAuditJson(origMain.Id, droppedNode.ToJsonString());
        uow.ResetCounters();
        AssertInvalidDataNoWrites(await repo.ChangeSelectionAsync(ownerId, setOgCmd), uow);
        uow.SetRawAuditJson(origMain.Id, origMainJson);

        // Restored replay succeeds again
        var restored = await repo.ChangeSelectionAsync(ownerId, setOgCmd);
        Assert.True(restored.IsSuccess && restored.Value!.WasReplayed);
    }

    [Fact]
    public async Task V1_legacy_ChangeSelection_and_Correct_witnesses_replay_cleanly_after_changes_and_reject_links_count_or_tampered_facts()
    {
        // Independently computed Python SHA-256 hashes (62a89d5 wire format):
        const string selHash = "7043d776abd3c37d2ec7c8b9d8fbed446eb996d594131b457bd7466c8bd461f8";
        const string corHash = "aecd35f7e355d7a323e2a908a67327f60995ebcac26b3a3fd9433cbd3270b827";

        var legOwner = Guid.Parse("0000008b-0000-0000-0000-000000000001");
        var legSession = Guid.Parse("0000008b-0000-0000-0000-000000000002");
        var legMeas = Guid.Parse("0000008b-0000-0000-0000-000000000003");
        var legRev = Guid.Parse("0000008b-0000-0000-0000-000000000004");
        var legSelOp = Guid.Parse("0000008b-0000-0000-0000-000000000005");
        var legSelCorr = Guid.Parse("0000008b-0000-0000-0000-000000000006");
        var legCorOp = Guid.Parse("0000008b-0000-0000-0000-000000000007");
        var legCorCorr = Guid.Parse("0000008b-0000-0000-0000-000000000008");
        var t0 = new DateTimeOffset(2026, 12, 14, 14, 0, 0, TimeSpan.Zero);
        var t0Str = t0.ToString("O");

        var selCmd = new ChangeBrewMeasurementSelectionCommand(
            "leg-sel-v1",
            legSession,
            5,
            "PostBoilVolume",
            "Set",
            legMeas,
            legRev,
            null
        );
        var corCmd = new CorrectBrewMeasurementCommand(
            "leg-cor-v1",
            legSession,
            6,
            legMeas,
            legRev
        );
        Assert.Equal(selHash, BrewMeasurementSelectionHash.ComputeChangeSelectionHash(selCmd));
        Assert.Equal(corHash, BrewMeasurementSelectionHash.ComputeCorrectHash(corCmd));

        var selV1Json =
            "{\"schemaVersion\":1,\"brewSessionId\":\""
            + legSession.ToString("D")
            + "\",\"sessionConcurrencyVersion\":6,\"role\":\"PostBoilVolume\",\"action\":\"Set\",\"measurementId\":\""
            + legMeas.ToString("D")
            + "\",\"revisionId\":\""
            + legRev.ToString("D")
            + "\",\"wasConfirmed\":false,\"confirmedPreviewHash\":null,\"previousSelection\":null,\"currentSelection\":{\"measurementId\":\""
            + legMeas.ToString("D")
            + "\",\"revisionId\":\""
            + legRev.ToString("D")
            + "\",\"revisionNumber\":1,\"kind\":\"Volume\",\"rawValue\":\"21.45\",\"rawUnit\":\"L\",\"method\":\"Volumetric\",\"stage\":\"PostBoil\",\"fermentationContext\":\"Unknown\"},\"corrections\":[{\"correctionId\":\""
            + legSelCorr.ToString("D")
            + "\",\"measurementRevisionId\":\""
            + legRev.ToString("D")
            + "\",\"formulaKey\":\"unit_conversion_volume\",\"formulaVersion\":\"1.0.0\",\"state\":\"Calculated\",\"correctedValue\":\"21450\",\"correctedUnit\":\"ml\",\"originalExtractRevisionId\":null,\"originalExtractBrix\":null,\"unavailableReason\":null,\"createdAt\":\""
            + t0Str
            + "\"}]}";
        var corV1Json =
            "{\"schemaVersion\":1,\"brewSessionId\":\""
            + legSession.ToString("D")
            + "\",\"sessionConcurrencyVersion\":7,\"measurementId\":\""
            + legMeas.ToString("D")
            + "\",\"revisionId\":\""
            + legRev.ToString("D")
            + "\",\"corrections\":[{\"correctionId\":\""
            + legCorCorr.ToString("D")
            + "\",\"measurementRevisionId\":\""
            + legRev.ToString("D")
            + "\",\"formulaKey\":\"unit_conversion_volume\",\"formulaVersion\":\"1.0.0\",\"state\":\"Calculated\",\"correctedValue\":\"21450\",\"correctedUnit\":\"ml\",\"originalExtractRevisionId\":null,\"originalExtractBrix\":null,\"unavailableReason\":null,\"createdAt\":\""
            + t0Str
            + "\"}]}";

        var uow = new SelectionAuditTestUnitOfWork();
        // Move CurrentRevisionId elsewhere and leave Sessions/Selections/Settings/Devices EMPTY to prove replay ignores live state!
        uow.Measurements.Add(
            new BrewMeasurementRow
            {
                Id = legMeas,
                UserId = legOwner,
                BrewSessionId = legSession,
                Kind = "Volume",
                CurrentRevisionId = Guid.NewGuid(),
                CreatedAt = t0.AddHours(-1),
                UpdatedAt = t0,
                ConcurrencyVersion = 2L,
            }
        );
        uow.Revisions.Add(
            new MeasurementRevisionRow
            {
                Id = legRev,
                UserId = legOwner,
                MeasurementId = legMeas,
                BrewSessionId = legSession,
                RevisionNumber = 1,
                OperationId = Guid.NewGuid(),
                RawValue = 21.45m,
                RawUnit = "L",
                Stage = "PostBoil",
                Method = "Volumetric",
                ObservedOn = observedDate,
                ObservedTimeZone = "UTC",
                TimePrecision = "Date",
                FermentationContext = "Unknown",
                IsVoid = false,
                CreatedAt = t0.AddHours(-1),
            }
        );
        uow.Operations.Add(
            new DomainOperationRow
            {
                Id = legSelOp,
                UserId = legOwner,
                Kind = "BrewMeasurementSelectionChange",
                IdempotencyKey = "leg-sel-v1",
                RequestHash = selHash,
                Status = InventoryOperationPersistence.OperationStatusCommitted,
                TargetSessionId = legSession,
                SourceMessageId = Guid.NewGuid(),
                CommittedAt = t0,
                CreatedAt = t0,
                UpdatedAt = t0,
                ConcurrencyVersion = 1L,
            }
        );
        uow.Operations.Add(
            new DomainOperationRow
            {
                Id = legCorOp,
                UserId = legOwner,
                Kind = "BrewMeasurementCorrect",
                IdempotencyKey = "leg-cor-v1",
                RequestHash = corHash,
                Status = InventoryOperationPersistence.OperationStatusCommitted,
                TargetSessionId = legSession,
                SourceMessageId = Guid.NewGuid(),
                CommittedAt = t0,
                CreatedAt = t0,
                UpdatedAt = t0,
                ConcurrencyVersion = 1L,
            }
        );
        uow.Corrections.Add(
            new MeasurementCorrectionRow
            {
                Id = legSelCorr,
                UserId = legOwner,
                MeasurementRevisionId = legRev,
                BrewSessionId = legSession,
                FormulaKey = "unit_conversion_volume",
                FormulaVersion = "1.0.0",
                State = "Calculated",
                CorrectedValue = 21450m,
                CorrectedUnit = "ml",
                CreatedAt = t0,
            }
        );
        uow.Corrections.Add(
            new MeasurementCorrectionRow
            {
                Id = legCorCorr,
                UserId = legOwner,
                MeasurementRevisionId = legRev,
                BrewSessionId = legSession,
                FormulaKey = "unit_conversion_volume",
                FormulaVersion = "1.0.0",
                State = "Calculated",
                CorrectedValue = 21450m,
                CorrectedUnit = "ml",
                CreatedAt = t0,
            }
        );
        var selMainId = Guid.NewGuid();
        var corMainId = Guid.NewGuid();
        uow.Audits.Add(
            new DomainAuditRow
            {
                Id = selMainId,
                UserId = legOwner,
                OperationId = legSelOp,
                EntityKind = "BrewMeasurement",
                EntityId = legMeas,
                Action = "BrewMeasurementSelectionChange",
                CreatedAt = t0,
            }
        );
        uow.SetRawAuditJson(selMainId, selV1Json);
        uow.Audits.Add(
            new DomainAuditRow
            {
                Id = corMainId,
                UserId = legOwner,
                OperationId = legCorOp,
                EntityKind = "BrewMeasurement",
                EntityId = legMeas,
                Action = "BrewMeasurementCorrect",
                CreatedAt = t0,
            }
        );
        uow.SetRawAuditJson(corMainId, corV1Json);

        var repo = CreateRepo(
            uow,
            new UnavailableBrewMeasurementConfirmationContext(),
            baseNow.AddDays(30)
        );
        var pSel = new PreparedChangeBrewMeasurementSelection(selCmd, selHash);
        var pCor = new PreparedCorrectBrewMeasurement(corCmd, corHash);

        // Both replay cleanly TWICE in the same scope with zero live-state queries and zero writes
        uow.ResetCounters();
        var sr1 = await repo.ChangeSelectionAsync(legOwner, pSel);
        var sr2 = await repo.ChangeSelectionAsync(legOwner, pSel);
        var cr1 = await repo.CorrectAsync(legOwner, pCor);
        var cr2 = await repo.CorrectAsync(legOwner, pCor);
        Assert.True(
            sr1.IsSuccess && sr1.Value!.WasReplayed && sr2.IsSuccess && sr2.Value!.WasReplayed
        );
        Assert.True(
            cr1.IsSuccess && cr1.Value!.WasReplayed && cr2.IsSuccess && cr2.Value!.WasReplayed
        );
        Assert.Equal(21450m, sr1.Value!.Corrections[0].CorrectedValue);
        Assert.Equal("ml", sr1.Value.Corrections[0].CorrectedUnit);
        Assert.Equal(0, uow.SaveCalls);
        Assert.Equal(0, uow.CommitCalls);
        Assert.Equal(0, uow.SessionTableQueries);
        Assert.Equal(0, uow.SelectionTableQueries);
        Assert.Equal(0, uow.SettingsTableQueries);
        Assert.Equal(0, uow.DeviceTableQueries);

        // v1 with unexpected link row -> InvalidData
        var badLink = new DomainAuditRow
        {
            Id = Guid.NewGuid(),
            UserId = legOwner,
            OperationId = legSelOp,
            EntityKind = "MeasurementCorrection",
            EntityId = legSelCorr,
            Action = "Created",
            Details = null,
            CreatedAt = t0,
        };
        uow.Audits.Add(badLink);
        uow.ResetCounters();
        AssertInvalidDataNoWrites(await repo.ChangeSelectionAsync(legOwner, pSel), uow);
        uow.Audits.Remove(badLink);

        // v1 with createdCorrectionCount -> InvalidData
        var badCountNode = JsonNode.Parse(selV1Json)!.AsObject();
        badCountNode["createdCorrectionCount"] = 1;
        uow.SetRawAuditJson(selMainId, badCountNode.ToJsonString());
        uow.ResetCounters();
        AssertInvalidDataNoWrites(await repo.ChangeSelectionAsync(legOwner, pSel), uow);
        uow.SetRawAuditJson(selMainId, selV1Json);

        // Tampered rawValue on revision row -> InvalidData
        uow.Revisions.Single().RawValue = 99m;
        uow.ResetCounters();
        AssertInvalidDataNoWrites(await repo.ChangeSelectionAsync(legOwner, pSel), uow);
        uow.Revisions.Single().RawValue = 21.45m;

        // Void revision -> InvalidData
        uow.Revisions.Single().IsVoid = true;
        uow.ResetCounters();
        AssertInvalidDataNoWrites(await repo.CorrectAsync(legOwner, pCor), uow);
        uow.Revisions.Single().IsVoid = false;

        // Tampered correction row value -> InvalidData
        uow.Corrections.Single(c => c.Id == legCorCorr).CorrectedValue = 20000m;
        uow.ResetCounters();
        AssertInvalidDataNoWrites(await repo.CorrectAsync(legOwner, pCor), uow);
        uow.Corrections.Single(c => c.Id == legCorCorr).CorrectedValue = 21450m;

        // Foreign owner must NOT receive history (fails with NotFound on BrewSessionId, no replay leak)
        var foreignRes = await repo.ChangeSelectionAsync(otherOwnerId, pSel);
        Assert.False(foreignRes.IsSuccess);
        Assert.Equal(CommandFailureKind.NotFound, foreignRes.Error?.Kind);
    }

    [Fact]
    public async Task Replay_rejects_semantic_corruption_even_when_json_and_row_match_identically()
    {
        // 1. Volume Calculated with unit "SG" instead of "ml" identically in JSON and row -> InvalidData
        {
            var uow = new SelectionAuditTestUnitOfWork();
            SeedSession(uow, version: 5);
            var (volM, volR1) = SeedVolume(uow, 21.45m, "L", "PostBoil");
            var repo = CreateRepo(uow, new UnavailableBrewMeasurementConfirmationContext());
            var corCmd = BrewMeasurementWriteCorrectionTests.PrepareCorrect(
                "sem-vol-sg",
                sessionId,
                5,
                volM.Id,
                volR1.Id
            );
            var cor = await repo.CorrectAsync(ownerId, corCmd);
            Assert.True(cor.IsSuccess);
            var opId = cor.Value!.OperationId!.Value;
            var mainAudit = uow.Audits.Single(a =>
                a.OperationId == opId && a.EntityKind == "BrewMeasurement"
            );
            var badJson = uow.GetRawAuditJson(mainAudit.Id)!
                .Replace(
                    "\"correctedUnit\":\"ml\"",
                    "\"correctedUnit\":\"SG\"",
                    StringComparison.Ordinal
                );
            uow.SetRawAuditJson(mainAudit.Id, badJson);
            uow
                .Corrections.Single(c => c.Id == cor.Value.Corrections[0].CorrectionId)
                .CorrectedUnit = "SG";
            uow.ResetCounters();
            AssertInvalidDataNoWrites(await repo.CorrectAsync(ownerId, corCmd), uow);
        }

        // 2. Clear OG with dependent FG identically tampered to Calculated in JSON and row -> InvalidData
        {
            var uow = new SelectionAuditTestUnitOfWork();
            SeedSession(uow, version: 5);
            var (ogM, ogR1) = SeedRefractometer(uow, 13.0m, "PostBoil", "BeforeAlcohol");
            var (fgM, fgR1) = SeedRefractometer(uow, 6.24m, "Fermentation", "AlcoholPresent");
            var conf = new TestBrewMeasurementConfirmationContext();
            var repo = CreateRepo(uow, conf);
            await repo.ChangeSelectionAsync(
                ownerId,
                BrewMeasurementWriteSelectionTests.PrepareSelection(
                    "s-fg",
                    sessionId,
                    5,
                    "FG",
                    "Set",
                    fgM.Id,
                    fgR1.Id
                )
            );
            await repo.ChangeSelectionAsync(
                ownerId,
                BrewMeasurementWriteSelectionTests.PrepareSelection(
                    "s-og",
                    sessionId,
                    6,
                    "OG",
                    "Set",
                    ogM.Id,
                    ogR1.Id
                )
            );
            var prev = await repo.ChangeSelectionAsync(
                ownerId,
                BrewMeasurementWriteSelectionTests.PrepareSelection(
                    "c-og",
                    sessionId,
                    7,
                    "OG",
                    "Clear",
                    ogM.Id,
                    ogR1.Id
                )
            );
            conf.Current = new BrewMeasurementConfirmation(
                ownerId,
                "BrewMeasurementSelectionChange",
                "c-og",
                sessionId,
                ogM.Id,
                prev.Value!.Preview!.PreviewHash,
                prev.Value.Preview.IssuedAtUtc,
                prev.Value.Preview.ExpiresAtUtc,
                baseNow,
                null,
                Enumerable.Repeat((byte)0x51, 32).ToArray()
            );
            var clearCmd = BrewMeasurementWriteSelectionTests.PrepareSelection(
                "c-og",
                sessionId,
                7,
                "OG",
                "Clear",
                ogM.Id,
                ogR1.Id,
                prev.Value.Preview.PreviewHash
            );
            var cleared = await repo.ChangeSelectionAsync(ownerId, clearCmd);
            Assert.True(cleared.IsSuccess);
            var opId = cleared.Value!.OperationId!.Value;
            var mainAudit = uow.Audits.Single(a =>
                a.OperationId == opId && a.EntityKind == "BrewMeasurement"
            );
            var node = JsonNode.Parse(uow.GetRawAuditJson(mainAudit.Id)!)!.AsObject();
            var cObj = node["corrections"]![0]!.AsObject();
            cObj["state"] = "Calculated";
            cObj["correctedValue"] = "1.012";
            cObj["correctedUnit"] = "SG";
            cObj["unavailableReason"] = null;
            uow.SetRawAuditJson(mainAudit.Id, node.ToJsonString());
            var row = uow.Corrections.Single(c =>
                c.Id == cleared.Value.Corrections[0].CorrectionId
            );
            row.State = "Calculated";
            row.CorrectedValue = 1.012m;
            row.CorrectedUnit = "SG";
            row.UnavailableReason = null;
            conf.Current = null;
            uow.ResetCounters();
            AssertInvalidDataNoWrites(await repo.ChangeSelectionAsync(ownerId, clearCmd), uow);
        }
    }

    [Fact]
    public async Task Replay_enforces_confirmation_evidence_without_legacy_empty_exception_for_both_sources()
    {
        var uow = new SelectionAuditTestUnitOfWork();
        SeedSession(uow, version: 5);
        var (ogM, ogR1) = SeedRefractometer(uow, 13.0m, "PostBoil", "BeforeAlcohol");
        var msgId = Guid.NewGuid();
        uow.Messages.Add(
            new ConversationMessageRow
            {
                Id = msgId,
                UserId = ownerId,
                ConversationId = Guid.NewGuid(),
                Role = "User",
                Kind = "Text",
                Text = "ok",
                BrewSessionId = sessionId,
                CreatedAt = baseNow,
            }
        );
        var conf = new TestBrewMeasurementConfirmationContext();
        var repo = CreateRepo(uow, conf);

        await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "ev-set",
                sessionId,
                5,
                "OG",
                "Set",
                ogM.Id,
                ogR1.Id
            )
        );
        var prev = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "ev-clr",
                sessionId,
                6,
                "OG",
                "Clear",
                ogM.Id,
                ogR1.Id
            )
        );
        conf.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementSelectionChange",
            "ev-clr",
            sessionId,
            ogM.Id,
            prev.Value!.Preview!.PreviewHash,
            prev.Value.Preview.IssuedAtUtc,
            prev.Value.Preview.ExpiresAtUtc,
            baseNow,
            msgId,
            null
        );
        var clrCmd = BrewMeasurementWriteSelectionTests.PrepareSelection(
            "ev-clr",
            sessionId,
            6,
            "OG",
            "Clear",
            ogM.Id,
            ogR1.Id,
            prev.Value.Preview.PreviewHash
        );
        var clr = await repo.ChangeSelectionAsync(ownerId, clrCmd);
        Assert.True(clr.IsSuccess);
        conf.Current = null;
        uow.ResetCounters();

        // Baseline replay succeeds with SourceMessageId evidence
        var okMsg = await repo.ChangeSelectionAsync(ownerId, clrCmd);
        Assert.True(okMsg.IsSuccess && okMsg.Value!.WasReplayed);

        var op = uow.Operations.Single(o => o.Id == clr.Value!.OperationId);
        // ALL 4 empty MUST fail (NO legacy 8A Revise exception for ChangeSelection!)
        op.ConfirmedPreviewHash = null;
        op.ConfirmedAt = null;
        op.ConfirmationSourceMessageId = null;
        op.ConfirmationCallbackDigest = null;
        uow.ResetCounters();
        AssertInvalidDataNoWrites(await repo.ChangeSelectionAsync(ownerId, clrCmd), uow);

        // Partial / invalid evidence must fail
        op.ConfirmedPreviewHash = prev.Value.Preview.PreviewHash;
        op.ConfirmedAt = baseNow;
        op.ConfirmationSourceMessageId = Guid.Empty;
        uow.ResetCounters();
        AssertInvalidDataNoWrites(await repo.ChangeSelectionAsync(ownerId, clrCmd), uow);

        op.ConfirmationSourceMessageId = null;
        op.ConfirmationCallbackDigest = Enumerable.Repeat((byte)0x11, 31).ToArray();
        uow.ResetCounters();
        AssertInvalidDataNoWrites(await repo.ChangeSelectionAsync(ownerId, clrCmd), uow);

        // Valid 32-byte CallbackDigest passes
        op.ConfirmationCallbackDigest = Enumerable.Repeat((byte)0x11, 32).ToArray();
        var okDigest = await repo.ChangeSelectionAsync(ownerId, clrCmd);
        Assert.True(okDigest.IsSuccess && okDigest.Value!.WasReplayed);

        // Both sources present -> InvalidData
        op.ConfirmationSourceMessageId = msgId;
        uow.ResetCounters();
        AssertInvalidDataNoWrites(await repo.ChangeSelectionAsync(ownerId, clrCmd), uow);

        // Unconfirmed Set with confirmation column populated -> InvalidData
        var setOp = uow.Operations.Single(o => o.IdempotencyKey == "ev-set");
        setOp.ConfirmedAt = baseNow;
        uow.ResetCounters();
        AssertInvalidDataNoWrites(
            await repo.ChangeSelectionAsync(
                ownerId,
                BrewMeasurementWriteSelectionTests.PrepareSelection(
                    "ev-set",
                    sessionId,
                    5,
                    "OG",
                    "Set",
                    ogM.Id,
                    ogR1.Id
                )
            ),
            uow
        );
    }

    [Fact]
    public async Task Replay_rejects_lossy_decimals_group_separators_subtick_or_zoneless_timestamps_and_accepts_equivalent_valid_formats()
    {
        // A. Volume ChangeSelection & Correct: rawValue, correctedValue, createdAt
        var uow = new SelectionAuditTestUnitOfWork();
        SeedSession(uow, version: 5);
        var (volM, volR1) = SeedVolume(uow, 21.45m, "L", "PostBoil");
        var repo = CreateRepo(uow, new UnavailableBrewMeasurementConfirmationContext());

        var selCmd = BrewMeasurementWriteSelectionTests.PrepareSelection(
            "lossy-sel-vol",
            sessionId,
            5,
            "PostBoilVolume",
            "Set",
            volM.Id,
            volR1.Id
        );
        var sel = await repo.ChangeSelectionAsync(ownerId, selCmd);
        Assert.True(sel.IsSuccess);
        var selMain = uow.Audits.Single(a =>
            a.OperationId == sel.Value!.OperationId && a.EntityKind == "BrewMeasurement"
        );
        var selOrigJson = uow.GetRawAuditJson(selMain.Id)!;

        var corCmd = BrewMeasurementWriteCorrectionTests.PrepareCorrect(
            "lossy-cor-vol",
            sessionId,
            6,
            volM.Id,
            volR1.Id
        );
        var cor = await repo.CorrectAsync(ownerId, corCmd);
        Assert.True(cor.IsSuccess);
        var corMain = uow.Audits.Single(a =>
            a.OperationId == cor.Value!.OperationId && a.EntityKind == "BrewMeasurement"
        );
        var corOrigJson = uow.GetRawAuditJson(corMain.Id)!;
        uow.ResetCounters();

        var badSelMutations = new (string Name, Action<JsonObject> Mutate)[]
        {
            (
                "rawValue_lossy_round",
                n => n["currentSelection"]!["rawValue"] = "21.450000000000000000000000000001"
            ),
            ("rawValue_group_sep", n => n["currentSelection"]!["rawValue"] = "2,1.45"),
            (
                "correctedValue_lossy_round",
                n => n["corrections"]![0]!["correctedValue"] = "21450.00000000000000000000000001"
            ),
            ("createdAt_no_zone", n => n["corrections"]![0]!["createdAt"] = "2026-12-14T12:00:00"),
            (
                "createdAt_subtick",
                n => n["corrections"]![0]!["createdAt"] = "2026-12-14T12:00:00.00000001Z"
            ),
        };
        foreach (var (name, mutate) in badSelMutations)
        {
            var node = JsonNode.Parse(selOrigJson)!.AsObject();
            mutate(node);
            uow.SetRawAuditJson(selMain.Id, node.ToJsonString());
            var res = await repo.ChangeSelectionAsync(ownerId, selCmd);
            Assert.False(res.IsSuccess, $"Expected InvalidData for ChangeSelection {name}");
            Assert.Equal(CommandFailureKind.InvalidData, res.Error?.Kind);
            Assert.Equal("IdempotencyKey", res.Error?.Field);
            Assert.Equal(0, uow.SaveCalls);
            Assert.Equal(0, uow.CommitCalls);
        }

        // Equivalent valid scale and explicit +03:00 offset MUST still pass!
        var equivNode = JsonNode.Parse(selOrigJson)!.AsObject();
        equivNode["currentSelection"]!["rawValue"] = "21.4500";
        equivNode["corrections"]![0]!["correctedValue"] = "21450";
        equivNode["corrections"]![0]!["createdAt"] = "2026-12-14T15:00:00.0000000+03:00";
        uow.SetRawAuditJson(selMain.Id, equivNode.ToJsonString());
        var okEquivSel = await repo.ChangeSelectionAsync(ownerId, selCmd);
        Assert.True(okEquivSel.IsSuccess, $"Equivalent valid format failed: {okEquivSel.Error}");
        Assert.True(okEquivSel.Value!.WasReplayed);
        uow.SetRawAuditJson(selMain.Id, selOrigJson);

        // Correct: lossy correctedValue, group sep, subtick, no-zone
        foreach (
            var (name, mutate) in badSelMutations.Where(m =>
                !m.Name.StartsWith("rawValue", StringComparison.Ordinal)
            )
        )
        {
            var node = JsonNode.Parse(corOrigJson)!.AsObject();
            mutate(node);
            uow.SetRawAuditJson(corMain.Id, node.ToJsonString());
            var res = await repo.CorrectAsync(ownerId, corCmd);
            Assert.False(res.IsSuccess, $"Expected InvalidData for Correct {name}");
            Assert.Equal(CommandFailureKind.InvalidData, res.Error?.Kind);
            Assert.Equal("IdempotencyKey", res.Error?.Field);
        }

        // B. Nullable originalExtractBrix lossy rounding / group separator on dependent FG
        var (ogM, ogR1) = SeedRefractometer(uow, 13.0m, "PostBoil", "BeforeAlcohol");
        var (fgM, fgR1) = SeedRefractometer(uow, 6.24m, "Fermentation", "AlcoholPresent");
        await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "lossy-og",
                sessionId,
                7,
                "OG",
                "Set",
                ogM.Id,
                ogR1.Id
            )
        );
        var corFgCmd = BrewMeasurementWriteCorrectionTests.PrepareCorrect(
            "lossy-cor-fg",
            sessionId,
            8,
            fgM.Id,
            fgR1.Id
        );
        var corFg = await repo.CorrectAsync(ownerId, corFgCmd);
        Assert.True(corFg.IsSuccess);
        var fgMain = uow.Audits.Single(a =>
            a.OperationId == corFg.Value!.OperationId && a.EntityKind == "BrewMeasurement"
        );
        var fgOrigJson = uow.GetRawAuditJson(fgMain.Id)!;
        var origBrix = corFg.Value!.Corrections[0].OriginalExtractBrix!.Value;
        var origBrixStr = origBrix.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var lossyBrix = origBrixStr.Contains('.', StringComparison.Ordinal)
            ? origBrixStr + "00000000000000000000000001"
            : origBrixStr + ".00000000000000000000000001";
        var fgBadBrixJson = fgOrigJson.Replace(
            $"\"originalExtractBrix\":\"{origBrixStr}\"",
            $"\"originalExtractBrix\":\"{lossyBrix}\"",
            StringComparison.Ordinal
        );
        Assert.NotEqual(fgOrigJson, fgBadBrixJson);
        uow.SetRawAuditJson(fgMain.Id, fgBadBrixJson);
        uow.ResetCounters();
        var badBrixRes = await repo.CorrectAsync(ownerId, corFgCmd);
        Assert.False(badBrixRes.IsSuccess, "Expected InvalidData for lossy originalExtractBrix");
        Assert.Equal(CommandFailureKind.InvalidData, badBrixRes.Error?.Kind);
        Assert.Equal("IdempotencyKey", badBrixRes.Error?.Field);
        Assert.Equal(0, uow.SaveCalls);
        Assert.Equal(0, uow.CommitCalls);
        Assert.Equal(0, uow.AddCalls);
        Assert.Equal(0, uow.RemoveCalls);
        Assert.Equal(1, uow.RollbackCleanCalls);

        // B2. Text that decimal.TryParse(NumberStyles.Number, InvariantCulture) rounds to exact same 12.5m
        var roundingSameBrix = "12.5000000000000000000000000001";
        Assert.True(
            decimal.TryParse(
                roundingSameBrix,
                System.Globalization.NumberStyles.Number,
                System.Globalization.CultureInfo.InvariantCulture,
                out var parsedSameBrix
            )
                && parsedSameBrix == origBrix
        );
        var fgRoundingSameJson = fgOrigJson.Replace(
            $"\"originalExtractBrix\":\"{origBrixStr}\"",
            $"\"originalExtractBrix\":\"{roundingSameBrix}\"",
            StringComparison.Ordinal
        );
        Assert.NotEqual(fgOrigJson, fgRoundingSameJson);
        uow.SetRawAuditJson(fgMain.Id, fgRoundingSameJson);
        uow.ResetCounters();
        var roundingSameRes = await repo.CorrectAsync(ownerId, corFgCmd);
        Assert.False(
            roundingSameRes.IsSuccess,
            "Expected InvalidData for rounding-to-same originalExtractBrix"
        );
        Assert.Equal(CommandFailureKind.InvalidData, roundingSameRes.Error?.Kind);
        Assert.Equal("IdempotencyKey", roundingSameRes.Error?.Field);
        Assert.Equal(0, uow.AddCalls);
        Assert.Equal(0, uow.RemoveCalls);
        Assert.Equal(0, uow.SaveCalls);
        Assert.Equal(0, uow.CommitCalls);
        Assert.Equal(1, uow.RollbackCleanCalls);

        // B3. Group separator text accepted by decimal.TryParse(NumberStyles.Number, InvariantCulture)
        var groupSepBrix = "0,012.5";
        Assert.True(
            decimal.TryParse(
                groupSepBrix,
                System.Globalization.NumberStyles.Number,
                System.Globalization.CultureInfo.InvariantCulture,
                out var parsedGroupBrix
            )
                && parsedGroupBrix == origBrix
        );
        var fgGroupSepJson = fgOrigJson.Replace(
            $"\"originalExtractBrix\":\"{origBrixStr}\"",
            $"\"originalExtractBrix\":\"{groupSepBrix}\"",
            StringComparison.Ordinal
        );
        Assert.NotEqual(fgOrigJson, fgGroupSepJson);
        uow.SetRawAuditJson(fgMain.Id, fgGroupSepJson);
        uow.ResetCounters();
        var groupSepRes = await repo.CorrectAsync(ownerId, corFgCmd);
        Assert.False(
            groupSepRes.IsSuccess,
            "Expected InvalidData for group-separator originalExtractBrix"
        );
        Assert.Equal(CommandFailureKind.InvalidData, groupSepRes.Error?.Kind);
        Assert.Equal("IdempotencyKey", groupSepRes.Error?.Field);
        Assert.Equal(0, uow.AddCalls);
        Assert.Equal(0, uow.RemoveCalls);
        Assert.Equal(0, uow.SaveCalls);
        Assert.Equal(0, uow.CommitCalls);
        Assert.Equal(1, uow.RollbackCleanCalls);

        // C. Restore original FG JSON -> succeeds
        uow.SetRawAuditJson(fgMain.Id, fgOrigJson);
        var restoredFg = await repo.CorrectAsync(ownerId, corFgCmd);
        Assert.True(restoredFg.IsSuccess && restoredFg.Value!.WasReplayed);
    }

    [Fact]
    public async Task Replay_closes_remaining_section3_gaps_and_proves_no_N_plus_1_and_clean_EfUnitOfWork_replay()
    {
        // 1. Confirmed OG replacement + dependent FG:
        //    - NO N+1 query counts on replay of 2 corrections
        //    - corrupted previousSelection rejected
        //    - replays cleanly after expiry & later changes (preserving exact IDs, version, time, order)
        //    - missing correctionId, unknown schemaVersion, missing revision, wrong owner/session rows, snapshot & correction field mutations
        var uow = new SelectionAuditTestUnitOfWork();
        SeedSession(uow, version: 5);
        var (og1M, og1R1) = SeedRefractometer(uow, 13.0m, "PostBoil", "BeforeAlcohol");
        var (og2M, og2R1) = SeedRefractometer(uow, 13.5m, "PostBoil", "BeforeAlcohol");
        var (fgM, fgR1) = SeedRefractometer(uow, 6.24m, "Fermentation", "AlcoholPresent");
        var conf = new TestBrewMeasurementConfirmationContext();
        var repo = CreateRepo(uow, conf);

        await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "gap-fg",
                sessionId,
                5,
                "FG",
                "Set",
                fgM.Id,
                fgR1.Id
            )
        );
        await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "gap-og1",
                sessionId,
                6,
                "OG",
                "Set",
                og1M.Id,
                og1R1.Id
            )
        );
        var repPrev = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "gap-og2",
                sessionId,
                7,
                "OG",
                "Set",
                og2M.Id,
                og2R1.Id
            )
        );
        conf.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementSelectionChange",
            "gap-og2",
            sessionId,
            og2M.Id,
            repPrev.Value!.Preview!.PreviewHash,
            repPrev.Value.Preview.IssuedAtUtc,
            repPrev.Value.Preview.ExpiresAtUtc,
            baseNow,
            null,
            Enumerable.Repeat((byte)0x61, 32).ToArray()
        );
        var repCmd = BrewMeasurementWriteSelectionTests.PrepareSelection(
            "gap-og2",
            sessionId,
            7,
            "OG",
            "Set",
            og2M.Id,
            og2R1.Id,
            repPrev.Value.Preview.PreviewHash
        );
        var rep = await repo.ChangeSelectionAsync(ownerId, repCmd);
        Assert.True(rep.IsSuccess);
        Assert.Equal(2, rep.Value!.Corrections.Count);
        var repOpId = rep.Value.OperationId!.Value;
        var repMain = uow.Audits.Single(a =>
            a.OperationId == repOpId && a.EntityKind == "BrewMeasurement"
        );
        var repOrigJson = uow.GetRawAuditJson(repMain.Id)!;
        conf.Current = null;

        // Wipe live state & expire clock -> replay MUST succeed with O(1) bounded queries (no N+1)
        uow.Sessions.Clear();
        uow.Selections.Clear();
        og2M.CurrentRevisionId = Guid.NewGuid();
        var expiredRepo = CreateRepo(
            uow,
            new UnavailableBrewMeasurementConfirmationContext(),
            baseNow.AddDays(30)
        );
        uow.ResetCounters();
        var okRep = await expiredRepo.ChangeSelectionAsync(ownerId, repCmd);
        Assert.True(okRep.IsSuccess && okRep.Value!.WasReplayed);
        Assert.Equal(rep.Value.OperationId, okRep.Value.OperationId);
        Assert.Equal(rep.Value.CommittedAt, okRep.Value.CommittedAt);
        Assert.Equal(8L, okRep.Value.SessionConcurrencyVersion);
        Assert.Equal(
            rep.Value.Corrections.Select(c => c.CorrectionId),
            okRep.Value.Corrections.Select(c => c.CorrectionId)
        );
        Assert.Equal(2, uow.OperationTableQueries); // initial lookup + confirmation evidence
        Assert.Equal(1, uow.AuditTableQueries);
        Assert.Equal(1, uow.RevisionTableQueries);
        Assert.Equal(1, uow.CorrectionTableQueries);
        Assert.Equal(0, uow.SessionTableQueries);
        Assert.Equal(0, uow.SelectionTableQueries);
        Assert.Equal(0, uow.SettingsTableQueries);
        Assert.Equal(0, uow.DeviceTableQueries);
        Assert.Equal(0, uow.SaveCalls);
        Assert.Equal(0, uow.CommitCalls);

        // Missing correctionId in JSON
        var missingIdNode = JsonNode.Parse(repOrigJson)!.AsObject();
        missingIdNode["corrections"]![0]!.AsObject().Remove("correctionId");
        uow.SetRawAuditJson(repMain.Id, missingIdNode.ToJsonString());
        uow.ResetCounters();
        AssertInvalidDataNoWrites(await expiredRepo.ChangeSelectionAsync(ownerId, repCmd), uow);

        // Unknown schemaVersion (3)
        var badVerNode = JsonNode.Parse(repOrigJson)!.AsObject();
        badVerNode["schemaVersion"] = 3;
        uow.SetRawAuditJson(repMain.Id, badVerNode.ToJsonString());
        uow.ResetCounters();
        AssertInvalidDataNoWrites(await expiredRepo.ChangeSelectionAsync(ownerId, repCmd), uow);

        // Corrupted previousSelection (wrong revisionNumber / method / rawUnit)
        foreach (
            var (prop, val) in new[]
            {
                ("revisionNumber", (JsonNode)2),
                ("method", (JsonNode)"Hydrometer"),
                ("rawUnit", (JsonNode)"SG"),
            }
        )
        {
            var badPrev = JsonNode.Parse(repOrigJson)!.AsObject();
            badPrev["previousSelection"]![prop] = val;
            uow.SetRawAuditJson(repMain.Id, badPrev.ToJsonString());
            uow.ResetCounters();
            AssertInvalidDataNoWrites(await expiredRepo.ChangeSelectionAsync(ownerId, repCmd), uow);
        }
        uow.SetRawAuditJson(repMain.Id, repOrigJson);

        // Missing revision row
        uow.Revisions.Remove(og1R1);
        uow.ResetCounters();
        AssertInvalidDataNoWrites(await expiredRepo.ChangeSelectionAsync(ownerId, repCmd), uow);
        uow.Revisions.Add(og1R1);

        // Wrong owner / wrong session on historical revision and correction rows (same ID)
        og2R1.UserId = otherOwnerId;
        uow.ResetCounters();
        AssertInvalidDataNoWrites(await expiredRepo.ChangeSelectionAsync(ownerId, repCmd), uow);
        og2R1.UserId = ownerId;
        og2R1.BrewSessionId = otherSessionId;
        uow.ResetCounters();
        AssertInvalidDataNoWrites(await expiredRepo.ChangeSelectionAsync(ownerId, repCmd), uow);
        og2R1.BrewSessionId = sessionId;

        var fgCorrRow = uow.Corrections.Single(c => c.Id == rep.Value.Corrections[1].CorrectionId);
        fgCorrRow.UserId = otherOwnerId;
        uow.ResetCounters();
        AssertInvalidDataNoWrites(await expiredRepo.ChangeSelectionAsync(ownerId, repCmd), uow);
        fgCorrRow.UserId = ownerId;
        fgCorrRow.BrewSessionId = otherSessionId;
        uow.ResetCounters();
        AssertInvalidDataNoWrites(await expiredRepo.ChangeSelectionAsync(ownerId, repCmd), uow);
        fgCorrRow.BrewSessionId = sessionId;

        // Mutated FormulaVersion, CreatedAt, and nullable fields on correction row
        var origFormulaVer = fgCorrRow.FormulaVersion;
        fgCorrRow.FormulaVersion = "9.9.9";
        uow.ResetCounters();
        AssertInvalidDataNoWrites(await expiredRepo.ChangeSelectionAsync(ownerId, repCmd), uow);
        fgCorrRow.FormulaVersion = origFormulaVer;

        fgCorrRow.CreatedAt = fgCorrRow.CreatedAt.AddSeconds(1);
        uow.ResetCounters();
        AssertInvalidDataNoWrites(await expiredRepo.ChangeSelectionAsync(ownerId, repCmd), uow);
        fgCorrRow.CreatedAt = rep.Value.CommittedAt!.Value;

        var origOgBrix = fgCorrRow.OriginalExtractBrix;
        fgCorrRow.OriginalExtractBrix = origOgBrix + 0.1m;
        uow.ResetCounters();
        AssertInvalidDataNoWrites(await expiredRepo.ChangeSelectionAsync(ownerId, repCmd), uow);
        fgCorrRow.OriginalExtractBrix = origOgBrix;

        var origOgRevId = fgCorrRow.OriginalExtractRevisionId;
        fgCorrRow.OriginalExtractRevisionId = null;
        uow.ResetCounters();
        AssertInvalidDataNoWrites(await expiredRepo.ChangeSelectionAsync(ownerId, repCmd), uow);
        fgCorrRow.OriginalExtractRevisionId = origOgRevId;

        // 2. Clear OG with dependent FG: valid Unavailable replay AND reject tampered dependent revision type (Hydrometer) matching JSON+row
        SeedSession(uow, version: 8);
        uow.Selections.Add(
            new BrewMeasurementSelectionRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                Role = "OG",
                MeasurementId = og2M.Id,
                OperationId = repOpId,
                CreatedAt = baseNow,
                UpdatedAt = baseNow,
                ConcurrencyVersion = 1L,
            }
        );
        uow.Selections.Add(
            new BrewMeasurementSelectionRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                Role = "FG",
                MeasurementId = fgM.Id,
                OperationId = repOpId,
                CreatedAt = baseNow,
                UpdatedAt = baseNow,
                ConcurrencyVersion = 1L,
            }
        );
        og2M.CurrentRevisionId = og2R1.Id;
        var clrPrev = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "gap-clr-og",
                sessionId,
                8,
                "OG",
                "Clear",
                og2M.Id,
                og2R1.Id
            )
        );
        conf.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementSelectionChange",
            "gap-clr-og",
            sessionId,
            og2M.Id,
            clrPrev.Value!.Preview!.PreviewHash,
            clrPrev.Value.Preview.IssuedAtUtc,
            clrPrev.Value.Preview.ExpiresAtUtc,
            baseNow,
            null,
            Enumerable.Repeat((byte)0x62, 32).ToArray()
        );
        var clrCmd = BrewMeasurementWriteSelectionTests.PrepareSelection(
            "gap-clr-og",
            sessionId,
            8,
            "OG",
            "Clear",
            og2M.Id,
            og2R1.Id,
            clrPrev.Value.Preview.PreviewHash
        );
        var clrOk = await repo.ChangeSelectionAsync(ownerId, clrCmd);
        Assert.True(clrOk.IsSuccess);
        conf.Current = null;
        var clrReplay = await expiredRepo.ChangeSelectionAsync(ownerId, clrCmd);
        Assert.True(clrReplay.IsSuccess && clrReplay.Value!.WasReplayed);
        Assert.Equal("Unavailable", clrReplay.Value.Corrections[0].State);
        // Tamper dependent FG revision method to Hydrometer (even with matching Unavailable JSON & row) -> InvalidData
        fgR1.Method = "Hydrometer";
        uow.ResetCounters();
        AssertInvalidDataNoWrites(await expiredRepo.ChangeSelectionAsync(ownerId, clrCmd), uow);
        fgR1.Method = "Refractometer";

        // 3. Correct with non-empty confirmation column -> InvalidData
        var corCmd = BrewMeasurementWriteCorrectionTests.PrepareCorrect(
            "gap-cor-conf",
            sessionId,
            9,
            og2M.Id,
            og2R1.Id
        );
        var cor = await repo.CorrectAsync(ownerId, corCmd);
        Assert.True(cor.IsSuccess);
        var corOp = uow.Operations.Single(o => o.Id == cor.Value!.OperationId);
        corOp.ConfirmedPreviewHash = new string('b', 64);
        uow.ResetCounters();
        AssertInvalidDataNoWrites(await repo.CorrectAsync(ownerId, corCmd), uow);
        corOp.ConfirmedPreviewHash = null;

        // 4. Successful AND rejected replay through real EfUnitOfWork + TransactionalEfSession: 0 flush, 0 commit, 1 clean rollback
        var efSession = CreateTransactionalEfSession(version: 5);
        var efUow = new EfUnitOfWork(efSession, new FixedTimeProvider(baseNow));
        var efRepo = CreateRepo(efUow, new UnavailableBrewMeasurementConfirmationContext());
        var efVolM = efSession.CommittedMeasurements.Single();
        var efVolR = efSession.CommittedRevisions.Single();
        var efCmd = BrewMeasurementWriteSelectionTests.PrepareSelection(
            "ef-rep-1",
            sessionId,
            5,
            "PostBoilVolume",
            "Set",
            efVolM.Id,
            efVolR.Id
        );
        var firstEf = await efRepo.ChangeSelectionAsync(ownerId, efCmd);
        Assert.True(firstEf.IsSuccess);
        Assert.Equal(1, efSession.CommitCount);
        efSession.ResetCounters();

        var efOkReplay = await efRepo.ChangeSelectionAsync(ownerId, efCmd);
        Assert.True(efOkReplay.IsSuccess && efOkReplay.Value!.WasReplayed);
        Assert.Equal(0, efSession.FlushCount);
        Assert.Equal(0, efSession.CommitCount);
        Assert.Equal(1, efSession.RollbackCount);

        // Corrupt committed audit row and verify rejected replay does 0 flush, 0 commit, 1 clean rollback
        var efMainAudit = efSession.CommittedAudits.Single(a => a.EntityKind == "BrewMeasurement");
        efMainAudit.Details = JsonDocument.Parse("{\"schemaVersion\":999}");
        efSession.ResetCounters();
        var efBadReplay = await efRepo.ChangeSelectionAsync(ownerId, efCmd);
        Assert.False(efBadReplay.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, efBadReplay.Error?.Kind);
        Assert.Equal("IdempotencyKey", efBadReplay.Error?.Field);
        Assert.Equal(0, efSession.FlushCount);
        Assert.Equal(0, efSession.CommitCount);
        Assert.Equal(1, efSession.RollbackCount);
    }

    [Fact]
    public async Task ChangeSelectionAsync_replay_enforces_confirmation_age_window_and_single_batch_executions()
    {
        var (uow, _, repCmd, repOk, _, _, _, _) = await SeedConfirmedSetOgWithDependentFgAsync();
        var repOp = uow.Operations.Single(o => o.Id == repOk.OperationId);
        var committedAt = repOp.CommittedAt!.Value;
        var monthLaterRepo = CreateRepo(
            uow,
            new UnavailableBrewMeasurementConfirmationContext(),
            committedAt.AddDays(35)
        );

        var evidenceModes = new (Guid? SourceMsg, byte[]? Digest)[]
        {
            (Guid.NewGuid(), null),
            (null, Enumerable.Repeat((byte)0x7C, 32).ToArray()),
        };

        foreach (var (sourceMsg, digest) in evidenceModes)
        {
            repOp.ConfirmationSourceMessageId = sourceMsg;
            repOp.ConfirmationCallbackDigest = digest;

            // 0 age -> valid even 35 days later, proves 1 batched revision + 1 batched correction execution and 0 forbidden GetTable
            repOp.ConfirmedAt = committedAt;
            uow.ResetCounters();
            var okZero = await monthLaterRepo.ChangeSelectionAsync(ownerId, repCmd);
            Assert.True(okZero.IsSuccess && okZero.Value!.WasReplayed);
            Assert.Equal(2, okZero.Value.Corrections.Count);
            Assert.Equal(1, uow.RevisionEnumerations);
            Assert.Equal(1, uow.CorrectionEnumerations);
            Assert.Equal(0, uow.SessionTableQueries);
            Assert.Equal(0, uow.SelectionTableQueries);
            Assert.Equal(0, uow.SettingsTableQueries);
            Assert.Equal(0, uow.DeviceTableQueries);
            Assert.Equal(0, uow.AddCalls);
            Assert.Equal(0, uow.RemoveCalls);
            Assert.Equal(0, uow.SaveCalls);
            Assert.Equal(0, uow.CommitCalls);
            Assert.Equal(1, uow.RollbackCleanCalls);

            // 29:59.999999 -> valid even 35 days later
            repOp.ConfirmedAt = committedAt - TimeSpan.FromMinutes(30) + TimeSpan.FromTicks(10);
            uow.ResetCounters();
            var okMax = await monthLaterRepo.ChangeSelectionAsync(ownerId, repCmd);
            Assert.True(okMax.IsSuccess && okMax.Value!.WasReplayed);
            Assert.Equal(1, uow.RollbackCleanCalls);

            // Exact 30:00.000000 -> InvalidData("IdempotencyKey"), 0 writes, 1 clean rollback
            repOp.ConfirmedAt = committedAt - TimeSpan.FromMinutes(30);
            uow.ResetCounters();
            AssertInvalidDataNoWrites(
                await monthLaterRepo.ChangeSelectionAsync(ownerId, repCmd),
                uow
            );

            // > 30 min -> InvalidData("IdempotencyKey")
            repOp.ConfirmedAt = committedAt - TimeSpan.FromMinutes(31);
            uow.ResetCounters();
            AssertInvalidDataNoWrites(
                await monthLaterRepo.ChangeSelectionAsync(ownerId, repCmd),
                uow
            );

            // Future -> InvalidData("IdempotencyKey")
            repOp.ConfirmedAt = committedAt + TimeSpan.FromTicks(10);
            uow.ResetCounters();
            AssertInvalidDataNoWrites(
                await monthLaterRepo.ChangeSelectionAsync(ownerId, repCmd),
                uow
            );
        }
    }

    [Fact]
    public async Task ChangeSelectionAsync_Set_OG_replay_enforces_dependent_FG_consistency_for_v2_and_v1_audits()
    {
        var (uow, _, repCmd, repOk, _, _, _, _) = await SeedConfirmedSetOgWithDependentFgAsync();
        var repOp = uow.Operations.Single(o => o.Id == repOk.OperationId);
        var committedAt = repOp.CommittedAt!.Value;
        var monthLaterRepo = CreateRepo(
            uow,
            new UnavailableBrewMeasurementConfirmationContext(),
            committedAt.AddDays(35)
        );

        var expectedOgCorrId = repOk.Corrections[0].CorrectionId;
        var expectedFgCorrId = repOk.Corrections[1].CorrectionId;
        var repMainAudit = uow.Audits.Single(a =>
            a.OperationId == repOk.OperationId && a.EntityKind == "BrewMeasurement"
        );
        var origV2Json = uow.GetRawAuditJson(repMainAudit.Id)!;
        var ogCorrRow = uow.Corrections.Single(c => c.Id == expectedOgCorrId);
        var fgCorrRow = uow.Corrections.Single(c => c.Id == expectedFgCorrId);

        async Task VerifyDependentOgInvariantsForAuditJsonAsync(string validJson, string label)
        {
            // Positive control: valid replay of the exact same 2 corrections and IDs BEFORE tampering
            uow.SetRawAuditJson(repMainAudit.Id, validJson);
            uow.ResetCounters();
            var baseline = await monthLaterRepo.ChangeSelectionAsync(ownerId, repCmd);
            Assert.True(
                baseline.IsSuccess && baseline.Value!.WasReplayed,
                $"Baseline valid replay failed for {label}: {baseline.Error}"
            );
            Assert.Equal(2, baseline.Value.Corrections.Count);
            Assert.Equal(expectedOgCorrId, baseline.Value.Corrections[0].CorrectionId);
            Assert.Equal(expectedFgCorrId, baseline.Value.Corrections[1].CorrectionId);
            Assert.Equal(0, uow.AddCalls);
            Assert.Equal(0, uow.RemoveCalls);
            Assert.Equal(0, uow.SaveCalls);
            Assert.Equal(0, uow.CommitCalls);
            Assert.Equal(1, uow.RollbackCleanCalls);

            // A. Dependent FG OriginalExtractBrix = 13.5m != OG CorrectedValue (12.5m Brix) (consistent JSON + DB row tampering)
            fgCorrRow.OriginalExtractBrix = 13.5m;
            var mismatchBrixJson = validJson.Replace(
                "\"originalExtractBrix\":\"12.5\"",
                "\"originalExtractBrix\":\"13.5\"",
                StringComparison.Ordinal
            );
            Assert.NotEqual(validJson, mismatchBrixJson);
            uow.SetRawAuditJson(repMainAudit.Id, mismatchBrixJson);
            uow.ResetCounters();
            AssertInvalidDataNoWrites(
                await monthLaterRepo.ChangeSelectionAsync(ownerId, repCmd),
                uow
            );
            fgCorrRow.OriginalExtractBrix = 12.5m;

            // B. Unavailable OG while dependent FG is Calculated (consistent JSON + DB row tampering)
            ogCorrRow.State = "Unavailable";
            ogCorrRow.CorrectedValue = null;
            ogCorrRow.CorrectedUnit = null;
            ogCorrRow.UnavailableReason = "MissingWortCorrectionFactor";
            var unavailOgJson = validJson.Replace(
                "\"state\":\"Calculated\",\"correctedValue\":\"12.5\",\"correctedUnit\":\"Brix\",\"originalExtractRevisionId\":null,\"originalExtractBrix\":null,\"unavailableReason\":null",
                "\"state\":\"Unavailable\",\"correctedValue\":null,\"correctedUnit\":null,\"originalExtractRevisionId\":null,\"originalExtractBrix\":null,\"unavailableReason\":\"MissingWortCorrectionFactor\"",
                StringComparison.Ordinal
            );
            Assert.NotEqual(validJson, unavailOgJson);
            uow.SetRawAuditJson(repMainAudit.Id, unavailOgJson);
            uow.ResetCounters();
            AssertInvalidDataNoWrites(
                await monthLaterRepo.ChangeSelectionAsync(ownerId, repCmd),
                uow
            );

            // Restore OG row & JSON
            ogCorrRow.State = "Calculated";
            ogCorrRow.CorrectedValue = 12.5m;
            ogCorrRow.CorrectedUnit = "Brix";
            ogCorrRow.UnavailableReason = null;
            uow.SetRawAuditJson(repMainAudit.Id, validJson);
        }

        // 1. Verify on v2 audit (with schemaVersion=2, createdCorrectionCount=2, and 2 link rows)
        await VerifyDependentOgInvariantsForAuditJsonAsync(origV2Json, "v2");

        // 2. Verify on v1 audit (schemaVersion=1, NO createdCorrectionCount, NO link rows)
        var savedLinks = uow
            .Audits.Where(a =>
                a.OperationId == repOk.OperationId
                && a.EntityKind == BrewMeasurementCorrectionAuditLinks.EntityKind
            )
            .ToList();
        foreach (var l in savedLinks)
        {
            uow.Audits.Remove(l);
        }

        var validV1Json = origV2Json
            .Replace("\"schemaVersion\":2,", "\"schemaVersion\":1,", StringComparison.Ordinal)
            .Replace("\"createdCorrectionCount\":2,", string.Empty, StringComparison.Ordinal);
        Assert.NotEqual(origV2Json, validV1Json);
        await VerifyDependentOgInvariantsForAuditJsonAsync(validV1Json, "v1");
    }

    [Fact]
    public async Task ChangeSelectionAsync_Set_OG_replay_enforces_dependent_FG_Brix_consistency_when_FG_is_Unavailable_for_v2_and_v1_audits()
    {
        var uow = new SelectionAuditTestUnitOfWork();
        SeedSession(uow, version: 5);
        var (og1M, og1R) = SeedRefractometer(uow, 12.0m, "PostBoil", "BeforeAlcohol");
        var (og2M, og2R) = SeedRefractometer(uow, 13.0m, "PostBoil", "BeforeAlcohol");
        var (fgM, fgR) = SeedRefractometer(uow, -1.0m, "Fermentation", "AlcoholPresent");
        var conf = new TestBrewMeasurementConfirmationContext();
        var repo = CreateRepo(uow, conf);

        var setOg1 = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "fg282-set-og1",
                sessionId,
                5,
                "OG",
                "Set",
                og1M.Id,
                og1R.Id
            )
        );
        Assert.True(setOg1.IsSuccess);

        var setFg = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "fg282-set-fg",
                sessionId,
                6,
                "FG",
                "Set",
                fgM.Id,
                fgR.Id
            )
        );
        Assert.True(setFg.IsSuccess);

        var prev = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "fg282-rep-og2",
                sessionId,
                7,
                "OG",
                "Set",
                og2M.Id,
                og2R.Id
            )
        );
        Assert.True(prev.IsSuccess && !prev.Value!.Committed);

        conf.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementSelectionChange",
            "fg282-rep-og2",
            sessionId,
            og2M.Id,
            prev.Value.Preview!.PreviewHash,
            prev.Value.Preview.IssuedAtUtc,
            prev.Value.Preview.ExpiresAtUtc,
            baseNow,
            null,
            Enumerable.Repeat((byte)0x7D, 32).ToArray()
        );
        var repCmd = BrewMeasurementWriteSelectionTests.PrepareSelection(
            "fg282-rep-og2",
            sessionId,
            7,
            "OG",
            "Set",
            og2M.Id,
            og2R.Id,
            prev.Value.Preview.PreviewHash
        );
        var repOk = await repo.ChangeSelectionAsync(ownerId, repCmd);
        Assert.True(repOk.IsSuccess && repOk.Value!.Committed);
        Assert.Equal(2, repOk.Value.Corrections.Count);
        Assert.Equal("Calculated", repOk.Value.Corrections[0].State);
        Assert.Equal(12.5m, repOk.Value.Corrections[0].CorrectedValue);
        Assert.Equal("Brix", repOk.Value.Corrections[0].CorrectedUnit);
        Assert.Equal("Unavailable", repOk.Value.Corrections[1].State);
        Assert.Equal(og2R.Id, repOk.Value.Corrections[1].OriginalExtractRevisionId);
        Assert.Equal(12.5m, repOk.Value.Corrections[1].OriginalExtractBrix);

        var repOp = uow.Operations.Single(o => o.Id == repOk.Value.OperationId);
        var committedAt = repOp.CommittedAt!.Value;
        var monthLaterRepo = CreateRepo(
            uow,
            new UnavailableBrewMeasurementConfirmationContext(),
            committedAt.AddDays(35)
        );

        var expectedOgCorrId = repOk.Value.Corrections[0].CorrectionId;
        var expectedFgCorrId = repOk.Value.Corrections[1].CorrectionId;
        var repMainAudit = uow.Audits.Single(a =>
            a.OperationId == repOk.Value.OperationId && a.EntityKind == "BrewMeasurement"
        );
        var origV2Json = uow.GetRawAuditJson(repMainAudit.Id)!;
        var ogCorrRow = uow.Corrections.Single(c => c.Id == expectedOgCorrId);
        var fgCorrRow = uow.Corrections.Single(c => c.Id == expectedFgCorrId);

        async Task VerifyUnavailableFgInvariantsForAuditJsonAsync(string validJson, string label)
        {
            // Positive control: late-failure Unavailable FG with matching OriginalExtractBrix replays cleanly
            uow.SetRawAuditJson(repMainAudit.Id, validJson);
            uow.ResetCounters();
            var baseline = await monthLaterRepo.ChangeSelectionAsync(ownerId, repCmd);
            Assert.True(
                baseline.IsSuccess && baseline.Value!.WasReplayed,
                $"Baseline valid Unavailable FG replay failed for {label}: {baseline.Error}"
            );
            Assert.Equal(2, baseline.Value.Corrections.Count);
            Assert.Equal(expectedOgCorrId, baseline.Value.Corrections[0].CorrectionId);
            Assert.Equal(expectedFgCorrId, baseline.Value.Corrections[1].CorrectionId);
            Assert.Equal("Unavailable", baseline.Value.Corrections[1].State);
            Assert.Equal(12.5m, baseline.Value.Corrections[1].OriginalExtractBrix);
            Assert.Equal(0, uow.AddCalls);
            Assert.Equal(0, uow.RemoveCalls);
            Assert.Equal(0, uow.SaveCalls);
            Assert.Equal(0, uow.CommitCalls);
            Assert.Equal(1, uow.RollbackCleanCalls);

            // A. Dependent Unavailable FG OriginalExtractBrix = 13.5m != OG CorrectedValue (12.5m Brix) (consistent JSON + DB row tampering)
            fgCorrRow.OriginalExtractBrix = 13.5m;
            var mismatchBrixJson = validJson.Replace(
                "\"originalExtractBrix\":\"12.5\"",
                "\"originalExtractBrix\":\"13.5\"",
                StringComparison.Ordinal
            );
            Assert.NotEqual(validJson, mismatchBrixJson);
            uow.SetRawAuditJson(repMainAudit.Id, mismatchBrixJson);
            uow.ResetCounters();
            AssertInvalidDataNoWrites(
                await monthLaterRepo.ChangeSelectionAsync(ownerId, repCmd),
                uow
            );
            fgCorrRow.OriginalExtractBrix = 12.5m;

            // B. Unavailable OG while dependent Unavailable FG still has saved OriginalExtractBrix (consistent JSON + DB row tampering)
            ogCorrRow.State = "Unavailable";
            ogCorrRow.CorrectedValue = null;
            ogCorrRow.CorrectedUnit = null;
            ogCorrRow.UnavailableReason = "MissingWortCorrectionFactor";
            var unavailOgJson = validJson.Replace(
                "\"state\":\"Calculated\",\"correctedValue\":\"12.5\",\"correctedUnit\":\"Brix\",\"originalExtractRevisionId\":null,\"originalExtractBrix\":null,\"unavailableReason\":null",
                "\"state\":\"Unavailable\",\"correctedValue\":null,\"correctedUnit\":null,\"originalExtractRevisionId\":null,\"originalExtractBrix\":null,\"unavailableReason\":\"MissingWortCorrectionFactor\"",
                StringComparison.Ordinal
            );
            Assert.NotEqual(validJson, unavailOgJson);
            uow.SetRawAuditJson(repMainAudit.Id, unavailOgJson);
            uow.ResetCounters();
            AssertInvalidDataNoWrites(
                await monthLaterRepo.ChangeSelectionAsync(ownerId, repCmd),
                uow
            );

            // Restore OG row & JSON
            ogCorrRow.State = "Calculated";
            ogCorrRow.CorrectedValue = 12.5m;
            ogCorrRow.CorrectedUnit = "Brix";
            ogCorrRow.UnavailableReason = null;
            uow.SetRawAuditJson(repMainAudit.Id, validJson);
        }

        // 1. Verify on v2 audit
        await VerifyUnavailableFgInvariantsForAuditJsonAsync(origV2Json, "v2");

        // 2. Verify on v1 audit (schemaVersion=1, no createdCorrectionCount, no link rows)
        var savedLinks = uow
            .Audits.Where(a =>
                a.OperationId == repOk.Value.OperationId
                && a.EntityKind == BrewMeasurementCorrectionAuditLinks.EntityKind
            )
            .ToList();
        foreach (var l in savedLinks)
        {
            uow.Audits.Remove(l);
        }

        var validV1Json = origV2Json
            .Replace("\"schemaVersion\":2,", "\"schemaVersion\":1,", StringComparison.Ordinal)
            .Replace("\"createdCorrectionCount\":2,", string.Empty, StringComparison.Ordinal);
        Assert.NotEqual(origV2Json, validV1Json);
        await VerifyUnavailableFgInvariantsForAuditJsonAsync(validV1Json, "v1");
    }

    [Fact]
    public async Task ChangeSelectionAsync_Set_OG_replay_preserves_valid_early_Unavailable_FG_and_hydrometer_SG_OG_for_v2_and_v1_audits()
    {
        // Helper to verify both v2 and v1 replay for a committed Set OG operation
        static async Task VerifyV2AndV1ReplayAsync(
            SelectionAuditTestUnitOfWork uow,
            PreparedChangeBrewMeasurementSelection cmd,
            BrewBotApp.Application.BrewMeasurements.Models.Results.BrewMeasurementSelectionResult committed,
            decimal? expectedFgBrix
        )
        {
            var op = uow.Operations.Single(o => o.Id == committed.OperationId);
            var replayRepo = CreateRepo(
                uow,
                new UnavailableBrewMeasurementConfirmationContext(),
                op.CommittedAt!.Value.AddDays(35)
            );

            // v2 replay
            uow.ResetCounters();
            var v2 = await replayRepo.ChangeSelectionAsync(ownerId, cmd);
            Assert.True(v2.IsSuccess && v2.Value!.WasReplayed);
            Assert.Equal(2, v2.Value.Corrections.Count);
            Assert.Equal("Unavailable", v2.Value.Corrections[1].State);
            Assert.Equal(expectedFgBrix, v2.Value.Corrections[1].OriginalExtractBrix);
            Assert.Equal(0, uow.AddCalls);
            Assert.Equal(0, uow.SaveCalls);

            // Convert to v1 audit and replay
            var mainAudit = uow.Audits.Single(a =>
                a.OperationId == committed.OperationId && a.EntityKind == "BrewMeasurement"
            );
            var origV2Json = uow.GetRawAuditJson(mainAudit.Id)!;
            foreach (
                var l in uow
                    .Audits.Where(a =>
                        a.OperationId == committed.OperationId
                        && a.EntityKind == BrewMeasurementCorrectionAuditLinks.EntityKind
                    )
                    .ToList()
            )
            {
                uow.Audits.Remove(l);
            }

            var v1Json = origV2Json
                .Replace("\"schemaVersion\":2,", "\"schemaVersion\":1,", StringComparison.Ordinal)
                .Replace("\"createdCorrectionCount\":2,", string.Empty, StringComparison.Ordinal);
            Assert.NotEqual(origV2Json, v1Json);
            uow.SetRawAuditJson(mainAudit.Id, v1Json);

            uow.ResetCounters();
            var v1 = await replayRepo.ChangeSelectionAsync(ownerId, cmd);
            Assert.True(v1.IsSuccess && v1.Value!.WasReplayed);
            Assert.Equal(2, v1.Value.Corrections.Count);
            Assert.Equal("Unavailable", v1.Value.Corrections[1].State);
            Assert.Equal(expectedFgBrix, v1.Value.Corrections[1].OriginalExtractBrix);
            Assert.Equal(0, uow.AddCalls);
            Assert.Equal(0, uow.SaveCalls);
        }

        // 1. Early-failure Unavailable FG when OG itself is Unavailable (OriginalExtractRevisionId set, OriginalExtractBrix == null)
        {
            var uow = new SelectionAuditTestUnitOfWork();
            SeedSession(uow, version: 5);
            var (ogM, ogR) = SeedRefractometer(uow, 13.0m, "PostBoil", "BeforeAlcohol");
            ogR.WortCorrectionFactor = 0m;
            var (fgM, fgR) = SeedRefractometer(uow, 6.24m, "Fermentation", "AlcoholPresent");
            var repo = CreateRepo(uow, new UnavailableBrewMeasurementConfirmationContext());

            Assert.True(
                (
                    await repo.ChangeSelectionAsync(
                        ownerId,
                        BrewMeasurementWriteSelectionTests.PrepareSelection(
                            "fg282-early-fg1",
                            sessionId,
                            5,
                            "FG",
                            "Set",
                            fgM.Id,
                            fgR.Id
                        )
                    )
                ).IsSuccess
            );

            var setOgCmd = BrewMeasurementWriteSelectionTests.PrepareSelection(
                "fg282-early-og1",
                sessionId,
                6,
                "OG",
                "Set",
                ogM.Id,
                ogR.Id
            );
            var setOg = await repo.ChangeSelectionAsync(ownerId, setOgCmd);
            Assert.True(setOg.IsSuccess && setOg.Value!.Committed);
            Assert.Equal("Unavailable", setOg.Value.Corrections[0].State);
            Assert.Equal("Unavailable", setOg.Value.Corrections[1].State);
            Assert.Equal(ogR.Id, setOg.Value.Corrections[1].OriginalExtractRevisionId);
            Assert.Null(setOg.Value.Corrections[1].OriginalExtractBrix);

            await VerifyV2AndV1ReplayAsync(uow, setOgCmd, setOg.Value, expectedFgBrix: null);
        }

        // 2. Early-failure Unavailable FG when FG fails before reading OG (OG Calculated Brix, FG OriginalExtractRevisionId == null, OriginalExtractBrix == null)
        {
            var uow = new SelectionAuditTestUnitOfWork();
            SeedSession(uow, version: 5);
            var (ogM, ogR) = SeedRefractometer(uow, 13.0m, "PostBoil", "BeforeAlcohol");
            var (fgM, fgR) = SeedRefractometer(uow, 1.012m, "Fermentation", "AlcoholPresent");
            fgR.RawUnit = "SG";
            var repo = CreateRepo(uow, new UnavailableBrewMeasurementConfirmationContext());

            Assert.True(
                (
                    await repo.ChangeSelectionAsync(
                        ownerId,
                        BrewMeasurementWriteSelectionTests.PrepareSelection(
                            "fg282-early-fg2",
                            sessionId,
                            5,
                            "FG",
                            "Set",
                            fgM.Id,
                            fgR.Id
                        )
                    )
                ).IsSuccess
            );

            var setOgCmd = BrewMeasurementWriteSelectionTests.PrepareSelection(
                "fg282-early-og2",
                sessionId,
                6,
                "OG",
                "Set",
                ogM.Id,
                ogR.Id
            );
            var setOg = await repo.ChangeSelectionAsync(ownerId, setOgCmd);
            Assert.True(setOg.IsSuccess && setOg.Value!.Committed);
            Assert.Equal("Calculated", setOg.Value.Corrections[0].State);
            Assert.Equal(12.5m, setOg.Value.Corrections[0].CorrectedValue);
            Assert.Equal("Unavailable", setOg.Value.Corrections[1].State);
            Assert.Null(setOg.Value.Corrections[1].OriginalExtractRevisionId);
            Assert.Null(setOg.Value.Corrections[1].OriginalExtractBrix);

            await VerifyV2AndV1ReplayAsync(uow, setOgCmd, setOg.Value, expectedFgBrix: null);
        }

        // 3. Hydrometer OG (CorrectedUnit == "SG") + late-failure Unavailable FG with saved OriginalExtractBrix (no reverse conversion from rounded SG)
        {
            var uow = new SelectionAuditTestUnitOfWork();
            SeedSession(uow, version: 5);
            var hydroMId = Guid.NewGuid();
            var hydroRId = Guid.NewGuid();
            var hydroM = new BrewMeasurementRow
            {
                Id = hydroMId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                Kind = "Density",
                CurrentRevisionId = hydroRId,
                CreatedAt = baseNow.AddHours(-1),
                UpdatedAt = baseNow.AddHours(-1),
                ConcurrencyVersion = 1L,
            };
            var hydroR = new MeasurementRevisionRow
            {
                Id = hydroRId,
                UserId = ownerId,
                MeasurementId = hydroMId,
                BrewSessionId = sessionId,
                RevisionNumber = 1,
                OperationId = Guid.NewGuid(),
                RawValue = 1.050m,
                RawUnit = "SG",
                Stage = "PostBoil",
                Method = "Hydrometer",
                TemperatureC = 20.0m,
                CalibrationTemperatureC = 20.0m,
                ObservedOn = observedDate,
                ObservedTimeZone = "UTC",
                TimePrecision = "Date",
                FermentationContext = "BeforeAlcohol",
                IsVoid = false,
                CreatedAt = baseNow.AddHours(-1),
            };
            uow.Measurements.Add(hydroM);
            uow.Revisions.Add(hydroR);

            var (fgM, fgR) = SeedRefractometer(uow, -1.0m, "Fermentation", "AlcoholPresent");
            var repo = CreateRepo(uow, new UnavailableBrewMeasurementConfirmationContext());

            Assert.True(
                (
                    await repo.ChangeSelectionAsync(
                        ownerId,
                        BrewMeasurementWriteSelectionTests.PrepareSelection(
                            "fg282-hydro-fg",
                            sessionId,
                            5,
                            "FG",
                            "Set",
                            fgM.Id,
                            fgR.Id
                        )
                    )
                ).IsSuccess
            );

            var setOgCmd = BrewMeasurementWriteSelectionTests.PrepareSelection(
                "fg282-hydro-og",
                sessionId,
                6,
                "OG",
                "Set",
                hydroM.Id,
                hydroR.Id
            );
            var setOg = await repo.ChangeSelectionAsync(ownerId, setOgCmd);
            Assert.True(setOg.IsSuccess && setOg.Value!.Committed);
            Assert.Equal("Calculated", setOg.Value.Corrections[0].State);
            Assert.Equal("SG", setOg.Value.Corrections[0].CorrectedUnit);
            Assert.Equal("Unavailable", setOg.Value.Corrections[1].State);
            Assert.Equal(hydroR.Id, setOg.Value.Corrections[1].OriginalExtractRevisionId);
            Assert.True(setOg.Value.Corrections[1].OriginalExtractBrix.HasValue);

            await VerifyV2AndV1ReplayAsync(
                uow,
                setOgCmd,
                setOg.Value,
                expectedFgBrix: setOg.Value.Corrections[1].OriginalExtractBrix
            );
        }
    }

    [Fact]
    public async Task CorrectAsync_replay_enforces_Brix_raw_unit_for_known_refractometer_1_0_0_formulas_including_hydrometer_bypass()
    {
        var (uow, repo, _, _, og2M, og2R, fgM, fgR) =
            await SeedConfirmedSetOgWithDependentFgAsync();

        // 1. Explicit CorrectAsync on refractometer_wcf 1.0.0 with tampered RawUnit = "SG" -> InvalidData("IdempotencyKey")
        var corOgCmd = BrewMeasurementWriteCorrectionTests.PrepareCorrect(
            "hg-cor-og-wcf",
            sessionId,
            8,
            og2M.Id,
            og2R.Id
        );
        var corOg = await repo.CorrectAsync(ownerId, corOgCmd);
        Assert.True(corOg.IsSuccess);
        var corOgMain = uow.Audits.Single(a =>
            a.OperationId == corOg.Value!.OperationId && a.EntityKind == "BrewMeasurement"
        );
        var corOgOrigJson = uow.GetRawAuditJson(corOgMain.Id)!;
        var corOgRow = uow.Corrections.Single(c =>
            c.Id == corOg.Value!.Corrections[0].CorrectionId
        );

        og2R.RawUnit = "SG";
        uow.ResetCounters();
        AssertInvalidDataNoWrites(await repo.CorrectAsync(ownerId, corOgCmd), uow);

        // Unknown historical formula version "2.0.0" with RawUnit = "SG" -> still allowed
        corOgRow.FormulaVersion = "2.0.0";
        uow.SetRawAuditJson(
            corOgMain.Id,
            corOgOrigJson.Replace(
                "\"formulaVersion\":\"1.0.0\"",
                "\"formulaVersion\":\"2.0.0\"",
                StringComparison.Ordinal
            )
        );
        uow.ResetCounters();
        var okUnknownVer = await repo.CorrectAsync(ownerId, corOgCmd);
        Assert.True(okUnknownVer.IsSuccess && okUnknownVer.Value!.WasReplayed);

        // Restore og2R and corOgRow
        og2R.RawUnit = "Brix";
        corOgRow.FormulaVersion = "1.0.0";
        uow.SetRawAuditJson(corOgMain.Id, corOgOrigJson);

        // 2. Explicit CorrectAsync on refractometer_terrill_cubic 1.0.0 with tampered RawUnit = "SG" -> InvalidData("IdempotencyKey")
        var corFgCmd = BrewMeasurementWriteCorrectionTests.PrepareCorrect(
            "hg-cor-fg-terrill",
            sessionId,
            9,
            fgM.Id,
            fgR.Id
        );
        var corFg = await repo.CorrectAsync(ownerId, corFgCmd);
        Assert.True(corFg.IsSuccess);
        fgR.RawUnit = "SG";
        uow.ResetCounters();
        AssertInvalidDataNoWrites(await repo.CorrectAsync(ownerId, corFgCmd), uow);
        fgR.RawUnit = "Brix";

        // 3. Hydrometer SG bypass: valid Hydrometer CorrectAsync (raw SG, result SG, no dependency),
        //    then tamper JSON + DB row FormulaKey/Version to refractometer_wcf 1.0.0 without touching raw SG or result SG.
        var hydroMId = Guid.NewGuid();
        var hydroRId = Guid.NewGuid();
        var hydroM = new BrewMeasurementRow
        {
            Id = hydroMId,
            UserId = ownerId,
            BrewSessionId = sessionId,
            Kind = "Density",
            CurrentRevisionId = hydroRId,
            CreatedAt = baseNow.AddHours(-1),
            UpdatedAt = baseNow.AddHours(-1),
            ConcurrencyVersion = 1L,
        };
        var hydroR = new MeasurementRevisionRow
        {
            Id = hydroRId,
            UserId = ownerId,
            MeasurementId = hydroMId,
            BrewSessionId = sessionId,
            RevisionNumber = 1,
            OperationId = Guid.NewGuid(),
            RawValue = 1.050m,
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
            CreatedAt = baseNow.AddHours(-1),
        };
        uow.Measurements.Add(hydroM);
        uow.Revisions.Add(hydroR);

        var corHydroCmd = BrewMeasurementWriteCorrectionTests.PrepareCorrect(
            "hg-cor-hydro-bypass",
            sessionId,
            10,
            hydroM.Id,
            hydroR.Id
        );
        var corHydro = await repo.CorrectAsync(ownerId, corHydroCmd);
        Assert.True(corHydro.IsSuccess);
        var hydroMain = uow.Audits.Single(a =>
            a.OperationId == corHydro.Value!.OperationId && a.EntityKind == "BrewMeasurement"
        );
        var hydroOrigJson = uow.GetRawAuditJson(hydroMain.Id)!;
        var hydroCorrRow = uow.Corrections.Single(c =>
            c.Id == corHydro.Value!.Corrections[0].CorrectionId
        );

        // Positive control: original hydrometer replay succeeds
        uow.ResetCounters();
        var hydroBaseline = await repo.CorrectAsync(ownerId, corHydroCmd);
        Assert.True(hydroBaseline.IsSuccess && hydroBaseline.Value!.WasReplayed);

        // Tamper JSON + DB row formulaKey to refractometer_wcf (version stays 1.0.0, rawUnit stays SG, correctedUnit stays SG)
        hydroCorrRow.FormulaKey = "refractometer_wcf";
        var hydroTamperedJson = hydroOrigJson.Replace(
            "\"formulaKey\":\"hydrometer_temp_lyons\"",
            "\"formulaKey\":\"refractometer_wcf\"",
            StringComparison.Ordinal
        );
        Assert.NotEqual(hydroOrigJson, hydroTamperedJson);
        uow.SetRawAuditJson(hydroMain.Id, hydroTamperedJson);
        uow.ResetCounters();
        AssertInvalidDataNoWrites(await repo.CorrectAsync(ownerId, corHydroCmd), uow);
    }

    private static async Task<(
        SelectionAuditTestUnitOfWork Uow,
        BrewMeasurementWriteRepository Repo,
        PreparedChangeBrewMeasurementSelection RepCmd,
        BrewBotApp.Application.BrewMeasurements.Models.Results.BrewMeasurementSelectionResult RepOk,
        BrewMeasurementRow Og2M,
        MeasurementRevisionRow Og2R,
        BrewMeasurementRow FgM,
        MeasurementRevisionRow FgR
    )> SeedConfirmedSetOgWithDependentFgAsync()
    {
        var uow = new SelectionAuditTestUnitOfWork();
        SeedSession(uow, version: 5);
        var (og1M, og1R) = SeedRefractometer(uow, 12.0m, "PostBoil", "BeforeAlcohol");
        var (og2M, og2R) = SeedRefractometer(uow, 13.0m, "PostBoil", "BeforeAlcohol");
        var (fgM, fgR) = SeedRefractometer(uow, 6.24m, "Fermentation", "AlcoholPresent");
        var conf = new TestBrewMeasurementConfirmationContext();
        var repo = CreateRepo(uow, conf);

        var setOg1 = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "hg-set-og1",
                sessionId,
                5,
                "OG",
                "Set",
                og1M.Id,
                og1R.Id
            )
        );
        Assert.True(setOg1.IsSuccess);
        var setFg = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "hg-set-fg",
                sessionId,
                6,
                "FG",
                "Set",
                fgM.Id,
                fgR.Id
            )
        );
        Assert.True(setFg.IsSuccess);

        var prev = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "hg-rep-og2",
                sessionId,
                7,
                "OG",
                "Set",
                og2M.Id,
                og2R.Id
            )
        );
        Assert.True(prev.IsSuccess && !prev.Value!.Committed);
        conf.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementSelectionChange",
            "hg-rep-og2",
            sessionId,
            og2M.Id,
            prev.Value.Preview!.PreviewHash,
            prev.Value.Preview.IssuedAtUtc,
            prev.Value.Preview.ExpiresAtUtc,
            baseNow,
            null,
            Enumerable.Repeat((byte)0x7C, 32).ToArray()
        );
        var repCmd = BrewMeasurementWriteSelectionTests.PrepareSelection(
            "hg-rep-og2",
            sessionId,
            7,
            "OG",
            "Set",
            og2M.Id,
            og2R.Id,
            prev.Value.Preview.PreviewHash
        );
        var repOk = await repo.ChangeSelectionAsync(ownerId, repCmd);
        Assert.True(repOk.IsSuccess && repOk.Value!.Committed);
        Assert.Equal(2, repOk.Value.Corrections.Count);
        Assert.Equal(12.5m, repOk.Value.Corrections[0].CorrectedValue);
        Assert.Equal(12.5m, repOk.Value.Corrections[1].OriginalExtractBrix);
        return (uow, repo, repCmd, repOk.Value, og2M, og2R, fgM, fgR);
    }

    private static void AssertMainAuditV2(
        SelectionAuditTestUnitOfWork uow,
        Guid opId,
        string action,
        int expectedCount
    )
    {
        var main = uow.Audits.Single(a =>
            a.OperationId == opId && a.EntityKind == "BrewMeasurement" && a.Action == action
        );
        var raw = uow.GetRawAuditJson(main.Id)!;
        using var doc = JsonDocument.Parse(raw);
        Assert.Equal(2, doc.RootElement.GetProperty("schemaVersion").GetInt32());
        Assert.Equal(
            expectedCount,
            doc.RootElement.GetProperty("createdCorrectionCount").GetInt32()
        );
    }

    private static void AssertExactLinks(
        SelectionAuditTestUnitOfWork uow,
        Guid opId,
        DateTimeOffset committedAt,
        IEnumerable<Guid> expectedCorrectionIds
    )
    {
        var links = uow
            .Audits.Where(a => a.OperationId == opId && a.EntityKind != "BrewMeasurement")
            .ToList();
        var expectedSet = expectedCorrectionIds.ToHashSet();
        Assert.Equal(expectedSet.Count, links.Count);
        Assert.All(
            links,
            l =>
            {
                Assert.Equal(ownerId, l.UserId);
                Assert.Equal("MeasurementCorrection", l.EntityKind);
                Assert.Equal("Created", l.Action);
                Assert.Null(uow.GetRawAuditJson(l.Id));
                Assert.Equal(committedAt, l.CreatedAt);
            }
        );
        Assert.Equal(expectedSet, links.Select(l => l.EntityId).ToHashSet());
    }

    private static void AssertInvalidDataNoWrites<T>(
        CommandResult<T> res,
        SelectionAuditTestUnitOfWork uow
    )
        where T : class
    {
        Assert.False(res.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, res.Error?.Kind);
        Assert.Equal("IdempotencyKey", res.Error?.Field);
        Assert.Equal(0, uow.AddCalls);
        Assert.Equal(0, uow.RemoveCalls);
        Assert.Equal(0, uow.SaveCalls);
        Assert.Equal(0, uow.CommitCalls);
        Assert.Equal(1, uow.RollbackCleanCalls);
    }

    private static BrewMeasurementWriteRepository CreateRepo(
        IUnitOfWork uow,
        IBrewMeasurementConfirmationContext conf,
        DateTimeOffset? now = null
    )
    {
        var db = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(now ?? baseNow);
        return new(
            uow,
            db,
            conf,
            BrewMeasurementWriteRepositoryTests.CreateRealCorrectionService(),
            BrewMeasurementWriteRepositoryTests.CreateRealAutoRecalculator(uow, db),
            new FixedTimeProvider(now ?? baseNow)
        );
    }

    private static void SeedSession(SelectionAuditTestUnitOfWork uow, long version)
    {
        var planId = Guid.NewGuid();
        var planRevisionId = Guid.NewGuid();
        uow.Plans.Add(
            new BrewPlanRow
            {
                Id = planId,
                UserId = ownerId,
                SourceRecipeVersionId = Guid.NewGuid(),
                SourceRecipeName = "Selection Audit Recipe",
                SchedulePrecision = "Date",
                CurrentRevisionId = planRevisionId,
                FrozenRevisionId = planRevisionId,
                Name = "Selection Audit Plan",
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
                NameSnapshot = "Selection Audit Plan",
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

    private static (BrewMeasurementRow M, MeasurementRevisionRow R) SeedRefractometer(
        SelectionAuditTestUnitOfWork uow,
        decimal brix,
        string stage,
        string context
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
            CreatedAt = baseNow.AddHours(-1),
            UpdatedAt = baseNow.AddHours(-1),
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
            WortCorrectionFactor = 1.04m,
            ObservedOn = observedDate,
            ObservedTimeZone = "UTC",
            TimePrecision = "Date",
            FermentationContext = context,
            IsVoid = false,
            CreatedAt = baseNow.AddHours(-1),
        };
        uow.Measurements.Add(m);
        uow.Revisions.Add(r);
        return (m, r);
    }

    private static (BrewMeasurementRow M, MeasurementRevisionRow R) SeedVolume(
        SelectionAuditTestUnitOfWork uow,
        decimal value,
        string unit,
        string stage
    )
    {
        var mId = Guid.NewGuid();
        var rId = Guid.NewGuid();
        var m = new BrewMeasurementRow
        {
            Id = mId,
            UserId = ownerId,
            BrewSessionId = sessionId,
            Kind = "Volume",
            CurrentRevisionId = rId,
            CreatedAt = baseNow.AddHours(-1),
            UpdatedAt = baseNow.AddHours(-1),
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
            RawValue = value,
            RawUnit = unit,
            Stage = stage,
            Method = "Volumetric",
            ObservedOn = observedDate,
            ObservedTimeZone = "UTC",
            TimePrecision = "Date",
            FermentationContext = "Unknown",
            IsVoid = false,
            CreatedAt = baseNow.AddHours(-1),
        };
        uow.Measurements.Add(m);
        uow.Revisions.Add(r);
        return (m, r);
    }

    private static DomainAuditRow CloneAuditLink(DomainAuditRow src, Guid id, Guid entityId) =>
        new()
        {
            Id = id,
            UserId = src.UserId,
            OperationId = src.OperationId,
            EntityKind = src.EntityKind,
            EntityId = entityId,
            Action = src.Action,
            Details = null,
            CreatedAt = src.CreatedAt,
        };

    private static MeasurementCorrectionRow CloneCorrection(MeasurementCorrectionRow c, Guid id) =>
        new()
        {
            Id = id,
            UserId = c.UserId,
            MeasurementRevisionId = c.MeasurementRevisionId,
            BrewSessionId = c.BrewSessionId,
            OriginalExtractRevisionId = c.OriginalExtractRevisionId,
            FormulaKey = c.FormulaKey,
            FormulaVersion = c.FormulaVersion,
            CorrectedValue = c.CorrectedValue,
            CorrectedUnit = c.CorrectedUnit,
            OriginalExtractBrix = c.OriginalExtractBrix,
            State = c.State,
            UnavailableReason = c.UnavailableReason,
            CreatedAt = c.CreatedAt,
        };

    private static TransactionalEfSession CreateTransactionalEfSession(long version)
    {
        var mId = Guid.NewGuid();
        var rId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        var planRevisionId = Guid.NewGuid();
        var p = new BrewPlanRow
        {
            Id = planId,
            UserId = ownerId,
            SourceRecipeVersionId = Guid.NewGuid(),
            SourceRecipeName = "Transactional EF Recipe",
            SchedulePrecision = "Date",
            CurrentRevisionId = planRevisionId,
            FrozenRevisionId = planRevisionId,
            Name = "Transactional EF Plan",
            Status = "Confirmed",
            CreatedAt = baseNow.AddDays(-3),
            UpdatedAt = baseNow.AddDays(-3),
            ConcurrencyVersion = 1L,
        };
        var pr = new BrewPlanRevisionRow
        {
            Id = planRevisionId,
            UserId = ownerId,
            BrewPlanId = planId,
            SourceRecipeVersionId = Guid.NewGuid(),
            RevisionNumber = 1,
            NameSnapshot = "Transactional EF Plan",
            TargetVolumeMl = 20_000m,
            CreatedAt = baseNow.AddDays(-3),
        };
        var s = new BrewSessionRow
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
        };
        var m = new BrewMeasurementRow
        {
            Id = mId,
            UserId = ownerId,
            BrewSessionId = sessionId,
            Kind = "Volume",
            CurrentRevisionId = rId,
            CreatedAt = baseNow.AddHours(-1),
            UpdatedAt = baseNow.AddHours(-1),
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
            RawValue = 21.45m,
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
        return new TransactionalEfSession([s], [m], [r], [p], [pr]);
    }

    private sealed class SelectionAuditTestUnitOfWork : IUnitOfWork
    {
        private readonly Dictionary<Guid, string?> auditJsonById = [];
        public List<DomainOperationRow> Operations { get; } = [];
        public List<DomainAuditRow> Audits { get; } = [];
        public List<BrewSessionRow> Sessions { get; } = [];
        public List<BrewPlanRow> Plans { get; } = [];
        public List<BrewPlanRevisionRow> PlanRevisions { get; } = [];
        public List<BrewCalculationRow> Calculations { get; } = [];
        public List<CalculationMeasurementInputRow> CalculationMeasurementInputs { get; } = [];
        public List<CalculationUsageInputRow> CalculationUsageInputs { get; } = [];
        public List<BrewMeasurementRow> Measurements { get; } = [];
        public List<MeasurementRevisionRow> Revisions { get; } = [];
        public List<BrewMeasurementSelectionRow> Selections { get; } = [];
        public List<MeasurementCorrectionRow> Corrections { get; } = [];
        public List<BrewEventRow> Events { get; } = [];
        public List<ConversationMessageRow> Messages { get; } = [];

        public int SaveCalls { get; private set; }
        public int CommitCalls { get; private set; }
        public int AddCalls { get; private set; }
        public int RemoveCalls { get; private set; }
        public int RollbackCleanCalls { get; private set; }
        public int RevisionEnumerations { get; private set; }
        public int CorrectionEnumerations { get; private set; }
        public int OperationTableQueries { get; private set; }
        public int AuditTableQueries { get; private set; }
        public int RevisionTableQueries { get; private set; }
        public int CorrectionTableQueries { get; private set; }
        public int SessionTableQueries { get; private set; }
        public int SelectionTableQueries { get; private set; }
        public int SettingsTableQueries { get; private set; }
        public int DeviceTableQueries { get; private set; }

        public string? GetRawAuditJson(Guid auditId) =>
            this.auditJsonById.TryGetValue(auditId, out var j) ? j : null;

        public void SetRawAuditJson(Guid auditId, string? json) =>
            this.auditJsonById[auditId] = json;

        public void ResetCounters()
        {
            this.SaveCalls = 0;
            this.CommitCalls = 0;
            this.AddCalls = 0;
            this.RemoveCalls = 0;
            this.RollbackCleanCalls = 0;
            this.RevisionEnumerations = 0;
            this.CorrectionEnumerations = 0;
            this.OperationTableQueries = 0;
            this.AuditTableQueries = 0;
            this.RevisionTableQueries = 0;
            this.CorrectionTableQueries = 0;
            this.SessionTableQueries = 0;
            this.SelectionTableQueries = 0;
            this.SettingsTableQueries = 0;
            this.DeviceTableQueries = 0;
        }

        public IRepository<TEntity> GetRepository<TEntity>()
            where TEntity : class => throw new NotSupportedException();

        public IQueryable<TEntity> GetTable<TEntity>()
            where TEntity : class
        {
            if (typeof(TEntity) == typeof(DomainOperationRow))
            {
                this.OperationTableQueries++;
                return (IQueryable<TEntity>)
                    new TestAsyncEnumerable<DomainOperationRow>(this.Operations);
            }

            if (typeof(TEntity) == typeof(DomainAuditRow))
            {
                this.AuditTableQueries++;
                var fresh = this
                    .Audits.Select(a => new DomainAuditRow
                    {
                        Id = a.Id,
                        UserId = a.UserId,
                        OperationId = a.OperationId,
                        EntityKind = a.EntityKind,
                        EntityId = a.EntityId,
                        Action = a.Action,
                        CreatedAt = a.CreatedAt,
                        Details = this.GetRawAuditJson(a.Id) is { } json
                            ? JsonDocument.Parse(json)
                            : null,
                    })
                    .ToList();
                return (IQueryable<TEntity>)new TestAsyncEnumerable<DomainAuditRow>(fresh);
            }
            if (typeof(TEntity) == typeof(BrewSessionRow))
            {
                this.SessionTableQueries++;
                return (IQueryable<TEntity>)new TestAsyncEnumerable<BrewSessionRow>(this.Sessions);
            }
            if (typeof(TEntity) == typeof(UserSettingsRow))
            {
                this.SettingsTableQueries++;
                return (IQueryable<TEntity>)new TestAsyncEnumerable<UserSettingsRow>([]);
            }
            if (typeof(TEntity) == typeof(MeasurementDeviceRow))
            {
                this.DeviceTableQueries++;
                return (IQueryable<TEntity>)new TestAsyncEnumerable<MeasurementDeviceRow>([]);
            }
            if (typeof(TEntity) == typeof(EquipmentRow))
            {
                return (IQueryable<TEntity>)new TestAsyncEnumerable<EquipmentRow>([]);
            }

            if (typeof(TEntity) == typeof(BrewSessionStepRow))
            {
                return (IQueryable<TEntity>)new TestAsyncEnumerable<BrewSessionStepRow>([]);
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
                return (IQueryable<TEntity>)new TestAsyncEnumerable<BrewIngredientUsageRow>([]);
            }

            if (typeof(TEntity) == typeof(BrewUsageRevisionRow))
            {
                return (IQueryable<TEntity>)new TestAsyncEnumerable<BrewUsageRevisionRow>([]);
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

            if (typeof(TEntity) == typeof(BrewMeasurementRow))
            {
                return (IQueryable<TEntity>)
                    new TestAsyncEnumerable<BrewMeasurementRow>(this.Measurements);
            }

            if (typeof(TEntity) == typeof(MeasurementRevisionRow))
            {
                this.RevisionTableQueries++;
                return (IQueryable<TEntity>)
                    new TestAsyncEnumerable<MeasurementRevisionRow>(
                        new CountingEnumerable<MeasurementRevisionRow>(
                            this.Revisions,
                            () => this.RevisionEnumerations++
                        )
                    );
            }

            if (typeof(TEntity) == typeof(BrewMeasurementSelectionRow))
            {
                this.SelectionTableQueries++;
                return (IQueryable<TEntity>)
                    new TestAsyncEnumerable<BrewMeasurementSelectionRow>(this.Selections);
            }
            if (typeof(TEntity) == typeof(MeasurementCorrectionRow))
            {
                this.CorrectionTableQueries++;
                return (IQueryable<TEntity>)
                    new TestAsyncEnumerable<MeasurementCorrectionRow>(
                        new CountingEnumerable<MeasurementCorrectionRow>(
                            this.Corrections,
                            () => this.CorrectionEnumerations++
                        )
                    );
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

            throw new NotSupportedException(typeof(TEntity).Name);
        }

        public void Add<TEntity>(TEntity entity)
            where TEntity : class
        {
            this.AddCalls++;
            switch (entity)
            {
                case DomainOperationRow op:
                    this.Operations.Add(op);
                    break;
                case DomainAuditRow a:
                    this.auditJsonById[a.Id] = a.Details?.RootElement.GetRawText();
                    a.Details?.Dispose();
                    a.Details = null;
                    this.Audits.Add(a);
                    break;
                case BrewMeasurementRow m:
                    this.Measurements.Add(m);
                    break;
                case MeasurementRevisionRow r:
                    this.Revisions.Add(r);
                    break;
                case BrewMeasurementSelectionRow s:
                    this.Selections.Add(s);
                    break;
                case MeasurementCorrectionRow c:
                    this.Corrections.Add(c);
                    break;
                case BrewEventRow e:
                    this.Events.Add(e);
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
                    throw new NotSupportedException(typeof(TEntity).Name);
            }
        }

        public void AddRange<TEntity>(IEnumerable<TEntity> entities)
            where TEntity : class
        {
            foreach (var e in entities)
            {
                this.Add(e);
            }
        }

        public void Remove<TEntity>(TEntity entity)
            where TEntity : class
        {
            this.RemoveCalls++;
            if (entity is BrewMeasurementSelectionRow s)
            {
                this.Selections.Remove(s);
            }
        }

        public void RemoveRange<TEntity>(IEnumerable<TEntity> entities)
            where TEntity : class
        {
            this.RemoveCalls++;
            throw new NotSupportedException();
        }

        public Task SaveChangesAsync(CancellationToken ct = default)
        {
            this.SaveCalls++;
            return Task.CompletedTask;
        }

        public Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken ct = default) =>
            Task.FromResult<IUnitOfWorkTransaction>(
                new DummyTx(() => this.CommitCalls++, () => this.RollbackCleanCalls++)
            );

        public Task<T> ExecuteAsync<T>(
            Func<IUnitOfWorkScope, CancellationToken, Task<T>> action,
            CancellationToken ct = default
        ) => throw new NotSupportedException();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class CountingEnumerable<T>(IEnumerable<T> inner, Action onEnumerate)
        : IEnumerable<T>
    {
        public IEnumerator<T> GetEnumerator()
        {
            onEnumerate();
            return inner.GetEnumerator();
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() =>
            this.GetEnumerator();
    }

    private sealed class DummyTx(Action onCommit, Action onRollbackClean) : IUnitOfWorkTransaction
    {
        public Task CommitAsync(CancellationToken ct = default)
        {
            onCommit();
            return Task.CompletedTask;
        }

        public Task RollbackCleanAsync(CancellationToken ct = default)
        {
            onRollbackClean();
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class TransactionalEfSession(
        List<BrewSessionRow> initSessions,
        List<BrewMeasurementRow> initMeasurements,
        List<MeasurementRevisionRow> initRevisions,
        List<BrewPlanRow> initPlans,
        List<BrewPlanRevisionRow> initPlanRevisions
    ) : IUnitOfWorkSession
    {
        private readonly List<BrewSessionRow> committedSessions = initSessions.ToList();
        private readonly List<BrewMeasurementRow> committedMeasurements = initMeasurements.ToList();
        private readonly List<MeasurementRevisionRow> committedRevisions = initRevisions.ToList();
        private readonly List<BrewPlanRow> committedPlans = initPlans.ToList();
        private readonly List<BrewPlanRevisionRow> committedPlanRevisions =
            initPlanRevisions.ToList();
        public List<DomainOperationRow> CommittedOperations { get; } = [];
        public List<DomainAuditRow> CommittedAudits { get; } = [];
        public List<BrewMeasurementSelectionRow> CommittedSelections { get; } = [];
        public List<MeasurementCorrectionRow> CommittedCorrections { get; } = [];
        public List<BrewEventRow> CommittedEvents { get; } = [];
        public List<BrewCalculationRow> CommittedCalculations { get; } = [];
        public List<CalculationMeasurementInputRow> CommittedCalculationMeasurementInputs { get; } =
        [];
        public List<CalculationUsageInputRow> CommittedCalculationUsageInputs { get; } = [];
        public IReadOnlyList<BrewSessionRow> CommittedSessions => this.committedSessions;
        public IReadOnlyList<BrewMeasurementRow> CommittedMeasurements =>
            this.committedMeasurements;
        public IReadOnlyList<MeasurementRevisionRow> CommittedRevisions => this.committedRevisions;

        private List<DomainAuditRow> workAudits = [];
        private List<MeasurementCorrectionRow> workCorrections = [];
        private List<BrewMeasurementSelectionRow> workSelections = [];
        private List<DomainOperationRow> workOps = [];
        private List<BrewEventRow> workEvents = [];
        private List<BrewCalculationRow> workCalculations = [];
        private List<CalculationMeasurementInputRow> workCalculationMeasurementInputs = [];
        private List<CalculationUsageInputRow> workCalculationUsageInputs = [];
        private List<BrewSessionRow> workSessions = initSessions.Select(CloneSession).ToList();
        public bool HasQueryFault { get; set; }
        public bool HasPendingChanges { get; private set; }
        public int FlushFailureAt { get; set; }
        public Exception? FlushFailure { get; set; }
        public int FlushCount { get; private set; }
        public int CommitCount { get; private set; }
        public int RollbackCount { get; private set; }

        public void ResetCounters()
        {
            this.FlushCount = 0;
            this.CommitCount = 0;
            this.RollbackCount = 0;
        }

        private static BrewSessionRow CloneSession(BrewSessionRow s) =>
            new()
            {
                Id = s.Id,
                UserId = s.UserId,
                BrewPlanId = s.BrewPlanId,
                PlanRevisionId = s.PlanRevisionId,
                Status = s.Status,
                CurrentCalculationId = s.CurrentCalculationId,
                StartedAt = s.StartedAt,
                CreatedAt = s.CreatedAt,
                UpdatedAt = s.UpdatedAt,
                ArchivedAt = s.ArchivedAt,
                ConcurrencyVersion = s.ConcurrencyVersion,
            };

        public IQueryable<T> GetTable<T>()
            where T : class
        {
            if (typeof(T) == typeof(DomainOperationRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<DomainOperationRow>(
                        this.CommittedOperations.Concat(this.workOps).ToList()
                    );
            }

            if (typeof(T) == typeof(DomainAuditRow))
            {
                var fresh = this
                    .CommittedAudits.Concat(this.workAudits)
                    .Select(a => new DomainAuditRow
                    {
                        Id = a.Id,
                        UserId = a.UserId,
                        OperationId = a.OperationId,
                        EntityKind = a.EntityKind,
                        EntityId = a.EntityId,
                        Action = a.Action,
                        CreatedAt = a.CreatedAt,
                        Details = a.Details is null
                            ? null
                            : JsonDocument.Parse(a.Details.RootElement.GetRawText()),
                    })
                    .ToList();
                return (IQueryable<T>)new TestAsyncEnumerable<DomainAuditRow>(fresh);
            }

            if (typeof(T) == typeof(BrewSessionRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<BrewSessionRow>(this.workSessions);
            }

            if (typeof(T) == typeof(BrewMeasurementRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewMeasurementRow>(this.committedMeasurements);
            }

            if (typeof(T) == typeof(MeasurementRevisionRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<MeasurementRevisionRow>(this.committedRevisions);
            }

            if (typeof(T) == typeof(BrewMeasurementSelectionRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewMeasurementSelectionRow>(
                        this.CommittedSelections.Concat(this.workSelections).ToList()
                    );
            }

            if (typeof(T) == typeof(MeasurementCorrectionRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<MeasurementCorrectionRow>(
                        this.CommittedCorrections.Concat(this.workCorrections).ToList()
                    );
            }

            if (typeof(T) == typeof(BrewEventRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewEventRow>(
                        this.CommittedEvents.Concat(this.workEvents).ToList()
                    );
            }

            if (typeof(T) == typeof(BrewPlanRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<BrewPlanRow>(this.committedPlans);
            }

            if (typeof(T) == typeof(BrewPlanRevisionRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewPlanRevisionRow>(this.committedPlanRevisions);
            }

            if (typeof(T) == typeof(BrewSessionStepRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<BrewSessionStepRow>([]);
            }

            if (typeof(T) == typeof(BrewIngredientUsageRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<BrewIngredientUsageRow>([]);
            }

            if (typeof(T) == typeof(BrewUsageRevisionRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<BrewUsageRevisionRow>([]);
            }

            if (typeof(T) == typeof(BrewCalculationRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewCalculationRow>(
                        this.CommittedCalculations.Concat(this.workCalculations).ToList()
                    );
            }

            if (typeof(T) == typeof(CalculationMeasurementInputRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<CalculationMeasurementInputRow>(
                        this.CommittedCalculationMeasurementInputs.Concat(
                                this.workCalculationMeasurementInputs
                            )
                            .ToList()
                    );
            }

            if (typeof(T) == typeof(CalculationUsageInputRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<CalculationUsageInputRow>(
                        this.CommittedCalculationUsageInputs.Concat(this.workCalculationUsageInputs)
                            .ToList()
                    );
            }

            return (IQueryable<T>)new TestAsyncEnumerable<T>([]);
        }

        public void Add<T>(T entity)
            where T : class
        {
            this.HasPendingChanges = true;
            switch (entity)
            {
                case DomainOperationRow op:
                    this.workOps.Add(op);
                    break;
                case DomainAuditRow a:
                    this.workAudits.Add(a);
                    break;
                case BrewMeasurementSelectionRow s:
                    this.workSelections.Add(s);
                    break;
                case MeasurementCorrectionRow c:
                    this.workCorrections.Add(c);
                    break;
                case BrewEventRow e:
                    this.workEvents.Add(e);
                    break;
                case BrewCalculationRow calc:
                    this.workCalculations.Add(calc);
                    break;
                case CalculationMeasurementInputRow mi:
                    this.workCalculationMeasurementInputs.Add(mi);
                    break;
                case CalculationUsageInputRow ui:
                    this.workCalculationUsageInputs.Add(ui);
                    break;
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
            where T : class { }

        public void RemoveRange<T>(IReadOnlyCollection<T> entities)
            where T : class { }

        public Task BeginAsync(CancellationToken ct)
        {
            this.workAudits = [];
            this.workCorrections = [];
            this.workSelections = [];
            this.workOps = [];
            this.workEvents = [];
            this.workCalculations = [];
            this.workCalculationMeasurementInputs = [];
            this.workCalculationUsageInputs = [];
            this.workSessions = this.committedSessions.Select(CloneSession).ToList();
            return Task.CompletedTask;
        }

        public Task FlushAsync(CancellationToken ct)
        {
            this.FlushCount++;
            if (this.FlushFailure is not null && this.FlushCount == this.FlushFailureAt)
            {
                throw this.FlushFailure;
            }
            this.HasPendingChanges = false;
            return Task.CompletedTask;
        }

        public Task CommitAsync(CancellationToken ct)
        {
            this.CommitCount++;
            this.CommittedAudits.AddRange(this.workAudits);
            this.CommittedCorrections.AddRange(this.workCorrections);
            this.CommittedSelections.AddRange(this.workSelections);
            this.CommittedOperations.AddRange(this.workOps);
            this.CommittedEvents.AddRange(this.workEvents);
            this.CommittedCalculations.AddRange(this.workCalculations);
            this.CommittedCalculationMeasurementInputs.AddRange(
                this.workCalculationMeasurementInputs
            );
            this.CommittedCalculationUsageInputs.AddRange(this.workCalculationUsageInputs);
            this.committedSessions.Clear();
            this.committedSessions.AddRange(this.workSessions.Select(CloneSession));
            return Task.CompletedTask;
        }

        public Task RollbackAsync(CancellationToken ct)
        {
            this.RollbackCount++;
            this.workAudits = [];
            this.workCorrections = [];
            this.workSelections = [];
            this.workOps = [];
            this.workEvents = [];
            this.workCalculations = [];
            this.workCalculationMeasurementInputs = [];
            this.workCalculationUsageInputs = [];
            this.workSessions = this.committedSessions.Select(CloneSession).ToList();
            this.HasPendingChanges = false;
            return Task.CompletedTask;
        }

        public Task DisposeTransactionAsync(CancellationToken ct) => Task.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
