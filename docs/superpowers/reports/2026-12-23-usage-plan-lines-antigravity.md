# Report: `P2-USAGE-PLAN-LINES` (antigravity)

- **Task ID:** `P2-USAGE-PLAN-LINES`
- **Plan:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-23-usage-plan-lines.md`
- **Branch / Base commit:** `feat/application` @ `c813b8c043a0dc79c7a55fe64703ef29957ad922`
- **Executor:** Antigravity/Gemini (`file` transport, session `a9529df5-9dba-4400-ba0a-c3a8398527b3`)
- **Date:** 2026-12-23
- **Outcome:** `completed` (all assigned gates passed; awaiting Codex independent acceptance)

## Changed Files (within allowlist)

Modified:
- `server/src/BrewBotApp.Application/BrewSessions/Models/Commands/RecordBrewIngredientUsageCommand.cs`
- `server/src/BrewBotApp.Application/BrewSessions/Models/Commands/PreparedRecordBrewIngredientUsage.cs`
- `server/src/BrewBotApp.Application/BrewSessions/Models/Commands/AssociateBrewUsageTransactionCommand.cs`
- `server/src/BrewBotApp.Application/BrewSessions/Models/Commands/PreparedAssociateBrewUsageTransaction.cs`
- `server/src/BrewBotApp.Application/BrewSessions/Models/Results/BrewIngredientUsageOperationStatus.cs`
- `server/src/BrewBotApp.Application/BrewSessions/Models/Results/BrewIngredientUsageOperationResult.cs`
- `server/src/BrewBotApp.Application/BrewSessions/Commands/BrewSessionUsageCommands.cs`
- `server/src/BrewBotApp.Application/BrewSessions/Commands/BrewSessionUsageRecordRequestHash.cs`
- `server/src/BrewBotApp.Application/BrewSessions/Commands/BrewSessionUsageAssociateRequestHash.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.Helpers.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.Corrections.cs`
- `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionUsageCommandsTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageWriteReplayTests.cs`
- `docs/agent-tools/sessions/usage-and-analysis.md`

Added:
- `server/src/BrewBotApp.Application/BrewSessions/Models/Results/BrewUsagePlanLineChoice.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.PlanLines.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsagePlanLineTests.cs`
- `docs/superpowers/reports/2026-12-23-usage-plan-lines-antigravity.md`

No pooled projection wiring, reversal formulas, reassignment, timeline, GET paths, schema, migrations, audit schema, or Git commits were modified/created.

## Summary of Changes

1. **Commands & Versioned Request Hashes:**
   - Appended optional `bool OutsidePlan = false` to `RecordBrewIngredientUsageCommand`, `PreparedRecordBrewIngredientUsage`, `AssociateBrewUsageTransactionCommand`, and `PreparedAssociateBrewUsageTransaction`.
   - `BrewSessionUsageCommands` rejects `OutsidePlan && PlanIngredientId.HasValue` as `InvalidRequest("OutsidePlan")` on both record and associate paths before calling the repository.
   - `BrewSessionUsageRecordRequestHash` and `BrewSessionUsageAssociateRequestHash` preserve **exact v1 bytes** when `outsidePlan == false` (verified independently against raw SHA-256 byte stream in tests) and emit distinct `:v2` hashes with `WriteBool(true)` when `outsidePlan == true`.

2. **Result Status & Choice Model:**
   - Added `BrewIngredientUsageOperationStatus.PlanIngredientChoiceRequired = 3`.
   - Added `BrewUsagePlanLineChoice(Guid PlanIngredientId, string OriginalName, int Position, string Stage, decimal Amount, string Unit)`.
   - Appended optional `IReadOnlyList<BrewUsagePlanLineChoice>? PlanIngredientChoices = null` to `BrewIngredientUsageOperationResult` (gate-only; `null` on committed/replayed results; audit schema untouched).

3. **Tracked Plan-Line Resolution (`BrewSessionUsageWriteRepository.PlanLines.cs`):**
   - For tracked `RecordIngredientUsageAsync` and `AssociateStandaloneTransactionAsync`:
     - Defense-in-depth rejection of `OutsidePlan && PlanIngredientId.HasValue` (`InvalidRequest("OutsidePlan")`).
     - Explicit `OutsidePlan = true`: returns `null` line (no fulfillment; does NOT grant `AssumedAvailable` permission without owner policy).
     - Explicit owned `PlanIngredientId`: authoritative (including intentional substitution); unknown/foreign returns `NotFound("PlanIngredientId")`.
     - Implicit (`PlanIngredientId == null && !OutsidePlan`): single projected `AsNoTracking()` query on `BrewPlanIngredientRow` filtered by exact `owner`, `plan`, `frozen revision`, `StockMode == "Tracked"`, exact `Unit`, and (`UnmappedPackageId == package.Id` OR (`UnmappedPackageId == null && package.CanonicalIngredientId != null && pi.CanonicalIngredientId == package.CanonicalIngredientId`)), ordered by `Position`, then `Id`.
     - `0` matches: outside plan (`null`), no fulfillment. `1` match: persisted on `usageRow.PlanIngredientId`, returned in response/audit/replay, and used for reservation lookup. `>1` matches: clean rollback and `PlanIngredientChoiceRequired` returned **before** terminal, shortage, cross-plan, or association confirmation gates (even when confirmation flags are `true`) with zero writes, no operation row, no version advance, no stock/fulfillment change, and no recalculation.

4. **Strict Own-Plan Fulfillment Lookup (`BrewSessionUsageWriteRepository.Helpers.cs`):**
   - `FindMatchingOwnPlanReservationAsync` now matches ONLY exact `resolvedPlanIngredientId.Value`, exact `owner`/`plan`/`planRevision`/`unit`, and `Status == "Active"`, and immediately returns `null` for terminal sessions or `null` line ID (zero fallback from unreserved/null/explicitly cleared lines).
   - Passed `IsTerminalSessionStatus(session.Status)` from `RecordIngredientUsageAsync`, `CorrectIngredientUsageAsync`, and `AssociateStandaloneTransactionAsync`.

5. **Fixture Upgrade & Tool Card:**
   - Added `CanonicalIngredientId = canonicalHopId` to `BrewSessionUsageWriteReplayTests.SeedSessionAndPlan` frozen line fixture so automatic fulfillment matches real frozen plan data.
   - Updated `docs/agent-tools/sessions/usage-and-analysis.md` with `outsidePlan`, `InvalidRequest OutsidePlan`, `v1`/`v2` hash semantics, `PlanIngredientChoiceRequired` / `planIngredientChoices`, exact fulfillment rules, preserved `AssumedAvailable` policy, and explicit scope note on upcoming accounting tasks.

## RED Evidence (before implementation)

- `RED-APP`: `.artifacts/usage-513/red/red-app.log`, TRX `.artifacts/usage-513/red/app/Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_18_32_24_net10.0.trx`
  - `total=4 passed=3 failed=1 skipped=0` (`exit=1`): `OutsidePlan_validates_exclusivity_preserves_v1_default_hash_and_hashes_true_distinctly` failed with `Assert.False() Failure Expected: False Actual: True`.
- `RED-INFRA`: `.artifacts/usage-513/red/red-infra.log` (`exit=1`, elapsed `26.63s`)
  - `total=3 passed=0 failed=3 skipped=0`:
    1. `Zero_matches_non_active_reservation_and_terminal_session_never_fulfill`: `Expected: 99999999-9999-9999-9999-999999999911 Actual: null`.
    2. `Unique_resolution_persists_line_and_replays_while_outside_plan_explicit_unreserved_and_terminal_never_fallback`: `Expected: 0 Actual: 5`.
    3. `Tracked_record_and_associate_require_plan_line_choice_when_ambiguous_before_confirmation_with_zero_writes`: `Expected: PlanIngredientChoiceRequired Actual: Committed`.

## Final Verification Gates

- Logical processors: `16`
- Concurrency: build `-m`; test `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` (App & Infra run concurrently)

Style/format/diff/build (`.artifacts/usage-513/gates/`):
- `dotnet tool restore`: `exit=0`, `0.35s`
- `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`: `exit=0`, `31.19s`
- `dotnet csharpier format .`: `exit=0`, `1.35s`
- `./scripts/check-code-style.ps1`: `exit=0`, `37.36s`
- `git diff --check`: `exit=0`, `0.07s`
- `dotnet build server/BrewBotApp.slnx -c Release -m`: `exit=0`, `12.47s` (`0 Warning(s)`, `0 Error(s)`)

Concurrent test runs with verified individual child exit codes (`.artifacts/usage-513/gates-exit/`, wall `162.50s`):
- `BrewBotApp.Application.Tests (Release, --no-build): PASS passed=1219 failed=0 skipped=0 total=1219 executed=1219 exit=0`
  - TRX: `D:\Projects\brewbotappfromscratch\.artifacts\usage-513\gates-exit\trx-app-20261223-153742\Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_18_37_47_net10.0.trx`
- `BrewBotApp.Infrastructure.Tests (Release, --no-build): PASS passed=3024 failed=0 skipped=0 total=3024 executed=3024 exit=0`
  - TRX: `D:\Projects\brewbotappfromscratch\.artifacts\usage-513\gates-exit\trx-infra-20261223-153742\Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_18_37_48_net10.0.trx`

*(Note: an earlier concurrent invocation in `.artifacts/usage-513/gates/` via `Start-Process -NoNewWindow` also passed 1219/1219 and 3024/3024 in logs/TRX, but PS 5.1 did not populate `.ExitCode`; it was re-run via `Start-Job` under `.artifacts/usage-513/gates-exit/` to capture verified `exit=0` for each child separately.)*

## Scope Exclusions & Limitations

- Does NOT wire `BrewSessionUsageProjection`, same-plan sibling shortage accounting, reversal formula fixes, or `PlanIngredientId` reassignment in `CorrectIngredientUsageAsync` (all explicitly deferred to separate tasks).
- Does NOT rewrite historical usages or run GET/mutating PostgreSQL integration suites (no GET path or schema changed).

## Cleanup & Retained Evidence

- No stray files created outside the allowlist and `.artifacts/usage-513/`.
- Retained under ignored `.artifacts/usage-513/` for Codex independent acceptance:
  - `red/` (RED logs and TRXs)
  - `gates/` (format/style/diff/build logs and initial concurrent run)
  - `gates-exit/` (final concurrent `Start-Job` logs and TRXs with verified `exit=0` per child)
- No cleanup failures.

## Stop Confirmation

All task commands, builds, test runs, and file writes for `P2-USAGE-PLAN-LINES` have stopped. No Git commit, merge, or push was performed.
