# P3-DIALOGUE-BASELINE — Antigravity Report

- **Task ID:** `P3-DIALOGUE-BASELINE` (`feat/telegram-ai`)
- **Outcome:** `completed`
- **tests_final:** `true` (final Release build and focused test gate passed on unchanged final inputs)
- **Plan:** `docs/superpowers/plans/2026-12-30-phase3-dialogue-baseline.md`
- **Dataset:** `docs/superpowers/plans/2026-12-30-phase3-inventory-dialogues.json` (unchanged; located via ancestors of `AppContext.BaseDirectory`)

## Changed Files

- `server/tests/BrewBotApp.Application.Tests/Communication/Evaluation/InventoryDialogueDataset.cs` — strict JSON dataset loader, ancestor locator (clear `FileNotFoundException` if missing), duplicate/missing case validation for all 8 required IDs.
- `server/tests/BrewBotApp.Application.Tests/Communication/Evaluation/QuantityEquivalence.cs` — exact decimal unit normalization (`1 kg == 1000 g`, `230 g`, Russian/English unit tokens) and reply quantity extraction.
- `server/tests/BrewBotApp.Application.Tests/Communication/Evaluation/DialogueHistoryContextProjector.cs` — pairs historical `tool` responses to prior assistant `tool_call_id`s without executing history; projects only trusted typed context (`KnownIngredientTurnSelection`, `SelectedPackageTurnSelection` choosing package B by identity in both candidate orders, `PendingReceiptClarificationTurnSelection`, or `null`).
- `server/tests/BrewBotApp.Application.Tests/Communication/Evaluation/InventoryDialogueBaselineHarness.cs` — `expect`-independent scripted model (`DialogueScriptedTurnModel`) and synthetic `inventory` fixture wired through real `InventoryTextTurnHandler`, `InventoryToolBinder`, `InventoryToolAdapter`, and recording Application fakes; `DialogueBaselineEvaluator` checking ordered proposals/dispatches, key args, counts, reply semantics, and trusted actor + server idempotency key at write.
- `server/tests/BrewBotApp.Application.Tests/Communication/Evaluation/InventoryDialogueBaselineTests.cs` — executes all 8 dataset cases, `1000 g == 1 kg` equivalence, failed receipt non-success check, read-only/missing-key write blocking, and negative controls (wrong args/reply, wrong call counts, unexpected write/false success, mismatched/duplicate/orphaned history, missing/duplicate dataset cases and missing file).

## Verification Evidence

Environment: `CPU=16`, `Config=Release`, `RunConfiguration.MaxCpuCount=0`, `xUnit.MaxParallelThreads=0`, `PS=5.1.26100.9168`.

- **Behavioral RED (omitted package-selection and pending-receipt projections):**
  - Command: `./scripts/run-task-gates.ps1 -OutDir .artifacts/p3baseline/red -Phase baseline -SkipFull -FocusedProject app -FocusedFilter 'FullyQualifiedName~InventoryDialogueBaselineTests'`
  - Build: `PASS` (0 warnings, 0 errors, `3.92s`, exit `0`, `.artifacts/p3baseline/red/build.log`)
  - Focused (`app`, `InventoryDialogueBaselineTests`): `FAIL` (`14` passed / `5` failed / `0` skipped of `19`, `3.06s`, exit `1`, `.artifacts/p3baseline/red/trx-focused/focused.trx`, `.artifacts/p3baseline/red/focused.log`)
  - First failure: `ReceiptCases_WhenCommandFails_DoesNotReportSuccessAndFailsReceiptCheck(caseId: "receipt_after_quantity_clarification")` (along with `package`, `package_reversed`, `receipt_after_quantity_clarification`, and `1000g` receipt follow-up).
- **Final GREEN (after completing history context projection):**
  - Command: `./scripts/run-task-gates.ps1 -OutDir .artifacts/p3baseline/final -Phase final -SkipFull -FocusedProject app -FocusedFilter 'FullyQualifiedName~InventoryDialogueBaselineTests'`
  - Diff/status checks: `diff-check` exit `0` (`0.24s`), `diff-check-staged` exit `0` (`0.22s`), `git-status` exit `0` (`0.21s`).
  - Build: `PASS` (0 warnings, 0 errors, `3.95s`, exit `0`, `.artifacts/p3baseline/final/build.log`)
  - Focused (`app`, `InventoryDialogueBaselineTests`): `PASS` (`19` passed / `0` failed / `0` skipped of `19`, `2.89s`, exit `0`, `.artifacts/p3baseline/final/trx-focused/focused.trx`, `.artifacts/p3baseline/final/focused.log`)
  - Summary: `.artifacts/p3baseline/final/summary.json` (`all_passed=true`).

## Limitations, Pending Checks & Cleanup

- **Scope & limitations:** Offline evaluation harness uses a scripted model and recording Application fakes; it does not prove live LLM prompt adherence, Telegram transport, or PostgreSQL persistence/atomicity. No production code, `.csproj`, DI registration, or seed JSON was modified.
- **Unselected checks:** Full `Application.Tests` and `Infrastructure.Tests` suites (`-SkipFull` per test-only plan), formatting/pre-commit hooks, and live/PostgreSQL integration suites were not run.
- **Cleanup:** Temporary directory created inside `NegativeControl_MissingAndDuplicateDatasetCasesAndMissingFile_DetectedByLoader` is removed in `finally`. Gate evidence under `.artifacts/p3baseline/red` and `.artifacts/p3baseline/final` is retained for Codex review. No database or external services were touched.
- **Stop confirmation:** All task writes and verification commands have stopped prior to publishing `RESULT`.
