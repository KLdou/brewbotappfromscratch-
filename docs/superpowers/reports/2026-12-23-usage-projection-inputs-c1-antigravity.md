# Report: `P2-USAGE-PROJECTION-INPUTS-C1` (Antigravity / Gemini)

## Metadata

- **Task ID:** `P2-USAGE-PROJECTION-INPUTS-C1` (correction round `1`)
- **Base commit / branch:** `78e747457055b35db97842f4c9f86a574f15d5ae` on `feat/application`
- **Session ID:** `a9529df5-9dba-4400-ba0a-c3a8398527b3`
- **Mailbox sequence claimed:** `READY #525` -> `RUNNING #526`
- **Plan:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-23-usage-projection-inputs-c1.md`
- **Initial report preserved:** `docs/superpowers/reports/2026-12-23-usage-projection-inputs-antigravity.md` (and initial evidence under `.artifacts/usage-521/`)
- **Author:** Gemini (Antigravity)
- **Date:** `2026-12-23`
- **Logical CPUs:** `16` (`[Environment]::ProcessorCount`)

## Scope and Changed Files

Only the four assigned `.cs` files (untracked on base `78e747457055b35db97842f4c9f86a574f15d5ae`) and this new C1 report are part of the task. `git diff --name-only` is empty (no tracked files modified). No changes were made to public routes, commands, contracts, DI, database schema, agent tools, existing tests, the initial report, or Git commits.

- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.Projection.cs` (861 lines)
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.ProjectionHistory.cs` (316 lines; unchanged from initial `#521`)
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageProjectionInputTests.cs` (1179 lines)
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageProjectionHistoryTests.cs` (233 lines)
- `docs/superpowers/reports/2026-12-23-usage-projection-inputs-c1-antigravity.md` (this report)

## Summary of C1 Changes

1. **Fail closed on contradictory active demand, unknown session status, and simplified single-pass pool loading (`BrewSessionUsageWriteRepository.Projection.cs`):**
   - Added explicit `knownSessionStatuses` allowlist (`"Brewing"`, `"Fermenting"`, `"Packaging"`, `"Completed"`, `"Cancelled"`, matching `BrewSessionConfiguration.cs:27`). Archived sessions or unknown statuses fail closed with `CommandFailureKind.InvalidData("BrewSessionId")`.
   - Removed the iterative 8-round expansion loop and historical-canonical expansion on pinned rows.
   - Single-pass loading:
     - Seeds physical package IDs from `request.PackageDeltas.Keys`, `existingFact.InventoryItemId` (always included even when `PackageDeltas` is empty on unchanged stock), and pinned `ownTouchedReservations.InventoryItemId`.
     - Collects `relevantCanonicals` from loaded seed packages (their **current** `CanonicalIngredientId`) and **unpinned** `ownTouchedReservations.CanonicalIngredientId` only — never from historical canonical IDs on pinned reservations.
     - Loads active (`ArchivedAt == null`) canonical+unit pool packages once, then loads all matching own and other-plan reservations once **without** pre-filtering `PlanRevisionId` or `ArchivedAt`.
   - Fails closed with `CommandFailureKind.InvalidData` when:
     - An active positive own reservation has a wrong `PlanRevisionId` (`InvalidData("PlanRevisionId")`).
     - An active positive other-plan reservation references a missing or archived plan (`InvalidData("BrewPlanId")`).
     - An active positive other-plan reservation has a mismatched `PlanRevisionId` (`InvalidData("PlanRevisionId")`).
     - An active positive other-plan reservation references a missing/mismatched `BrewPlanRevisionRow` (`InvalidData("BrewPlanRevision")`).
     - A required pinned package is missing/unavailable (`InvalidData("InventoryItemId")`).
   - Historical inactive/released/void rows, unrelated pools, and foreign-owner data remain ignored.

2. **Strict per-operation physical delta validation (`ValidateOperationPackageDeltas` in `BrewSessionUsageWriteRepository.Projection.cs`):**
   - Validates `OperationKind`, `Unit`, `ProposedAmount`, duplicate/malformed `PackageDeltas`, and required physical evidence per operation kind:
     - `Record`: exactly 1 delta equal to `-ProposedAmount`.
     - `Associate`: exactly 1 delta equal to `0m`.
     - `PackageSwap`: exactly 2 distinct packages — `existingFact.InventoryItemId` with `0 <= delta <= existingFact.Amount`, and a distinct replacement package with `delta == -ProposedAmount`.
     - `Correct`: at most 1 delta; when present it must target `existingFact.InventoryItemId`.
     - `Void`: at most 1 delta; when present it must target `existingFact.InventoryItemId` with `0 <= delta <= existingFact.Amount`.
   - Caller retains responsibility for actual ledger validation.

3. **History loader (`BrewSessionUsageWriteRepository.ProjectionHistory.cs`):**
   - Unchanged from initial `#521`: already enforces non-null `CurrentRevisionId` and `InventoryItemId`, verifies `rev1` and `opUsageCounts`, recovers unambiguous `SessionUsageFulfillment` positive links, and does not resurrect `PlanIngredientId == null` when `RevisionNumber > 1`.

4. **Expanded behavioral and numeric tests (`BrewSessionUsageProjectionInputTests.cs`, `BrewSessionUsageProjectionHistoryTests.cs`):**
   - Updated the 100g decision test so the historical 999g row is `Released` (ignored), `package2Id` (`200 g` from shared fixture) is removed for an exact 100g pool, and archived packages are excluded.
   - Added `Projection_input_fails_closed_on_contradictory_active_demand_missing_or_archived_plan_bad_status_and_missing_pin` covering all 7 fail-closed cases (wrong-revision active own/other reservations, missing/archived other plan, missing/mismatched `BrewPlanRevisionRow`, unknown session status, missing required pin).
   - Added `Projection_input_enforces_strict_physical_delta_evidence_per_operation_kind` covering 9 invalid `PackageDeltas` cases plus empty-delta `Correct` retaining `package1Id`.
   - Added `Projection_input_covers_real_cross_pool_swap_pinned_shared_capacity_stale_historical_canonical_clarification_and_terminal` verifying a real cross-pool swap (`canonicalHopId` -> `canonicalMaltId`), stale historical canonical `unrelatedCanonId` (`eeeeeeee-eeee-eeee-eeee-eeeeeeeeee77`, 500g) excluded from evidence, pinned shared capacity, tied future plans clarification, scoped ordered choice retry, and terminal session handling.
   - Retained `Projection_input_handles_same_canonical_swap_overuse_void_excess_full_assoc_reversal_reassign_unlink_and_terminal`.
   - Extended `History_loader_recovers_unambiguous_rev1_event_link_and_rejects_ambiguous_or_corrupt_links` with shared `rev1.OperationId` across two usages failing closed as `InvalidData`.

## TDD RED Evidence (Before C1 Fix)

- **Log:** `.artifacts/usage-525/red/red.log`
- **TRX:** `D:\Projects\brewbotappfromscratch\.artifacts\usage-525\red\Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_19_16_04_net10.0.trx`
- **Counters:** `total=6 executed=6 passed=3 failed=3 skipped=0`, VSTest duration `790 ms`, `exit=1` (TRX timestamps `2026-12-23T19:16:02.176+03:00` -> `19:16:04.765+03:00`)
- **Three behavioral failures confirmed:**
  1. `Projection_input_fails_closed_on_contradictory_active_demand_missing_or_archived_plan_bad_status_and_missing_pin`: `Assert.False() Failure Expected: False Actual: True` (`ProjectionInputTests.cs:240`).
  2. `Projection_input_covers_real_cross_pool_swap_pinned_shared_capacity_stale_historical_canonical_clarification_and_terminal`: `Assert.DoesNotContain() Failure` — unrelated historical canonical `eeeeeeee-eeee-eeee-eeee-eeeeeeeeee77` (500g package) was pulled into evidence (`ProjectionInputTests.cs:496`).
  3. `Projection_input_enforces_strict_physical_delta_evidence_per_operation_kind`: `Expected InvalidData for Record` (`ProjectionInputTests.cs:399`).

## Final Verification Gates

All gates ran after the final edit with `-c Release`, bare `-m` build, and `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` on 16 logical CPUs. Raw stdout/stderr logs are under `.artifacts/usage-525/gates/`.

| Gate | Command | Result | Log |
| --- | --- | --- | --- |
| Tool restore | `dotnet tool restore` | `exit=0` | `.artifacts/usage-525/gates/01-tool-restore.log` |
| Format style | `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | `exit=0` | `.artifacts/usage-525/gates/02-format-style.log` |
| CSharpier | `dotnet csharpier format .` | `exit=0` (`Formatted 1638 files in 1014ms`) | `.artifacts/usage-525/gates/03-csharpier.log` |
| Style check | `./scripts/check-code-style.ps1` | `exit=0` (`Checked 1638 files in 5971ms`) | `.artifacts/usage-525/gates/04-check-style.log` |
| Diff check | `git diff --check` | `exit=0` | `.artifacts/usage-525/gates/05-diff-check.log` |
| Solution build | `dotnet build server/BrewBotApp.slnx -c Release -m` | `exit=0`, `0 Warning(s)`, `0 Error(s)`, `Time Elapsed 00:00:09.78` | `.artifacts/usage-525/gates/06-build.log` |
| Infrastructure tests | `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --logger trx --results-directory .artifacts/usage-525/gates/trx-20261223-161639 -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | `PASS passed=3032 failed=0 skipped=0 total=3032 executed=3032 duration=2m37s (TRX 19:18:02->19:20:42) exit=0` | `.artifacts/usage-525/gates/07-infra-tests.log` |

- **Current-run TRX:** `D:\Projects\brewbotappfromscratch\.artifacts\usage-525\gates\trx-20261223-161639\Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_19_18_04_net10.0.trx`
- **Targeted projection tests verified `Passed` in final TRX (`6/6`):**
  - `Projection_input_fails_closed_on_contradictory_active_demand_missing_or_archived_plan_bad_status_and_missing_pin`
  - `Projection_input_handles_100g_decision_example_with_separate_categories_and_deterministic_versions`
  - `Projection_input_covers_real_cross_pool_swap_pinned_shared_capacity_stale_historical_canonical_clarification_and_terminal`
  - `Projection_input_handles_same_canonical_swap_overuse_void_excess_full_assoc_reversal_reassign_unlink_and_terminal`
  - `History_loader_recovers_unambiguous_rev1_event_link_and_rejects_ambiguous_or_corrupt_links`
  - `Projection_input_enforces_strict_physical_delta_evidence_per_operation_kind`
- **Targeted integration policy (`docs/decisions/2026-10-11-targeted-integration-tests.md`):** No GET route, public contract, or database schema changed, so no GET or mutating/round-trip integration suites were run. PostgreSQL execution was not verified in this in-memory test step.

## Limitations

- Projection input loaders are not yet wired into live command/route execution.
- Legacy `BrewUsageRevisionRow` has no `PlanIngredientId`, so usages with `PlanIngredientId == null` and `RevisionNumber > 1` are never resurrected (cannot be distinguished from explicitly cleared links).
- Multiple usages sharing the same `rev1.OperationId` fail closed as `InvalidData`.
- An active positive *other-plan* reservation pinned to an *archived* package is not matched by the `ArchivedAt == null` package query (touched own pins and `PackageDeltas` referencing archived packages do fail closed via `requireAllIds`).
- In-memory EF tests do not substitute for PostgreSQL verification when database integration is later selected.

## Cleanup and Retained Evidence

- **Retained for acceptance:**
  - `.artifacts/usage-525/` (`red/` and `gates/`, including logs and current-run TRX).
  - `.artifacts/usage-521/` (preserved initial task evidence per plan).
- **Cleaned up:** No temporary files left outside ignored `.artifacts/`. No pre-existing untracked files or Codex drafts were touched.

## Stop Confirmation

All task commands, builds, tests, and file writes for `P2-USAGE-PROJECTION-INPUTS-C1` have stopped. No commit, merge, or push was performed. Ready for Codex independent acceptance.
