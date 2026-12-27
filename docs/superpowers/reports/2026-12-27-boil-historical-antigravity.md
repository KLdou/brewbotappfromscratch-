# P2-BOIL-HISTORICAL — Antigravity Report

- **Task:** `P2-BOIL-HISTORICAL` (05c20eabea10 P2 #2 — historical replay of active and pending boil step previews)
- **Session / Branch / Base:** `cc8ffed1-c995-4960-a96a-1085f478f736` / `feat/application` / `9610aca`
- **Mailbox:** Claimed `637 -> 638` (`RUNNING`); publishing `638 -> 639` (`RESULT`).
- **Environment:** Windows (16 logical CPUs), .NET SDK `10.0.401`, Release, `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.

## Changed Files (Allowlisted)
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionBoilStepHistoricalPreviewTests.cs` — test-only extension (no production edits):
  - Extended theory with `proposedStatus` covering all 4 existing `Completed` (`Set`/`Clear`, with/without current calc) plus `Set` with `Active` (actual start only) and `Pending` (neither actual time), each with/without current calc (`8` cases total).
  - Kept live step2 row and snapshot consistent via optional `step2Status`/`step2ActualStartAt`/`step2ActualEndAt` parameters on `CreateSeededSession`.
  - Specified ordered `legacyCodes` and `currentCodes` independently (including trailing `IbuUnavailableWithoutCompletedPositiveBoilInterval` for non-completed `Set`, and `IbuUnavailableWithoutBoilStep` for `Clear`), verifying `preview.Consequences.Count == currentCodes.Count` and exact `PreviewHash` match (human-readable strings live in `Consequences`, exact code list & order are authenticated by `PreviewHash`).
  - Verified unexpired legacy hash rejected (`Conflict/ConfirmedPreviewHash`, `FlushCount == 0`) and current hash accepted/committed.
  - Verified replay of previously committed legacy operation succeeds even when the live step2 row has since `Completed` with both actual timestamps, matching original `OperationId`, `SessionConcurrencyVersion`, `PreviousSelection`, and `CurrentSelection` snapshot/status/times, with zero writes and clean rollback (`RollbackCount == 1`).
  - Added negative case omitting the required final code from `legacyCodes` with coherently recomputed request/preview hashes and valid audit -> `InvalidData/IdempotencyKey`, zero flush/commit; kept existing forged-code assertion.
  - Used fresh `JsonDocument` inside `using` per replay so owned documents are always disposed.

## Verification
- **Note:** Test-only task covering existing behavior (no production change, no manufactured failing baseline).
- **Focused run** (logs/TRX under `.artifacts/boil-historical-637/focused/`):
  - After aligning property names (`Consequences`, `PreviousSelection`, `CurrentSelection`) and asserting `Consequences.Count` alongside exact `PreviewHash`:
  - `dotnet build server/BrewBotApp.slnx -c Release -m` — pass, 0 warnings/errors, `6.03s`, exit `0`.
  - Filtered Application (`BrewSessionBoilStepHistoricalPreviewTests|BrewSessionBoilStepPreviewTests`) — pass, `1/1` (`0` failed, `0` skipped), `1.27s`, exit `0`.
  - Filtered Infrastructure (`BrewSessionBoilStepHistoricalPreviewTests|BrewSessionBoilStepPreviewTests`) — pass, `8/8` (`0` failed, `0` skipped), `7.45s`, exit `0`.
- **Final Gates** (logs/TRX under `.artifacts/boil-historical-637/final/`, CPU=`16`, concurrent test runs):
  - `dotnet tool restore` + `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` + `dotnet csharpier format .` + `./scripts/check-code-style.ps1` — pass (`1700` files checked), `74.01s`, exit `0`.
  - `git diff --check` — pass, exit `0`.
  - `dotnet build server/BrewBotApp.slnx -c Release -m` — pass, 0 warnings/errors, `6.07s`, exit `0`.
  - Application unit tests (`--no-build -c Release`) — pass, `1269/1269` (`0` failed, `0` skipped), `2.18s`, exit `0`.
  - Infrastructure unit tests (`--no-build -c Release`) — pass, `3164/3164` (`0` failed, `0` skipped), `192.58s`, exit `0`.

## Notes, Scope & Cleanup
- Unselected checks: GET / Postgres / RoundTrip integration tests were intentionally skipped per offline test-only plan; no production, DB, or integration files touched; no commits created.
- Retained evidence: `.artifacts/boil-historical-637/`.
- All task writes and commands have stopped.

## Codex acceptance 640
Reviewed the eight-case matrix, including the exact missing-interval outcome,
legacy hash replay vs live validation, snapshot identity and corruption rejection.
Independent offline gates (16 logical CPUs): restore, style (34.02s), format
(1.19s), style check, diff check and Release -m (2.37s, 0 warnings/errors)
exit 0. Concurrent --no-build TRX (MaxCpuCount and MaxParallelThreads 0):
Application 1269/0/0 (3.91s), Infrastructure 3164/0/0 (186.34s), both exit 0.
Test-only; no DB or integration run.
Removed scoped boil-historical-637 and boil-historical-640 evidence after review.
