# P2-GET-READY-22 — Implementer Report (Antigravity)

- **Task:** `P2-GET-READY-22` (`22.1`) — durable readiness transition
- **Branch / Base:** `feat/application` at `5098ed6`
- **Plan:** `docs/superpowers/plans/2026-12-28-get-ready-transition.md`
- **Status:** `completed` (`tests_final=true`, `commands_stopped=true`)

## Independent Validation (Verdict)
- **22.1 (`ExternalReview/brewbot-review-d24591338d53.md:7`, P2 at `d24591338d53` vs `HEAD` `5098ed6`):** **Confirmed.**
  - In `ReadTestDatabaseProvisioner.ProvisionNewGenerationAsync` (`ReadTestDatabaseProvisioner.cs:448-512`), local `record` was mutated to `Stage = "Ready"` *before* `onReadyBeforePublish` and *before* `ReadDatabaseRegistry.SaveEntry(this.registryDirectory, record)`.
  - If `onReadyBeforePublish` (e.g., `ActualResultGetRecovery.Save` in `ActualResultGetCommands.cs:737-752`) or `SaveEntry` threw before persisting `Ready`, the `catch` block passed the locally promoted `Ready` record to `ReadCleanupCoordinator.HandleProvisioningFailureAsync`, which skipped cleanup and skipped marking `Failed`, leaving the database/role orphaned and `AclConfigured` blocking subsequent commands.
  - Conversely, when `SaveEntry` fails after writing `{gen}.stage.json` (`Ready`) but before replacing `registry.json`, `ReadDatabaseRegistry.LoadEntries`/`FindEntry` reconciles journal `Ready` ahead of central `AclConfigured`; failure handling must consult this authoritative durable state rather than local memory.

## Changes Made (Strictly Within Scope)
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadDatabaseRegistry.cs`: Added `internal` `SaveEntry` overload with optional deterministic local `beforeStageWrite` and `beforeCentralReplace` seams (public `SaveEntry` unchanged) and exposed `internal` `HasSameImmutableIdentity` shared with `EnsureSameIdentity`.
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadProvisioningReadyTransition.cs` (new `internal`):
  - `PromoteToReadyAndPublishAsync`: Builds a separate `readyCandidate = currentRecord with { Stage = "Ready" }`, invokes `onReadyBeforePublish(readyCandidate)` first (preserving marker order), persists `readyCandidate` via `SaveEntry`, and only then publishes settings; caller's `currentRecord` is never promoted before durable `Ready` persistence succeeds.
  - `HandleProvisioningFailureAsync`: Inspects authoritative durable state via `ReadDatabaseRegistry.FindEntry` (which reconciles `{gen}.stage.json` ahead of `registry.json`), verifies exact immutable identity via `HasSameImmutableIdentity`, retains any durably `Ready` generation (including journal-only `Ready` and post-`Ready` publish failures) without cleanup or `Failed` rewrite, runs `ReadCleanupCoordinator.HandleProvisioningFailureAsync(durableEntry, cleanup)` and marks `Failed` only for confirmed same-identity in-flight non-ready stages (`IntentSaved`..`AclConfigured`) when cleanup completes, and fails closed with safe `AggregateException` diagnostics (zero raw paths/secrets, preserving original cause/cancellation) on missing, corrupt, foreign, or unexpected durable state.
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadTestDatabaseProvisioner.cs`: Wired steps 7–8 and the provisioning `catch` block to `ReadProvisioningReadyTransition.PromoteToReadyAndPublishAsync` and `HandleProvisioningFailureAsync`.
- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ReadProvisioningReadyTransitionTests.cs` (new): 10 synthetic offline test cases covering callback failure before `Ready`, `SaveEntry` failure before stage write, `SaveEntry` failure after `Ready` stage write before central replace, successful transition ordering, post-`Ready` publish cancellation, missing/corrupt/foreign durable state (fail-closed + safe diagnostic without paths/nonces), incomplete cleanup retention, and unexpected `CleanedUp` stage fail-closed.

## Verification & Evidence
- **Behavioral RED (`.artifacts/ready221/red`):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/ready221/red -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ReadProvisioningReadyTransition'` -> `build` EXIT 0 (`0W/0E`, `39.05s`), `focused` EXIT 1 (`3/8` passed, `5` failed on callback failure, pre-stage failure, and missing/corrupt/foreign fail-closed checks).
- **Final Offline Gates (`.artifacts/ready221/final2`):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/ready221/final2 -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ReadProvisioning|FullyQualifiedName~ReadDatabaseRegistry|FullyQualifiedName~ActualResultGet'` -> `ALL_PASSED=True` (`cpu_count=16`, `max_cpu_count=0`, `max_parallel_threads=0`, `skip_style=true`; prior `.artifacts/ready221/final` had `177/178` due to raw `registryFilePath` bubbling from `LoadEntriesCore` into `AggregateException.Message`, sanitized with safe wrapper inner exception):
  - `diff-check`: EXIT 0 (`0.07s`) | `git-status`: EXIT 0 (`0.09s`) | `build` (Release): EXIT 0 (`8.87s`, `0W/0E`)
  - `focused`: EXIT 0 (`21.00s`, `178/178` passed) — `.artifacts/ready221/final2/trx-focused/focused.trx`
  - `app` (`Application.Tests`): EXIT 0 (`4.64s`, `1307/1307` passed) — `.artifacts/ready221/final2/trx-app/app.trx`
  - `infra` (`Infrastructure.Tests`): EXIT 0 (`52.75s`, `3491/3491` passed, `0` failed, `0` skipped) — `.artifacts/ready221/final2/trx-infra/infra.trx` | `CONCURRENT_WALL`: `54.84s`

## Cleanup & Gaps
- Offline synthetic files and fake cleanup only; no live PostgreSQL, real settings, lifecycle commands, staging, or commits performed. Style check deferred to pre-commit per plan.
- Retained `.artifacts/ready221/{red,final,final2}`. All task writes and commands stopped prior to publishing `RESULT`.


## Codex Correction 1 (`P2-GET-READY-22-C1`)
- **Status:** `completed` (`tests_final=true`, `commands_stopped=true`)
- **Fixes Applied:**
  - `ReadProvisioningReadyTransition.cs`: Removed the test-only wrapper and consolidated into a single production entry point `CommitReadyAndPublishAsync(...)` shared by `ReadTestDatabaseProvisioner` and tests. Promotes `committedRecord = readyCandidate` immediately after `SaveEntry(Ready)` succeeds (before `publishSettingsAsync`), and in `HandleProvisioningFailureAsync` guarantees a known committed `Ready` generation is NEVER cleaned up or rewritten to `Failed` even if the durable registry subsequently appears stale (`AclConfigured`), missing, corrupt, or foreign (retaining normal rethrow when durable state confirms `Ready`, and failing closed with safe `AggregateException` preserving the original cause when durable state disagrees). Kept full durable inspection, identity checks, and journal-ahead-of-central reconciliation for ambiguous `SaveEntry` exceptions.
  - `ReadTestDatabaseProvisioner.cs`: Closed the steps 1–6 `try/catch` before steps 7–8 and invoked `ReadProvisioningReadyTransition.CommitReadyAndPublishAsync(...)` directly after it so there is zero double cleanup in an outer `catch`.
  - `ReadProvisioningReadyTransitionTests.cs`: Updated all tests to invoke `CommitReadyAndPublishAsync` directly and added `Post_Ready_publish_failure_with_stale_same_identity_AclConfigured_registry_never_cleans_up_or_marks_Failed` (11 total synthetic tests).
- **Behavioral RED (`.artifacts/ready221/red2`):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/ready221/red2 -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ReadProvisioningReadyTransition'` -> `build` EXIT 0 (`0W/0E`, `21.09s`), `focused` EXIT 1 (`10/11` passed, `1` failed on the new post-Ready publish failure with stale same-identity `AclConfigured` registry view).
- **Final Offline Gates (`.artifacts/ready221/final3`):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/ready221/final3 -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ReadProvisioning|FullyQualifiedName~ReadDatabaseRegistry|FullyQualifiedName~ActualResultGet'` -> `ALL_PASSED=True` (`cpu_count=16`, `max_cpu_count=0`, `max_parallel_threads=0`, `skip_style=true`):
  - `diff-check`: EXIT 0 (`0.07s`) | `git-status`: EXIT 0 (`0.08s`) | `build` (Release): EXIT 0 (`23.65s`, `0W/0E`)
  - `focused`: EXIT 0 (`21.34s`, `179/179` passed) — `.artifacts/ready221/final3/trx-focused/focused.trx`
  - `app` (`Application.Tests`): EXIT 0 (`3.97s`, `1307/1307` passed) — `.artifacts/ready221/final3/trx-app/app.trx`
  - `infra` (`Infrastructure.Tests`): EXIT 0 (`57.72s`, `3492/3492` passed, `0` failed, `0` skipped) — `.artifacts/ready221/final3/trx-infra/infra.trx` | `CONCURRENT_WALL`: `59.78s`
- **Retained Evidence & Cleanup:** Preserved `.artifacts/ready221/{red,final,final2,red2,final3}`. No DB, staging, or commits. All task writes and commands stopped prior to publishing `RESULT`.
