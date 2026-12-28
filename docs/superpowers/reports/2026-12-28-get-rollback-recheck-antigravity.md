# P2-GET-ROLLBACK-22 — Implementer Report (Antigravity/Gemini)

- **Branch / Base:** `feat/application` at `b1afe3ac6190c313b2cdd1fba81bdfc13b87c54a` (`b1afe3a`)
- **Plan:** `docs/superpowers/plans/2026-12-28-get-rollback-recheck.md`
- **Status:** `completed` | `tests_final=true` | `commands_stopped=true`

## Independent Finding Verdict
- **22.2 (`ExternalReview/brewbot-review-d24591338d53.md:15`) — Confirmed on `b1afe3a`:** In `ActualResultGetSelection.RollbackAsync`, `ActualResultGetRecovery.ValidateCanProceedForRollback` ran only before async `ValidateReaderFileAsync` calls for `R` and `A`. On the `A == R` idempotent branch (`ActualResultGetSelection.cs:365-398`), only `A` and `R` hashes were re-checked before `ActualResultGetRecovery.Clear(...)`, allowing lost/modified `B`, drifted/corrupted/deleted recovery markers, drifted/unfinished registry state, or newly appeared markers (when no initial marker existed) to be ignored or cleared. This violated `2026-12-17-brew-actual-results-get-provision-c2.md:41-46` and `ActualResultGetMaintenance.md:79-82`.

## Changes (Allowlist Only)
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ActualResultGetRecovery.cs`: Added `internal LoadWithSha256(string, out string?)` to compute exact recovery-marker SHA-256 and deserialize from a single read (`Load` delegates to it; public API unchanged).
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ActualResultGetSelection.cs`: In `RollbackAsync`, captured initial marker + SHA-256 via `LoadWithSha256`. On the `A == R` branch:
  - When `recoveryState is not null`, added `RevalidateInterruptedRollbackEvidenceBeforeClear` immediately before `Clear`: verifies the original marker is still present and unchanged (SHA-256 + record equality), revalidates exact `A`/`B`/`R` hashes and generations via `ActualResultGetRecovery.ValidateCanProceedForRollback`, re-checks registry (`EnsureNoUnfinishedRegistryStages`, `RequireMatchingReadyRegistryEntry` for `B` and `R`, `ValidateDistinctGenerationsSameServer`) without any live `B` connection, and re-verifies path/reparse-point and `A`/`R`/`B`/marker bytes before clearing.
  - When `recoveryState is null`, preserves the verified no-op (including absent `B`), fails closed with `UnresolvedRecoveryState` if a recovery marker newly appeared, and never calls `Clear`.
  - Forward replace, `ActivateAsync`, and 22.3 untouched.
- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ActualResultGetRollbackRecheckTests.cs`: Added 11 offline synthetic-file test cases covering `RollbackAsync` (`B` deleted/modified during async `A` validation after `RollbackVerifyingA`; marker modified/corrupted/deleted; registry `B` not-ready/missing/unfinished-stage; positive unchanged interrupted rollback; no-marker absent `B`; no-marker newly appeared marker), asserting actual bytes, marker state, `FailureKind`, and zero live `B` validation.

## Verification & Evidence
- **Host / Concurrency:** `cpu_count=16`, `Configuration=Release`, `max_cpu_count=0`, `max_parallel_threads=0`, `skip_style=true` (style formatted via `dotnet csharpier format` on the 3 touched files; pre-commit style only per plan).
- **RED 1 (`.artifacts/rollback222/red`):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/rollback222/red -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ActualResultGet'` — `build` `EXIT=1` (`0W/1E`, `38.35s`; `ReadDatabaseRegistry.GetStageFilePath` does not exist).
- **RED 2 (`.artifacts/rollback222/red2`):** Same RED command after fixing stage path — `build` `EXIT=0` (`0W/0E`, `20.51s`), `focused` `EXIT=1` (`21.61s`, `147/155` passed, `8` failed: `B` deleted, `B` modified, marker modified/corrupted/deleted, registry `b_missing`/`unfinished_stage`, and newly appeared marker). Note: `b_not_ready` initially threw inside `OnValidateCall` (`SaveEntry` rejected `Ready -> Failed`); fixed setup and added explicit `FailureKind` assertions across all drift tests before final run.
- **Format:** `dotnet csharpier format` on the 3 touched files (`EXIT=0`, `1102ms`).
- **Final (`.artifacts/rollback222/final`):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/rollback222/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ActualResultGet'` — `ALL_PASSED=True`:
  - `diff-check`: `EXIT=0` (`0.09s`), `git-status`: `EXIT=0` (`0.07s`)
  - `build`: `EXIT=0` (`24.7s`, `0W/0E`)
  - `focused`: `EXIT=0` (`20.78s`, `155/155`, `0` failed, `0` skipped) — `.artifacts/rollback222/final/trx-focused/focused.trx`
  - `app`: `EXIT=0` (`4.39s`, `1307/1307`, `0` failed, `0` skipped) — `.artifacts/rollback222/final/trx-app/app.trx`
  - `infra`: `EXIT=0` (`55.99s`, `3503/3503`, `0` failed, `0` skipped) — `.artifacts/rollback222/final/trx-infra/infra.trx`
  - `CONCURRENT_WALL=58.03s`; summary at `.artifacts/rollback222/final/summary.json`.

## Cleanup, Limitations & Handoff
- Temporary test directories cleaned via `IDisposable`; `.artifacts/rollback222/{red,red2,final}` preserved for Codex inspection. No DB, real settings, credentials, staging, or commits touched.
- Offline synthetic-file verification only; live PostgreSQL/GET integration and pre-commit style check remain outside this task scope.
- All task writes and commands stopped prior to `RESULT` publication.
