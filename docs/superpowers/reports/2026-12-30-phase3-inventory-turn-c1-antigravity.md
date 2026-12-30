# P3-INVENTORY-TURN-C1 — Correction 1 Report (Antigravity)

- **Task:** `P3-INVENTORY-TURN-C1` (Correction 1 on `feat/telegram-ai`)
- **Plan:** `docs/superpowers/plans/2026-12-30-phase3-inventory-turn.md`
- **tests_final:** `true` (all final Release gates passed on unchanged final source/test inputs)

## Changed Files

- `server/src/BrewBotApp.Application/Communication/Turns/InventoryTurnTrace.cs` — added additive `InventoryToolProposalOutcome.RejectedMalformedProposal = 10` (existing API and enum values preserved).
- `server/src/BrewBotApp.Application/Communication/Turns/InventoryTextTurnHandler.cs` — recorded one safe `RejectedMalformedProposal` trace entry when a model step contains both a proposal and nonblank final text (usage accounted, `ModelFailed`, no text/dispatch/service calls); added post-await `cancellationToken.ThrowIfCancellationRequested()` for model and read-tool awaits while preserving already committed receipts on late cancellation; replaced repeated 15-argument `BuildResult` calls with local per-turn `Finish`, `RecordProposal`, and `RecordDispatch` helpers (zero shared mutable state); removed unreachable `mutationAttempted` branch.
- `server/tests/BrewBotApp.Application.Tests/Communication/Turns/InventoryTextTurnTests.cs` — added 4 tests covering malformed step with both proposal + final text (with privacy check), malformed step with neither, cancellation during model returning terminal text, and late cancellation during receipt commit preserving the committed receipt.

## Verification

Environment: `CPU_COUNT=16`, `CONFIG=Release`, `RunConfiguration.MaxCpuCount=0`, `xUnit.MaxParallelThreads=0`, PowerShell `5.1.26100.9168`.

### Behavioral RED (`.artifacts/p3turnc1/red`)
Command: `./scripts/run-task-gates.ps1 -OutDir .artifacts/p3turnc1/red -Phase baseline -SkipFull -FocusedProject app -FocusedFilter 'FullyQualifiedName~InventoryTextTurnTests'`
- `build`: PASS, warnings=0, errors=0, elapsed=14.14s, exit=0
- `focused` (`InventoryTextTurnTests`): FAIL (expected RED), 40/2/0 (42 executed), elapsed=2.9s, exit=1 — failed: `HandleAsync_MalformedStepWithBothProposalAndFinalText_ReturnsModelFailedWithSafeProposalTrace` (`Assert.Single() Failure: The collection was empty`) and `HandleAsync_CancellationDuringModelReturningTerminalText_ThrowsOperationCanceledException` (`Assert.ThrowsAny() Failure: No exception was thrown`); log: `.artifacts/p3turnc1/red/focused.log`

### Final Release Gates (`.artifacts/p3turnc1/final`)
Command: `./scripts/run-task-gates.ps1 -OutDir .artifacts/p3turnc1/final -Phase final -FocusedProject app -FocusedFilter 'FullyQualifiedName~InventoryTextTurnTests'`
- `diff-check` / `diff-check-staged` / `git-status`: PASS, elapsed=0.25s / 0.21s / 0.21s, exit=0
- `build`: PASS, warnings=0, errors=0, elapsed=13.06s, exit=0
- `focused` (`InventoryTextTurnTests`): PASS, 42/0/0 (42 executed), elapsed=2.89s, exit=0
- `app` (`BrewBotApp.Application.Tests`): PASS, 1511/0/0 (1511 executed), elapsed=3.9s, exit=0
- `infra` (`BrewBotApp.Infrastructure.Tests`): PASS, 3753/0/0 (3753 executed), elapsed=55.39s, exit=0
- Concurrent wall time (`app` + `infra`): `55.39s`; `ALL_PASSED=True`; `tests_final_candidate=true`.

## Evidence Paths

- RED summary/TRX/logs: `.artifacts/p3turnc1/red/summary.json`, `.artifacts/p3turnc1/red/trx-focused/focused.trx`, `.artifacts/p3turnc1/red/focused.log`
- Final summary/env/status: `.artifacts/p3turnc1/final/summary.json`, `.artifacts/p3turnc1/final/env.txt`, `.artifacts/p3turnc1/final/git-status.txt`
- Final TRX: `.artifacts/p3turnc1/final/trx-focused/focused.trx`, `.artifacts/p3turnc1/final/trx-app/app.trx`, `.artifacts/p3turnc1/final/trx-infra/infra.trx`

## Cleanup, Limitations & Stop Confirmation

- **Cleanup:** Retained `.artifacts/p3turnc1/` evidence for Codex review; no stray files, commits, external calls, or database operations performed.
- **Limitations / Pending:** Offline unit verification only; no integration/DB suites selected per targeted policy (no DB read/write paths changed). CSharpier formatting runs at pre-commit.
- **Stop Confirmation:** All task writes and commands stopped before publishing `RESULT`.
