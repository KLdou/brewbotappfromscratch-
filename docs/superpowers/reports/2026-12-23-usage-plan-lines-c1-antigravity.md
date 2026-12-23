# Report: `P2-USAGE-PLAN-LINES-C1` (antigravity)

- **Task ID:** `P2-USAGE-PLAN-LINES-C1` (correction round 1)
- **Plan:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-23-usage-plan-lines-c1.md`
- **Original plan:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-23-usage-plan-lines.md`
- **Branch / Base commit:** `feat/application` @ `c813b8c043a0dc79c7a55fe64703ef29957ad922`
- **Executor:** Antigravity/Gemini (`file` transport, session `a9529df5-9dba-4400-ba0a-c3a8398527b3`)
- **Date:** 2026-12-23
- **Outcome:** `completed` (all assigned gates passed; zero production edits; awaiting Codex independent acceptance)
- **Preserved prior artifacts:** Original report (`docs/superpowers/reports/2026-12-23-usage-plan-lines-antigravity.md`), prior uncommitted edits, and `.artifacts/usage-513/` preserved unchanged.

## Changed Files (within allowlist)

Modified:
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsagePlanLineTests.cs`
- `docs/agent-tools/sessions/usage-and-analysis.md`

Added:
- `docs/superpowers/reports/2026-12-23-usage-plan-lines-c1-antigravity.md`

No production code, API contracts, GET paths, schema, migrations, unrelated files, or Git commits were modified/created.

## Summary of C1 Changes

1. **Expanded `BrewSessionUsagePlanLineTests.cs` (5/5 passing, 0 skipped):**
   - Strengthened `Tracked_record_and_associate_require_plan_line_choice_when_ambiguous_before_confirmation_with_zero_writes`:
     - Asserts zero writes across `Usages`, `Operations`, `Allocations`, `Events`, `Audits`, `ReservationEvents`, unchanged `Transactions` count (`1` standalone tx), unchanged package stock, unchanged balances on all 3 active reservations (`resPos1`, `resPos2A`, `resPos2B`), unchanged session `ConcurrencyVersion = 1L`, `CommitCount = 0`, `FlushCount = 0`, `RollbackCount = 1/2`, and `recalcSpy.CallCount == 0` via `CountingNoOpRecalculator`.
     - After ambiguity on both **Record** (`"amb-rec"`) and **Associate** (`"amb-assoc"`), switches session to `"Brewing"` and retries with the **same unconsumed idempotency keys** and explicit selections (`linePos2AId` for Record, `linePos2BId` for Associate) — only the chosen reservation is fulfilled in each case; physical stock decreases only by the 10 g Record, never by Associate.
   - Added `Associate_covers_unique_canonical_and_unmapped_pin_explicit_selection_outside_plan_replay_and_not_found`:
     - Proves `NotFound("PlanIngredientId")` with zero writes on both Record and Associate for unknown/foreign explicit lines.
     - Proves Associate `OutsidePlan = true` persists `null` line, fulfills no reservation, and leaves stock unchanged.
     - Proves Associate explicit unreserved line (`lineSubId`) does not fall back to competing `resHop`.
     - Proves Associate unique canonical match persists `linePos1Id`, fulfills `resHop`, leaves stock unchanged, sets `PlanIngredientChoices = null`, and replays identically with original `AssociationPreview` (`AlreadyAllocated = 10, Remaining = 40`) and resolved `Usage.PlanIngredientId`.
     - Proves Associate unique exact `UnmappedPackageId` pin (with `CanonicalIngredientId = null`) persists `pinnedLineId`, fulfills `resPin`, and leaves stock unchanged.
   - Added `Active_session_does_not_fulfill_released_or_cancelled_reservations`:
     - Proves an active (`"Brewing"`) session never fulfills `Released` or `Cancelled` reservations even when matching lines are explicitly selected.

2. **Clarified `docs/agent-tools/sessions/usage-and-analysis.md`:**
   - Removed ambiguous wording about `outsidePlan` omission (explicitly states omitting `outsidePlan` means `outsidePlan = false`, so omitting both `planIngredientId` and `outsidePlan = true` triggers automatic resolution).
   - Added explicit field types, error list (including `OutsidePlan`), `planIngredientChoices = null` on commit/replay, and hash versioning (`v1`/`v2`) for `brew_session_associate_transaction`.
   - Added concrete two-hop `Cascade` (`L1`, `L2`) examples for BOTH `brew_session_record_usage` and `brew_session_associate_transaction`.
   - Removed future-behavior phrasing from current-slice boundary note.

## Final Verification Gates

- Logical processors: `16`
- Concurrency: build `-m`; test `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` (App & Infra concurrent via `Start-Job`)

*(Earlier attempts in `.artifacts/usage-517/gates/` and `.artifacts/usage-517/gates-final/` caught a missing `using BrewBotApp.Infrastructure.Repositories;` in the new test file; fixed and re-run cleanly below.)*

Final pass (`.artifacts/usage-517/gates-final/`):
- `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`: `exit=0`, `31.32s`
- `dotnet csharpier format server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsagePlanLineTests.cs`: `exit=0`, `1.08s`
- `./scripts/check-code-style.ps1`: `exit=0`, `38.60s`
- `git diff --check`: `exit=0`, `0.07s`
- `dotnet build server/BrewBotApp.slnx -c Release -m`: `exit=0`, `15.28s` (`0 Warning(s)`, `0 Error(s)`)

Concurrent test runs with verified individual child exit codes (wall `160.64s`):
- `BrewBotApp.Application.Tests (Release, --no-build): PASS passed=1219 failed=0 skipped=0 total=1219 executed=1219 exit=0`
  - TRX: `D:\Projects\brewbotappfromscratch\.artifacts\usage-517\gates-final\trx-app-20261223-154901\Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_18_50_32_net10.0.trx`
- `BrewBotApp.Infrastructure.Tests (Release, --no-build): PASS passed=3026 failed=0 skipped=0 total=3026 executed=3026 exit=0`
  - TRX: `D:\Projects\brewbotappfromscratch\.artifacts\usage-517\gates-final\trx-infra-20261223-154901\Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_18_50_34_net10.0.trx`
- All 5 plan-line tests verified `Passed` (`5/5`).

## Scope Exclusions & Limitations

- Test-and-documentation correction only; no production code edited and no GET/mutating PostgreSQL integration suites run per targeted integration policy.

## Cleanup & Retained Evidence

- No stray files created outside the allowlist and `.artifacts/usage-517/`.
- Retained under ignored `.artifacts/usage-517/` (and preserved `.artifacts/usage-513/`).
- No cleanup failures.

## Stop Confirmation

All task commands, builds, test runs, and file writes for `P2-USAGE-PLAN-LINES-C1` have stopped. No Git commit, merge, or push was performed.
