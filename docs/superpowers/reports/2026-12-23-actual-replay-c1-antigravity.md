# ER-ACTUAL-REPLAY-C1 · Correction Report (Antigravity)

- **Task ID:** `ER-ACTUAL-REPLAY-C1` (correction round `1` on intact diff at `af42972ecbc223f10ca9c03d0007d0d58f577951`, `feat/application`)
- **Plan:** `docs/superpowers/plans/2026-12-23-actual-replay.md` (section `C1 · Codex review #451 · ER-ACTUAL-REPLAY-C1`)
- **Host / Concurrency:** `16` logical processors (`[Environment]::ProcessorCount`); `dotnet build -m`; `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
- **Targeted Integration Policy:** No GET read paths or DB schema/migrations were touched; no PostgreSQL integration suites were selected or run (`docs/decisions/2026-10-11-targeted-integration-tests.md`).

---

## 1. C1 Changes (Strictly Within C1 Allowlist)

1. **Audit-Only `DerivedExtractBrix` Validation Without Recomputation (`BrewActualResultAuditSnapshots.Inputs.cs`):**
   - Tightened `IsValidAuditCorrectionOutcomeState` via `IsValidAuditDerivedExtractBrix` and `IsValidDerivedExtractBrixRangeAndScale` matching `BrewMeasurementCorrectionService.cs:160-183, 370-387, 441, 535, 641`:
     - **`State == "Unavailable"`:** `DerivedExtractBrix` must be `null`.
     - **`State == "Calculated"`, `CorrectedUnit == "Brix"`:** eligible iff `!OriginalExtractRevisionId.HasValue && !OriginalExtractBrix.HasValue` and `CorrectedValue` is in `[0, 100]` with at most 6 fractional digits ignoring trailing zeroes; when eligible, `DerivedExtractBrix` must be non-null and equal to `CorrectedValue`; otherwise must be `null`.
     - **`State == "Calculated"`, `CorrectedUnit == "SG"`:** if `OriginalExtractRevisionId.HasValue || OriginalExtractBrix.HasValue` (alcohol-corrected SG), `DerivedExtractBrix` must be `null`; otherwise `DerivedExtractBrix` is nullable (`null` preserved without fresh calculation) and, when present, must be in `[0, 100]` with at most 6 fractional digits ignoring trailing zeroes.
     - **`State == "Calculated"`, any other unit (e.g., `"ml"`):** `DerivedExtractBrix` must be `null`.
   - Historical `v1` parsing and `v2 → v1` downgrade rejection remain unchanged.
2. **Behavioral Tests (`BrewActualResultCommandReplayIntegrityTests.cs`):**
   - Added `RecalculateAsync_v2_replay_rejects_invalid_audit_only_derived_extract_brix_and_accepts_valid_boundaries`:
     - Rejects (`InvalidData("IdempotencyKey")`, 0 writes, `JsonDocument` disposed): negative (`"-0.01"`), `> 100` (`"101"`, `"100.000001"`), 7th nonzero fractional digit (`"12.3456789"`), volume `"ml"` (`"10"`), alcohol-corrected SG with original-extract dependency (`"6.2"`), mismatched `"Brix"` (`"12.0"`), missing/null on eligible `"Brix"`, and non-null on ineligible `"Brix"` (`"12.1234567"`).
     - Accepts (`WasReplayed = true`, 0 writes): valid boundaries (`"0"`, `"100"`, `"12.345678"`), trailing zeroes (`"12.345678000"`, `"12.5000000"` on `"Brix"`), unknown (`null`) on SG without dependency, and `null` on ineligible `"Brix"`.
3. **Tool Catalog (`docs/agent-tools/measurements/actual-results.md`):**
   - Scoped full initial-vs-replay equivalence explicitly to new operations (`schemaVersion = 2`).
   - Documented exact limits: `v1` checks only keys + structural state (`DerivedExtractBrix = null`); `v2` compares all row-backed values against DB rows while `DerivedExtractBrix` (having no DB column) is reconstructed from audit JSON with bounds `[0, 100]`, `<= 6` significant fractional digits, and outcome-compatibility validation (not a second independent DB source).

### C1 Modified Files (on top of intact `ER-ACTUAL-REPLAY` diff)
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultAuditSnapshots.Inputs.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultCommandReplayIntegrityTests.cs`
- `docs/agent-tools/measurements/actual-results.md`
- `docs/superpowers/reports/2026-12-23-actual-replay-c1-antigravity.md`

---

## 2. Focused & Full Gate Results (Initial + C1)

### Initial `ER-ACTUAL-REPLAY` Focused Runs (retained under `.artifacts/er-actual-replay/`)
- **RED:** `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --filter "FullyQualifiedName~BrewActualResultCommand" --logger trx --results-directory .artifacts/er-actual-replay/red -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
  - `RED BrewActualResultCommand | outcome=Failed total=19 executed=19 passed=12 failed=7 skipped=0 | elapsed=28.40s | exit=1`
- **GREEN:** `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --filter "FullyQualifiedName~BrewActualResultCommand" --logger trx --results-directory .artifacts/er-actual-replay/green -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
  - `GREEN BrewActualResultCommand | outcome=Completed total=19 executed=19 passed=19 failed=0 skipped=0 | elapsed=27.30s | exit=0`

### C1 `ER-ACTUAL-REPLAY-C1` Focused & Full Runs (under `.artifacts/er-actual-replay-c1/`)
- **C1 RED (before production edit):**
  - Command: `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --filter "FullyQualifiedName~BrewActualResultCommand" --logger trx --results-directory .artifacts/er-actual-replay-c1/red -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
  - Result: `C1 RED BrewActualResultCommand | outcome=Failed total=20 executed=20 passed=19 failed=1 skipped=0 | elapsed=27.24s | exit=1 | trx=Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_15_05_31_net10.0.trx`
  - RED cause: `RecalculateAsync_v2_replay_rejects_invalid_audit_only_derived_extract_brix_and_accepts_valid_boundaries` failed (`Assert.False() Failure Expected: False Actual: True`) because tampered `derivedExtractBrix = "-0.01"` was accepted by `IsValidAuditCorrectionOutcomeState`.
- **C1 Focused GREEN:**
  - Command: `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --filter "FullyQualifiedName~BrewActualResultCommand" --logger trx --results-directory .artifacts/er-actual-replay-c1/green -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
  - Result: `C1 GREEN BrewActualResultCommand | outcome=Completed total=20 executed=20 passed=20 failed=0 skipped=0 | elapsed=24.33s | exit=0 | trx=Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_15_06_28_net10.0.trx`

| C1 Gate | Command | Exit | Elapsed | Evidence |
| --- | --- | --- | --- | --- |
| Tool restore | `dotnet tool restore` | `0` | `<1s` | `.artifacts/er-actual-replay-c1/gates/tool-restore.log` |
| Format style | `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | `0` | `~33s` | `.artifacts/er-actual-replay-c1/gates/format-style.log` |
| CSharpier | `dotnet csharpier format .` | `0` | `~2s` | `.artifacts/er-actual-replay-c1/gates/csharpier.log` |
| Style check | `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | `0` | `39.20s` | `.artifacts/er-actual-replay-c1/gates/style-check-verify.log` |
| Diff check | `git diff --check` | `0` | `0.06s` | `.artifacts/er-actual-replay-c1/gates/diff-check-verify.log` |
| Final build | `dotnet build server/BrewBotApp.slnx -c Release -m` | `0` | `2.98s` | `.artifacts/er-actual-replay-c1/final/build.log` |
| Full Infra tests | `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --logger trx --results-directory .artifacts/er-actual-replay-c1/final -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | `0` | `161.01s` | `outcome=Completed total=2974 executed=2974 passed=2974 failed=0 skipped=0` (`Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_15_08_56_net10.0.trx`) |

---

## 3. Limitations, Cleanup & Stop Confirmation

- **Limitations:** No PostgreSQL integration or Application tests were run (no GET, schema, or Application files were modified).
- **Cleanup & Retained Evidence:** Both `.artifacts/er-actual-replay/` and `.artifacts/er-actual-replay-c1/` (RED, GREEN, gates, and final build/TRX) are retained under ignored `.artifacts/` for Codex acceptance review.
- **Stop Confirmation:** No reset, commit, push, or merge was performed. All task commands and writes have stopped before publishing `RESULT`.
