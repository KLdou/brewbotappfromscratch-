# ER-ACTUAL-REPLAY · Implementer Report (Antigravity)

- **Task ID:** `ER-ACTUAL-REPLAY`
- **Plan:** `docs/superpowers/plans/2026-12-23-actual-replay.md`
- **Branch / Base HEAD:** `feat/application` / `af42972ecbc223f10ca9c03d0007d0d58f577951`
- **Host / Concurrency:** `16` logical processors (`[Environment]::ProcessorCount`); `dotnet build -m`; `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
- **Targeted Integration Policy:** No GET read paths or DB schema/migrations were touched; no PostgreSQL integration suites were selected or run (`docs/decisions/2026-10-11-targeted-integration-tests.md`).

---

## 1. Summary of Changes (Allowlist Only)

1. **Public Snapshot Normalization on Initial Write (`BrewActualResultWriteRepository.cs`):**
   - Added `TryNormalizePublicSnapshot(BrewActualResultWriteReceipt, out BrewActualResultSnapshot?)` to resolve every `Snapshot.MeasurementInputs[i].CorrectionId` to the real persisted `CorrectionId` from `receipt.MeasurementInputs` (matched strictly by `(Role, MeasurementRevisionId)` with bijection and `MeasurementId` checks), preserve `CorrectionOutcome` (including known `DerivedExtractBrix` and `null`s), and enforce deterministic ordering of `MeasurementInputs` (`Role`, `StringComparer.Ordinal`) and `UsageInputs` (`UsageId.ToString("D")`, `StringComparer.Ordinal`).
   - Initial response and `CreateRecalculateAudit` both use this normalized snapshot, achieving full deep equality with replay (differing only in `WasReplayed`).
2. **Audit JSON `schemaVersion = 2` & Strict `schemaVersion = 1` Compatibility (`BrewActualResultAuditSnapshots.cs`, `BrewActualResultAuditSnapshots.Inputs.cs`):**
   - Bumped new writes to `schemaVersion = 2` (`CurrentSchemaVersion = 2`, `LegacySchemaVersion = 1`).
   - In `v2`, `measurementInputs` captures all 13 fields (4 keys + `formulaKey`, `formulaVersion`, `state`, `correctedValue`, `correctedUnit`, `originalExtractRevisionId`, `originalExtractBrix`, `unavailableReason`, `derivedExtractBrix`) and `usageInputs` captures all 10 fields (2 keys + `canonicalAtCalculationId`, `ingredientReferenceId`, `effectiveExtractAsIsPercent`, `effectiveExtractAsIsPercentSource`, `effectiveAlphaAcidPercent`, `effectiveAlphaAcidPercentSource`, `effectiveColorEbc`, `effectiveColorEbcSource`), using existing exact decimal strings and explicit `null`s.
   - Added strict unique-property-count validation (`HasExactUniquePropertyCount`) for both `v1` (exact 4/2 properties) and `v2` (exact 13/10 properties), preventing `v2 → v1` downgrade by editing `schemaVersion`, missing/extra fields, duplicate property names, wrong JSON types, invalid `Calculated`/`Unavailable` state shapes, and duplicate input keys.
3. **Replay Integrity & Clock Rollback Handling (`BrewActualResultWriteRepository.Replay.cs`):**
   - Removed the `CorrectionCreatedAt > committedUtc` check on *reused* corrections so a recalculation committed after a small cross-process clock rollback (`T - 5 ms`) replays cleanly without requiring monotonic clocks across processes.
   - Preserved exact `CreatedAt == committedUtc` verification (in both directions) and complete audit-link bijection for corrections *created* by the operation.
   - For `schemaVersion = 2`, verified every row-backed field of `MeasurementCorrectionRow` and `CalculationUsageInputRow` against the independent captured audit values and reconstructed `DerivedExtractBrix` strictly from the audit without recomputation or live table reads.
   - For `schemaVersion = 1`, preserved strict legacy key-only validation with `DerivedExtractBrix = null` (no invented data or backfill).
4. **Tests & Tool Catalog:**
   - Added `BrewActualResultCommandReplayIntegrityTests.cs` (5 comprehensive tests covering deep equality for new/reused/mixed corrections & multiple usages, clock rollback + bidirectional created-timestamp tamper, v2 value tampering at unchanged keys including `null` vs `0m`, v2 malformed/missing/wrong-type/duplicate-key/v2→v1 downgrade rejection, and strict historical v1 compatibility).
   - Updated `BrewActualResultCommandWriteTests.cs` (assert persisted `CorrectionId`s, `DerivedExtractBrix` presence/null, and `schemaVersion == 2`) and `BrewActualResultCommandReplayTests.cs` (deep equality of `MeasurementInputs` and `UsageInputs` on replay).
   - Updated `docs/agent-tools/measurements/actual-results.md` with `schemaVersion = 2`, deep replay equivalence, clock-rollback rules for reused vs created corrections, and historical `v1` limits.

### Changed Paths
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultWriteRepository.cs` (modified)
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultWriteRepository.Replay.cs` (modified)
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultAuditSnapshots.cs` (modified)
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultAuditSnapshots.Inputs.cs` (added)
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultCommandWriteTests.cs` (modified)
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultCommandReplayTests.cs` (modified)
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultCommandReplayIntegrityTests.cs` (added)
- `docs/agent-tools/measurements/actual-results.md` (modified)
- `docs/superpowers/reports/2026-12-23-actual-replay-antigravity.md` (added)

---

## 2. TDD RED → GREEN & Gate Results

### Behavioral RED (Before Production Edits)
- `RED BrewActualResultCommand | outcome=Failed total=19 executed=19 passed=12 failed=7 skipped=0 | elapsed=28.40s | exit=1 | trx=.artifacts/er-actual-replay/red/Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_14_49_30_net10.0.trx`
- **Recorded RED causes:**
  1. `BrewActualResultCommandWriteTests.RecalculateAsync_positive_end_to_end_...`: 4/4 `Snapshot.MeasurementInputs` had `CorrectionId = null` on initial response.
  2. `BrewActualResultCommandReplayTests.RecalculateAsync_replays_original_calculation_...`: `MeasurementInputs` collections differed between initial response and replay (`CorrectionId` and `DerivedExtractBrix`).
  3. `BrewActualResultCommandReplayIntegrityTests.RecalculateAsync_initial_and_replay_snapshots_match_deeply_...`: `mi.CorrectionId.HasValue` was `false`.
  4. `BrewActualResultCommandReplayIntegrityTests.RecalculateAsync_replays_reused_corrections_after_clock_rollback_...`: replay of `clock-2` at `T - 5ms` returned `InvalidData(IdempotencyKey)`.
  5. `BrewActualResultCommandReplayIntegrityTests.RecalculateAsync_v2_replay_rejects_tampered_correction_and_usage_values_at_same_keys`: replay accepted tampered `CorrectedValue = 1.045m` (`IsSuccess = true`).
  6. `BrewActualResultCommandReplayIntegrityTests.RecalculateAsync_v2_audit_rejects_missing_fields_wrong_types_duplicate_keys_and_downgrade_to_v1`: replay accepted `v2 → v1` downgrade (`IsSuccess = true`).
  7. `BrewActualResultCommandReplayIntegrityTests.RecalculateAsync_preserves_strict_historical_v1_audit_compatibility_...`: replay accepted extra unexpected field on `v1` (`IsSuccess = true`).

### Focused GREEN
- `GREEN BrewActualResultCommand | outcome=Completed total=19 executed=19 passed=19 failed=0 skipped=0 | elapsed=27.30s | exit=0 | trx=.artifacts/er-actual-replay/green/Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_14_52_28_net10.0.trx`

### Formatting, Style, Diff, Final Build & Full Infrastructure Suite

| Gate | Command | Exit | Elapsed | Evidence |
| --- | --- | --- | --- | --- |
| Tool restore | `dotnet tool restore` | `0` | `0.51s` | `.artifacts/er-actual-replay/gates/tool-restore.log` |
| Format style | `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | `0` | `33.20s` | `.artifacts/er-actual-replay/gates/format-style.log` |
| CSharpier | `dotnet csharpier format .` | `0` | `1.58s` | `.artifacts/er-actual-replay/gates/csharpier.log` |
| Style check | `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | `0` | `41.12s` | `.artifacts/er-actual-replay/gates/style-check.log` |
| Diff check | `git diff --check` | `0` | `0.08s` | `.artifacts/er-actual-replay/gates/diff-check.log` |
| Final build | `dotnet build server/BrewBotApp.slnx -c Release -m` | `0` | `33.25s` | `.artifacts/er-actual-replay/final/build.log` |
| Full Infra tests | `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --logger trx --results-directory .artifacts/er-actual-replay/final -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | `0` | `169.49s` | `outcome=Completed total=2973 executed=2973 passed=2973 failed=0 skipped=0` (`Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_14_54_55_net10.0.trx`) |

---

## 3. Limitations, Cleanup & Stop Confirmation

- **Limitations:** Per plan and targeted integration policy, no live PostgreSQL mutating or GET integration tests were run; `BrewBotApp.Application.Tests` was not touched or re-run because no Application files were modified.
- **Cleanup & Retained Evidence:** Earlier failed compile/test scratch folders were cleaned up; `.artifacts/er-actual-replay/{red,green,gates,final}` are retained under ignored `.artifacts/` for Codex acceptance review per plan ("keep RED and final evidence for review").
- **Stop Confirmation:** No commits, pushes, or merges were performed. All task commands and file writes have stopped prior to publishing `RESULT`.
