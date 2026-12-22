# Implementer Report: APP-MES-08C-HISTORY-GUARDS

- **Task ID:** `APP-MES-08C-HISTORY-GUARDS`
- **Executor:** Antigravity / Gemini (file mode)
- **Session ID:** `dc5e0e3a-e749-439e-b5f1-af69f6d96139`
- **Branch / Parent Commit:** `feat/application` / `9b865c6daab3b870635022c7b65ffcf43d60462a`
- **Plan Path:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-22-brew-actual-results-history-guards.md`
- **Date:** 2026-12-22
- **Logical Processors:** `16`
- **Concurrency Settings:** `dotnet build ... -c Release -m`; `dotnet test ... -c Release --no-build -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` (full `Application` and `Infrastructure` unit projects run in parallel via `System.Diagnostics.Process`)

## 1. Summary of Implemented Guards & Behavioral Coverage

1. **Role incompatibility vs. stored incompatible binding (`BrewMeasurementWriteRepository.Selections.cs`):**
   - Reordered `Set` validation so an already-selected `existingForRole.MeasurementId == target.MeasurementId` is checked against `BrewMeasurementRoleRules.IsCompatible` first:
     - Repeated `Set` on a stored incompatible binding → `InvalidData("Selections")` (consistent with `Clear`), zero writes, clean rollback.
     - Compatible duplicate `Set` → `Conflict("MeasurementId")`, zero writes.
     - New incompatible target `Set` → `Conflict("Role")`, zero writes.
   - Covered in `BrewMeasurementWritePreBoilGravityTests.cs` for both `PreBoilGravity` (stored `PostBoil` density) and `OG` (stored `AlcoholPresent` density).
2. **Stored confirmation age window (`BrewMeasurementWriteRepository.History.cs`, `BrewMeasurementWriteRepository.SelectionHistory.cs`):**
   - Enforced `0 <= CommittedAt - ConfirmedAt < 30 minutes` (`confirmationLifetime`) relative to `CommittedAt` (never comparing against current wall clock and never reconstructing `IssuedAtUtc`).
   - Verified across both `ReviseAsync` and `ChangeSelectionAsync` replays with both confirmation evidence forms (`ConfirmationSourceMessageId` and 32-byte `ConfirmationCallbackDigest`) and `UnavailableBrewMeasurementConfirmationContext` 35 days later:
     - `0` and `29:59.999999` remain valid.
     - Exactly `30:00.000000`, `31 minutes`, and future (`ConfirmedAt > CommittedAt`) return `InvalidData("IdempotencyKey")` with zero mutations (`AddCalls == 0`, `RemoveCalls == 0`, `SaveCalls == 0`, `CommitCalls == 0`, `RollbackCleanCalls == 1`).
     - Preserved legacy 8A confirmed `Revise` rows with all four confirmation columns empty.
3. **Correction raw-unit and dependent FG/OG consistency (`BrewMeasurementWriteRepository.SelectionHistory.cs`):**
   - In `IsCorrectionSemanticallyValid`: for stored `Calculated` corrections of known formulas `refractometer_wcf` and `refractometer_terrill_cubic` `1.0.0`, enforced `rev.RawUnit == "Brix"` (rejecting tampered `"SG"` raw unit even on explicit `CorrectAsync` without a selection snapshot, while preserving `Unavailable` corrections and unknown historical formula versions such as `"2.0.0"`).
   - In `ValidateSelectionDependentCorrections`: for `Set OG` with 2 corrections (`corrections[0]` = OG, `corrections[1]` = dependent FG), when dependent FG is `Calculated`, required `OG.State == "Calculated"`, matching `OriginalExtractRevisionId == ExpectedCurrentRevisionId`, and—when OG correction is in `"Brix"`—exact numeric equality `OriginalExtractBrix == OG.CorrectedValue` (`13 Brix / 1.04 -> 12.5`; consistent JSON + DB row tampering to `13.5` or `Unavailable` OG returns `InvalidData("IdempotencyKey")` on both `v2` and `v1` audits). Rounded hydrometer SG is not back-converted to Brix, and early `Unavailable` FG without `OriginalExtractRevisionId` remains permitted.
4. **Historical `PostBoilVolume` preview consequences (`4eacf44` → `50fb8b2`):**
   - Added `BrewMeasurementWriteHistoricalPreviewTests.cs` independently computing pre-`50fb8b2` consequence codes (`["RoleVolumeCheckpointAffected:PostBoilVolume", "CurrentCalculationAffected"]`) for fixed facts, clock, key, and versions:
     - Unexpired `4eacf44` preview hash is rejected with `Conflict("ConfirmedPreviewHash")` and zero writes for both `ReviseAsync` and `ChangeSelectionAsync`.
     - Current `50fb8b2` preview hash (including `RolePostBoilVolumeAffectsIbu`) is accepted and committed.
     - Previously committed `4eacf44` operations replay original IDs and version with zero writes, zero saves, clean rollback, and `UnavailableBrewMeasurementConfirmationContext`.
5. **Test strengthening (`BrewMeasurementWriteHistoryTests.cs`, `BrewMeasurementWriteSelectionHistoryTests.cs`):**
   - Added `AddCalls`, `RemoveCalls`, and `RollbackCleanCalls` counters (including `AddRange`/`RemoveRange`) to both local test UoWs and verified `AddCalls == 0`, `RemoveCalls == 0`, `SaveCalls == 0`, `CommitCalls == 0`, `RollbackCleanCalls == 1` on audit-corruption failures (including `RecordAsync` without confirmation).
   - In `BrewMeasurementWriteSelectionHistoryTests.cs`: kept the differing-number `originalExtractBrix` test (`lossyBrix`) and added two explicit tests with in-test premise assertions:
     - `"12.5000000000000000000000000001"` (rounds to exact `12.5m` under `decimal.TryParse(NumberStyles.Number, InvariantCulture)`) → rejected with `InvalidData("IdempotencyKey")`.
     - `"0,012.5"` (group separator accepted as `12.5m` under `decimal.TryParse(NumberStyles.Number, InvariantCulture)`) → rejected with `InvalidData("IdempotencyKey")`.
   - Added local `CountingEnumerable<T>` inside `SelectionAuditTestUnitOfWork` (without changing any shared test provider) and verified that 2-correction `Set OG` replay executes exactly `1` revision batch enumeration and `1` correction batch enumeration while keeping `0` `GetTable` calls for forbidden sources (`Session`, `Selection`, `Settings`, `Device`).
6. **Tool cards (`docs/agent-tools/measurements/record-and-revise.md`, `docs/agent-tools/measurements/selection-and-corrections.md`):**
   - Documented the confirmation age window (`0 <= CommittedAt - ConfirmedAt < 30 минут`), role conflict matrix (`InvalidData(Selections)` vs `Conflict(MeasurementId)` vs `Conflict(Role)`), refractometer `1.0.0` `Brix` and dependent FG/OG invariants, no side effects on replay, and the explicit proof boundary for `PreviousSelection` on replacement (matching an existing revision proves its facts and ownership, not that it was the selected one before replacement).

## 2. Changed Files (10 Files, All Within Allowlist)

### Production (3)
1. `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.Selections.cs`
2. `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.History.cs`
3. `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.SelectionHistory.cs`

### Tests (4)
4. `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWritePreBoilGravityTests.cs`
5. `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteHistoryTests.cs`
6. `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteSelectionHistoryTests.cs`
7. `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteHistoricalPreviewTests.cs` (new)

### Tool Cards (2)
8. `docs/agent-tools/measurements/record-and-revise.md`
9. `docs/agent-tools/measurements/selection-and-corrections.md`

### Report (1)
10. `docs/superpowers/reports/2026-12-22-brew-actual-results-history-guards-antigravity.md`

No files outside the allowlist were modified.

## 3. Verification Gates & Exact Results

All evidence is preserved under `.artifacts/APP-MES-08C-HISTORY-GUARDS/`.

1. **Behavioral RED (`.artifacts/APP-MES-08C-HISTORY-GUARDS/red/red.trx` & `red.log`):**
   - Command: `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --filter FullyQualifiedName~BrewMeasurementWrite --logger "trx;LogFileName=red.trx" --results-directory .artifacts/APP-MES-08C-HISTORY-GUARDS/red -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
   - Result: `HISTORY_GUARDS_RED status=Failed passed=78 failed=5 skipped=0 elapsed=27.57s exit=1`
   - Confirmed behavioral RED on all three targeted bugs: `ReviseAsync` 30-minute confirmation age (`Expected: False Actual: True`), `ChangeSelectionAsync` stored incompatible role binding (`Expected: InvalidData Actual: Conflict`), and `ChangeSelection`/`Correct` confirmation age / raw-unit / dependent FG/OG guards (`Expected: False Actual: True`). (The 2 new `HistoricalPreviewTests` also failed on initial missing `BrewCalculationRow` seed and `OperationKind` typo before being fixed as green regression coverage.)
2. **Targeted GREEN (`.artifacts/APP-MES-08C-HISTORY-GUARDS/green/green.trx` & `green.log`):**
   - Command: `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --filter FullyQualifiedName~BrewMeasurementWrite --logger "trx;LogFileName=green.trx" --results-directory .artifacts/APP-MES-08C-HISTORY-GUARDS/green -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
   - Result: `HISTORY_GUARDS_GREEN status=Completed passed=83 failed=0 skipped=0 elapsed=27.38s exit=0`
3. **Formatting & Style (`.artifacts/APP-MES-08C-HISTORY-GUARDS/style/style.log`):**
   - `dotnet tool restore` → `exit=0`, `elapsed=0.45s`
   - `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` → `exit=0`, `elapsed=30.93s`
   - `dotnet csharpier format .` → `exit=0`, `elapsed=1.63s`
   - `./scripts/check-code-style.ps1` → `exit=0`, `elapsed=37.93s`
   - `git diff --check` → `exit=0`, `elapsed=0.07s`
4. **Single Release Build (`.artifacts/APP-MES-08C-HISTORY-GUARDS/build/build.log`):**
   - Command: `dotnet build server/BrewBotApp.slnx -c Release -m`
   - Result: `exit=0`, `0 Warning(s)`, `0 Error(s)`, `elapsed=29.56s`
5. **Parallel Full Unit Tests (`-c Release --no-build -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`, 16 logical CPUs, wall clock `160.92s`):**
   - `BrewBotApp.Infrastructure.Tests` (`.artifacts/APP-MES-08C-HISTORY-GUARDS/infra/infra.trx` & `infra.log`): `status=Completed passed=2885 failed=0 skipped=0 elapsed=160.56s exit=0`
   - `BrewBotApp.Application.Tests` (`.artifacts/APP-MES-08C-HISTORY-GUARDS/app/app.trx` & `app.log`): `status=Completed passed=1149 failed=0 skipped=0 elapsed=160.74s exit=0`
6. **Targeted Integration Policy:**
   - No GET read paths and no database schema/migrations were changed. Per `docs/decisions/2026-10-11-targeted-integration-tests.md`, no persistent GET or mutating PostgreSQL integration suites were executed; PostgreSQL test projects compiled cleanly via `server/BrewBotApp.slnx`.

## 4. Limitations, Exclusions & Cleanup

- **Exclusions honored:** No changes to Application contracts, DTOs, DI, DB schema, audit formats (`v1`/`v2`), preview hashes, GET queries, shared test providers, git index, commits, pushes, merges, or live DB/integration tests. No Context7 lookups were required.
- **Cleanup:** No stray temporary or lock files left behind. All evidence subdirectories (`red/`, `green/`, `style/`, `build/`, `infra/`, `app/`) under ignored `.artifacts/APP-MES-08C-HISTORY-GUARDS/` are intentionally retained for Codex independent acceptance.

## 5. Stopped Confirmation

All task writes, builds, tests, and background commands have completely stopped. No files will be modified until a fresh `READY` assignment is claimed.
