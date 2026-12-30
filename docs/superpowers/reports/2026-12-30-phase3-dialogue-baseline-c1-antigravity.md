# P3-DIALOGUE-BASELINE-C1 — Antigravity Report

- **Task ID:** `P3-DIALOGUE-BASELINE-C1` (`feat/telegram-ai`, Correction 1)
- **Outcome:** `completed`
- **tests_final:** `true` (final Release build and focused test gate passed on unchanged final inputs)
- **Plan:** `docs/superpowers/plans/2026-12-30-phase3-dialogue-baseline.md` (Correction 1)

## Changed Files

- `server/tests/BrewBotApp.Application.Tests/Communication/Evaluation/QuantityEquivalence.cs` — anchored `QuantityTokenRegex()` with negative lookbehinds `(?<![\p{L}\p{N}_.,\-\u2212\u2013])(?<!\u2212\s+)` and negative lookahead `(?![\p{L}\p{N}_])` so both `TryExtractFirstQuantity` and `ContainsEquivalentQuantity` reject ASCII/Unicode minus signs, identifier-embedded digits/suffixes, and malformed decimal tails while preserving legitimate `0,23 кг` / `230 г` tokens.
- `server/tests/BrewBotApp.Application.Tests/Communication/Evaluation/InventoryDialogueBaselineTests.cs` — added focused negative controls for ASCII/Unicode minus (`-`, `−`, `–`), embedded digits/identifier suffixes, and malformed decimal tails across both quantity helpers (`NegativeControl_QuantityHelpers_RejectNegativeEmbeddedAndMalformedTokens`), positive preservation checks (`QuantityHelpers_PreserveLegitimateQuantities` including `0,23 кг` and `230 г`), and end-to-end evaluator negative controls (`NegativeControl_InvalidStockReply_DetectedByEvaluator`); formatted with `dotnet csharpier`.

## Verification Evidence

Environment: `CPU=16`, `Config=Release`, `RunConfiguration.MaxCpuCount=0`, `xUnit.MaxParallelThreads=0`, `PS=5.1.26100.9168`.

- **Behavioral RED (new negative controls against old unsigned, unanchored regex):**
  - Command: `./scripts/run-task-gates.ps1 -OutDir .artifacts/p3baselinec1/red -Phase baseline -SkipFull -FocusedProject app -FocusedFilter 'FullyQualifiedName~InventoryDialogueBaselineTests'`
  - Build: `PASS` (0 warnings, 0 errors, `3.94s`, exit `0`, `.artifacts/p3baselinec1/red/build.log`)
  - Focused (`app`, `InventoryDialogueBaselineTests`): `FAIL` (`29` passed / `27` failed / `0` skipped of `56`, `2.91s`, exit `1`, `.artifacts/p3baselinec1/red/trx-focused/focused.trx`, `.artifacts/p3baselinec1/red/focused.log`)
  - First failure: `NegativeControl_InvalidStockReply_DetectedByEvaluator(invalidReply: "Осталось −230 г Magnum.")` (log: `.artifacts/p3baselinec1/red/focused.log`).
- **Formatting check (before final gate):**
  - Command: `dotnet csharpier check server/tests/BrewBotApp.Application.Tests/Communication/Evaluation/QuantityEquivalence.cs server/tests/BrewBotApp.Application.Tests/Communication/Evaluation/InventoryDialogueBaselineTests.cs` — `PASS` (exit `0`).
- **Final GREEN (after anchoring `QuantityTokenRegex()` and formatting):**
  - Command: `./scripts/run-task-gates.ps1 -OutDir .artifacts/p3baselinec1/final -Phase final -SkipFull -FocusedProject app -FocusedFilter 'FullyQualifiedName~InventoryDialogueBaselineTests'`
  - Diff/status checks: `diff-check` exit `0` (`0.25s`), `diff-check-staged` exit `0` (`0.22s`), `git-status` exit `0` (`0.22s`).
  - Build: `PASS` (0 warnings, 0 errors, `3.88s`, exit `0`, `.artifacts/p3baselinec1/final/build.log`)
  - Focused (`app`, `InventoryDialogueBaselineTests`): `PASS` (`56` passed / `0` failed / `0` skipped of `56`, `2.88s`, exit `0`, `.artifacts/p3baselinec1/final/trx-focused/focused.trx`, `.artifacts/p3baselinec1/final/focused.log`)
  - Summary: `.artifacts/p3baselinec1/final/summary.json` (`all_passed=true`).

## Limitations, Pending Checks & Cleanup

- **Scope & limitations:** Changes are strictly local to `server/tests/BrewBotApp.Application.Tests/Communication/Evaluation/` with no production edits, new dependencies, or modifications to prior evidence (`.artifacts/p3baseline/` untouched). Offline harness does not cover live LLM, Telegram transport, or PostgreSQL.
- **Unselected checks:** Full `Application.Tests` and `Infrastructure.Tests` suites (`-SkipFull` per test-only plan) and live/PostgreSQL integration suites were not run.
- **Cleanup:** Gate evidence under `.artifacts/p3baselinec1/red` and `.artifacts/p3baselinec1/final` is retained for Codex review. No temporary files, databases, or external services remain open.
- **Stop confirmation:** All task writes and verification commands have stopped prior to publishing `RESULT`.
