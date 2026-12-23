# Report: `P2-USAGE-PROJECTION-INPUTS-C2` (Antigravity / Gemini)

## Metadata

- **Task ID:** `P2-USAGE-PROJECTION-INPUTS-C2` (correction round `2`, test-only)
- **Base commit / branch:** `78e747457055b35db97842f4c9f86a574f15d5ae` on `feat/application`
- **Session ID:** `a9529df5-9dba-4400-ba0a-c3a8398527b3`
- **Mailbox sequence claimed:** `READY #529` -> `RUNNING #530`
- **Plan:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-23-usage-projection-inputs-c2.md`
- **Preserved prior reports:**
  - `docs/superpowers/reports/2026-12-23-usage-projection-inputs-antigravity.md` (`.artifacts/usage-521/`)
  - `docs/superpowers/reports/2026-12-23-usage-projection-inputs-c1-antigravity.md` (`.artifacts/usage-525/`)
- **Author:** Gemini (Antigravity)
- **Date:** `2026-12-23`
- **Logical CPUs:** `16` (`[Environment]::ProcessorCount`)

## Scope and Changed Files

Test-only changes strictly inside the allowlist. Zero production files, C1 assertions, public routes, schemas, agent tools, prior reports, or tracked files were modified (`git diff --name-only` is empty). No commit was performed.

- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageProjectionInputTests.cs` (1525 lines)
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageProjectionHistoryTests.cs` (595 lines)
- `docs/superpowers/reports/2026-12-23-usage-projection-inputs-c2-antigravity.md` (this report)

## Summary of C2 Changes

1. **Corrected misleading test method names (no C1 assertions removed or rewritten):**
   - `Projection_input_covers_real_cross_pool_swap_pinned_shared_capacity_stale_historical_canonical_clarification_and_terminal` -> `Projection_input_covers_real_cross_pool_swap_stale_historical_canonical_clarification_and_ordered_choice`
   - `Projection_input_handles_same_canonical_swap_overuse_void_excess_full_assoc_reversal_reassign_unlink_and_terminal` -> `Projection_input_handles_same_canonical_swap_full_assoc_reversal_reassign_unlink_and_terminal`

2. **Appended independent `[Fact]` methods in `BrewSessionUsageProjectionInputTests.cs`:**
   - `Projection_input_handles_overuse_reductions_and_void_excess_with_effective_totals`:
     - Required 20g, fulfilled 20g, free pool 50g.
     - `30 -> 25` (`Correct`, delta `+5g`): `Valid`, empty `AllChanges`, `AffectedLines` single entry `30 -> 25`.
     - `25 -> 15` (`Correct`, delta `+10g` with free supply): `Valid`, `AffectedLines` `25 -> 15`, `OwnChanges` single entry `NewFulfilledAmount = 15`, `NewReservedAmount = 5`, `ResultingDeficitAmount = 0`, empty `OtherPlanChanges` and `SiblingChanges`.
     - Two additions `20 + 15`, `Void` excess `15` (delta `+15g`): `Valid`, empty `AllChanges`, `AffectedLines` `35 -> 20`.
   - `Projection_input_handles_partial_association_reversal_unchanged_stock_unlink_and_rejects_foreign_owner`:
     - Required 20g, fulfilled 20g, free stock 20g.
     - Partial association `20 -> 10` (`Correct`, zero physical delta `0m`): `Valid`, package `20 -> 20`, `AffectedLines` `20 -> 10`, `OwnChanges` `NewFulfilledAmount = 10`, `NewReservedAmount = 10`, `ResultingDeficitAmount = 0`.
     - Unchanged-stock unlink (`Correct`, `ProposedPlanIngredientId = null`, empty `PackageDeltas`): `Valid`, package `20 -> 20`, `AffectedLines` `20 -> 0`, `OwnChanges` `NewFulfilledAmount = 0`, `NewReservedAmount = 20`, `ResultingDeficitAmount = 0`.
     - Foreign owner (`otherOwnerId`) querying `ownerId`'s session: fails with `CommandFailureKind.NotFound`.

3. **Appended independent `[Fact]` method in `BrewSessionUsageProjectionHistoryTests.cs`:**
   - `History_loader_ignores_unrelated_stale_void_non_event_and_dirty_tracked_entities`:
     - Committed rows in `session.*` lists contain target usage (`rev2 = 20g`, linked to `planIngId`) plus stale `rev1 = 99g`, void usage `50g`, unlinked usage `12g` with non-event `ManualAdjustment` and zero-delta `SessionUsageFulfillment` rows, foreign-owner usage `77g`, and other-session usage `88g`.
     - Conflicting stale `BrewIngredientUsageRow` (`ConcurrencyVersion = 99`, wrong `PlanIngredientId`), `BrewUsageRevisionRow` (`Amount = 999m`), and `InventoryReservationRow` (`RequiredAmount = 999m`, `FulfilledAmount = 999m`) are attached as `EntityState.Modified` on the dummy EF `ChangeTracker`.
     - Verifies `LoadEffectiveOwnTrackedUsagesAsync` returns only the clean committed `20g` (linked, `RecoveredFromLegacyEvent = false`) and `12g` (unlinked, `RecoveredFromLegacyEvent = false`), and `BuildUsageProjectionAsync` (`Correct` `20 -> 20`, empty `PackageDeltas`) returns `Valid`, empty `AllChanges`, `AffectedLines` `20 -> 20`, and reservation evidence `20 / 20`.

## RED / Regression Note

Per the C2 plan, no production code was changed and no artificial RED was manufactured; all regression cases passed on first execution after resolving one initial missing `using` directive (`error CS0103: The name 'BrewSessionUsageProjection' does not exist in the current context` in `BrewSessionUsageProjectionHistoryTests.cs:582`, resolved by adding `using BrewBotApp.Application.BrewSessions;`). No production defect was found.

## Final Verification Gates

All gates ran after the final edit with `-c Release`, bare `-m` build, and `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` on 16 logical CPUs. Raw stdout/stderr logs are under `.artifacts/usage-529/`.

| Gate | Command | Result | Log |
| --- | --- | --- | --- |
| Tool restore | `dotnet tool restore` | `exit=0 elapsed=0.36s` | `.artifacts/usage-529/gates/01-tool-restore.log` |
| Format style | `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | `exit=0 elapsed=31.69s` | `.artifacts/usage-529/gates/02-format-style.log` |
| CSharpier | `dotnet csharpier format .` | `exit=0 elapsed=1.45s` | `.artifacts/usage-529/gates/03-csharpier.log` |
| Style check | `./scripts/check-code-style.ps1` | `exit=0 elapsed=38.42s` | `.artifacts/usage-529/gates/04-check-style.log` |
| Diff check | `git diff --check` | `exit=0 elapsed=0.07s` | `.artifacts/usage-529/gates/05-diff-check.log` |
| Solution build | `dotnet build server/BrewBotApp.slnx -c Release -m` | `exit=0 elapsed=12.05s (Build 00:00:11.68, 0 Warning(s), 0 Error(s))` | `.artifacts/usage-529/gates/06-build.log` |
| Selected tests | `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --filter 'FullyQualifiedName~Projection_input_|FullyQualifiedName~History_loader_' --logger trx --results-directory .artifacts/usage-529/selected -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | `PASS passed=9 failed=0 skipped=0 total=9 executed=9 elapsed=9.11s exit=0` | `.artifacts/usage-529/selected/selected.log` |
| Infrastructure tests | `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --logger trx --results-directory .artifacts/usage-529/gates/trx-20261223-162929 -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | `PASS passed=3035 failed=0 skipped=0 total=3035 executed=3035 elapsed=162.58s exit=0` | `.artifacts/usage-529/gates/07-infra-tests.log` |

- **Selected TRX:** `D:\Projects\brewbotappfromscratch\.artifacts\usage-529\selected\Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_19_30_58_net10.0.trx`
- **Full TRX:** `D:\Projects\brewbotappfromscratch\.artifacts\usage-529\gates\trx-20261223-162929\Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_19_31_06_net10.0.trx`
- **All `9/9` projection/history tests verified `Passed` in final TRX:**
  - `Projection_input_covers_real_cross_pool_swap_stale_historical_canonical_clarification_and_ordered_choice`
  - `Projection_input_handles_partial_association_reversal_unchanged_stock_unlink_and_rejects_foreign_owner`
  - `History_loader_recovers_unambiguous_rev1_event_link_and_rejects_ambiguous_or_corrupt_links`
  - `Projection_input_fails_closed_on_contradictory_active_demand_missing_or_archived_plan_bad_status_and_missing_pin`
  - `Projection_input_enforces_strict_physical_delta_evidence_per_operation_kind`
  - `History_loader_ignores_unrelated_stale_void_non_event_and_dirty_tracked_entities`
  - `Projection_input_handles_overuse_reductions_and_void_excess_with_effective_totals`
  - `Projection_input_handles_100g_decision_example_with_separate_categories_and_deterministic_versions`
  - `Projection_input_handles_same_canonical_swap_full_assoc_reversal_reassign_unlink_and_terminal`
- **Targeted integration policy (`docs/decisions/2026-10-11-targeted-integration-tests.md`):** No GET route, public contract, or database schema changed, so no GET or mutating/round-trip integration suites were run.

## Limitations

- **Fake unit-of-work limitation:** `UsageAutoRecalcTestSession` serves `EfUnitOfWork.GetTable<T>()` from in-memory lists rather than executing SQL against PostgreSQL. Attaching conflicting stale entities to the dummy EF `ChangeTracker` proves that the repository loaders do not read dirty tracked instances from `dbContext`; it does **not** verify EF Core SQL translation or PostgreSQL concurrency/isolation behavior.
- Prior limitations from `#521`/`#525` remain unchanged (no live route wiring yet; legacy `RevisionNumber > 1` null-line non-resurrection; shared `rev1.OperationId` across two usages fails closed; active positive other-plan reservation pinned to an archived package is not matched by the `ArchivedAt == null` package query).

## Cleanup and Retained Evidence

- **Retained for acceptance:** `.artifacts/usage-529/` (gate logs, selected TRX, full TRX), plus preserved `.artifacts/usage-525/` and `.artifacts/usage-521/`.
- **Cleaned up:** No temporary files created outside ignored `.artifacts/`. No pre-existing untracked files or Codex drafts were touched.

## Stop Confirmation

All task commands, builds, tests, and file writes for `P2-USAGE-PROJECTION-INPUTS-C2` have stopped. No commit, merge, or push was performed. Ready for Codex independent acceptance.
