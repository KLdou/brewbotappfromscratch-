# P3-INVENTORY-BINDING-C1 — Antigravity Report

- **Task:** `P3-INVENTORY-BINDING-C1` (correction 1 on `feat/telegram-ai`)
- **Plan:** `docs/superpowers/plans/2026-12-30-phase3-inventory-binding.md` (Correction 1)
- **tests_final:** `true`

## Changes

- `server/src/BrewBotApp.Application/Communication/Tools/Binding/ExactJsonDecimalParser.cs` (new):
  linear-time, stack-allocated exact positive decimal verifier (`IsExactPositiveDecimal`) over raw
  UTF-8 number spans without `BigInteger`, repeated division, or `Math.Abs(int.MinValue)`. Ignores
  insignificant trailing fractional zeros and bounds exponent parsing safely in `long`.
- `server/src/BrewBotApp.Application/Communication/Tools/Binding/InventoryToolDefinitions.cs` (new):
  extracted provider-neutral tool definition builders, policy selection, and shared binding
  constants/ingredient kinds out of `InventoryToolBinder.cs`.
- `server/src/BrewBotApp.Application/Communication/Tools/Binding/InventoryToolBinder.cs`:
  switched UTF-8 encoding from `Encoding.UTF8` (replacement fallback) to strict
  `UTF8Encoding(false, true)`, delegated definition discovery to `InventoryToolDefinitions` and
  exact decimal checks to `ExactJsonDecimalParser`. Public surface unchanged.
- `server/tests/BrewBotApp.Application.Tests/Communication/Tools/Binding/InventoryToolBindingTests.cs`:
  added behavioral RED/GREEN coverage for raw in-memory isolated UTF-16 surrogate rejection
  (`InvalidJson`, no bound write, no payload leak), valid non-BMP surrogate pair preservation,
  10,000 trailing zeros after `1.0` (exact) and followed by `1` (reject), `1e-2147483648`
  (reject without throwing), valid exponent (`1.25e2`), and `decimal.MaxValue`.

## Verification

1. **Behavioral RED (`baseline`, `-SkipFull`):**
   - Command: `.\scripts\run-task-gates.ps1 -OutDir .artifacts\p3bindingc1\baseline -Phase baseline -SkipFull -FocusedProject app -FocusedFilter 'FullyQualifiedName~InventoryToolBindingTests'`
   - Result: exit `1` (`build` 0w/0e in 3.94s; `focused` exit `1` in 2.89s — 35/36 passed, 1 failed on raw isolated UTF-16 surrogate before strict UTF-8 encoding).
   - Evidence: `.artifacts/p3bindingc1/baseline/summary.json`, `.artifacts/p3bindingc1/baseline/trx-focused/focused.trx`.
2. **Final Release gates (`final`, unchanged final inputs):**
   - Command: `.\scripts\run-task-gates.ps1 -OutDir .artifacts\p3bindingc1\final -Phase final -FocusedProject app -FocusedFilter 'FullyQualifiedName~InventoryToolBindingTests'`
   - Result: exit `0`, `ALL_PASSED=True`, `diff-check` 0 (0.25s), `diff-check-staged` 0 (0.21s), `build` 0w/0e (14.9s), `focused` 36/36 passed (2.86s), `app` 1469/1469 passed (4.13s), `infra` 3753/3753 passed (68.43s), concurrent wall `68.43s`.
   - Evidence: `.artifacts/p3bindingc1/final/summary.json`, `.artifacts/p3bindingc1/final/trx-focused/focused.trx`, `.artifacts/p3bindingc1/final/trx-app/app.trx`, `.artifacts/p3bindingc1/final/trx-infra/infra.trx`.

## Cleanup, Limitations, and Handoff

- No commits made; no DB, network, external calls, or out-of-scope file edits.
- `.artifacts/p3bindingc1` retained for Codex inspection.
- All task writes and commands have stopped prior to publishing `RESULT`.
