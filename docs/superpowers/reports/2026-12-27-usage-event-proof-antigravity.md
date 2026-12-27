# P2-USAGE-EVENT-PROOF — Antigravity Report

- **Task:** `P2-USAGE-EVENT-PROOF` (`sequence: 803 -> 804 -> 805`), branch `feat/application` (base `f48636c`)
- **Outcome:** `completed` | `tests_final: true` | `commands_stopped: true`
- **Changed files (allowlist only, test-only):**
  - `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageAutoRecalculationTests.cs`
  - `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageCorrectionEventTests.cs`
  - `docs/superpowers/reports/2026-12-27-usage-event-proof-antigravity.md`

## Changes

1. **Revision lineage & void ownership (`BrewSessionUsageCorrectionEventTests.cs`):**
   - Extended `Record -> Correct -> PackageSwap -> Void` assertions in `Correction_event_metadata_handles_multi_field_clear_notes_marker_null_reason_detach_culture_swap_void_and_rollback` against independent operation receipts and `UsageRevisions`/`Usages` rows.
   - Verified `Correct` (`before` = initial revision, `after` = corrected revision, `voidRevisionId` = null), `PackageSwap` (`before` = corrected revision != initial, `after` = new active revision != void, distinct `voidRevisionId` owned by old usage and linked as old `CurrentRevisionId`), and `Void` (`before` = swap active revision != void, `after` = null, distinct `voidRevisionId` owned by swap usage and linked as its `CurrentRevisionId`). All prior assertions kept.
2. **Flush-time metadata freeze & late recalculation rollback (`BrewSessionUsageAutoRecalculationTests.cs`, `BrewSessionUsageCorrectionEventTests.cs`):**
   - Extended `UsageAutoRecalcTestSession` to cache immutable `ev.Metadata?.RootElement.GetRawText()` per `ev.Id` inside `FlushAsync` (avoiding later reads of disposed `JsonDocument`s) and included `UsageId` and `MetadataJson` in `EventSnap` so `AssertSnapshotsEqual` compares event metadata durably.
   - Added `Correction_event_late_recalculation_failure_rolls_back_flushed_metadata_for_Correct_Void_and_PackageSwap_while_success_persists_it`: independent post-`Record` cases for `Correct`, `Void`, and `PackageSwap` fail in `SpyWriter.StageAsync`. Each observes the new correction event (matching new `OperationId`, `Kind`, `action`, and valid nonempty JSON metadata) in `TentativeAtEntry` at flush before spy failure, then verifies exact error, single rollback, zero extra commits, `TentativeSnapshot == null`, `AssertSnapshotsEqual(baseline, durableAfter)` (preexisting `IngredientUsageRecorded` preserved, new event never durable), and distinguishes tracked in-memory `session.Events` from committed `ReadDurableSnapshot().Events`.
   - Added an independent successful `Correct` control proving flushed correction event metadata persists durably on commit.

## Verification

- **Command:** `./scripts/run-task-gates.ps1 -OutDir .artifacts/usage-event-proof-803/final -Phase final -Format -FocusedFilter 'FullyQualifiedName~BrewSessionUsageAutoRecalculationTests'`
- **Environment:** `CPU_COUNT=16`, `CONFIG=Release`, `RunConfiguration.MaxCpuCount=0`, `xUnit.MaxParallelThreads=0`, `PS 5.1.26100.9168`, concurrent wall `204.07s`
- **Style & build:** `tool-restore` exit `0` (`0.39s`), `dotnet-format` exit `0` (`36.09s`), `csharpier` exit `0` (`1.58s`), `check-style` exit `0` (`43.74s`), `diff-check` exit `0` (`0.06s`), `git-status` exit `0` (`0.07s`), `build` exit `0` (`41.28s`, `0` warnings, `0` errors)
- **Test batches:**
  - `focused` (`BrewSessionUsageAutoRecalculationTests` in `Infrastructure.Tests`): `Passed` | `55/0/0` (executed `55`) | `20.74s` | exit `0`
  - `app` (`BrewBotApp.Application.Tests`): `Passed` | `1304/0/0` (executed `1304`) | `4.58s` | exit `0`
  - `infra` (`BrewBotApp.Infrastructure.Tests`): `Passed` | `3242/0/0` (executed `3242`) | `201.99s` | exit `0`
- **Retained evidence:** `.artifacts/usage-event-proof-803/final/` (`summary.json`, `env.txt`, `git-status.txt`, per-step `.log`/`.exit`/`.elapsed`, `trx-focused/focused.trx`, `trx-app/app.trx`, `trx-infra/infra.trx`).

## Limitations, cleanup, and stop confirmation

- **Limitations / unselected checks:** Offline unit tests only; no live DB or PostgreSQL integration suite was run (per plan and targeted integration policy). Rollback assertions prove in-memory UoW transaction rollback semantics (discarded tentative snapshot, preserved durable snapshot, tracked list distinguished from committed state), not physical database rollback.
- **Cleanup & stop:** Only allowlisted test files and this report were edited; no commits, index changes, production edits, or stray artifacts. No code/test/config edits occurred after the final gate run (`tests_final=true`). All task writes and commands have stopped.

## Codex acceptance
Reviewed all hunks, revision links, spy timing and committed snapshot comparisons.
Verified Gemini final Release build, filter, individual exit files and all three
TRX counters above. No reruns. P2-2/3 covered in the UoW model only.
Removed verified raw evidence and consumed draft using nonrecursive cleanup.
