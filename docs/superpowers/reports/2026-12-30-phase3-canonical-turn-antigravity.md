# P3-CANONICAL-TURN — Antigravity Implementation Report

- **Task ID:** `P3-CANONICAL-TURN`
- **Branch:** `feat/telegram-ai`
- **Plan:** `docs/superpowers/plans/2026-12-30-phase3-canonical-turn.md`
- **Status:** `completed`
- **tests_final:** `true` (all final Release gates ran on unchanged final inputs with zero subsequent code/test/config edits)

## Summary of Changes

- **Policy, discovery & binding (`server/src/BrewBotApp.Application/Communication/Tools/Binding/`):**
  - Added opt-in `CanonicalGroupEnabled = false` and `RestrictToDetailedRead = false` to `InventoryToolPolicy` without widening inventory or allowing writes via canonical.
  - Added `InventoryToolNames.CanonicalSearchIngredients` (`"canonical_search_ingredients"`), `BoundCanonicalSearchIngredientsCall`, and shared schema parts (`ingredients`, `offset`, `limit`) in `InventoryToolDefinitions`.
  - Implemented strict ordinal JSON binding for `canonical_search_ingredients` in `InventoryToolBinder`: required trimmed `text` (1..200 UTF-16 code units, NUL rejected, punctuation/internal spaces preserved), reused `TryParseIngredients`, `includeInactive` (default `false`), `offset` (default `0`), `limit` (default `50`, bounds 1..200), rejecting duplicate/escaped-duplicate, malformed, extra, or trusted fields.
- **Turn contracts & handler (`server/src/BrewBotApp.Application/Communication/Turns/`):**
  - Added `CanonicalGroupEnabled = false` to `InventoryTurnControls`, `CanonicalIngredientSearchToolObservation`, `CanonicalSearchIngredients` trace tool, `RejectedCanonicalBindingMismatch` proposal outcome, `ClarificationRequired` turn outcome, `CanonicalResolutionStopReason`, and `CanonicalSearchPage` / `ClarificationReason` on `InventoryTextTurnResult`.
  - Injected `ICanonicalIngredientQueries` into `InventoryTextTurnHandler`; dispatched `SearchAsync` after actor checks with `CancellationToken`, propagating typed `QueryError` and exceptions (never treating exceptions as `NoMatch`).
  - Enforced strict unique active candidate resolution (`MatchStatus == Unique`, `TotalRows == 1`, `!HasMore`, 1 active non-empty ID, valid kind/name); stopped immediately with `ClarificationRequired` and preserved `CanonicalSearchPage` on `Ambiguous`, `NoMatch`, missing, inactive, invalid, or inconsistent results (and on budget stops).
  - Restricted post-search discovery and binding to `inventory_get_detailed` only (or empty when inventory disabled) and required an exact single canonical ID match (no missing, extra, foreign ID, or conflicting kind) before inventory dispatch; state resets per turn.
- **Tests (`server/tests/BrewBotApp.Application.Tests/Communication/Turns/`):**
  - Added `CanonicalInventoryTurnTests` (52 cases covering `unresolved_magnum` -> `05df9845-6c03-4be8-ba7c-000000000001` -> `230 g`, policy/discovery, strict binding, clarification stops, chain mismatch/spoof rejections, errors/exceptions/cancellation, budget preservation, and per-turn reset) and `RecordingCanonicalIngredientQueries`; updated `InventoryTextTurnTests` for the new constructor dependency.

## Verification & Evidence

- **Environment:** 16 logical CPUs, `Configuration=Release`, `RunConfiguration.MaxCpuCount=0`, `xUnit.MaxParallelThreads=0`.
- **TDD RED command:** `./scripts/run-task-gates.ps1 -OutDir .artifacts/p3can/red -Phase baseline -SkipFull -FocusedProject app -FocusedFilter 'FullyQualifiedName~CanonicalInventoryTurnTests'`
  - Build (`Release`): passed, 0 warnings / 0 errors, `13.93s`, exit `0` (`.artifacts/p3can/red/build.log`).
  - Focused RED (`CanonicalInventoryTurnTests`): failed as expected (genuine behavioral RED), `1` passed / `50` failed / `0` skipped (`51` executed), `3.07s`, exit `1` (`.artifacts/p3can/red/trx-focused/focused.trx`, `.artifacts/p3can/red/focused.log`).
- **Final command:** `./scripts/run-task-gates.ps1 -OutDir .artifacts/p3can/final -Phase final -FocusedProject app -FocusedFilter 'FullyQualifiedName~CanonicalInventoryTurnTests'`
  - Diff whitespace (`diff-check` / `diff-check-staged`): passed, `0.24s` / `0.21s`, exit `0`.
  - Build (`Release`, `-m`): passed, 0 warnings / 0 errors, `13.89s`, exit `0` (`.artifacts/p3can/final/build.log`).
  - Focused (`CanonicalInventoryTurnTests`): passed, `52` passed / `0` failed / `0` skipped (`52` executed), `2.91s`, exit `0` (`.artifacts/p3can/final/trx-focused/focused.trx`).
  - Full `BrewBotApp.Application.Tests`: passed, `1563` passed / `0` failed / `0` skipped (`1563` executed), `4.3s`, exit `0` (`.artifacts/p3can/final/trx-app/app.trx`).
  - Full `BrewBotApp.Infrastructure.Tests`: passed, `3753` passed / `0` failed / `0` skipped (`3753` executed), `71.97s` (concurrent wall `71.96s`), exit `0` (`.artifacts/p3can/final/trx-infra/infra.trx`).
  - Summary: `.artifacts/p3can/final/summary.json` (`all_passed=true`, `tests_final_candidate=true`).

## Cleanup, Limitations & Pending Checks

- **Cleanup:** No temporary files or databases created outside `.artifacts/p3can/red` and `.artifacts/p3can/final` (retained for Codex review); no production DI or git commits made.
- **Limitations / Unselected checks:** Offline pilot only; no live model, PostgreSQL, network, or provider checks were run (none authorized or required since no DB read path or schema changed). Pre-commit CSharpier formatting runs at Codex commit time.
- **Stop confirmation:** All task writes and commands have stopped prior to publishing `RESULT`.
