# Report: `P2-USAGE-PROJECTION` (antigravity)

- **Task ID:** `P2-USAGE-PROJECTION`
- **Plan:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-23-usage-projection.md`
- **Branch / Base commit:** `feat/application` @ `01b8c0bf807dddcac65bec481f20237ea27fef48`
- **Executor:** Antigravity/Gemini (`file` transport, session `a9529df5-9dba-4400-ba0a-c3a8398527b3`)
- **Date:** 2026-12-23
- **Outcome:** `completed` (all assigned gates passed; awaiting Codex independent acceptance)

## Changed Files (within allowlist)

Added:
- `server/src/BrewBotApp.Application/BrewSessions/BrewSessionUsageProjection.cs`
- `server/src/BrewBotApp.Application/BrewSessions/BrewSessionUsageProjectionOrdering.cs`
- `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionUsageProjectionTests.cs`
- `docs/superpowers/reports/2026-12-23-usage-projection-antigravity.md`

No existing repository/writer code, commands, tools, DTOs, GET paths, schema, migrations, forecast logic, unrelated files, or Git commits were modified/created.

## Contract Summary

`BrewBotApp.Application.BrewSessions.BrewSessionUsageProjection` is a pure, deterministic static utility (`Project(ProjectionInput input) -> UsageProjectionResult`) with nested records and enums:

- **Statuses (`UsageProjectionStatus`):**
  - `Valid`: returns itemized, non-zero `OwnChanges`, `OtherPlanChanges`, `SiblingChanges`, and combined `AllChanges`, plus separate `RequiresOtherPlanConfirmation` and `RequiresSiblingConfirmation` flags.
  - `NeedsTargetPlanClarification`: returns NO executable cuts (`OwnChanges/OtherPlanChanges/SiblingChanges/AllChanges` are all empty; confirmation flags are `false`) and a `TargetPlanClarification` describing scope, pool key, remaining shortage, and sorted `CandidatePlanIds` at the unresolved rank.
  - `Invalid`: returns typed `ErrorCode`/`ErrorField` with no executable cuts on any contradictory/duplicate/malformed input or invalid/unused/duplicate explicit target choice.

- **Algorithm Steps:**
  1. **Strict input validation:** Rejects empty GUIDs, duplicate package/reservation/affected-line IDs, unknown statuses, negative amounts, fractional `"each"`, `Fulfilled + Reserved > Required`, non-`Active` with positive `Reserved`, unit mismatch on pinned packages present in `Packages`, conflicting dates within the same `BrewPlanId`, multiple eligible own reservations per `PlanIngredientId`, inconsistent `FulfilledAmount != min(RequiredAmount, EffectiveUsageBefore)` on active touched own lines, and empty/duplicate/session-plan explicit choices.
  2. **Provisional active own-line accounting:** For active sessions only, recomputes `fulfilled = min(required, effectiveUsageAfter)` on touched `Active`/`Fulfilled` lines (`Released`/`Cancelled` untouched; terminal sessions never change own lines). On increase, releases up to the fulfillment delta from `reserved` (preserving any pre-existing deficit). On decrease, reduces `fulfilled` immediately and defers restoration (`pendingRestoration = min(lostFulfillment, required - newFulfilled - oldReserved)`) until after mandatory capacity accounting so restorations never cut another line.
  3. **Mandatory capacity accounting (pinned first, then canonical pool):**
     - Deduplicated packages processed in deterministic `PackageId` order. Computes `cutNeeded = max(0, newShortage - oldShortage)` to preserve pre-existing shortages.
     - Canonical pools `(CanonicalIngredientId, Unit)` processed after pinned cuts using `poolFreeAfter = sum(max(0, pkg.AmountAfter - afterPinnedDemand))`, preserving pre-existing shortages and never double-counting pinned demand.
     - Consumes other plans' eligible active positive reserves before siblings. Groups other plans by distinct `BrewPlanId` before sorting; latest scheduled first (UTC instant when both known, otherwise effective local day); tied or missing dates among competing plans emit `NeedsTargetPlanClarification`. Honors valid `ExplicitAffectedPlanChoices` in sequence (allowing explicit alternate choice from competing plans in scope) and rejects stale/unrelated/unused/duplicate choices as `Invalid`. Within a plan, orders deterministically by `(PlanIngredientId, ReservationId)`.
     - Only after all other plans' eligible reserves in that scope are exhausted, cuts sibling own-plan reservations deterministically by `(PlanIngredientId, ReservationId)` and flags them separately as `SiblingReduction` (status stays `"Active"` even with partial or zero remaining reserved).
  4. **Provisional restorations:** After mandatory cuts, grants each `pendingRestoration` (ordered by `(PlanIngredientId, ReservationId)`) at most the free physical capacity remaining (updating both `pkgFreeAfter` and `poolFreeRemaining` for pinned packages belonging to a canonical pool).
  5. **Non-zero itemized output:** Emits separate `OwnChanges`, `OtherPlanChanges`, and `SiblingChanges` (summing deltas across `OwnChanges` + `SiblingChanges` always matches final minus original amounts with zero drift). Skips zero-delta entries.

## Integration Guidance (for subsequent write-layer wiring slice)

- Caller remains responsible for actor ownership, advisory locks (`Idempotency -> OwnerStock -> OwnerPlan -> OwnerSession`), `PlanIngredientId` disambiguation / explicit "off-plan" choice, physical negative-stock shortage gate, ledger integrity check (`currentRev.Amount == netStockEffect + sum(netAssociate)`), and persisting exact `ReservationEventRow` / `OperationPlanImpactRow` rows from `AllChanges`.
- Pass ALL packages of every relevant pool (`oldPackage`, `replacementPackage`, and sibling packages sharing the canonical + unit) with both `AmountBefore` (before return + deduction) and `AmountAfter` (after return + deduction in a single combined projection).
- Pass ALL touched own plan lines (`oldPlanIngredientId`, `newPlanIngredientId`) with aggregate non-void `EffectiveUsageBefore` and `EffectiveUsageAfter` (including `Associate`-backed usages and second additions).
- Require separate explicit user consent for `RequiresOtherPlanConfirmation` and `RequiresSiblingConfirmation` (consent to future plans does not authorize sibling cuts). On `NeedsTargetPlanClarification`, return the `CandidatePlanIds` without writing; on `Invalid`, fail cleanly without partial writes.
- When updating a single reservation with both an own change and a sibling cut, persist events in `OwnChanges` then `SiblingChanges` order so running `Old`/`New` values match the exact ledger sum.

## Limitations

- Pure Application utility only; not yet wired into `BrewSessionUsageWriteRepository` or `BrewSessionReservationImpactCalculator`.
- `EffectiveLocalDay` falls back to UTC date (`DateOnly.FromDateTime(scheduledAtUtc.UtcDateTime)`) when a plan has `ScheduledAt` without `ScheduledOn` and is compared against a plan with only `ScheduledOn` (matching existing `BrewSessionReservationImpactCalculator` convention).
- Assumes all active pinned reservations whose packages participate in pool capacity are included in `Packages`; pinned reservations referencing packages absent from `Packages` cannot contribute to or receive restorations from unknown physical balances.
- No currency/cost, unit conversion, or same-name matching is performed.

## RED Evidence (before implementation)

- Log: `.artifacts/usage-505/red/red-tests.log`
- TRX: `.artifacts/usage-505/red/Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_18_15_45_net10.0.trx`
- Counters: `total=15 executed=15 passed=2 failed=13 skipped=0` (`exit=1`, elapsed `8.54s`)
- Behavioral failures: 13 projection tests failed with `Assert.Equal() Failure: Values differ Expected: Valid Actual: Invalid` against the minimal stub returning `Invalid("NotImplemented", null)`.

## Final Verification Gates

- Logical processors: `16`
- Concurrency: build `-m`; test `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`

| Gate | Command | Exit | Elapsed | Log |
| --- | --- | --- | --- | --- |
| Tool restore | `dotnet tool restore` | 0 | 0.39s | `.artifacts/usage-505/gates/01-tool-restore.log` |
| Format style | `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | 0 | 32.84s | `.artifacts/usage-505/gates/02-format-style.log` |
| CSharpier | `dotnet csharpier format .` | 0 | 1.31s | `.artifacts/usage-505/gates/03-csharpier.log` |
| Code style | `./scripts/check-code-style.ps1` | 0 | 38.42s | `.artifacts/usage-505/gates/04-check-style.log` |
| Diff check | `git diff --check` | 0 | 0.05s | `.artifacts/usage-505/gates/05-diff-check.log` |
| Build | `dotnet build server/BrewBotApp.slnx -c Release -m` | 0 | 12.70s | `.artifacts/usage-505/gates/06-build.log` (0 warnings, 0 errors) |
| App tests | `dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release --no-build --logger trx --results-directory .artifacts/usage-505/gates/trx-20261223-151632 -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | 0 | 3.84s | `.artifacts/usage-505/gates/07-app-tests.log` |

Test summary line:
`BrewBotApp.Application.Tests (Release, --no-build): PASS passed=1214 failed=0 skipped=0 total=1214 executed=1214 elapsed=3.84s exit=0`

Current-run TRX:
`D:\Projects\brewbotappfromscratch\.artifacts\usage-505\gates\trx-20261223-151632\Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_18_18_01_net10.0.trx`
- All 15 tests in `BrewSessionUsageProjectionTests` verified `Passed` (`15/15`).

## Scope Exclusions

- Per `docs/decisions/2026-10-11-targeted-integration-tests.md` and the plan: no GET path or database schema changed, so no GET or mutating PostgreSQL integration suites were run.

## Cleanup & Retained Evidence

- No stray files created outside the allowlist and `.artifacts/usage-505/`.
- Retained under ignored `.artifacts/usage-505/` for Codex independent acceptance:
  - `red/` (RED log and TRX)
  - `gates/` (tool/format/style/diff/build/test logs and final TRX)
- No cleanup failures.

## Stop Confirmation

All task commands, builds, test runs, and file writes for `P2-USAGE-PROJECTION` have stopped. No Git commit, merge, or push was performed.
