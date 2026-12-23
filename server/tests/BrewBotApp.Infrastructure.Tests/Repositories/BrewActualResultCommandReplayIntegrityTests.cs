using System.Text.Json;
using System.Text.Json.Nodes;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Repositories;
using static BrewBotApp.Infrastructure.Tests.Repositories.BrewActualResultCommandTestData;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewActualResultCommandReplayIntegrityTests
{
    [Fact]
    public async Task RecalculateAsync_initial_and_replay_snapshots_match_deeply_for_new_reused_mixed_corrections_and_multiple_usages()
    {
        var capturedLocks = new List<long>();
        var session = new BrewActualResultCommandTestSession();
        var clock = new AdjustableTimeProvider(BaseNow);
        session.Sessions.Add(
            MakeSession(status: "Fermenting", concurrencyVersion: 4L, boilStepId: BoilStepId)
        );
        SeedStandardBrewFacts(session);

        // Add a second hop usage with an ID that sorts before the standard hop usage to verify deterministic ordering
        var earlyUsageId = Guid.Parse("00000001-0000-0000-0000-000000000001");
        var earlyUsageRevId = DeterministicGuid("usage-rev-early");
        var canonicalHopId = DeterministicGuid("canonical-hop-citra");
        var (hop2, hop2Rev) = MakeHopUsage(
            "Citra",
            20m,
            "Pellet",
            13.5m,
            BoilStartUtc.AddMinutes(75),
            usageId: earlyUsageId,
            revisionId: earlyUsageRevId
        );
        hop2Rev.CanonicalAtUseId = canonicalHopId;
        session.Usages.Add(hop2);
        session.UsageRevisions.Add(hop2Rev);

        // Add a Refractometer FG measurement in AlcoholPresent context for later mixed-correction test
        var repo = CreateRepo(session, clock: clock, capturedLocks: capturedLocks);

        // 1. Initial calculation: all corrections newly created, multiple usages
        var cmd1 = PrepareRecalculate("deep-1", SessionId, 4L);
        var res1 = await repo.RecalculateAsync(OwnerId, cmd1);
        Assert.True(res1.IsSuccess, $"Unexpected error: {res1.Error}");
        var v1 = res1.Value!;

        // Independently verify persisted correction IDs match Snapshot.MeasurementInputs
        var persistedInputs1 = session
            .CalculationMeasurementInputs.Where(i => i.CalculationId == v1.CalculationId)
            .ToDictionary(i => i.Role!, StringComparer.Ordinal);
        Assert.Equal(persistedInputs1.Count, v1.Snapshot.MeasurementInputs.Count);
        foreach (var mi in v1.Snapshot.MeasurementInputs)
        {
            Assert.True(mi.CorrectionId.HasValue);
            Assert.Equal(persistedInputs1[mi.Role].CorrectionId, mi.CorrectionId.Value);
            Assert.Contains(session.MeasurementCorrections, c => c.Id == mi.CorrectionId.Value);
        }

        // Known DerivedExtractBrix preserved for density hydrometer, null for volume
        var og1 = Assert.Single(v1.Snapshot.MeasurementInputs, m => m.Role == "OG");
        Assert.True(og1.CorrectionOutcome.DerivedExtractBrix.HasValue);
        var vol1 = Assert.Single(v1.Snapshot.MeasurementInputs, m => m.Role == "PostBoilVolume");
        Assert.Null(vol1.CorrectionOutcome.DerivedExtractBrix);

        // Deterministic ordering of UsageInputs by UsageId ("D")
        Assert.Equal(2, v1.Snapshot.UsageInputs.Count);
        Assert.Equal(
            v1.Snapshot.UsageInputs.Select(u => u.UsageId.ToString("D"))
                .OrderBy(x => x, StringComparer.Ordinal),
            v1.Snapshot.UsageInputs.Select(u => u.UsageId.ToString("D"))
        );
        Assert.Equal(earlyUsageId, v1.Snapshot.UsageInputs[0].UsageId);
        Assert.Equal(canonicalHopId, v1.Snapshot.UsageInputs[0].CanonicalAtCalculationId);

        // 2. Second calculation with MIXED corrections: revise FG to a Refractometer AlcoholPresent reading
        //    (creates 1 new correction with OriginalExtractRevisionId/Brix, reuses the other 3 corrections)
        var fgSel = Assert.Single(session.Selections, s => s.Role == "FG");
        var fgMeas = Assert.Single(session.Measurements, m => m.Id == fgSel.MeasurementId);
        var newFgRevId = DeterministicGuid("rev-fg-refract-2");
        session.MeasurementRevisions.Add(
            new MeasurementRevisionRow
            {
                Id = newFgRevId,
                UserId = OwnerId,
                BrewSessionId = SessionId,
                MeasurementId = fgMeas.Id,
                RevisionNumber = 2,
                OperationId = DeterministicGuid("op-fg-rev2"),
                RawValue = 6.2m,
                RawUnit = "Brix",
                Stage = "Fermentation",
                Method = "Refractometer",
                ObservedOn = DateOnly.FromDateTime(BoilStartUtc.UtcDateTime),
                ObservedTimeZone = "UTC",
                TimePrecision = "Date",
                FermentationContext = "AlcoholPresent",
                WortCorrectionFactor = 1.04m,
                IsVoid = false,
                CreatedAt = BaseNow.AddMinutes(1),
            }
        );
        fgMeas.CurrentRevisionId = newFgRevId;

        clock.UtcNow = BaseNow.AddMinutes(5);
        var cmd2 = PrepareRecalculate("deep-2", SessionId, 5L);
        var res2 = await repo.RecalculateAsync(OwnerId, cmd2);
        Assert.True(res2.IsSuccess, $"Unexpected error: {res2.Error}");
        var v2 = res2.Value!;
        Assert.Single(v2.CreatedCorrectionIds);
        var fg2 = Assert.Single(v2.Snapshot.MeasurementInputs, m => m.Role == "FG");
        Assert.Equal(v2.CreatedCorrectionIds[0], fg2.CorrectionId);
        Assert.Equal(og1.MeasurementRevisionId, fg2.CorrectionOutcome.OriginalExtractRevisionId);
        Assert.True(fg2.CorrectionOutcome.OriginalExtractBrix.HasValue);

        // Block live tables during replay
        var forbiddenTablesAccessed = new List<Type>();
        session.OnTableAccess = t =>
        {
            if (
                t == typeof(BrewSessionRow)
                || t == typeof(BrewMeasurementSelectionRow)
                || t == typeof(BrewSessionStepRow)
                || t == typeof(BrewIngredientUsageRow)
            )
            {
                forbiddenTablesAccessed.Add(t);
            }
        };

        // Replay call 1 (all created)
        capturedLocks.Clear();
        var replay1 = await repo.RecalculateAsync(OwnerId, cmd1);
        Assert.True(replay1.IsSuccess, $"Unexpected replay1 error: {replay1.Error}");
        Assert.Empty(forbiddenTablesAccessed);
        Assert.Equal(
            [InventoryWriteLocks.ComputeIdempotencyLockKey(OwnerId, "deep-1")],
            capturedLocks
        );
        AssertDeepEqualExceptWasReplayed(v1, replay1.Value!);

        // Replay call 2 (mixed reused + created, with OriginalExtract dependency)
        capturedLocks.Clear();
        var replay2 = await repo.RecalculateAsync(OwnerId, cmd2);
        Assert.True(replay2.IsSuccess, $"Unexpected replay2 error: {replay2.Error}");
        Assert.Empty(forbiddenTablesAccessed);
        Assert.Equal(
            [InventoryWriteLocks.ComputeIdempotencyLockKey(OwnerId, "deep-2")],
            capturedLocks
        );
        AssertDeepEqualExceptWasReplayed(v2, replay2.Value!);
        Assert.Equal(2, session.CommitCount);
    }

    [Fact]
    public async Task RecalculateAsync_replays_reused_corrections_after_clock_rollback_while_enforcing_exact_utc_for_created_corrections()
    {
        var session = new BrewActualResultCommandTestSession();
        var clock = new AdjustableTimeProvider(BaseNow);
        session.Sessions.Add(
            MakeSession(status: "Fermenting", concurrencyVersion: 4L, boilStepId: BoilStepId)
        );
        SeedStandardBrewFacts(session);
        var repo = CreateRepo(session, clock: clock);

        // Call 1 at T creates 4 corrections with CreatedAt = T
        var cmd1 = PrepareRecalculate("clock-1", SessionId, 4L);
        var res1 = await repo.RecalculateAsync(OwnerId, cmd1);
        Assert.True(res1.IsSuccess, $"Unexpected error: {res1.Error}");
        Assert.Equal(4, res1.Value!.CreatedCorrectionIds.Count);

        // Call 2 at T - 5 ms reuses all 4 corrections and commits with CommittedAt = T - 5 ms
        clock.UtcNow = BaseNow.AddMilliseconds(-5);
        var cmd2 = PrepareRecalculate("clock-2", SessionId, 5L);
        var res2 = await repo.RecalculateAsync(OwnerId, cmd2);
        Assert.True(res2.IsSuccess, $"Unexpected error: {res2.Error}");
        Assert.Empty(res2.Value!.CreatedCorrectionIds);
        Assert.Equal(BaseNow.AddMilliseconds(-5), res2.Value.CommittedAt);

        // Replay Call 2 must succeed unchanged even though reused corrections have CreatedAt (T) > CommittedAt (T - 5 ms)
        var replay2 = await repo.RecalculateAsync(OwnerId, cmd2);
        Assert.True(replay2.IsSuccess, $"Unexpected replay2 error: {replay2.Error}");
        AssertDeepEqualExceptWasReplayed(res2.Value, replay2.Value!);
        Assert.Equal(2, session.CommitCount);

        // Created correction timestamp tamper in EITHER direction (-1ms and +1ms) still fails replay of Call 1
        var audit1Main = Assert.Single(
            session.Audits,
            a => a.OperationId == res1.Value.OperationId && a.EntityKind == "BrewCalculation"
        );
        var validAudit1Json = audit1Main.Details!.RootElement.GetRawText();
        var createdCorr = session.MeasurementCorrections.First(c =>
            c.Id == res1.Value.CreatedCorrectionIds[0]
        );
        var originalCreatedAt = createdCorr.CreatedAt;

        foreach (var deltaMs in new[] { -1, 1 })
        {
            audit1Main.Details = JsonDocument.Parse(validAudit1Json);
            createdCorr.CreatedAt = originalCreatedAt.AddMilliseconds(deltaMs);
            var tampered = await repo.RecalculateAsync(OwnerId, cmd1);
            Assert.False(tampered.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidData, tampered.Error?.Kind);
            Assert.Equal("IdempotencyKey", tampered.Error?.Field);
            Assert.Throws<ObjectDisposedException>(() =>
                audit1Main.Details!.RootElement.GetRawText()
            );
        }

        createdCorr.CreatedAt = originalCreatedAt;
        Assert.Equal(2, session.CommitCount);
    }

    [Fact]
    public async Task RecalculateAsync_v2_replay_rejects_tampered_correction_and_usage_values_at_same_keys()
    {
        var session = new BrewActualResultCommandTestSession();
        var clock = new AdjustableTimeProvider(BaseNow);
        session.Sessions.Add(
            MakeSession(status: "Fermenting", concurrencyVersion: 4L, boilStepId: BoilStepId)
        );
        SeedStandardBrewFacts(session);

        // Replace FG with Refractometer AlcoholPresent so OriginalExtractRevisionId/Brix are populated
        var fgSel = Assert.Single(session.Selections, s => s.Role == "FG");
        var fgMeas = Assert.Single(session.Measurements, m => m.Id == fgSel.MeasurementId);
        var fgRev = Assert.Single(
            session.MeasurementRevisions,
            r => r.Id == fgMeas.CurrentRevisionId
        );
        fgRev.Method = "Refractometer";
        fgRev.RawValue = 6.2m;
        fgRev.RawUnit = "Brix";
        fgRev.FermentationContext = "AlcoholPresent";
        fgRev.WortCorrectionFactor = 1.04m;

        var repo = CreateRepo(session, clock: clock);
        var cmd = PrepareRecalculate("tamper-v2", SessionId, 4L);
        var initial = await repo.RecalculateAsync(OwnerId, cmd);
        Assert.True(initial.IsSuccess, $"Unexpected error: {initial.Error}");

        var auditMain = Assert.Single(
            session.Audits,
            a => a.OperationId == initial.Value!.OperationId && a.EntityKind == "BrewCalculation"
        );
        var validAuditJson = auditMain.Details!.RootElement.GetRawText();

        var ogInputRow = Assert.Single(
            session.CalculationMeasurementInputs,
            mi => mi.CalculationId == initial.Value!.CalculationId && mi.Role == "OG"
        );
        var ogCorr = Assert.Single(
            session.MeasurementCorrections,
            c => c.Id == ogInputRow.CorrectionId
        );
        var fgInputRow = Assert.Single(
            session.CalculationMeasurementInputs,
            mi => mi.CalculationId == initial.Value!.CalculationId && mi.Role == "FG"
        );
        var fgCorr = Assert.Single(
            session.MeasurementCorrections,
            c => c.Id == fgInputRow.CorrectionId
        );
        var usageInputRow = Assert.Single(
            session.CalculationUsageInputs,
            ui => ui.CalculationId == initial.Value!.CalculationId
        );

        async Task AssertTamperRejected(Action apply, Action revert)
        {
            auditMain.Details = JsonDocument.Parse(validAuditJson);
            apply();
            try
            {
                var res = await repo.RecalculateAsync(OwnerId, cmd);
                Assert.False(res.IsSuccess);
                Assert.Equal(CommandFailureKind.InvalidData, res.Error?.Kind);
                Assert.Equal("IdempotencyKey", res.Error?.Field);
                Assert.Throws<ObjectDisposedException>(() =>
                    auditMain.Details!.RootElement.GetRawText()
                );
            }
            finally
            {
                revert();
            }
        }

        // Correction value, unit, formula, dependency, state tampers (same IDs, valid shapes)
        var origOgVal = ogCorr.CorrectedValue;
        await AssertTamperRejected(
            () => ogCorr.CorrectedValue = 1.045m,
            () => ogCorr.CorrectedValue = origOgVal
        );

        var origOgUnit = ogCorr.CorrectedUnit;
        await AssertTamperRejected(
            () => ogCorr.CorrectedUnit = "Brix",
            () => ogCorr.CorrectedUnit = origOgUnit
        );

        var origOgFormula = ogCorr.FormulaKey;
        await AssertTamperRejected(
            () => ogCorr.FormulaKey = "other-formula",
            () => ogCorr.FormulaKey = origOgFormula
        );

        var origOgFormulaVer = ogCorr.FormulaVersion;
        await AssertTamperRejected(
            () => ogCorr.FormulaVersion = "9.9.9",
            () => ogCorr.FormulaVersion = origOgFormulaVer
        );

        var origFgDepRev = fgCorr.OriginalExtractRevisionId;
        await AssertTamperRejected(
            () => fgCorr.OriginalExtractRevisionId = Guid.NewGuid(),
            () => fgCorr.OriginalExtractRevisionId = origFgDepRev
        );

        var origFgDepBrix = fgCorr.OriginalExtractBrix;
        await AssertTamperRejected(
            () => fgCorr.OriginalExtractBrix = 11.50m,
            () => fgCorr.OriginalExtractBrix = origFgDepBrix
        );

        // Valid-shaped state flip: Calculated -> Unavailable
        var origOgState = ogCorr.State;
        var origOgReason = ogCorr.UnavailableReason;
        await AssertTamperRejected(
            () =>
            {
                ogCorr.State = "Unavailable";
                ogCorr.CorrectedValue = null;
                ogCorr.CorrectedUnit = null;
                ogCorr.UnavailableReason = "TamperedReason";
            },
            () =>
            {
                ogCorr.State = origOgState;
                ogCorr.CorrectedValue = origOgVal;
                ogCorr.CorrectedUnit = origOgUnit;
                ogCorr.UnavailableReason = origOgReason;
            }
        );

        // Usage alpha acid (12 -> 11), null vs zero (extract/color), source, canonical/reference IDs
        var origAa = usageInputRow.EffectiveAlphaAcidPercent;
        await AssertTamperRejected(
            () => usageInputRow.EffectiveAlphaAcidPercent = 11m,
            () => usageInputRow.EffectiveAlphaAcidPercent = origAa
        );

        var origExtract = usageInputRow.EffectiveExtractAsIsPercent;
        await AssertTamperRejected(
            () => usageInputRow.EffectiveExtractAsIsPercent = 0m,
            () => usageInputRow.EffectiveExtractAsIsPercent = origExtract
        );

        var origColor = usageInputRow.EffectiveColorEbc;
        await AssertTamperRejected(
            () => usageInputRow.EffectiveColorEbc = 0m,
            () => usageInputRow.EffectiveColorEbc = origColor
        );

        var origAaSource = usageInputRow.EffectiveAlphaAcidPercentSource;
        await AssertTamperRejected(
            () => usageInputRow.EffectiveAlphaAcidPercentSource = "Unknown",
            () => usageInputRow.EffectiveAlphaAcidPercentSource = origAaSource
        );

        var origCanonical = usageInputRow.CanonicalAtCalculationId;
        await AssertTamperRejected(
            () => usageInputRow.CanonicalAtCalculationId = Guid.NewGuid(),
            () => usageInputRow.CanonicalAtCalculationId = origCanonical
        );

        var origIngRef = usageInputRow.IngredientReferenceId;
        await AssertTamperRejected(
            () => usageInputRow.IngredientReferenceId = Guid.NewGuid(),
            () => usageInputRow.IngredientReferenceId = origIngRef
        );

        Assert.Equal(1, session.CommitCount);
    }

    [Fact]
    public async Task RecalculateAsync_v2_audit_rejects_missing_fields_wrong_types_duplicate_keys_and_downgrade_to_v1()
    {
        var session = new BrewActualResultCommandTestSession();
        session.Sessions.Add(
            MakeSession(status: "Fermenting", concurrencyVersion: 4L, boilStepId: BoilStepId)
        );
        SeedStandardBrewFacts(session);
        var repo = CreateRepo(session);

        var cmd = PrepareRecalculate("malformed-v2", SessionId, 4L);
        var initial = await repo.RecalculateAsync(OwnerId, cmd);
        Assert.True(initial.IsSuccess, $"Unexpected error: {initial.Error}");

        var auditMain = Assert.Single(
            session.Audits,
            a => a.OperationId == initial.Value!.OperationId && a.EntityKind == "BrewCalculation"
        );
        var validAuditJson = auditMain.Details!.RootElement.GetRawText();

        async Task AssertMutatedJsonRejected(Action<JsonObject> mutate)
        {
            var node = JsonNode.Parse(validAuditJson)!.AsObject();
            mutate(node);
            auditMain.Details = JsonDocument.Parse(node.ToJsonString());
            var res = await repo.RecalculateAsync(OwnerId, cmd);
            Assert.False(res.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidData, res.Error?.Kind);
            Assert.Equal("IdempotencyKey", res.Error?.Field);
            Assert.Throws<ObjectDisposedException>(() =>
                auditMain.Details!.RootElement.GetRawText()
            );
        }

        // 1. Downgrade attack: changing ONLY schemaVersion 2 -> 1 must fail
        await AssertMutatedJsonRejected(root => root["schemaVersion"] = 1);

        // 2. Missing required field in v2 measurementInputs
        await AssertMutatedJsonRejected(root =>
        {
            var firstMeas = root["measurementInputs"]!.AsArray()[0]!.AsObject();
            firstMeas.Remove("derivedExtractBrix");
        });

        // 3. Missing required field in v2 usageInputs
        await AssertMutatedJsonRejected(root =>
        {
            var firstUsage = root["usageInputs"]!.AsArray()[0]!.AsObject();
            firstUsage.Remove("effectiveAlphaAcidPercent");
        });

        // 4. Wrong JSON type (number instead of exact decimal string)
        await AssertMutatedJsonRejected(root =>
        {
            var firstUsage = root["usageInputs"]!.AsArray()[0]!.AsObject();
            firstUsage["effectiveAlphaAcidPercent"] = 12;
        });

        // 5. Duplicate role key in measurementInputs
        await AssertMutatedJsonRejected(root =>
        {
            var arr = root["measurementInputs"]!.AsArray();
            var clone = JsonNode.Parse(arr[0]!.ToJsonString());
            arr.Add(clone);
            root["measurementInputCount"] = arr.Count;
        });

        // 6. Duplicate usageId key in usageInputs
        await AssertMutatedJsonRejected(root =>
        {
            var arr = root["usageInputs"]!.AsArray();
            var clone = JsonNode.Parse(arr[0]!.ToJsonString());
            arr.Add(clone);
            root["usageInputCount"] = arr.Count;
        });
    }

    [Fact]
    public async Task RecalculateAsync_preserves_strict_historical_v1_audit_compatibility_without_inventing_derived_brix()
    {
        var session = new BrewActualResultCommandTestSession();
        session.Sessions.Add(
            MakeSession(status: "Fermenting", concurrencyVersion: 4L, boilStepId: BoilStepId)
        );
        SeedStandardBrewFacts(session);
        var repo = CreateRepo(session);

        var cmd = PrepareRecalculate("legacy-v1", SessionId, 4L);
        var initial = await repo.RecalculateAsync(OwnerId, cmd);
        Assert.True(initial.IsSuccess, $"Unexpected error: {initial.Error}");

        var auditMain = Assert.Single(
            session.Audits,
            a => a.OperationId == initial.Value!.OperationId && a.EntityKind == "BrewCalculation"
        );
        var v2Json = auditMain.Details!.RootElement.GetRawText();

        // Build an authentic historical v1 audit JSON (only old keys on measurementInputs and usageInputs)
        var v1Root = JsonNode.Parse(v2Json)!.AsObject();
        v1Root["schemaVersion"] = 1;
        var v1Meas = new JsonArray();
        foreach (var item in v1Root["measurementInputs"]!.AsArray())
        {
            var obj = item!.AsObject();
            v1Meas.Add(
                new JsonObject
                {
                    ["role"] = obj["role"]!.GetValue<string>(),
                    ["measurementId"] = obj["measurementId"]!.GetValue<string>(),
                    ["measurementRevisionId"] = obj["measurementRevisionId"]!.GetValue<string>(),
                    ["correctionId"] = obj["correctionId"]!.GetValue<string>(),
                }
            );
        }

        v1Root["measurementInputs"] = v1Meas;

        var v1Usage = new JsonArray();
        foreach (var item in v1Root["usageInputs"]!.AsArray())
        {
            var obj = item!.AsObject();
            v1Usage.Add(
                new JsonObject
                {
                    ["usageId"] = obj["usageId"]!.GetValue<string>(),
                    ["usageRevisionId"] = obj["usageRevisionId"]!.GetValue<string>(),
                }
            );
        }

        v1Root["usageInputs"] = v1Usage;
        var validV1Json = v1Root.ToJsonString();

        // Block live tables
        var forbiddenTablesAccessed = new List<Type>();
        session.OnTableAccess = t =>
        {
            if (
                t == typeof(BrewSessionRow)
                || t == typeof(BrewMeasurementSelectionRow)
                || t == typeof(BrewSessionStepRow)
                || t == typeof(BrewIngredientUsageRow)
            )
            {
                forbiddenTablesAccessed.Add(t);
            }
        };

        auditMain.Details = JsonDocument.Parse(validV1Json);
        var replay = await repo.RecalculateAsync(OwnerId, cmd);
        Assert.True(replay.IsSuccess, $"Unexpected v1 replay error: {replay.Error}");
        Assert.Empty(forbiddenTablesAccessed);
        Assert.True(replay.Value!.WasReplayed);
        Assert.Equal(initial.Value!.CalculationId, replay.Value.CalculationId);
        Assert.Equal(initial.Value.Snapshot.AbvPercent, replay.Value.Snapshot.AbvPercent);
        Assert.Equal(initial.Value.Snapshot.Ibu, replay.Value.Snapshot.Ibu);
        Assert.Equal(initial.Value.Snapshot.UsageInputs, replay.Value.Snapshot.UsageInputs);
        // Historical v1 does not invent DerivedExtractBrix
        Assert.All(
            replay.Value.Snapshot.MeasurementInputs,
            mi => Assert.Null(mi.CorrectionOutcome.DerivedExtractBrix)
        );
        Assert.Throws<ObjectDisposedException>(() => auditMain.Details!.RootElement.GetRawText());

        // Corrupted v1 (extra unexpected field on v1 measurementInput) must be rejected
        var badV1Root = JsonNode.Parse(validV1Json)!.AsObject();
        badV1Root["measurementInputs"]!.AsArray()[0]!.AsObject()["extraField"] = "unexpected";
        auditMain.Details = JsonDocument.Parse(badV1Root.ToJsonString());
        var badV1Res = await repo.RecalculateAsync(OwnerId, cmd);
        Assert.False(badV1Res.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, badV1Res.Error?.Kind);
        Assert.Equal("IdempotencyKey", badV1Res.Error?.Field);
        Assert.Equal(1, session.CommitCount);
    }

    [Fact]
    public async Task RecalculateAsync_v2_replay_rejects_invalid_audit_only_derived_extract_brix_and_accepts_valid_boundaries()
    {
        var session = new BrewActualResultCommandTestSession();
        session.Sessions.Add(
            MakeSession(status: "Fermenting", concurrencyVersion: 4L, boilStepId: BoilStepId)
        );
        SeedStandardBrewFacts(session);

        // Configure FG as Refractometer AlcoholPresent (creates alcohol-corrected SG with OriginalExtract dependency)
        var fgSel = Assert.Single(session.Selections, s => s.Role == "FG");
        var fgMeas = Assert.Single(session.Measurements, m => m.Id == fgSel.MeasurementId);
        var fgRev = Assert.Single(
            session.MeasurementRevisions,
            r => r.Id == fgMeas.CurrentRevisionId
        );
        fgRev.Method = "Refractometer";
        fgRev.RawValue = 6.2m;
        fgRev.RawUnit = "Brix";
        fgRev.FermentationContext = "AlcoholPresent";
        fgRev.WortCorrectionFactor = 1.04m;

        // Configure PreBoilGravity as Refractometer BeforeAlcohol (produces Calculated Brix output with matching DerivedExtractBrix)
        var preSel = Assert.Single(session.Selections, s => s.Role == "PreBoilGravity");
        var preMeas = Assert.Single(session.Measurements, m => m.Id == preSel.MeasurementId);
        var preRev = Assert.Single(
            session.MeasurementRevisions,
            r => r.Id == preMeas.CurrentRevisionId
        );
        preRev.Method = "Refractometer";
        preRev.RawValue = 13.0m;
        preRev.RawUnit = "Brix";
        preRev.FermentationContext = "BeforeAlcohol";
        preRev.WortCorrectionFactor = 1.04m;

        var repo = CreateRepo(session);
        var cmd = PrepareRecalculate("derived-brix-c1", SessionId, 4L);
        var initial = await repo.RecalculateAsync(OwnerId, cmd);
        Assert.True(initial.IsSuccess, $"Unexpected error: {initial.Error}");

        var auditMain = Assert.Single(
            session.Audits,
            a => a.OperationId == initial.Value!.OperationId && a.EntityKind == "BrewCalculation"
        );
        var validAuditJson = auditMain.Details!.RootElement.GetRawText();

        async Task AssertDerivedTamperRejected(string role, JsonNode? value)
        {
            var root = JsonNode.Parse(validAuditJson)!.AsObject();
            var target = root["measurementInputs"]!
                .AsArray()
                .Select(n => n!.AsObject())
                .Single(o => o["role"]!.GetValue<string>() == role);
            target["derivedExtractBrix"] = value;
            auditMain.Details = JsonDocument.Parse(root.ToJsonString());

            var res = await repo.RecalculateAsync(OwnerId, cmd);
            Assert.False(res.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidData, res.Error?.Kind);
            Assert.Equal("IdempotencyKey", res.Error?.Field);
            Assert.Throws<ObjectDisposedException>(() =>
                auditMain.Details!.RootElement.GetRawText()
            );
        }

        // Invalid audit-only DerivedExtractBrix cases
        await AssertDerivedTamperRejected("OG", JsonValue.Create("-0.01")); // negative
        await AssertDerivedTamperRejected("OG", JsonValue.Create("101")); // > 100
        await AssertDerivedTamperRejected("OG", JsonValue.Create("100.000001")); // > 100
        await AssertDerivedTamperRejected("OG", JsonValue.Create("12.3456789")); // 7th nonzero fractional digit
        await AssertDerivedTamperRejected("PostBoilVolume", JsonValue.Create("10")); // volume (ml) must be null
        await AssertDerivedTamperRejected("FG", JsonValue.Create("6.2")); // alcohol-corrected SG with original extract dependency must be null
        await AssertDerivedTamperRejected("PreBoilGravity", JsonValue.Create("12.0")); // Brix output mismatch
        await AssertDerivedTamperRejected("PreBoilGravity", null); // eligible Brix output must match, not be null

        // Valid boundaries, trailing zeroes, unknown (null) SG, and compatible Brix with trailing zeroes
        foreach (
            var (role, jsonVal, expectedDecimal) in new (string, string?, decimal?)[]
            {
                ("OG", "0", 0m),
                ("OG", "100", 100m),
                ("OG", "12.345678", 12.345678m),
                ("OG", "12.345678000", 12.345678m),
                ("OG", null, null),
                ("PreBoilGravity", "12.5000000", 12.5m),
            }
        )
        {
            var root = JsonNode.Parse(validAuditJson)!.AsObject();
            var target = root["measurementInputs"]!
                .AsArray()
                .Select(n => n!.AsObject())
                .Single(o => o["role"]!.GetValue<string>() == role);
            target["derivedExtractBrix"] = jsonVal is null ? null : JsonValue.Create(jsonVal);
            auditMain.Details = JsonDocument.Parse(root.ToJsonString());

            var res = await repo.RecalculateAsync(OwnerId, cmd);
            Assert.True(
                res.IsSuccess,
                $"Expected valid derivedExtractBrix ({role}={jsonVal ?? "null"}) to succeed, got {res.Error}"
            );
            var replayedInput = Assert.Single(
                res.Value!.Snapshot.MeasurementInputs,
                mi => mi.Role == role
            );
            Assert.Equal(expectedDecimal, replayedInput.CorrectionOutcome.DerivedExtractBrix);
        }

        // Ineligible Brix output (e.g., > 100 or 7th nonzero fractional digit): non-null derivedExtractBrix rejected, null accepted
        var preInputRow = Assert.Single(
            session.CalculationMeasurementInputs,
            mi => mi.CalculationId == initial.Value!.CalculationId && mi.Role == "PreBoilGravity"
        );
        var preCorr = Assert.Single(
            session.MeasurementCorrections,
            c => c.Id == preInputRow.CorrectionId
        );
        var origPreCorrVal = preCorr.CorrectedValue;
        try
        {
            preCorr.CorrectedValue = 12.1234567m;
            var root = JsonNode.Parse(validAuditJson)!.AsObject();
            var target = root["measurementInputs"]!
                .AsArray()
                .Select(n => n!.AsObject())
                .Single(o => o["role"]!.GetValue<string>() == "PreBoilGravity");
            target["correctedValue"] = "12.1234567";
            target["derivedExtractBrix"] = "12.1234567";
            auditMain.Details = JsonDocument.Parse(root.ToJsonString());
            var badIneligibleBrix = await repo.RecalculateAsync(OwnerId, cmd);
            Assert.False(badIneligibleBrix.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidData, badIneligibleBrix.Error?.Kind);
            Assert.Equal("IdempotencyKey", badIneligibleBrix.Error?.Field);

            target["derivedExtractBrix"] = null;
            auditMain.Details = JsonDocument.Parse(root.ToJsonString());
            var okIneligibleBrix = await repo.RecalculateAsync(OwnerId, cmd);
            Assert.True(okIneligibleBrix.IsSuccess, $"Unexpected error: {okIneligibleBrix.Error}");
            var replayedPre = Assert.Single(
                okIneligibleBrix.Value!.Snapshot.MeasurementInputs,
                mi => mi.Role == "PreBoilGravity"
            );
            Assert.Null(replayedPre.CorrectionOutcome.DerivedExtractBrix);
        }
        finally
        {
            preCorr.CorrectedValue = origPreCorrVal;
        }

        Assert.Equal(1, session.CommitCount);
    }

    private static void AssertDeepEqualExceptWasReplayed(
        BrewActualResultCommandResult initial,
        BrewActualResultCommandResult replayed
    )
    {
        Assert.False(initial.WasReplayed);
        Assert.True(replayed.WasReplayed);
        Assert.Equal(initial.BrewSessionId, replayed.BrewSessionId);
        Assert.Equal(initial.SessionConcurrencyVersion, replayed.SessionConcurrencyVersion);
        Assert.Equal(initial.OperationId, replayed.OperationId);
        Assert.Equal(initial.CommittedAt, replayed.CommittedAt);
        Assert.Equal(initial.CalculationId, replayed.CalculationId);
        Assert.Equal(initial.PreviousCalculationId, replayed.PreviousCalculationId);
        Assert.Equal(initial.CreatedCorrectionIds, replayed.CreatedCorrectionIds);

        var s1 = initial.Snapshot;
        var s2 = replayed.Snapshot;
        Assert.Equal(s1.EngineVersion, s2.EngineVersion);
        Assert.Equal(s1.EffectiveEfficiencyPercent, s2.EffectiveEfficiencyPercent);
        Assert.Equal(s1.EffectiveEfficiencyBasis, s2.EffectiveEfficiencyBasis);
        Assert.Equal(s1.EfficiencySource, s2.EfficiencySource);
        Assert.Equal(s1.PreBoilMl, s2.PreBoilMl);
        Assert.Equal(s1.PostBoilMl, s2.PostBoilMl);
        Assert.Equal(s1.IntoFermenterMl, s2.IntoFermenterMl);
        Assert.Equal(s1.PackagedMl, s2.PackagedMl);
        Assert.Equal(s1.PredictedIntoFermenterMl, s2.PredictedIntoFermenterMl);
        Assert.Equal(s1.Ibu, s2.Ibu);
        Assert.Equal(s1.IbuMethod, s2.IbuMethod);
        Assert.Equal(s1.IbuFormulaVersion, s2.IbuFormulaVersion);
        Assert.Equal(s1.ColorEbc, s2.ColorEbc);
        Assert.Equal(s1.OgBrix, s2.OgBrix);
        Assert.Equal(s1.FgBrix, s2.FgBrix);
        Assert.Equal(s1.AbvPercent, s2.AbvPercent);
        Assert.Equal(s1.AbvMethod, s2.AbvMethod);
        Assert.Equal(s1.AbvFormulaVersion, s2.AbvFormulaVersion);
        Assert.Equal(s1.BoilStepId, s2.BoilStepId);
        Assert.Equal(s1.BoilStepVersion, s2.BoilStepVersion);
        Assert.Equal(s1.BoilStepStatus, s2.BoilStepStatus);
        Assert.Equal(s1.BoilStartedAt, s2.BoilStartedAt);
        Assert.Equal(s1.BoilEndedAt, s2.BoilEndedAt);
        Assert.Equal(s1.MissingInputCodes, s2.MissingInputCodes);
        Assert.Equal(s1.MeasurementInputs, s2.MeasurementInputs);
        Assert.Equal(s1.UsageInputs, s2.UsageInputs);
    }
}
