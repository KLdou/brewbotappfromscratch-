# P3-DISCOVERY — Report (Antigravity)

- Branch: `feat/telegram-ai`, base `f82915e`
- Task: `P3-DISCOVERY` (model-selected domain before restricted inventory tool loop, scripted only)
- `tests_final`: `true`
- Writes/commands stopped: `true`

## Changes

- Added `server/src/BrewBotApp.Application/Communication/Turns/IInventoryDomainDiscoveryModel.cs`:
  immutable `InventoryDomainDescriptor`, `InventoryDomainDiscoveryRequest` (correlation, user text,
  immutable offered domain descriptors, remaining token budget, optional projected model context —
  no tool names, schemas, identity, route, permissions or idempotency key),
  `InventoryDomainDiscoveryResult`, and `IInventoryDomainDiscoveryModel`.
- Updated `server/src/BrewBotApp.Application/Communication/Turns/InventoryTextTurnHandler.cs`:
  - Preserved 5-arg preselected-domain constructor unchanged in behavior; added explicit 6-arg
    discovery constructor (`ArgumentNullException` on null discovery model; no silent fallback).
  - Kept all existing auth/permission/input/budget/trusted-context checks and slash bypass ahead of
    discovery.
  - Added single-place domain projection (`BuildOfferedDomains`, `IsOfferedDomain`,
    `HasToolInGroup`) deriving distinct immutable `inventory`/`canonical` offers from filtered
    `ToolDefinition.Group` values only (ignoring any other groups).
  - Added single-place token accounting (`ComputeRemainingTokens`, `TryRecordStepUsage`) shared by
    discovery and the main model loop with `long` arithmetic and `SaturatingAdd`.
  - Validated discovery output strictly (exact ordinal match, nonblank final text, both/neither/
    null/invalid-usage rejected as `ModelFailed` with valid usage recorded, exceptions as
    `ModelFailed` with no retry, cancellation propagated, overspend as `TokenBudgetExhausted`,
    exact last-token text allowed, exact last-token selection stopped on next step).
  - Restricted both schemas and binder policy after selection: `inventory` retains filtered stock
    tools (and canonical helper only when already present in filtered tools); `canonical` disables
    inventory and writes for the entire turn, including post-unique resolution (yielding `[]` tools
    instead of granting `inventory_get_detailed`).
- Added `server/tests/BrewBotApp.Application.Tests/Communication/Turns/InventoryDomainDiscoveryTests.cs`:
  27 tests covering frozen scenarios 1–4, auth/slash bypass, request privacy/immutability,
  unknown/disabled/case/padded/malformed/invalid-usage/exception/cancellation, overspend, mixed
  usage and limits, zero/max-int usage, read-only malicious receipt, canonical-to-detailed flow,
  two turns on one handler, and trusted receipt commit.
- Existing tests, domain commands, adapters, tool names/schemas, DI registrations, and
  `docs/agent-tools/README.md` left unchanged.

## Verification

Host CPU count: 16; configuration: `Release`; `max_cpu_count=0`, `max_parallel_threads=0`;
`skip_style=true` (formatting runs at pre-commit).

### Behavioral RED (scaffold only, 6-arg constructor ignored discovery)

- Command: `./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3discovery/red -FocusedProject app -FocusedFilter 'FullyQualifiedName~InventoryDomain' -SkipFull`
- Result: `build` exit 0 (45.33s, 0 warnings, 0 errors); `focused` exit 1 (3.29s): `total=25 executed=25 passed=3 failed=22 skipped=0` (behavioral assertions failed; 3 passing were null ctor, auth/slash bypass, read-only malicious receipt).
- Evidence: `.artifacts/p3discovery/red/summary.json`, `.artifacts/p3discovery/red/focused.log`, `.artifacts/p3discovery/red/trx-focused/focused.trx`.

### Final gates (unchanged final inputs)

- Command: `./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3discovery/final -FocusedProject app -FocusedFilter 'FullyQualifiedName~Communication'`
- Result: `ALL_PASSED=True`, `tests_final_candidate=true`, `concurrent_wall_sec=64.7`:
  - `diff-check` 0 (0.24s), `diff-check-staged` 0 (0.22s), `git-status` 0 (0.22s)
  - `build` 0 (38.83s, 0 warnings, 0 errors)
  - `focused` (`Communication`) 0 (3.49s): `537/537` passed, 0 failed, 0 skipped
  - `app` (`BrewBotApp.Application.Tests`) 0 (4.72s): `1992/1992` passed, 0 failed, 0 skipped
  - `infra` (`BrewBotApp.Infrastructure.Tests`) 0 (64.72s): `4768/4768` passed, 0 failed, 0 skipped
- Evidence:
  - `.artifacts/p3discovery/final/summary.json`
  - `.artifacts/p3discovery/final/trx-focused/focused.trx`
  - `.artifacts/p3discovery/final/trx-app/app.trx`
  - `.artifacts/p3discovery/final/trx-infra/infra.trx`
  - Per-step logs/exits under `.artifacts/p3discovery/final/*.{log,exit}`.

## Cleanup & Limitations

- No commits, pushes, packages, DB operations, or external calls performed.
- Formatting (`csharpier`) skipped in task gates per repo policy; runs at pre-commit.
- No live provider, Telegram host, or PostgreSQL integration tests selected for this offline pilot.
- `worker_processor_count` was not recorded by the test host in TRX.
- All task writes and commands have stopped.
