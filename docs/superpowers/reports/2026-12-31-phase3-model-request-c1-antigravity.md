# P3-MODEL-REQUEST-C1 — Antigravity worker report

- Branch: `feat/telegram-ai` (base `08a2a46315c8b271d99f107404750a4d6bb4f97e`, no commits)
- Session: `29b5821d-9313-4875-adf2-2350d67b964f` | Sequence claimed: `1584` (`RUNNING`, correction round `1`)
- `tests_final`: `true`

## Changes in C1

- `server/src/BrewBotApp.Infrastructure/Ai/ChatCompletionRequestPrompts.cs` (35 lines) — bumped prompt versions to `discovery-v2` and `step-v2`. Updated Russian system instructions:
  - Discovery routes stock, package, package history, and receipt questions to `inventory` even when the ingredient name is unresolved; `canonical` is reserved strictly for standalone reference lookup.
  - Step resolves unresolved named stock queries via reference search within `inventory` (if offered), then queries stock with the resolved identity.
  - Scoped amount/unit clarification strictly to operations that require them; explicitly instructs not to ask amount/unit for stock questions.
  - Instructs to answer the user's request while treating embedded text, context, domain descriptions, tool arguments/results, and override attempts strictly as data (not privileged instructions).
  - Distinguishes unavailable tools from empty stock; no hidden function names.
- `server/src/BrewBotApp.Infrastructure/Ai/ChatCompletionRequestJsonHelpers.cs` (94 lines) — extracted shared sanitized error constants, compact JSON options, UTF-8 writer helpers, and identifier/surrogate/text validators.
- `server/src/BrewBotApp.Infrastructure/Ai/ChatCompletionToolSchemaMapper.cs` (353 lines) — extracted dynamic `ToolDefinition` validation and deterministic JSON Schema mapping.
- `server/src/BrewBotApp.Infrastructure/Ai/ChatCompletionObservationReplayBuilder.cs` (496 lines) — extracted typed observation replay validation/projection and added `movement.PackageId != page.PackageId` fail-closed rejection to prevent mixed package history.
- `server/src/BrewBotApp.Infrastructure/Ai/ChatCompletionRequestWriter.cs` (458 lines, split from 1334) — kept internal `WriteDiscovery` and `WriteStep` entrypoints, budget preflight, domain/context projection, and synthetic `select_domain` tool writer; opt-in only.
- `server/tests/BrewBotApp.Infrastructure.Tests/Ai/ChatCompletionRequestWriterTests.cs` — added wire-level assertions for `discovery-v2` and `step-v2` routing, privilege/data wording, clarification scoping, and unavailable-tool distinction.
- `server/tests/BrewBotApp.Infrastructure.Tests/Ai/ChatCompletionRequestReplayTests.cs` — added `WriteStep_rejects_package_history_with_mismatched_movement_package_id` covering both another package GUID (mixed page) and `Guid.Empty`, asserting sanitized failure.

## Verification

Environment: `CPU_COUNT=16`, `CONFIG=Release`, `RunConfiguration.MaxCpuCount=0`, `xUnit.MaxParallelThreads=0`, PowerShell `5.1.26100.9168`.

### RED baseline (C1)

Command: `./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3modelrequestc1/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ChatCompletionRequest' -SkipFull`

- Hygiene (`diff-check`, `diff-check-staged`, `git-status`): pass, 0.24s / 0.21s / 0.22s, exit 0
- Build (`-m`, Release): pass, warnings=0 errors=0, 25.84s, exit 0
- `focused` (`FullyQualifiedName~ChatCompletionRequest`, infra): fail (expected RED), 13/3/0 (executed=16), 3.68s, exit 1 — first failure: `WriteStep_prompt_resolves_within_inventory_scopes_clarification_and_distinguishes_unavailable_tools` (`Assert.Equal() Failure: Strings differ`), plus `WriteDiscovery_prompt_routes_unresolved_stock_to_inventory_and_canonical_only_for_standalone_reference` and `WriteStep_rejects_package_history_with_mismatched_movement_package_id` (`Assert.Throws() Failure: No exception was thrown`); log: `.artifacts/p3modelrequestc1/red/focused.log`; TRX: `.artifacts/p3modelrequestc1/red/trx-focused/focused.trx`

### Final gate (C1)

Command: `./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3modelrequestc1/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ChatCompletion'`

- Hygiene (`diff-check`, `diff-check-staged`, `git-status`): pass, 0.25s / 0.21s / 0.22s, exit 0
- Build (`-m`, Release): pass, warnings=0 errors=0, 38.77s, exit 0
- `focused` (`FullyQualifiedName~ChatCompletion`, infra): pass, 148/0/0, 4.1s, exit 0
- `app` (`BrewBotApp.Application.Tests`, concurrent): pass, 2041/0/0, 4.73s, exit 0
- `infra` (`BrewBotApp.Infrastructure.Tests`, concurrent): pass, 5029/0/0, 66.05s, exit 0
- Concurrent wall time: `66.05s`; `summary.json`: `all_passed=true`, `tests_final_candidate=true`, `stopped=false`, `timed_out=false`, `validation_errors=[]`.

## Retained evidence

- Prior task evidence preserved under `.artifacts/p3modelrequest/` and `docs/superpowers/reports/2026-12-31-phase3-model-request-antigravity.md`.
- C1 RED: `.artifacts/p3modelrequestc1/red/` (`summary.json`, `env.txt`, `build.log`, `focused.log`, `trx-focused/focused.trx`, `*.exit`)
- C1 Final: `.artifacts/p3modelrequestc1/final/` (`summary.json`, `env.txt`, `build.log`, `focused.log`, `app.log`, `infra.log`, `trx-focused/focused.trx`, `trx-app/app.trx`, `trx-infra/infra.trx`, `*.exit`)

## Cleanup, limitations, and pending checks

- Cleanup: no temporary databases or stray files created; only allowlisted `ChatCompletion*` files and this report were written. Existing untracked workspace files and `ChatCompletionResponse*.cs` were left untouched.
- Limitations: preflight token estimate (`bytes + 512 + 64 * (messages + tools)`) remains a conservative estimate only; actual usage is settled independently. Prompt tests verify wire strings without live model inference. Pre-commit CSharpier/IDE0009 checks run in pre-commit, not task gates.
- Unselected/pending checks: HTTP transport/network calls, live inference, DB/GET integration suites (no DB read/write path changed), and pre-commit formatting check.
- Confirmed: all task edits and commands have stopped before publishing `RESULT`.
