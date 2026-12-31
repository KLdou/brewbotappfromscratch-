# P3-DISCOVERY-C1 — Report (Antigravity)

- Branch: `feat/telegram-ai`, base `f82915e`
- Task: `P3-DISCOVERY-C1` (correction round `1` for `P3-DISCOVERY`; keep concrete tool schemas and proposals inside the selection)
- `tests_final`: `true`
- Writes/commands stopped: `true`

## Changes

Only `InventoryTextTurnHandler.cs` and `InventoryDomainDiscoveryTests.cs` were modified for C1; prior `P3-DISCOVERY` evidence and all other files were left untouched.

- Updated `server/src/BrewBotApp.Application/Communication/Turns/InventoryTextTurnHandler.cs`:
  - Dynamic mode only (`this.domainDiscoveryModel is not null`): introduced `NarrowDynamicTools`, `IsKnownToolAllowedByPolicy`, and shared `IsToolPermittedForContext` (reused by `FilterToolsForContext` with no change to preselected 5-arg behavior).
  - Restricted dynamic initial discovery, domain-selection narrowing, and post-canonical refresh strictly to known tool names with matching exact ordinal `Group`, active policy (`InventoryGroupEnabled`, `CanonicalGroupEnabled`, `MutationsPermitted`, `RestrictToDetailedRead`), context restrictions, and previous offered name cap (`previousAllowedNames`) so tools can only narrow (never add or re-grant). Deduplicated by ordinal name and froze every published list (`Array.Empty<ToolDefinition>()` or `Array.AsReadOnly(filtered.ToArray())`).
  - Removed the extra `DiscoverTools` call after `canonical` selection; skipped `DiscoverTools` on canonical-only post-resolution refresh (leaving frozen `[]`). On inventory-mode post-resolution refresh, narrowed refreshed results through `NarrowDynamicTools` against the prior offered set (at most previously available `inventory_get_detailed`).
  - Enforced exact ordinal membership in `allowedToolNames` before `toolBinder.Bind(...)` in dynamic mode even when `modelContext is null`; rejected unoffered calls as `ToolNotAvailable` (`RejectedToolNotAvailable`) before JSON parsing or dispatch.
- Updated `server/tests/BrewBotApp.Application.Tests/Communication/Turns/InventoryDomainDiscoveryTests.cs`:
  - Added 6 behavioral C1 tests (and `RecordingExtraGroupToolBinder` / `ScriptedDiscoverBinder` helpers) covering:
    1. Extra group (`recipe_list` / `recipes`) with `inventory` selection (excluded, frozen, rejected before `Bind`).
    2. Extra group with `canonical` selection and after unique search (no leak, `DiscoverCallCount == 1`, frozen empty post-resolution, rejected before `Bind`).
    3. Extra group with `inventory` selection and refresh widening attempt (keeps only `inventory_get_detailed`, frozen, happy flow succeeds).
    4. Refresh attempt to grant previously omitted `inventory_get_detailed` (remains empty, rejected before `Bind`).
    5. Binder omitting `inventory_record_receipt` in discovery while delegating `Bind` to real authorized binder (valid forged receipt never reaches `Bind` or adapter with `trustedContext: null`).
    6. Wrong-group known tool, policy mismatch (`MutationsPermitted == false`), duplicate deduplication, and padded exact-ordinal rejection before `Bind`.

## Verification

Host CPU count: 16; configuration: `Release`; `max_cpu_count=0`, `max_parallel_threads=0`; `skip_style=true` (formatting runs at pre-commit).

### Behavioral RED (tests added before editing `InventoryTextTurnHandler.cs`)

- Command: `./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3discoveryc1/red -FocusedProject app -FocusedFilter 'FullyQualifiedName~InventoryDomain' -SkipFull`
- Result: `build` exit 0 (12.86s, 0 warnings, 0 errors); `focused` exit 1 (3.06s): `total=33 executed=33 passed=27 failed=6 skipped=0` (all 6 new C1 tests failed on the expected leaks, rediscovery, widening, wrong-group offer, and pre-`Bind` bypass).
- Evidence: `.artifacts/p3discoveryc1/red/summary.json`, `.artifacts/p3discoveryc1/red/focused.log`, `.artifacts/p3discoveryc1/red/trx-focused/focused.trx`.

### Final gates (unchanged final inputs)

- Command: `./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3discoveryc1/final -FocusedProject app -FocusedFilter 'FullyQualifiedName~Communication'`
- Result: `ALL_PASSED=True`, `tests_final_candidate=true`, `concurrent_wall_sec=63.16`:
  - `diff-check` 0 (0.25s), `diff-check-staged` 0 (0.21s), `git-status` 0 (0.21s)
  - `build` 0 (39.88s, 0 warnings, 0 errors)
  - `focused` (`Communication`) 0 (3.49s): `543/543` passed, 0 failed, 0 skipped
  - `app` (`BrewBotApp.Application.Tests`) 0 (4.74s): `1998/1998` passed, 0 failed, 0 skipped
  - `infra` (`BrewBotApp.Infrastructure.Tests`) 0 (63.17s): `4768/4768` passed, 0 failed, 0 skipped
- Evidence:
  - `.artifacts/p3discoveryc1/final/summary.json`
  - `.artifacts/p3discoveryc1/final/trx-focused/focused.trx`
  - `.artifacts/p3discoveryc1/final/trx-app/app.trx`
  - `.artifacts/p3discoveryc1/final/trx-infra/infra.trx`
  - Per-step logs/exits under `.artifacts/p3discoveryc1/final/*.{log,exit}`.

## Cleanup & Limitations

- Prior `.artifacts/p3discovery/` evidence and `docs/superpowers/reports/2026-12-31-phase3-discovery-antigravity.md` preserved.
- No commits, pushes, packages, DB operations, or external calls performed.
- Formatting (`csharpier`) skipped in task gates per repo policy; runs at pre-commit.
- No live provider, Telegram host, or PostgreSQL integration tests selected for this offline pilot.
- `worker_processor_count` was not recorded by the test host in TRX.
- All task writes and commands have stopped.
