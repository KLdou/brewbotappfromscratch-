# P2-GET-REPLACE-22 — Implementer Report (Antigravity/Gemini)

- **Branch / Base:** `feat/application` at `d0913bb2f8f20713fe96b8ff6da71af27a23f9b7` (`d0913bb`)
- **Plan:** `docs/superpowers/plans/2026-12-28-get-replace-outcome.md`
- **Status:** `completed` | `tests_final=true` | `commands_stopped=true`

## Independent Finding Verdicts (at Reviewed SHAs & `d0913bb`)
- **22.3 (`ExternalReview/brewbot-review-d24591338d53.md:23`) — Confirmed production gap:** In both `ActivateAsync` and `RollbackAsync`, `PublishGuardedAsync` and `ActualResultGetRecovery.Save(...VerifyingA)` were unprotected: a failure advancing to `VerifyingA` threw a raw `IOException` after A was already replaced, and a post-replace cleanup exception from `ReadSettingsPublisher` was misclassified as `SourceChangedBeforeReplace`. Verified via 8 behavioral RED failures across `activate` and `rollback`.
- **19.2 (`ExternalReview/brewbot-review-6dc9e7b5c2e5.md:26`) — Confirmed documentation boundary (existing restart-refusal tests already present):** Verified both with-marker (`ActualResultGetRecoveryTests.cs:54`, `UnresolvedRecoveryState`) and without-marker (`ActualResultGetRecoveryTests.cs:288-310`, `ExistingReadyTargetWithoutSettings`) offline restart-refusal tests already enforce zero duplicate provisioning and preserved `Ready` records. Documented the manual-only boundary in `ActualResultGetMaintenance.md` (ephemeral in-process credentials not recoverable from `registry.json`; no duplicate, deletion, automatic repair, or new credential store). No provisioning behavior changed.
- **19.3 (`ExternalReview/brewbot-review-6dc9e7b5c2e5.md:34`) — Confirmed live-acceptance boundary & added offline cycle test:** Historical live acceptance verified `B` and `activate`, not live `rollback`. Documented the exact unverified live boundary and future opt-in live reversible acceptance cycle in `ActualResultGetMaintenance.md`, and added an offline selector temp-file `activate -> rollback -> activate` cycle test verifying `A == B / R / B`, stable `B`/`R`, and cleared markers (without claiming live coverage).

## Changes (Allowlist Only)
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadSettingsPublisher.cs`: Added `internal` `PublishExactBytesAsync` overload with optional `Action<string>? afterReplaceBeforeCleanup` seam (invoked only after `File.Replace`/`File.Move` succeeds, with `CleanupTemporaryFiles` still guaranteed in inner `finally`). Public signature and semantics unchanged.
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ActualResultGetSelection.cs`:
  - Added `internal Action<string>? AfterReplaceBeforeCleanupHook { get; init; }` and shared `ReplaceActiveAndAdvancePhaseAsync(...)` called by both `ActivateAsync` and `RollbackAsync`.
  - Invokes existing `beforeRecoverySaveHook?.Invoke(verifyingPhase)` before saving `VerifyingA`.
  - On failure in `replace-a`, revalidates paths before observing A, never overwrites external bytes or clears the durable `ReplacingA` marker, and distinguishes: unchanged A (retains specific failure / cancellation / `ReplaceNotApplied`), observed target bytes (`ReplacedPendingVerification`, without inferring authorship), external bytes (`ActiveModifiedExternally`, preserving pre-replace `SourceChangedBeforeReplace`), and path/read/missing ambiguity (`ReplaceOutcomeUnconfirmed`). CLI `ActualResultGetCommands` exposes all safe `FailureKind` values via `FormatSafeDiagnostic`. Existing `VerifyAndRestoreAfterReplaceAsync` protocol, restore hooks, and cancellation preserved.
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ActualResultGetMaintenance.md`: Documented `22.3` replace-and-advance failure classification, `19.2` manual-only `Ready`-without-`B` boundary, and `19.3` unverified live-rollback boundary + future opt-in live reversible acceptance cycle.
- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ActualResultGetReplaceOutcomeTests.cs`: Added 11 offline temp-file test cases covering `22.3` (both `activate` and `rollback`: `VerifyingA` save failure, post-replace cleanup failure, external A after post-replace failure, missing A after post-replace failure, pre-write failure with unchanged A) and `19.3` (`activate -> rollback -> activate` cycle).

## Verification & Evidence
- **Host / Concurrency:** `cpu_count=16`, `Configuration=Release`, `max_cpu_count=0`, `max_parallel_threads=0`, `skip_style=true` (`dotnet csharpier format` formatted 3 touched C# files in `1064ms`; pre-commit style only per plan).
- **RED (`.artifacts/replace22/red`):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/replace22/red -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ActualResultGet'` — `build` `EXIT=0` (`0W/0E`, `38.26s`), `focused` `EXIT=1` (`22.48s`, `158/166` passed, `8` failed across `activate` and `rollback` for all 4 post-replace failure scenarios).
- **Final (`.artifacts/replace22/final`):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/replace22/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ActualResultGet|FullyQualifiedName~ReadSettingsPublisher'` — `ALL_PASSED=True`:
  - `diff-check`: `EXIT=0` (`0.08s`), `git-status`: `EXIT=0` (`0.07s`), `build`: `EXIT=0` (`25.48s`, `0W/0E`)
  - `focused`: `EXIT=0` (`21.67s`, `166/166`, `0` failed, `0` skipped) — `.artifacts/replace22/final/trx-focused/focused.trx`
  - `app`: `EXIT=0` (`4.84s`, `1307/1307`, `0` failed, `0` skipped) — `.artifacts/replace22/final/trx-app/app.trx`
  - `infra`: `EXIT=0` (`55.2s`, `3540/3540`, `0` failed, `0` skipped) — `.artifacts/replace22/final/trx-infra/infra.trx`
  - `CONCURRENT_WALL=57.23s`; summary at `.artifacts/replace22/final/summary.json`.

## Cleanup, Boundaries & Handoff
- Temp sandboxes cleaned via `IDisposable`; `.artifacts/replace22/{red,final}` preserved for Codex inspection. No DB, real settings, credentials, staging, or commits touched.
- Offline synthetic verification only; live PostgreSQL rollback/reversible acceptance remains explicitly unverified and requires separate opt-in authorization.
- All task writes and commands stopped prior to `RESULT` publication.
