using System.Text.Json;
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
using Npgsql;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewMeasurementWriteHistoryTests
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
    public async Task Record_replay_rejects_missing_duplicate_foreign_session_wrong_operation_and_void_revision()
    {
        var obs = new BrewObservationInput(
            "Density",
            1.052m,
            observedDate,
            "SG",
            "Hydrometer",
            ObservedTimeZone: "Europe/Minsk",
            Stage: "PostBoil",
            FermentationContext: "BeforeAlcohol",
            TemperatureC: 20m,
            Notes: "Initial"
        );
        var prepared = BrewMeasurementWriteRepositoryTests.PrepareRecord(
            "hist-rec-struct",
            sessionId,
            4,
            obs
        );

        // 1. Missing revision row
        {
            var (uow, repo, first) = await RecordInitialAsync(prepared);
            uow.Revisions.Clear();
            var res = await repo.RecordAsync(ownerId, prepared);
            AssertInvalidDataNoWrites(res, uow, expectedOpId: first.OperationId!.Value);
        }

        // 2. Duplicate revision row for same (owner, operationId)
        {
            var (uow, repo, first) = await RecordInitialAsync(prepared);
            var orig = uow.Revisions.Single();
            uow.Revisions.Add(CloneRevision(orig, Guid.NewGuid(), revisionNumber: 2));
            var res = await repo.RecordAsync(ownerId, prepared);
            AssertInvalidDataNoWrites(res, uow, expectedOpId: first.OperationId!.Value);
        }

        // 3. Duplicate revision row pointing to foreign session (must still fail uniqueness, not be hidden by inner join)
        {
            var (uow, repo, first) = await RecordInitialAsync(prepared);
            var orig = uow.Revisions.Single();
            var foreignDup = CloneRevision(orig, Guid.NewGuid(), revisionNumber: 2);
            foreignDup.BrewSessionId = otherSessionId;
            uow.Revisions.Add(foreignDup);
            var res = await repo.RecordAsync(ownerId, prepared);
            AssertInvalidDataNoWrites(res, uow, expectedOpId: first.OperationId!.Value);
        }

        // 4. Revision belongs to other owner
        {
            var (uow, repo, first) = await RecordInitialAsync(prepared);
            uow.Revisions.Single().UserId = otherOwnerId;
            var res = await repo.RecordAsync(ownerId, prepared);
            AssertInvalidDataNoWrites(res, uow, expectedOpId: first.OperationId!.Value);
        }

        // 5. Revision belongs to other session
        {
            var (uow, repo, first) = await RecordInitialAsync(prepared);
            uow.Revisions.Single().BrewSessionId = otherSessionId;
            var res = await repo.RecordAsync(ownerId, prepared);
            AssertInvalidDataNoWrites(res, uow, expectedOpId: first.OperationId!.Value);
        }

        // 6. Revision has wrong OperationId
        {
            var (uow, repo, first) = await RecordInitialAsync(prepared);
            uow.Revisions.Single().OperationId = Guid.NewGuid();
            var res = await repo.RecordAsync(ownerId, prepared);
            AssertInvalidDataNoWrites(res, uow, expectedOpId: first.OperationId!.Value);
        }

        // 7. Revision is void
        {
            var (uow, repo, first) = await RecordInitialAsync(prepared);
            uow.Revisions.Single().IsVoid = true;
            var res = await repo.RecordAsync(ownerId, prepared);
            AssertInvalidDataNoWrites(res, uow, expectedOpId: first.OperationId!.Value);
        }

        // 8. Measurement row belongs to other session (missing owned measurement)
        {
            var (uow, repo, first) = await RecordInitialAsync(prepared);
            uow.Measurements.Single().BrewSessionId = otherSessionId;
            var res = await repo.RecordAsync(ownerId, prepared);
            AssertInvalidDataNoWrites(res, uow, expectedOpId: first.OperationId!.Value);
        }
    }

    [Fact]
    public async Task Record_replay_rejects_tampered_revision_fields_and_measurement_kind()
    {
        var obs = new BrewObservationInput(
            "Density",
            1.052m,
            observedDate,
            "SG",
            "Hydrometer",
            ObservedTimeZone: "Europe/Minsk",
            Stage: "PostBoil",
            FermentationContext: "BeforeAlcohol",
            TemperatureC: 20m,
            Notes: "Initial"
        );
        var prepared = BrewMeasurementWriteRepositoryTests.PrepareRecord(
            "hist-rec-fields",
            sessionId,
            4,
            obs
        );

        var mutations = new (string Name, Action<HistoryTestUnitOfWork> Mutate)[]
        {
            ("RevisionId", u => u.Revisions.Single().Id = Guid.NewGuid()),
            ("RevisionNumber", u => u.Revisions.Single().RevisionNumber = 2),
            ("MeasurementId", u => u.Revisions.Single().MeasurementId = Guid.NewGuid()),
            ("MeasurementKind", u => u.Measurements.Single().Kind = "Volume"),
            ("RawValue", u => u.Revisions.Single().RawValue = 1.099m),
            ("RawUnit", u => u.Revisions.Single().RawUnit = "Brix"),
            ("Method", u => u.Revisions.Single().Method = "Refractometer"),
            ("DeviceId", u => u.Revisions.Single().DeviceId = Guid.NewGuid()),
            ("DeviceNameSnapshot", u => u.Revisions.Single().DeviceNameSnapshot = "Spoofed"),
            ("TemperatureC", u => u.Revisions.Single().TemperatureC = 25m),
            ("ObservedOn", u => u.Revisions.Single().ObservedOn = observedDate.AddDays(1)),
            ("ObservedAt", u => u.Revisions.Single().ObservedAt = baseNow),
            ("ObservedTimeZone", u => u.Revisions.Single().ObservedTimeZone = "UTC"),
            ("TimePrecision", u => u.Revisions.Single().TimePrecision = "Instant"),
            ("Stage", u => u.Revisions.Single().Stage = "Fermentation"),
            ("StepId", u => u.Revisions.Single().StepId = Guid.NewGuid()),
            ("FermentationContext", u => u.Revisions.Single().FermentationContext = "Unknown"),
            ("InstrumentOffset", u => u.Revisions.Single().InstrumentOffset = 0.002m),
            ("InstrumentOffsetUnit", u => u.Revisions.Single().InstrumentOffsetUnit = "SG"),
            ("CalibrationTemperatureC", u => u.Revisions.Single().CalibrationTemperatureC = 15m),
            ("WortCorrectionFactor", u => u.Revisions.Single().WortCorrectionFactor = 1.04m),
            ("Notes", u => u.Revisions.Single().Notes = "Tampered"),
            ("CreatedAt", u => u.Revisions.Single().CreatedAt = baseNow.AddSeconds(1)),
        };

        foreach (var (name, mutate) in mutations)
        {
            var (uow, repo, _) = await RecordInitialAsync(prepared);
            mutate(uow);
            var res = await repo.RecordAsync(ownerId, prepared);
            Assert.False(res.IsSuccess, $"Expected InvalidData for tampered {name}");
            Assert.Equal(CommandFailureKind.InvalidData, res.Error?.Kind);
            Assert.Equal("IdempotencyKey", res.Error?.Field);
            Assert.Equal(0, uow.SaveCalls);
            Assert.Equal(0, uow.CommitCalls);
            Assert.True(uow.LastTransaction!.RolledBackCleanly);
        }
    }

    [Fact]
    public async Task Revise_replay_rejects_missing_revision_tampered_audit_json_and_partial_or_contradictory_confirmation_evidence()
    {
        // A. Missing historical R2 row on confirmed Revise
        {
            var (uow, repo, confirmCmd, opId) = await SeedConfirmedReviseAsync();
            var r2Rev = uow.Revisions.Single(r => r.OperationId == opId);
            Assert.True(uow.Revisions.Remove(r2Rev));
            var res = await repo.ReviseAsync(ownerId, confirmCmd);
            AssertInvalidDataNoWrites(res, uow, opId);
        }

        // B. Tampering the audit JSON itself on confirmed R2 (rows untouched), proving clean replay before & after restore
        {
            var (uow, repo, confirmCmd, opId) = await SeedConfirmedReviseAsync();
            var r2Rev = uow.Revisions.Single(r => r.OperationId == opId);
            var (entityId, action, originalJson) = uow.AuditJsonByOperation[opId];

            var before = await repo.ReviseAsync(ownerId, confirmCmd);
            Assert.True(before.IsSuccess, $"Baseline replay failed: {before.Error}");
            Assert.True(before.Value!.WasReplayed);
            uow.ResetCounters();

            var fakeRevId = Guid.Parse("99999999-9999-9999-9999-999999999999");
            var jsonMutations = new (string Name, string OldFragment, string NewFragment)[]
            {
                (
                    "RevisionId",
                    $"\"revisionId\":\"{r2Rev.Id:D}\"",
                    $"\"revisionId\":\"{fakeRevId:D}\""
                ),
                ("RevisionNumber", "\"revisionNumber\":2", "\"revisionNumber\":3"),
                (
                    "CalibrationTemperatureC",
                    "\"calibrationTemperatureC\":null",
                    "\"calibrationTemperatureC\":\"20.0\""
                ),
                (
                    "DeviceNameSnapshot",
                    "\"deviceNameSnapshot\":null",
                    "\"deviceNameSnapshot\":\"Spoofed Hydro\""
                ),
            };

            foreach (var (name, oldFrag, newFrag) in jsonMutations)
            {
                Assert.Contains(oldFrag, originalJson, StringComparison.Ordinal);
                var tamperedJson = originalJson.Replace(oldFrag, newFrag, StringComparison.Ordinal);
                Assert.NotEqual(originalJson, tamperedJson);

                uow.AuditJsonByOperation[opId] = (entityId, action, tamperedJson);
                var res = await repo.ReviseAsync(ownerId, confirmCmd);
                Assert.False(res.IsSuccess, $"Expected InvalidData for tampered R2 JSON {name}");
                Assert.Equal(CommandFailureKind.InvalidData, res.Error?.Kind);
                Assert.Equal("IdempotencyKey", res.Error?.Field);
                Assert.Equal(0, uow.SaveCalls);
                Assert.Equal(0, uow.CommitCalls);
                Assert.True(uow.LastTransaction!.RolledBackCleanly);
                uow.ResetCounters();
            }

            uow.AuditJsonByOperation[opId] = (entityId, action, originalJson);
            var restored = await repo.ReviseAsync(ownerId, confirmCmd);
            Assert.True(restored.IsSuccess, $"Restored replay failed: {restored.Error}");
            Assert.True(restored.Value!.WasReplayed);
            Assert.Equal(r2Rev.Id, restored.Value.RevisionId);
            Assert.Equal(0, uow.SaveCalls);
            Assert.Equal(0, uow.CommitCalls);
        }

        // C. Record with default-resolved fields (RawUnit, Method, ObservedTimeZone omitted in request):
        //    tampering default-resolved field in audit JSON without changing request or DB row -> InvalidData
        {
            var defaultRecCmd = BrewMeasurementWriteRepositoryTests.PrepareRecord(
                "hist-rec-defaults-json",
                sessionId,
                4,
                new BrewObservationInput(
                    "Density",
                    1.050m,
                    observedDate,
                    RawUnit: null,
                    Method: null,
                    ObservedTimeZone: null,
                    Stage: "PostBoil",
                    FermentationContext: "BeforeAlcohol"
                )
            );
            var (uow, repo, first) = await RecordInitialAsync(defaultRecCmd);
            var opId = first.OperationId!.Value;
            var (entityId, action, originalJson) = uow.AuditJsonByOperation[opId];

            var baseline = await repo.RecordAsync(ownerId, defaultRecCmd);
            Assert.True(baseline.IsSuccess, $"Baseline default replay failed: {baseline.Error}");
            Assert.True(baseline.Value!.WasReplayed);
            uow.ResetCounters();

            var defaultMutations = new (string Name, string OldFragment, string NewFragment)[]
            {
                ("RawUnit", "\"rawUnit\":\"SG\"", "\"rawUnit\":\"Brix\""),
                ("Method", "\"method\":\"Hydrometer\"", "\"method\":\"Refractometer\""),
                (
                    "ObservedTimeZone",
                    "\"observedTimeZone\":\"Europe/Minsk\"",
                    "\"observedTimeZone\":\"UTC\""
                ),
            };

            foreach (var (name, oldFrag, newFrag) in defaultMutations)
            {
                Assert.Contains(oldFrag, originalJson, StringComparison.Ordinal);
                var tamperedJson = originalJson.Replace(oldFrag, newFrag, StringComparison.Ordinal);
                Assert.NotEqual(originalJson, tamperedJson);

                uow.AuditJsonByOperation[opId] = (entityId, action, tamperedJson);
                var res = await repo.RecordAsync(ownerId, defaultRecCmd);
                Assert.False(
                    res.IsSuccess,
                    $"Expected InvalidData for tampered default JSON {name}"
                );
                Assert.Equal(CommandFailureKind.InvalidData, res.Error?.Kind);
                Assert.Equal("IdempotencyKey", res.Error?.Field);
                Assert.Equal(0, uow.SaveCalls);
                Assert.Equal(0, uow.CommitCalls);
                Assert.True(uow.LastTransaction!.RolledBackCleanly);
                uow.ResetCounters();
            }

            uow.AuditJsonByOperation[opId] = (entityId, action, originalJson);
            var restored = await repo.RecordAsync(ownerId, defaultRecCmd);
            Assert.True(restored.IsSuccess, $"Restored default replay failed: {restored.Error}");
            Assert.True(restored.Value!.WasReplayed);
            Assert.Equal("Europe/Minsk", restored.Value.Observation.ObservedTimeZone);
            Assert.Equal("SG", restored.Value.Observation.RawUnit);
            Assert.Equal("Hydrometer", restored.Value.Observation.Method);
            Assert.Equal(0, uow.SaveCalls);
            Assert.Equal(0, uow.CommitCalls);
        }

        // D. Partial or contradictory confirmation evidence on domain_operation
        var mutations = new (string Name, Action<DomainOperationRow> Mutate)[]
        {
            ("MismatchedHash", op => op.ConfirmedPreviewHash = new string('f', 64)),
            ("ConfirmedAtAfterCommittedAt", op => op.ConfirmedAt = baseNow.AddMicroseconds(1)),
            ("MissingConfirmedAt", op => op.ConfirmedAt = null),
            ("MissingHashOnly", op => op.ConfirmedPreviewHash = null),
            (
                "MissingBothSources",
                op =>
                {
                    op.ConfirmationSourceMessageId = null;
                    op.ConfirmationCallbackDigest = null;
                }
            ),
            (
                "BothSourcesPresent",
                op =>
                {
                    op.ConfirmationSourceMessageId = Guid.NewGuid();
                    op.ConfirmationCallbackDigest = Enumerable.Repeat((byte)0x11, 32).ToArray();
                }
            ),
            (
                "EmptySourceMessageId",
                op =>
                {
                    op.ConfirmationSourceMessageId = Guid.Empty;
                    op.ConfirmationCallbackDigest = null;
                }
            ),
            (
                "ShortCallbackDigest",
                op =>
                {
                    op.ConfirmationSourceMessageId = null;
                    op.ConfirmationCallbackDigest = Enumerable.Repeat((byte)0x22, 31).ToArray();
                }
            ),
            (
                "LongCallbackDigest",
                op =>
                {
                    op.ConfirmationSourceMessageId = null;
                    op.ConfirmationCallbackDigest = Enumerable.Repeat((byte)0x22, 33).ToArray();
                }
            ),
        };

        foreach (var (name, mutate) in mutations)
        {
            var (uow, repo, confirmCmd, opId) = await SeedConfirmedReviseAsync();
            var op = uow.Operations.Single(o => o.Id == opId);
            mutate(op);
            var res = await repo.ReviseAsync(ownerId, confirmCmd);
            Assert.False(res.IsSuccess, $"Expected InvalidData for confirmation case {name}");
            Assert.Equal(CommandFailureKind.InvalidData, res.Error?.Kind);
            Assert.Equal("IdempotencyKey", res.Error?.Field);
            Assert.Equal(0, uow.SaveCalls);
            Assert.Equal(0, uow.CommitCalls);
            Assert.True(uow.LastTransaction!.RolledBackCleanly);
        }

        // E. Unconfirmed Record with ANY confirmation evidence column set -> InvalidData
        var recCmd = BrewMeasurementWriteRepositoryTests.PrepareRecord(
            "hist-unconf-ev",
            sessionId,
            4,
            new BrewObservationInput(
                "Density",
                1.050m,
                observedDate,
                "SG",
                "Hydrometer",
                ObservedTimeZone: "UTC",
                Stage: "PostBoil",
                FermentationContext: "BeforeAlcohol"
            )
        );
        var unconfMutations = new (string Name, Action<DomainOperationRow> Mutate)[]
        {
            ("HashOnUnconfirmed", op => op.ConfirmedPreviewHash = new string('a', 64)),
            ("ConfirmedAtOnUnconfirmed", op => op.ConfirmedAt = baseNow),
            ("ConfirmMsgOnUnconfirmed", op => op.ConfirmationSourceMessageId = Guid.NewGuid()),
            (
                "DigestOnUnconfirmed",
                op => op.ConfirmationCallbackDigest = Enumerable.Repeat((byte)0x11, 32).ToArray()
            ),
        };
        foreach (var (name, mutate) in unconfMutations)
        {
            var (uow, repo, initial) = await RecordInitialAsync(recCmd);
            mutate(uow.Operations.Single());
            uow.ResetCounters();
            var res = await repo.RecordAsync(ownerId, recCmd);
            AssertInvalidDataNoWrites(
                res,
                uow,
                initial.OperationId!.Value,
                $"unconfirmed case {name}"
            );
        }
    }

    [Fact]
    public async Task Replay_allows_unconfirmed_Record_with_regular_SourceMessageId_and_legacy_8A_confirmed_Revise_witness()
    {
        // 1. Unconfirmed Record with regular DomainOperationRow.SourceMessageId (NOT ConfirmationSourceMessageId) must replay cleanly
        var recCmd = BrewMeasurementWriteRepositoryTests.PrepareRecord(
            "hist-src-msg-ok",
            sessionId,
            4,
            new BrewObservationInput(
                "Density",
                1.050m,
                observedDate,
                "SG",
                "Hydrometer",
                ObservedTimeZone: "UTC",
                Stage: "PostBoil",
                FermentationContext: "BeforeAlcohol"
            )
        );
        var (recUow, recRepo, firstRec) = await RecordInitialAsync(recCmd);
        recUow.Operations.Single().SourceMessageId = Guid.NewGuid();
        var recReplay = await recRepo.RecordAsync(ownerId, recCmd);
        Assert.True(recReplay.IsSuccess, $"Expected clean replay: {recReplay.Error}");
        Assert.True(recReplay.Value!.WasReplayed);
        Assert.Equal(firstRec.RevisionId, recReplay.Value.RevisionId);
        Assert.Equal(0, recUow.SaveCalls);
        Assert.Equal(0, recUow.CommitCalls);

        // 2. Immutable synthetic legacy 8A confirmed Revise witness (commit a6ef7a0 wire format).
        //    Expected request hash independently computed via Python SHA-256 of BrewMeasurementRevise:v1 wire format:
        //    ad8aea6cbf56843f98a760d77f92c3b002d7ec70c41e50fc001da3f423278359
        //    Now verified against the ACTUAL ComputeReviseHash output before passing it into replay!
        const string legacyHash =
            "ad8aea6cbf56843f98a760d77f92c3b002d7ec70c41e50fc001da3f423278359";
        const string legacyPreviewHash =
            "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        var legOwner = Guid.Parse("0000008a-0000-0000-0000-000000000001");
        var legSession = Guid.Parse("0000008a-0000-0000-0000-000000000002");
        var legMeasurement = Guid.Parse("0000008a-0000-0000-0000-000000000003");
        var legRev1 = Guid.Parse("0000008a-0000-0000-0000-000000000004");
        var legOp = Guid.Parse("0000008a-0000-0000-0000-000000000005");
        var legRev2 = Guid.Parse("0000008a-0000-0000-0000-000000000006");
        var legCommittedAt = new DateTimeOffset(2026, 12, 14, 13, 30, 0, TimeSpan.Zero);

        var legAuditJson =
            "{\"schemaVersion\":1,\"brewSessionId\":\""
            + legSession.ToString("D")
            + "\",\"measurementId\":\""
            + legMeasurement.ToString("D")
            + "\",\"sessionConcurrencyVersion\":6,\"revisionId\":\""
            + legRev2.ToString("D")
            + "\",\"revisionNumber\":2,\"wasConfirmed\":true,\"confirmedPreviewHash\":\""
            + legacyPreviewHash
            + "\",\"observation\":{\"kind\":\"Density\",\"rawValue\":\"1.050\",\"rawUnit\":\"SG\",\"stage\":\"PostBoil\",\"stepId\":null,\"method\":\"Hydrometer\",\"deviceId\":null,\"deviceNameSnapshot\":null,\"temperatureC\":\"20.0\",\"observedOn\":\"2026-12-13\",\"observedAt\":null,\"observedTimeZone\":\"Europe/Minsk\",\"timePrecision\":\"Date\",\"fermentationContext\":\"BeforeAlcohol\",\"instrumentOffset\":null,\"instrumentOffsetUnit\":null,\"calibrationTemperatureC\":null,\"wortCorrectionFactor\":null,\"notes\":\"Legacy 8A confirmed OG revision\"}}";

        var legUow = new HistoryTestUnitOfWork();
        legUow.Operations.Add(
            new DomainOperationRow
            {
                Id = legOp,
                UserId = legOwner,
                Kind = "BrewMeasurementRevise",
                IdempotencyKey = "legacy-8a-rev-1",
                RequestHash = legacyHash,
                Status = InventoryOperationPersistence.OperationStatusCommitted,
                TargetSessionId = legSession,
                CommittedAt = legCommittedAt,
                ConfirmedPreviewHash = null,
                ConfirmedAt = null,
                ConfirmationSourceMessageId = null,
                ConfirmationCallbackDigest = null,
                CreatedAt = legCommittedAt,
                UpdatedAt = legCommittedAt,
                ConcurrencyVersion = 1L,
            }
        );
        legUow.AuditJsonByOperation[legOp] = (
            legMeasurement,
            "BrewMeasurementRevise",
            legAuditJson
        );
        legUow.Measurements.Add(
            new BrewMeasurementRow
            {
                Id = legMeasurement,
                UserId = legOwner,
                BrewSessionId = legSession,
                Kind = "Density",
                CurrentRevisionId = Guid.NewGuid(), // Points elsewhere (R3) to prove replay ignores current pointer
                CreatedAt = legCommittedAt.AddHours(-1),
                UpdatedAt = legCommittedAt,
                ConcurrencyVersion = 3L,
            }
        );
        legUow.Revisions.Add(
            new MeasurementRevisionRow
            {
                Id = legRev2,
                UserId = legOwner,
                MeasurementId = legMeasurement,
                BrewSessionId = legSession,
                RevisionNumber = 2,
                OperationId = legOp,
                RawValue = 1.050m,
                RawUnit = "SG",
                Stage = "PostBoil",
                Method = "Hydrometer",
                TemperatureC = 20.0m,
                ObservedOn = new DateOnly(2026, 12, 13),
                ObservedTimeZone = "Europe/Minsk",
                TimePrecision = "Date",
                FermentationContext = "BeforeAlcohol",
                IsVoid = false,
                Notes = "Legacy 8A confirmed OG revision",
                CreatedAt = legCommittedAt,
            }
        );

        var legCmd = new ReviseBrewMeasurementCommand(
            "legacy-8a-rev-1",
            legSession,
            5,
            legMeasurement,
            legRev1,
            new BrewObservationReplacement(
                "Density",
                1.050m,
                new DateOnly(2026, 12, 13),
                "SG",
                "Hydrometer",
                null,
                "Europe/Minsk",
                null,
                "PostBoil",
                null,
                "BeforeAlcohol",
                20.0m,
                "Legacy 8A confirmed OG revision"
            ),
            legacyPreviewHash
        );
        var computedLegacyHash = BrewMeasurementRequestHash.ComputeReviseHash(legCmd);
        Assert.Equal(legacyHash, computedLegacyHash);

        var legRepo = CreateRepo(
            legUow,
            new UnavailableBrewMeasurementConfirmationContext(),
            baseNow.AddDays(30)
        );
        var legPrepared = new PreparedReviseBrewMeasurement(legCmd, computedLegacyHash);

        var legReplay = await legRepo.ReviseAsync(legOwner, legPrepared);
        Assert.True(legReplay.IsSuccess, $"Legacy 8A replay failed: {legReplay.Error}");
        var val = legReplay.Value!;
        Assert.Equal(legSession, val.BrewSessionId);
        Assert.Equal(legMeasurement, val.MeasurementId);
        Assert.Equal(6, val.SessionConcurrencyVersion);
        Assert.True(val.Committed);
        Assert.True(val.WasReplayed);
        Assert.Equal(legOp, val.OperationId);
        Assert.Equal(legRev2, val.RevisionId);
        Assert.Equal(2, val.RevisionNumber);
        Assert.Equal(legCommittedAt, val.CommittedAt);
        Assert.Null(val.Preview);
        var snap = val.Observation;
        Assert.Equal("Density", snap.Kind);
        Assert.Equal(1.050m, snap.RawValue);
        Assert.Equal("SG", snap.RawUnit);
        Assert.Equal("PostBoil", snap.Stage);
        Assert.Null(snap.StepId);
        Assert.Equal("Hydrometer", snap.Method);
        Assert.Null(snap.DeviceId);
        Assert.Null(snap.DeviceNameSnapshot);
        Assert.Equal(20.0m, snap.TemperatureC);
        Assert.Equal(new DateOnly(2026, 12, 13), snap.ObservedOn);
        Assert.Null(snap.ObservedAt);
        Assert.Equal("Europe/Minsk", snap.ObservedTimeZone);
        Assert.Equal("Date", snap.TimePrecision);
        Assert.Equal("BeforeAlcohol", snap.FermentationContext);
        Assert.Null(snap.InstrumentOffset);
        Assert.Null(snap.InstrumentOffsetUnit);
        Assert.Null(snap.CalibrationTemperatureC);
        Assert.Null(snap.WortCorrectionFactor);
        Assert.Equal("Legacy 8A confirmed OG revision", snap.Notes);
        Assert.Equal(0, legUow.SaveCalls);
        Assert.Equal(0, legUow.CommitCalls);
    }

    [Fact]
    public async Task Replay_returns_R2_after_R3_with_equal_CreatedAt_and_changed_settings_device_and_expired_consent()
    {
        var (uow, repo, confirmR2Cmd, r2OpId) = await SeedConfirmedReviseAsync();
        var r2Rev = uow.Revisions.Single(r => r.OperationId == r2OpId);

        // Add R3 with the EXACT SAME CreatedAt as R2, bump measurement pointer, remove settings/selections/devices
        var r3Rev = CloneRevision(r2Rev, Guid.NewGuid(), revisionNumber: 3);
        r3Rev.RawValue = 1.045m;
        r3Rev.CreatedAt = r2Rev.CreatedAt;
        r3Rev.OperationId = Guid.NewGuid();
        uow.Revisions.Add(r3Rev);
        uow.Measurements.Single().CurrentRevisionId = r3Rev.Id;
        uow.Sessions.Clear();
        uow.Selections.Clear();
        uow.Settings.Clear();
        uow.Devices.Clear();
        uow.Equipment.Clear();

        var expiredRepo = CreateRepo(
            uow,
            new UnavailableBrewMeasurementConfirmationContext(),
            baseNow.AddDays(10)
        );
        uow.ResetCounters();
        var replay = await expiredRepo.ReviseAsync(ownerId, confirmR2Cmd);
        Assert.True(replay.IsSuccess, $"Expected R2 replay after R3: {replay.Error}");
        Assert.True(replay.Value!.WasReplayed);
        Assert.Equal(r2Rev.Id, replay.Value.RevisionId);
        Assert.Equal(2, replay.Value.RevisionNumber);
        Assert.Equal(r2Rev.RawValue, replay.Value.Observation.RawValue);
        Assert.Equal(0, uow.SaveCalls);
        Assert.Equal(0, uow.CommitCalls);
        Assert.Equal(0, uow.SessionTableQueries);
        Assert.Equal(0, uow.SelectionTableQueries);
        Assert.Equal(0, uow.SettingsTableQueries);
        Assert.Equal(0, uow.DeviceTableQueries);
    }

    [Fact]
    public async Task ReviseAsync_replay_enforces_confirmation_age_window_relative_to_CommittedAt_and_proves_zero_mutations_on_audit_corruption()
    {
        var (uow, _, confirmCmd, opId) = await SeedConfirmedReviseAsync();
        var op = uow.Operations.Single(o => o.Id == opId);
        var committedAt = op.CommittedAt!.Value;
        var monthLaterRepo = CreateRepo(
            uow,
            new UnavailableBrewMeasurementConfirmationContext(),
            committedAt.AddDays(35)
        );

        // Test both confirmation evidence forms: source message id and callback digest
        var evidenceModes = new (Guid? SourceMsg, byte[]? CallbackDigest)[]
        {
            (op.ConfirmationSourceMessageId ?? Guid.NewGuid(), null),
            (null, Enumerable.Repeat((byte)0x5A, 32).ToArray()),
        };

        foreach (var (sourceMsg, digest) in evidenceModes)
        {
            op.ConfirmationSourceMessageId = sourceMsg;
            op.ConfirmationCallbackDigest = digest;

            // 1. Exact 0 age -> valid even 35 days later
            op.ConfirmedAt = committedAt;
            uow.ResetCounters();
            var zeroAge = await monthLaterRepo.ReviseAsync(ownerId, confirmCmd);
            Assert.True(zeroAge.IsSuccess && zeroAge.Value!.WasReplayed);
            Assert.Equal(0, uow.AddCalls);
            Assert.Equal(0, uow.RemoveCalls);
            Assert.Equal(0, uow.SaveCalls);
            Assert.Equal(0, uow.CommitCalls);
            Assert.Equal(1, uow.RollbackCleanCalls);

            // 2. 29:59.999999 -> valid even 35 days later
            op.ConfirmedAt = committedAt - TimeSpan.FromMinutes(30) + TimeSpan.FromTicks(10);
            uow.ResetCounters();
            var maxValidAge = await monthLaterRepo.ReviseAsync(ownerId, confirmCmd);
            Assert.True(maxValidAge.IsSuccess && maxValidAge.Value!.WasReplayed);
            Assert.Equal(0, uow.AddCalls);
            Assert.Equal(0, uow.RemoveCalls);
            Assert.Equal(0, uow.SaveCalls);
            Assert.Equal(0, uow.CommitCalls);
            Assert.Equal(1, uow.RollbackCleanCalls);

            // 3. Exactly 30:00.000000 -> InvalidData("IdempotencyKey"), 0 writes, 1 clean rollback
            op.ConfirmedAt = committedAt - TimeSpan.FromMinutes(30);
            uow.ResetCounters();
            var exactThirty = await monthLaterRepo.ReviseAsync(ownerId, confirmCmd);
            Assert.False(exactThirty.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidData, exactThirty.Error?.Kind);
            Assert.Equal("IdempotencyKey", exactThirty.Error?.Field);
            Assert.Equal(0, uow.AddCalls);
            Assert.Equal(0, uow.RemoveCalls);
            Assert.Equal(0, uow.SaveCalls);
            Assert.Equal(0, uow.CommitCalls);
            Assert.Equal(1, uow.RollbackCleanCalls);

            // 4. > 30 minutes -> InvalidData("IdempotencyKey"), 0 writes, 1 clean rollback
            op.ConfirmedAt = committedAt - TimeSpan.FromMinutes(31);
            uow.ResetCounters();
            var overThirty = await monthLaterRepo.ReviseAsync(ownerId, confirmCmd);
            Assert.False(overThirty.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidData, overThirty.Error?.Kind);
            Assert.Equal("IdempotencyKey", overThirty.Error?.Field);
            Assert.Equal(0, uow.AddCalls);
            Assert.Equal(0, uow.RemoveCalls);
            Assert.Equal(0, uow.SaveCalls);
            Assert.Equal(0, uow.CommitCalls);
            Assert.Equal(1, uow.RollbackCleanCalls);

            // 5. Future ConfirmedAt > CommittedAt -> InvalidData("IdempotencyKey"), 0 writes, 1 clean rollback
            op.ConfirmedAt = committedAt + TimeSpan.FromTicks(10);
            uow.ResetCounters();
            var futureConf = await monthLaterRepo.ReviseAsync(ownerId, confirmCmd);
            Assert.False(futureConf.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidData, futureConf.Error?.Kind);
            Assert.Equal("IdempotencyKey", futureConf.Error?.Field);
            Assert.Equal(0, uow.AddCalls);
            Assert.Equal(0, uow.RemoveCalls);
            Assert.Equal(0, uow.SaveCalls);
            Assert.Equal(0, uow.CommitCalls);
            Assert.Equal(1, uow.RollbackCleanCalls);
        }

        // 6. Legacy 8A confirmed Revise (all confirmation columns empty) remains valid
        op.ConfirmedPreviewHash = null;
        op.ConfirmedAt = null;
        op.ConfirmationSourceMessageId = null;
        op.ConfirmationCallbackDigest = null;
        uow.ResetCounters();
        var legacyOk = await monthLaterRepo.ReviseAsync(ownerId, confirmCmd);
        Assert.True(legacyOk.IsSuccess && legacyOk.Value!.WasReplayed);
        Assert.Equal(0, uow.AddCalls);
        Assert.Equal(0, uow.RemoveCalls);
        Assert.Equal(0, uow.SaveCalls);
        Assert.Equal(0, uow.CommitCalls);
        Assert.Equal(1, uow.RollbackCleanCalls);

        // 7. RecordAsync (without confirmation) audit corruption -> InvalidData("IdempotencyKey"), 0 Add/Remove/Save/Commit, 1 clean rollback
        var recUow = new HistoryTestUnitOfWork();
        SeedSessionAndSettings(recUow, version: 2);
        var recRepo = CreateRepo(
            recUow,
            new UnavailableBrewMeasurementConfirmationContext(),
            baseNow
        );
        var recRawCmd = new RecordBrewMeasurementCommand(
            "rec-corrupt-1",
            sessionId,
            2,
            new BrewObservationInput(
                "Density",
                1.050m,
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
        var recCmd = new PreparedRecordBrewMeasurement(
            recRawCmd,
            BrewMeasurementRequestHash.ComputeRecordHash(recRawCmd)
        );
        var recFirst = await recRepo.RecordAsync(ownerId, recCmd);
        Assert.True(recFirst.IsSuccess);
        var recOpId = recFirst.Value!.OperationId!.Value;
        var origRecAudit = recUow.AuditJsonByOperation[recOpId];
        recUow.AuditJsonByOperation[recOpId] = (
            origRecAudit.EntityId,
            origRecAudit.Action,
            "{\"schemaVersion\":999}"
        );
        recUow.ResetCounters();
        var recCorrupt = await recRepo.RecordAsync(ownerId, recCmd);
        Assert.False(recCorrupt.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, recCorrupt.Error?.Kind);
        Assert.Equal("IdempotencyKey", recCorrupt.Error?.Field);
        Assert.Equal(0, recUow.AddCalls);
        Assert.Equal(0, recUow.RemoveCalls);
        Assert.Equal(0, recUow.SaveCalls);
        Assert.Equal(0, recUow.CommitCalls);
        Assert.Equal(1, recUow.RollbackCleanCalls);
    }

    [Fact]
    public async Task ReviseAsync_rejects_lagging_CurrentRevisionId_pointer_before_preview_and_write_for_unselected_and_selected_including_adjacent_void_and_gap()
    {
        var obs = new BrewObservationReplacement(
            "Density",
            1.048m,
            observedDate,
            "SG",
            "Hydrometer",
            null,
            "UTC",
            null,
            "PostBoil",
            null,
            "BeforeAlcohol",
            null,
            null
        );

        foreach (var selectedAsOg in new[] { false, true })
        {
            foreach (var isVoidLater in new[] { false, true })
            {
                foreach (var laterRevisionNumber in new[] { 2, 5 }) // adjacent occupied next number AND gap
                {
                    var uow = new HistoryTestUnitOfWork();
                    SeedSessionAndSettings(uow, version: 5);
                    var (m, r1) = SeedMeasurement(uow, 1.052m, "PostBoil", "BeforeAlcohol");
                    if (selectedAsOg)
                    {
                        uow.Selections.Add(
                            new BrewMeasurementSelectionRow
                            {
                                Id = Guid.NewGuid(),
                                UserId = ownerId,
                                BrewSessionId = sessionId,
                                Role = "OG",
                                MeasurementId = m.Id,
                                OperationId = r1.OperationId,
                                CreatedAt = baseNow,
                                UpdatedAt = baseNow,
                                ConcurrencyVersion = 1L,
                            }
                        );
                    }

                    var later = CloneRevision(r1, Guid.NewGuid(), laterRevisionNumber);
                    later.IsVoid = isVoidLater;
                    later.OperationId = Guid.NewGuid();
                    uow.Revisions.Add(later);

                    var repo = CreateRepo(uow, new UnavailableBrewMeasurementConfirmationContext());
                    var res = await repo.ReviseAsync(
                        ownerId,
                        BrewMeasurementWriteRepositoryTests.PrepareRevise(
                            $"lag-{selectedAsOg}-{isVoidLater}-{laterRevisionNumber}",
                            sessionId,
                            5,
                            m.Id,
                            r1.Id,
                            obs
                        )
                    );
                    Assert.False(
                        res.IsSuccess,
                        $"Expected InvalidData(CurrentRevisionId) for selected={selectedAsOg}, voidLater={isVoidLater}, laterRev={laterRevisionNumber}"
                    );
                    Assert.Equal(CommandFailureKind.InvalidData, res.Error?.Kind);
                    Assert.Equal("CurrentRevisionId", res.Error?.Field);
                    Assert.Equal(0, uow.SaveCalls);
                    Assert.Equal(0, uow.CommitCalls);
                    Assert.True(uow.LastTransaction!.RolledBackCleanly);
                }
            }
        }
    }

    [Fact]
    public async Task ReviseAsync_preserves_ExpectedCurrentRevisionId_priority_void_intMax_and_ignores_other_measurement_revision_numbers()
    {
        var obs = new BrewObservationReplacement(
            "Density",
            1.048m,
            observedDate,
            "SG",
            "Hydrometer",
            null,
            "UTC",
            null,
            "PostBoil",
            null,
            "BeforeAlcohol",
            null,
            null
        );

        // 1. Wrong ExpectedCurrentRevisionId keeps Conflict(ExpectedCurrentRevisionId) priority over lagging pointer
        {
            var uow = new HistoryTestUnitOfWork();
            SeedSessionAndSettings(uow, version: 5);
            var (m, r1) = SeedMeasurement(uow, 1.052m, "PostBoil", "BeforeAlcohol");
            uow.Revisions.Add(CloneRevision(r1, Guid.NewGuid(), revisionNumber: 3));
            var res = await CreateRepo(uow, new UnavailableBrewMeasurementConfirmationContext())
                .ReviseAsync(
                    ownerId,
                    BrewMeasurementWriteRepositoryTests.PrepareRevise(
                        "prio-expected",
                        sessionId,
                        5,
                        m.Id,
                        Guid.NewGuid(),
                        obs
                    )
                );
            Assert.Equal(CommandFailureKind.Conflict, res.Error?.Kind);
            Assert.Equal("ExpectedCurrentRevisionId", res.Error?.Field);
            Assert.Equal(0, uow.SaveCalls);
            Assert.Equal(0, uow.CommitCalls);
        }

        // 2. Void current revision returns Conflict(MeasurementId)
        {
            var uow = new HistoryTestUnitOfWork();
            SeedSessionAndSettings(uow, version: 5);
            var (m, r1) = SeedMeasurement(uow, 1.052m, "PostBoil", "BeforeAlcohol");
            r1.IsVoid = true;
            var res = await CreateRepo(uow, new UnavailableBrewMeasurementConfirmationContext())
                .ReviseAsync(
                    ownerId,
                    BrewMeasurementWriteRepositoryTests.PrepareRevise(
                        "current-void",
                        sessionId,
                        5,
                        m.Id,
                        r1.Id,
                        obs
                    )
                );
            Assert.False(res.IsSuccess);
            Assert.Equal(CommandFailureKind.Conflict, res.Error?.Kind);
            Assert.Equal("MeasurementId", res.Error?.Field);
            Assert.Equal(0, uow.SaveCalls);
            Assert.Equal(0, uow.CommitCalls);
            Assert.True(uow.LastTransaction!.RolledBackCleanly);
        }

        // 3. int.MaxValue current revision returns Conflict(MeasurementId)
        {
            var uow = new HistoryTestUnitOfWork();
            SeedSessionAndSettings(uow, version: 5);
            var (m, r1) = SeedMeasurement(uow, 1.052m, "PostBoil", "BeforeAlcohol");
            r1.RevisionNumber = int.MaxValue;
            var res = await CreateRepo(uow, new UnavailableBrewMeasurementConfirmationContext())
                .ReviseAsync(
                    ownerId,
                    BrewMeasurementWriteRepositoryTests.PrepareRevise(
                        "current-intmax",
                        sessionId,
                        5,
                        m.Id,
                        r1.Id,
                        obs
                    )
                );
            Assert.False(res.IsSuccess);
            Assert.Equal(CommandFailureKind.Conflict, res.Error?.Kind);
            Assert.Equal("MeasurementId", res.Error?.Field);
            Assert.Equal(0, uow.SaveCalls);
            Assert.Equal(0, uow.CommitCalls);
            Assert.True(uow.LastTransaction!.RolledBackCleanly);
        }

        // 4. Later revision on a DIFFERENT measurement must NOT interfere
        {
            var uow = new HistoryTestUnitOfWork();
            SeedSessionAndSettings(uow, version: 5);
            var (m1, r1) = SeedMeasurement(uow, 1.052m, "PostBoil", "BeforeAlcohol");
            var (_, otherR1) = SeedMeasurement(uow, 1.012m, "Fermentation", "AlcoholPresent");
            uow.Revisions.Add(CloneRevision(otherR1, Guid.NewGuid(), revisionNumber: 9));
            var res = await CreateRepo(uow, new UnavailableBrewMeasurementConfirmationContext())
                .ReviseAsync(
                    ownerId,
                    BrewMeasurementWriteRepositoryTests.PrepareRevise(
                        "other-meas-ok",
                        sessionId,
                        5,
                        m1.Id,
                        r1.Id,
                        obs
                    )
                );
            Assert.True(res.IsSuccess, $"Other measurement must not block revise: {res.Error}");
            Assert.Equal(2, res.Value!.RevisionNumber);
        }
    }

    [Fact]
    public async Task ReviseAsync_maps_uq_measurement_revision_revision_UniqueViolation_with_real_EfUnitOfWork_rollback_for_both_phases_without_masking_other_errors()
    {
        var obs = new BrewObservationReplacement(
            "Density",
            1.048m,
            observedDate,
            "SG",
            "Hydrometer",
            null,
            "UTC",
            null,
            "PostBoil",
            null,
            "BeforeAlcohol",
            null,
            null
        );
        var calcId = Guid.NewGuid();

        // 1. UniqueViolation on uq_measurement_revision_revision at Phase 1 and Phase 2 (selected OG with CurrentCalculationId)
        //    -> InvalidData(CurrentRevisionId), 1 rollback, 0 commits, ZERO committed mutations, R1 pointer/version/calcId intact
        foreach (var flushAt in new[] { 1, 2 })
        {
            var session = CreateTransactionalEfSession(selectedAsOg: true, calcId);
            var uow = new EfUnitOfWork(session, new FixedTimeProvider(baseNow));
            var confirmation = new TestBrewMeasurementConfirmationContext();
            var repo = CreateRepo(uow, confirmation);

            var mId = session.CommittedMeasurements.Single().Id;
            var r1Id = session.CommittedRevisions.Single().Id;

            var preview = await repo.ReviseAsync(
                ownerId,
                BrewMeasurementWriteRepositoryTests.PrepareRevise(
                    $"uq-rev-{flushAt}",
                    sessionId,
                    5,
                    mId,
                    r1Id,
                    obs
                )
            );
            Assert.True(preview.IsSuccess, $"Preview failed: {preview.Error}");
            session.ResetCounters();

            session.FlushFailureAt = flushAt;
            session.FlushFailure = CreateUniqueViolation("uq_measurement_revision_revision");
            confirmation.Current = new BrewMeasurementConfirmation(
                ownerId,
                "BrewMeasurementRevise",
                $"uq-rev-{flushAt}",
                sessionId,
                mId,
                preview.Value!.Preview!.PreviewHash,
                preview.Value.Preview.IssuedAtUtc,
                preview.Value.Preview.ExpiresAtUtc,
                baseNow,
                SourceMessageId: null,
                CallbackDigest: Enumerable.Repeat((byte)0x77, 32).ToArray()
            );

            var res = await repo.ReviseAsync(
                ownerId,
                BrewMeasurementWriteRepositoryTests.PrepareRevise(
                    $"uq-rev-{flushAt}",
                    sessionId,
                    5,
                    mId,
                    r1Id,
                    obs,
                    preview.Value.Preview.PreviewHash
                )
            );
            Assert.False(res.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidData, res.Error?.Kind);
            Assert.Equal("CurrentRevisionId", res.Error?.Field);
            Assert.Equal(1, session.BeginCount);
            Assert.Equal(flushAt, session.FlushCount);
            Assert.Equal(1, session.RollbackCount);
            Assert.Equal(0, session.CommitCount);
            Assert.Empty(session.CommittedOperations);
            Assert.Empty(session.CommittedEvents);
            Assert.Empty(session.CommittedAudits);
            Assert.Empty(session.CommittedCorrections);
            Assert.Single(session.CommittedRevisions);
            Assert.Equal(r1Id, session.CommittedMeasurements.Single().CurrentRevisionId);
            Assert.Equal(5L, session.CommittedSessions.Single().ConcurrencyVersion);
            Assert.Equal(calcId, session.CommittedSessions.Single().CurrentCalculationId);
        }

        // 2. Different UniqueViolation index must NOT be swallowed as CurrentRevisionId
        {
            var session = CreateTransactionalEfSession(selectedAsOg: false, calcId);
            session.FlushFailureAt = 1;
            var otherEx = CreateUniqueViolation("uq_some_other_index");
            session.FlushFailure = otherEx;
            var uow = new EfUnitOfWork(session, new FixedTimeProvider(baseNow));
            var repo = CreateRepo(uow, new UnavailableBrewMeasurementConfirmationContext());

            var mId = session.CommittedMeasurements.Single().Id;
            var r1Id = session.CommittedRevisions.Single().Id;
            var actual = await Assert.ThrowsAsync<DbUpdateException>(() =>
                repo.ReviseAsync(
                    ownerId,
                    BrewMeasurementWriteRepositoryTests.PrepareRevise(
                        "uq-other",
                        sessionId,
                        5,
                        mId,
                        r1Id,
                        obs
                    )
                )
            );
            Assert.Same(otherEx, actual);
            Assert.Equal(1, session.FlushCount);
            Assert.Equal(1, session.RollbackCount);
            Assert.Equal(0, session.CommitCount);
            Assert.Empty(session.CommittedOperations);
            Assert.Empty(session.CommittedEvents);
            Assert.Empty(session.CommittedAudits);
            Assert.Single(session.CommittedRevisions);
            Assert.Equal(r1Id, session.CommittedMeasurements.Single().CurrentRevisionId);
            Assert.Equal(5L, session.CommittedSessions.Single().ConcurrencyVersion);
            Assert.Equal(calcId, session.CommittedSessions.Single().CurrentCalculationId);
        }

        // 3. Normal selected revise succeeds: committed new rows, R2 pointer, single version advance, updated CurrentCalculationId
        {
            var session = CreateTransactionalEfSession(selectedAsOg: true, calcId);
            var uow = new EfUnitOfWork(session, new FixedTimeProvider(baseNow));
            var confirmation = new TestBrewMeasurementConfirmationContext();
            var repo = CreateRepo(uow, confirmation);

            var mId = session.CommittedMeasurements.Single().Id;
            var r1Id = session.CommittedRevisions.Single().Id;

            var preview = await repo.ReviseAsync(
                ownerId,
                BrewMeasurementWriteRepositoryTests.PrepareRevise(
                    "uq-normal",
                    sessionId,
                    5,
                    mId,
                    r1Id,
                    obs
                )
            );
            Assert.True(preview.IsSuccess, $"Preview failed: {preview.Error}");
            session.ResetCounters();

            confirmation.Current = new BrewMeasurementConfirmation(
                ownerId,
                "BrewMeasurementRevise",
                "uq-normal",
                sessionId,
                mId,
                preview.Value!.Preview!.PreviewHash,
                preview.Value.Preview.IssuedAtUtc,
                preview.Value.Preview.ExpiresAtUtc,
                baseNow,
                SourceMessageId: null,
                CallbackDigest: Enumerable.Repeat((byte)0x88, 32).ToArray()
            );

            var res = await repo.ReviseAsync(
                ownerId,
                BrewMeasurementWriteRepositoryTests.PrepareRevise(
                    "uq-normal",
                    sessionId,
                    5,
                    mId,
                    r1Id,
                    obs,
                    preview.Value.Preview.PreviewHash
                )
            );
            Assert.True(res.IsSuccess, $"Normal revise failed: {res.Error}");
            Assert.Equal(2, res.Value!.RevisionNumber);
            Assert.Equal(1, session.BeginCount);
            Assert.Equal(5, session.FlushCount); // Phase 1 + Phase 2 + AutoRecalc Phase 2 + AutoRecalc Phase 3 + EfUnitOfWork commit flush
            Assert.Equal(1, session.CommitCount);
            Assert.Equal(0, session.RollbackCount);
            Assert.Single(session.CommittedOperations);
            Assert.Single(session.CommittedEvents);
            Assert.Single(session.CommittedAudits, a => a.EntityKind == "BrewMeasurement");
            var corrLink = Assert.Single(
                session.CommittedAudits,
                a => a.EntityKind == BrewMeasurementCorrectionAuditLinks.EntityKind
            );
            Assert.Single(session.CommittedCorrections);
            Assert.Equal(session.CommittedCorrections.Single().Id, corrLink.EntityId);
            Assert.Equal(res.Value.OperationId, corrLink.OperationId);
            Assert.Equal(2, session.CommittedRevisions.Count);
            Assert.Equal(
                res.Value.RevisionId,
                session.CommittedMeasurements.Single().CurrentRevisionId
            );
            Assert.Equal(6L, session.CommittedSessions.Single().ConcurrencyVersion);
            Assert.NotNull(session.CommittedSessions.Single().CurrentCalculationId);
            Assert.NotEqual(calcId, session.CommittedSessions.Single().CurrentCalculationId);
        }
    }

    private static DbUpdateException CreateUniqueViolation(string constraintName)
    {
        var pg = new PostgresException(
            messageText: "duplicate key value violates unique constraint",
            severity: "ERROR",
            invariantSeverity: "ERROR",
            sqlState: PostgresErrorCodes.UniqueViolation,
            detail: null,
            hint: null,
            position: 0,
            internalPosition: 0,
            internalQuery: null,
            where: null,
            schemaName: "public",
            tableName: "measurement_revision",
            columnName: null,
            dataTypeName: null,
            constraintName: constraintName,
            file: null,
            line: null,
            routine: null
        );
        return new DbUpdateException("unique violation", pg);
    }

    private static async Task<(
        HistoryTestUnitOfWork Uow,
        BrewMeasurementWriteRepository Repo,
        BrewBotApp.Application.BrewMeasurements.Models.Results.BrewMeasurementWriteResult First
    )> RecordInitialAsync(PreparedRecordBrewMeasurement prepared)
    {
        var uow = new HistoryTestUnitOfWork();
        SeedSessionAndSettings(uow, version: 4);
        var repo = CreateRepo(uow, new UnavailableBrewMeasurementConfirmationContext());
        var first = await repo.RecordAsync(ownerId, prepared);
        Assert.True(first.IsSuccess, $"Initial Record failed: {first.Error}");
        uow.ResetCounters();
        return (uow, repo, first.Value!);
    }

    private static async Task<(
        HistoryTestUnitOfWork Uow,
        BrewMeasurementWriteRepository Repo,
        PreparedReviseBrewMeasurement ConfirmCmd,
        Guid OpId
    )> SeedConfirmedReviseAsync()
    {
        var uow = new HistoryTestUnitOfWork();
        SeedSessionAndSettings(uow, version: 4);
        var confirmation = new TestBrewMeasurementConfirmationContext();
        var repo = CreateRepo(uow, confirmation);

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
            BrewMeasurementWriteRepositoryTests.PrepareRecord("seed-rec", sessionId, 4, obs1)
        );
        Assert.True(rec.IsSuccess);
        var mId = rec.Value!.MeasurementId;
        var r1Id = rec.Value.RevisionId!.Value;

        uow.Selections.Add(
            new BrewMeasurementSelectionRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                Role = "OG",
                MeasurementId = mId,
                OperationId = rec.Value.OperationId!.Value,
                CreatedAt = baseNow,
                UpdatedAt = baseNow,
                ConcurrencyVersion = 1L,
            }
        );

        var obs2 = BrewMeasurementWriteRepositoryTests.ToReplacement(
            obs1 with
            {
                RawValue = 1.050m,
            }
        );
        var prev = await repo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "seed-rev-2",
                sessionId,
                5,
                mId,
                r1Id,
                obs2
            )
        );
        Assert.True(prev.IsSuccess);

        confirmation.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementRevise",
            "seed-rev-2",
            sessionId,
            mId,
            prev.Value!.Preview!.PreviewHash,
            prev.Value.Preview.IssuedAtUtc,
            prev.Value.Preview.ExpiresAtUtc,
            baseNow,
            SourceMessageId: null,
            CallbackDigest: Enumerable.Repeat((byte)0x33, 32).ToArray()
        );
        var confirmCmd = BrewMeasurementWriteRepositoryTests.PrepareRevise(
            "seed-rev-2",
            sessionId,
            5,
            mId,
            r1Id,
            obs2,
            prev.Value.Preview.PreviewHash
        );
        var r2 = await repo.ReviseAsync(ownerId, confirmCmd);
        Assert.True(r2.IsSuccess, $"Initial confirmed Revise failed: {r2.Error}");
        confirmation.Current = null;
        uow.ResetCounters();
        return (uow, repo, confirmCmd, r2.Value!.OperationId!.Value);
    }

    private static BrewMeasurementWriteRepository CreateRepo(
        IUnitOfWork uow,
        IBrewMeasurementConfirmationContext confirmation,
        DateTimeOffset? now = null
    )
    {
        var db = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(now ?? baseNow);
        return new(
            uow,
            db,
            confirmation,
            BrewMeasurementWriteRepositoryTests.CreateRealCorrectionService(),
            BrewMeasurementWriteRepositoryTests.CreateRealAutoRecalculator(uow, db),
            new FixedTimeProvider(now ?? baseNow)
        );
    }

    private static void AssertInvalidDataNoWrites(
        CommandResult<BrewBotApp.Application.BrewMeasurements.Models.Results.BrewMeasurementWriteResult> res,
        HistoryTestUnitOfWork uow,
        Guid expectedOpId,
        string? context = null
    )
    {
        Assert.False(
            res.IsSuccess,
            context is null
                ? $"Expected InvalidData for op {expectedOpId}"
                : $"Expected InvalidData for {context} (op {expectedOpId})"
        );
        Assert.Equal(CommandFailureKind.InvalidData, res.Error?.Kind);
        Assert.Equal("IdempotencyKey", res.Error?.Field);
        Assert.Equal(0, uow.AddCalls);
        Assert.Equal(0, uow.RemoveCalls);
        Assert.Equal(0, uow.SaveCalls);
        Assert.Equal(0, uow.CommitCalls);
        Assert.Equal(1, uow.RollbackCleanCalls);
        Assert.True(uow.LastTransaction!.RolledBackCleanly);
    }

    private static void SeedSessionAndSettings(HistoryTestUnitOfWork uow, long version)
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
                NameSnapshot = "Test Plan",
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
        uow.Settings.Add(
            new UserSettingsRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                TimeZone = "Europe/Minsk",
                Language = "ru",
                UnitSystem = "Metric",
                DensityUnit = "SG",
                DensityMethod = "Hydrometer",
                RepeatSeconds = 300,
                CreatedAt = baseNow.AddDays(-10),
                UpdatedAt = baseNow.AddDays(-10),
                ConcurrencyVersion = 1L,
            }
        );
    }

    private static (
        BrewMeasurementRow Measurement,
        MeasurementRevisionRow Revision
    ) SeedMeasurement(HistoryTestUnitOfWork uow, decimal sg, string stage, string context)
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
            RawValue = sg,
            RawUnit = "SG",
            Stage = stage,
            Method = "Hydrometer",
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

    private static MeasurementRevisionRow CloneRevision(
        MeasurementRevisionRow source,
        Guid newId,
        int revisionNumber
    ) =>
        new()
        {
            Id = newId,
            UserId = source.UserId,
            MeasurementId = source.MeasurementId,
            BrewSessionId = source.BrewSessionId,
            RevisionNumber = revisionNumber,
            OperationId = source.OperationId,
            RawValue = source.RawValue,
            RawUnit = source.RawUnit,
            Stage = source.Stage,
            StepId = source.StepId,
            Method = source.Method,
            DeviceId = source.DeviceId,
            DeviceNameSnapshot = source.DeviceNameSnapshot,
            TemperatureC = source.TemperatureC,
            ObservedOn = source.ObservedOn,
            ObservedAt = source.ObservedAt,
            ObservedTimeZone = source.ObservedTimeZone,
            TimePrecision = source.TimePrecision,
            FermentationContext = source.FermentationContext,
            InstrumentOffset = source.InstrumentOffset,
            InstrumentOffsetUnit = source.InstrumentOffsetUnit,
            CalibrationTemperatureC = source.CalibrationTemperatureC,
            WortCorrectionFactor = source.WortCorrectionFactor,
            IsVoid = source.IsVoid,
            Notes = source.Notes,
            CreatedAt = source.CreatedAt,
        };

    private static TransactionalEfSession CreateTransactionalEfSession(
        bool selectedAsOg,
        Guid? currentCalculationId
    )
    {
        var mId = Guid.NewGuid();
        var rId = Guid.NewGuid();
        var opId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        var planRevisionId = Guid.NewGuid();
        var planRow = new BrewPlanRow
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
            CreatedAt = baseNow.AddDays(-2),
            UpdatedAt = baseNow.AddDays(-2),
            ConcurrencyVersion = 1L,
        };
        var planRevRow = new BrewPlanRevisionRow
        {
            Id = planRevisionId,
            UserId = ownerId,
            BrewPlanId = planId,
            SourceRecipeVersionId = Guid.NewGuid(),
            RevisionNumber = 1,
            NameSnapshot = "Test Plan",
            TargetVolumeMl = 20_000m,
            CreatedAt = baseNow.AddDays(-2),
        };
        var sessionRow = new BrewSessionRow
        {
            Id = sessionId,
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = planRevisionId,
            Status = "Fermenting",
            CurrentCalculationId = currentCalculationId,
            StartedAt = baseNow.AddDays(-2),
            CreatedAt = baseNow.AddDays(-2),
            UpdatedAt = baseNow.AddDays(-1),
            ConcurrencyVersion = 5L,
        };
        var calculations = new List<BrewCalculationRow>();
        if (currentCalculationId.HasValue)
        {
            calculations.Add(
                new BrewCalculationRow
                {
                    Id = currentCalculationId.Value,
                    UserId = ownerId,
                    BrewPlanId = planId,
                    PlanRevisionId = planRevisionId,
                    BrewSessionId = sessionId,
                    Scope = "ActualForecast",
                    PlanVersion = 1L,
                    SessionVersion = 5L,
                    EngineVersion = "1.0.0",
                    EfficiencySource = "Unknown",
                    MissingInputCodes = [],
                    CreatedAt = baseNow.AddDays(-1),
                }
            );
        }
        var measurementRow = new BrewMeasurementRow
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
        var revisionRow = new MeasurementRevisionRow
        {
            Id = rId,
            UserId = ownerId,
            MeasurementId = mId,
            BrewSessionId = sessionId,
            RevisionNumber = 1,
            OperationId = opId,
            RawValue = 1.052m,
            RawUnit = "SG",
            Stage = "PostBoil",
            Method = "Hydrometer",
            ObservedOn = observedDate,
            ObservedTimeZone = "UTC",
            TimePrecision = "Date",
            FermentationContext = "BeforeAlcohol",
            IsVoid = false,
            CreatedAt = baseNow.AddHours(-1),
        };
        var selections = new List<BrewMeasurementSelectionRow>();
        if (selectedAsOg)
        {
            selections.Add(
                new BrewMeasurementSelectionRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    BrewSessionId = sessionId,
                    Role = "OG",
                    MeasurementId = mId,
                    OperationId = opId,
                    CreatedAt = baseNow.AddHours(-1),
                    UpdatedAt = baseNow.AddHours(-1),
                    ConcurrencyVersion = 1L,
                }
            );
        }

        return new TransactionalEfSession(
            [planRow],
            [planRevRow],
            calculations,
            [sessionRow],
            [measurementRow],
            [revisionRow],
            selections
        );
    }

    private sealed class HistoryTestUnitOfWork : IUnitOfWork
    {
        public List<DomainOperationRow> Operations { get; } = [];
        public Dictionary<
            Guid,
            (Guid EntityId, string Action, string Json)
        > AuditJsonByOperation { get; } = [];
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

        public int SaveCalls { get; private set; }
        public int CommitCalls { get; private set; }
        public int AddCalls { get; private set; }
        public int RemoveCalls { get; private set; }
        public int RollbackCleanCalls { get; private set; }
        public int SessionTableQueries { get; private set; }
        public int SelectionTableQueries { get; private set; }
        public int SettingsTableQueries { get; private set; }
        public int DeviceTableQueries { get; private set; }
        public TrackingTransaction? LastTransaction { get; private set; }

        public void ResetCounters()
        {
            this.SaveCalls = 0;
            this.CommitCalls = 0;
            this.AddCalls = 0;
            this.RemoveCalls = 0;
            this.RollbackCleanCalls = 0;
            this.SessionTableQueries = 0;
            this.SelectionTableQueries = 0;
            this.SettingsTableQueries = 0;
            this.DeviceTableQueries = 0;
        }

        public IRepository<TEntity> GetRepository<TEntity>()
            where TEntity : class => throw new NotSupportedException();

        public List<DomainAuditRow> CorrectionAuditLinks { get; } = [];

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
                // Materialize a fresh JsonDocument per query so disposing in finally never breaks subsequent reads
                var fresh = this
                    .AuditJsonByOperation.Select(kv => new DomainAuditRow
                    {
                        Id = Guid.NewGuid(),
                        UserId =
                            this.Operations.SingleOrDefault(o => o.Id == kv.Key)?.UserId ?? ownerId,
                        OperationId = kv.Key,
                        EntityKind = "BrewMeasurement",
                        EntityId = kv.Value.EntityId,
                        Action = kv.Value.Action,
                        Details = JsonDocument.Parse(kv.Value.Json),
                        CreatedAt = baseNow,
                    })
                    .Concat(this.CorrectionAuditLinks)
                    .ToList();
                return (IQueryable<TEntity>)new TestAsyncEnumerable<DomainAuditRow>(fresh);
            }

            if (typeof(TEntity) == typeof(BrewSessionRow))
            {
                this.SessionTableQueries++;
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
                this.SettingsTableQueries++;
                return (IQueryable<TEntity>)new TestAsyncEnumerable<UserSettingsRow>(this.Settings);
            }

            if (typeof(TEntity) == typeof(MeasurementDeviceRow))
            {
                this.DeviceTableQueries++;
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
                this.SelectionTableQueries++;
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
            this.AddCalls++;
            switch (entity)
            {
                case DomainOperationRow op:
                    this.Operations.Add(op);
                    break;
                case DomainAuditRow audit
                    when string.Equals(
                        audit.EntityKind,
                        BrewMeasurementCorrectionAuditLinks.EntityKind,
                        StringComparison.Ordinal
                    ):
                    this.CorrectionAuditLinks.Add(audit);
                    break;
                case DomainAuditRow audit:
                    this.AuditJsonByOperation[audit.OperationId] = (
                        audit.EntityId,
                        audit.Action,
                        audit.Details!.RootElement.GetRawText()
                    );
                    audit.Details.Dispose();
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
            foreach (var e in entities)
            {
                this.Add(e);
            }
        }

        public void Remove<TEntity>(TEntity entity)
            where TEntity : class
        {
            this.RemoveCalls++;
            if (entity is BrewMeasurementSelectionRow sel)
            {
                this.Selections.Remove(sel);
                return;
            }

            throw new NotSupportedException();
        }

        public void RemoveRange<TEntity>(IEnumerable<TEntity> entities)
            where TEntity : class
        {
            this.RemoveCalls++;
            throw new NotSupportedException();
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            this.SaveCalls++;
            return Task.CompletedTask;
        }

        public Task<IUnitOfWorkTransaction> BeginTransactionAsync(
            CancellationToken cancellationToken = default
        )
        {
            var tx = new TrackingTransaction(
                () => this.CommitCalls++,
                () => this.RollbackCleanCalls++
            );
            this.LastTransaction = tx;
            return Task.FromResult<IUnitOfWorkTransaction>(tx);
        }

        public Task<T> ExecuteAsync<T>(
            Func<IUnitOfWorkScope, CancellationToken, Task<T>> action,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class TrackingTransaction(Action onCommit, Action onRollbackClean)
        : IUnitOfWorkTransaction
    {
        public bool RolledBackCleanly { get; private set; }
        public bool SessionVersionBumped { get; set; }

        public Task CommitAsync(CancellationToken cancellationToken = default)
        {
            onCommit();
            return Task.CompletedTask;
        }

        public Task RollbackCleanAsync(CancellationToken cancellationToken = default)
        {
            this.RolledBackCleanly = true;
            onRollbackClean();
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    /// <summary>
    /// In-memory transactional model separating committed snapshots (cloned by value) from working state.
    /// Does not execute PostgreSQL SQL; models Begin/Flush/Commit/Rollback atomicity boundaries.
    /// </summary>
    private sealed class TransactionalEfSession : IUnitOfWorkSession
    {
        private readonly List<DomainOperationRow> committedOperations = [];
        private readonly List<DomainAuditRow> committedAudits = [];
        private readonly List<BrewPlanRow> committedPlans;
        private readonly List<BrewPlanRevisionRow> committedPlanRevisions;
        private readonly List<BrewCalculationRow> committedCalculations;
        private readonly List<CalculationMeasurementInputRow> committedCalcMeasurementInputs = [];
        private readonly List<CalculationUsageInputRow> committedCalcUsageInputs = [];
        private readonly List<BrewSessionRow> committedSessions;
        private readonly List<BrewMeasurementRow> committedMeasurements;
        private readonly List<MeasurementRevisionRow> committedRevisions;
        private readonly List<BrewMeasurementSelectionRow> committedSelections;
        private readonly List<MeasurementCorrectionRow> committedCorrections = [];
        private readonly List<BrewEventRow> committedEvents = [];

        private List<DomainOperationRow> workingOperations = [];
        private List<DomainAuditRow> workingAudits = [];
        private List<BrewCalculationRow> workingCalculations = [];
        private List<CalculationMeasurementInputRow> workingCalcMeasurementInputs = [];
        private List<CalculationUsageInputRow> workingCalcUsageInputs = [];
        private List<BrewSessionRow> workingSessions = [];
        private List<BrewMeasurementRow> workingMeasurements = [];
        private List<MeasurementRevisionRow> workingRevisions = [];
        private List<BrewMeasurementSelectionRow> workingSelections = [];
        private List<MeasurementCorrectionRow> workingCorrections = [];
        private List<BrewEventRow> workingEvents = [];

        public IReadOnlyList<DomainOperationRow> CommittedOperations => this.committedOperations;
        public IReadOnlyList<DomainAuditRow> CommittedAudits => this.committedAudits;
        public IReadOnlyList<BrewSessionRow> CommittedSessions => this.committedSessions;
        public IReadOnlyList<BrewMeasurementRow> CommittedMeasurements =>
            this.committedMeasurements;
        public IReadOnlyList<MeasurementRevisionRow> CommittedRevisions => this.committedRevisions;
        public IReadOnlyList<MeasurementCorrectionRow> CommittedCorrections =>
            this.committedCorrections;
        public IReadOnlyList<BrewEventRow> CommittedEvents => this.committedEvents;

        public bool HasQueryFault { get; set; }
        public bool HasPendingChanges { get; private set; }
        public int FlushFailureAt { get; set; }
        public Exception? FlushFailure { get; set; }
        public int BeginCount { get; private set; }
        public int FlushCount { get; private set; }
        public int CommitCount { get; private set; }
        public int RollbackCount { get; private set; }

        public TransactionalEfSession(
            IEnumerable<BrewPlanRow> plans,
            IEnumerable<BrewPlanRevisionRow> planRevisions,
            IEnumerable<BrewCalculationRow> calculations,
            IEnumerable<BrewSessionRow> sessions,
            IEnumerable<BrewMeasurementRow> measurements,
            IEnumerable<MeasurementRevisionRow> revisions,
            IEnumerable<BrewMeasurementSelectionRow> selections
        )
        {
            this.committedPlans = plans.ToList();
            this.committedPlanRevisions = planRevisions.ToList();
            this.committedCalculations = calculations.Select(CloneCalculation).ToList();
            this.committedSessions = sessions.Select(CloneSession).ToList();
            this.committedMeasurements = measurements.Select(CloneMeasurement).ToList();
            this.committedRevisions = revisions
                .Select(r => CloneRevision(r, r.Id, r.RevisionNumber))
                .ToList();
            this.committedSelections = selections.Select(CloneSelection).ToList();
            this.ResetWorkingFromCommitted();
        }

        public void ResetCounters()
        {
            this.BeginCount = 0;
            this.FlushCount = 0;
            this.CommitCount = 0;
            this.RollbackCount = 0;
        }

        public IQueryable<T> GetTable<T>()
            where T : class
        {
            if (typeof(T) == typeof(DomainOperationRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<DomainOperationRow>(this.workingOperations);
            }

            if (typeof(T) == typeof(DomainAuditRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<DomainAuditRow>(this.workingAudits);
            }

            if (typeof(T) == typeof(BrewSessionRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<BrewSessionRow>(this.workingSessions);
            }

            if (typeof(T) == typeof(BrewMeasurementRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewMeasurementRow>(this.workingMeasurements);
            }

            if (typeof(T) == typeof(MeasurementRevisionRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<MeasurementRevisionRow>(this.workingRevisions);
            }

            if (typeof(T) == typeof(BrewMeasurementSelectionRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewMeasurementSelectionRow>(this.workingSelections);
            }

            if (typeof(T) == typeof(MeasurementCorrectionRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<MeasurementCorrectionRow>(this.workingCorrections);
            }

            if (typeof(T) == typeof(BrewEventRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<BrewEventRow>(this.workingEvents);
            }

            if (typeof(T) == typeof(BrewSessionStepRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<BrewSessionStepRow>([]);
            }

            if (typeof(T) == typeof(UserSettingsRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<UserSettingsRow>([]);
            }

            if (typeof(T) == typeof(MeasurementDeviceRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<MeasurementDeviceRow>([]);
            }

            if (typeof(T) == typeof(EquipmentRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<EquipmentRow>([]);
            }

            if (typeof(T) == typeof(ConversationMessageRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<ConversationMessageRow>([]);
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
                    new TestAsyncEnumerable<BrewCalculationRow>(this.workingCalculations);
            }

            if (typeof(T) == typeof(CalculationMeasurementInputRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<CalculationMeasurementInputRow>(
                        this.workingCalcMeasurementInputs
                    );
            }

            if (typeof(T) == typeof(CalculationUsageInputRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<CalculationUsageInputRow>(this.workingCalcUsageInputs);
            }

            throw new NotSupportedException($"Unexpected table {typeof(T).Name}");
        }

        public void Add<T>(T entity)
            where T : class
        {
            this.HasPendingChanges = true;
            switch (entity)
            {
                case DomainOperationRow op:
                    this.workingOperations.Add(CloneOperation(op));
                    break;
                case DomainAuditRow a:
                    this.workingAudits.Add(CloneAudit(a));
                    break;
                case BrewMeasurementRow m:
                    this.workingMeasurements.Add(CloneMeasurement(m));
                    break;
                case MeasurementRevisionRow r:
                    this.workingRevisions.Add(CloneRevision(r, r.Id, r.RevisionNumber));
                    break;
                case BrewMeasurementSelectionRow s:
                    this.workingSelections.Add(CloneSelection(s));
                    break;
                case MeasurementCorrectionRow c:
                    this.workingCorrections.Add(CloneCorrection(c));
                    break;
                case BrewEventRow e:
                    this.workingEvents.Add(CloneEvent(e));
                    break;
                case BrewCalculationRow calc:
                    this.workingCalculations.Add(CloneCalculation(calc));
                    break;
                case CalculationMeasurementInputRow mi:
                    this.workingCalcMeasurementInputs.Add(CloneCalculationMeasurementInput(mi));
                    break;
                case CalculationUsageInputRow ui:
                    this.workingCalcUsageInputs.Add(CloneCalculationUsageInput(ui));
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
            where T : class => throw new NotSupportedException();

        public void RemoveRange<T>(IReadOnlyCollection<T> entities)
            where T : class => throw new NotSupportedException();

        public Task BeginAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            this.BeginCount++;
            this.ResetWorkingFromCommitted();
            return Task.CompletedTask;
        }

        public Task FlushAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            this.FlushCount++;
            if (this.FlushFailure is not null && this.FlushCount == this.FlushFailureAt)
            {
                throw this.FlushFailure;
            }

            this.HasPendingChanges = false;
            return Task.CompletedTask;
        }

        public Task CommitAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            this.CommitCount++;
            ReplaceList(this.committedOperations, this.workingOperations, CloneOperation);
            ReplaceList(this.committedAudits, this.workingAudits, CloneAudit);
            ReplaceList(this.committedCalculations, this.workingCalculations, CloneCalculation);
            ReplaceList(
                this.committedCalcMeasurementInputs,
                this.workingCalcMeasurementInputs,
                CloneCalculationMeasurementInput
            );
            ReplaceList(
                this.committedCalcUsageInputs,
                this.workingCalcUsageInputs,
                CloneCalculationUsageInput
            );
            ReplaceList(this.committedSessions, this.workingSessions, CloneSession);
            ReplaceList(this.committedMeasurements, this.workingMeasurements, CloneMeasurement);
            ReplaceList(
                this.committedRevisions,
                this.workingRevisions,
                r => CloneRevision(r, r.Id, r.RevisionNumber)
            );
            ReplaceList(this.committedSelections, this.workingSelections, CloneSelection);
            ReplaceList(this.committedCorrections, this.workingCorrections, CloneCorrection);
            ReplaceList(this.committedEvents, this.workingEvents, CloneEvent);
            this.HasPendingChanges = false;
            return Task.CompletedTask;
        }

        public Task RollbackAsync(CancellationToken cancellationToken)
        {
            this.RollbackCount++;
            this.ResetWorkingFromCommitted();
            this.HasPendingChanges = false;
            return Task.CompletedTask;
        }

        public Task DisposeTransactionAsync(CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        private void ResetWorkingFromCommitted()
        {
            this.workingOperations = this.committedOperations.Select(CloneOperation).ToList();
            this.workingAudits = this.committedAudits.Select(CloneAudit).ToList();
            this.workingCalculations = this.committedCalculations.Select(CloneCalculation).ToList();
            this.workingCalcMeasurementInputs = this
                .committedCalcMeasurementInputs.Select(CloneCalculationMeasurementInput)
                .ToList();
            this.workingCalcUsageInputs = this
                .committedCalcUsageInputs.Select(CloneCalculationUsageInput)
                .ToList();
            this.workingSessions = this.committedSessions.Select(CloneSession).ToList();
            this.workingMeasurements = this.committedMeasurements.Select(CloneMeasurement).ToList();
            this.workingRevisions = this
                .committedRevisions.Select(r => CloneRevision(r, r.Id, r.RevisionNumber))
                .ToList();
            this.workingSelections = this.committedSelections.Select(CloneSelection).ToList();
            this.workingCorrections = this.committedCorrections.Select(CloneCorrection).ToList();
            this.workingEvents = this.committedEvents.Select(CloneEvent).ToList();
        }

        private static void ReplaceList<T>(List<T> target, List<T> source, Func<T, T> clone)
        {
            target.Clear();
            target.AddRange(source.Select(clone));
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

        private static BrewMeasurementRow CloneMeasurement(BrewMeasurementRow m) =>
            new()
            {
                Id = m.Id,
                UserId = m.UserId,
                BrewSessionId = m.BrewSessionId,
                Kind = m.Kind,
                CurrentRevisionId = m.CurrentRevisionId,
                CreatedAt = m.CreatedAt,
                UpdatedAt = m.UpdatedAt,
                ConcurrencyVersion = m.ConcurrencyVersion,
            };

        private static BrewMeasurementSelectionRow CloneSelection(BrewMeasurementSelectionRow s) =>
            new()
            {
                Id = s.Id,
                UserId = s.UserId,
                BrewSessionId = s.BrewSessionId,
                Role = s.Role,
                MeasurementId = s.MeasurementId,
                OperationId = s.OperationId,
                CreatedAt = s.CreatedAt,
                UpdatedAt = s.UpdatedAt,
                ConcurrencyVersion = s.ConcurrencyVersion,
            };

        private static DomainOperationRow CloneOperation(DomainOperationRow o) =>
            new()
            {
                Id = o.Id,
                UserId = o.UserId,
                Kind = o.Kind,
                IdempotencyKey = o.IdempotencyKey,
                RequestHash = o.RequestHash,
                Status = o.Status,
                SourceMessageId = o.SourceMessageId,
                TargetSessionId = o.TargetSessionId,
                CommittedAt = o.CommittedAt,
                ConfirmedPreviewHash = o.ConfirmedPreviewHash,
                ConfirmedAt = o.ConfirmedAt,
                ConfirmationSourceMessageId = o.ConfirmationSourceMessageId,
                ConfirmationCallbackDigest = o.ConfirmationCallbackDigest?.ToArray(),
                CreatedAt = o.CreatedAt,
                UpdatedAt = o.UpdatedAt,
                ConcurrencyVersion = o.ConcurrencyVersion,
            };

        private static DomainAuditRow CloneAudit(DomainAuditRow a) =>
            new()
            {
                Id = a.Id,
                UserId = a.UserId,
                OperationId = a.OperationId,
                EntityKind = a.EntityKind,
                EntityId = a.EntityId,
                Action = a.Action,
                Details = a.Details is null
                    ? null
                    : JsonDocument.Parse(a.Details.RootElement.GetRawText()),
                CreatedAt = a.CreatedAt,
            };

        private static MeasurementCorrectionRow CloneCorrection(MeasurementCorrectionRow c) =>
            new()
            {
                Id = c.Id,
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

        private static BrewEventRow CloneEvent(BrewEventRow e) =>
            new()
            {
                Id = e.Id,
                UserId = e.UserId,
                BrewSessionId = e.BrewSessionId,
                OperationId = e.OperationId,
                Kind = e.Kind,
                OccurredAt = e.OccurredAt,
                Description = e.Description,
                StepId = e.StepId,
                MeasurementId = e.MeasurementId,
                CreatedAt = e.CreatedAt,
            };

        private static BrewCalculationRow CloneCalculation(BrewCalculationRow c) =>
            new()
            {
                Id = c.Id,
                UserId = c.UserId,
                BrewPlanId = c.BrewPlanId,
                PlanRevisionId = c.PlanRevisionId,
                BrewSessionId = c.BrewSessionId,
                Scope = c.Scope,
                PlanVersion = c.PlanVersion,
                SessionVersion = c.SessionVersion,
                EngineVersion = c.EngineVersion,
                EfficiencySource = c.EfficiencySource,
                MissingInputCodes = c.MissingInputCodes.ToArray(),
                CreatedAt = c.CreatedAt,
            };

        private static CalculationMeasurementInputRow CloneCalculationMeasurementInput(
            CalculationMeasurementInputRow mi
        ) =>
            new()
            {
                Id = mi.Id,
                UserId = mi.UserId,
                CalculationId = mi.CalculationId,
                BrewSessionId = mi.BrewSessionId,
                Role = mi.Role,
                MeasurementRevisionId = mi.MeasurementRevisionId,
                CorrectionId = mi.CorrectionId,
                CreatedAt = mi.CreatedAt,
            };

        private static CalculationUsageInputRow CloneCalculationUsageInput(
            CalculationUsageInputRow ui
        ) =>
            new()
            {
                Id = ui.Id,
                UserId = ui.UserId,
                CalculationId = ui.CalculationId,
                BrewSessionId = ui.BrewSessionId,
                UsageRevisionId = ui.UsageRevisionId,
                CanonicalAtCalculationId = ui.CanonicalAtCalculationId,
                IngredientReferenceId = ui.IngredientReferenceId,
                EffectiveExtractAsIsPercent = ui.EffectiveExtractAsIsPercent,
                EffectiveExtractAsIsPercentSource = ui.EffectiveExtractAsIsPercentSource,
                EffectiveAlphaAcidPercent = ui.EffectiveAlphaAcidPercent,
                EffectiveAlphaAcidPercentSource = ui.EffectiveAlphaAcidPercentSource,
                EffectiveColorEbc = ui.EffectiveColorEbc,
                EffectiveColorEbcSource = ui.EffectiveColorEbcSource,
                CreatedAt = ui.CreatedAt,
            };
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
