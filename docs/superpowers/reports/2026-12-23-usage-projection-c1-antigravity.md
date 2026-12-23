# Report: `P2-USAGE-PROJECTION-C1` (antigravity)

- **Task ID:** `P2-USAGE-PROJECTION-C1` (correction round 1)
- **Plan:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-23-usage-projection-c1.md`
- **Original plan:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-23-usage-projection.md`
- **Branch / Base commit:** `feat/application` @ `01b8c0bf807dddcac65bec481f20237ea27fef48`
- **Executor:** Antigravity/Gemini (`file` transport, session `a9529df5-9dba-4400-ba0a-c3a8398527b3`)
- **Date:** 2026-12-23
- **Outcome:** `completed` (all assigned gates passed; awaiting Codex independent acceptance)
- **Preserved prior artifacts:** Original report (`docs/superpowers/reports/2026-12-23-usage-projection-antigravity.md`) and `.artifacts/usage-505/` retained unchanged.

## Changed Files (within allowlist)

Modified:
- `server/src/BrewBotApp.Application/BrewSessions/BrewSessionUsageProjection.cs`
- `server/src/BrewBotApp.Application/BrewSessions/BrewSessionUsageProjectionOrdering.cs`
- `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionUsageProjectionTests.cs`

Added:
- `docs/superpowers/reports/2026-12-23-usage-projection-c1-antigravity.md`

No live paths, existing repository/writer code, commands, tools, GET paths, schema, migrations, unrelated files, or Git commits were modified/created.

## Summary of C1 Corrections

1. **Pinned reversal uses current package canonical + unit (`BrewSessionUsageProjection.cs`):**
   - Step 3 now looks up `packagesById[pid].CanonicalIngredientId` and `packagesById[pid].Unit` instead of the reservation's historical `r.CanonicalIngredientId`.
   - When an own pinned reservation has `null` or a stale different historical canonical while the package is now in canonical `C` with `20 g` free and other unpinned `C` demand of `20 g`, restoration is capped at `0 g` (or `3 g` at `23 g` balance).

2. **Strict validation completeness & overflow safety (`BrewSessionUsageProjection.cs`):**
   - Rejects reservations missing both `CanonicalIngredientId` and `PinnedPackageId` (`MissingReservationTarget`).
   - Rejects `RequiredAmount <= 0m` (`NonPositiveRequiredAmount`).
   - Rejects any unit outside exact ordinal `{ "g", "ml", "each" }` on packages, reservations, and choice pool keys (`InvalidUnit` / `InvalidExplicitChoice`).
   - Uses subtraction-safe bound check `r.ReservedAmount > r.RequiredAmount - r.FulfilledAmount`, `checked(...)` aggregation, and top-level `catch (OverflowException)` returning `Invalid("ArithmeticOverflow", null)` without throwing.
   - Rejects contradictory distinct non-null `ScheduledAt` or `ScheduledOn` values within the same `BrewPlanId` (`ConflictingPlanSchedule`).
   - Rejects active positive pinned reservations whose `PinnedPackageId` is absent from `Packages` (`MissingPinnedPackage`).
   - Rejects terminal sessions containing any own active positive reservation (`TerminalOwnActiveReservation`) so they are never cut as siblings; `Released`/`Cancelled` reservations remain untouched.

3. **Mixed-precision ordering & cycle safety (`BrewSessionUsageProjectionOrdering.cs`):**
   - Removed UTC-to-local-date synthesis (`EffectiveLocalDay`). `TryCompare` compares UTC instants only when both plans have `ScheduledAtUtc`, else compares `ScheduledOn` only when both plans have `ScheduledOn`, else treats the pair as incomparable and requires clarification.
   - When `undominated.Count == 0` (contradictory ordering cycle) or when a lone undominated plan does not strictly dominate every other plan in the group, returns all competing `planIds` sorted (never an empty candidate set).

4. **Scoped ordered choices & resolved choice prefix (`BrewSessionUsageProjection.cs`):**
   - Added `ReservationPoolKey(UsageReservationPoolScope Scope, Guid TargetId, string Unit)` (exact `kind/id/unit`) and `ScopedPlanChoice(ReservationPoolKey PoolKey, Guid BrewPlanId)`.
   - Changed `ProjectionInput.ExplicitAffectedPlanChoices` to `IReadOnlyList<ScopedPlanChoice>?`.
   - Updated `TargetPlanClarification` to carry `PoolKey`, `RemainingShortageAmount`, `CandidatePlanIds`, `ResolvedChoicePrefix` (`IReadOnlyList<ScopedPlanChoice>`, NOT executable changes), and `IsSiblingPool`.
   - Per-scope duplicate check rejects duplicate `(PoolKey, BrewPlanId)` while allowing the same `BrewPlanId` to be selected in distinct scopes (e.g., both `Package` and `CanonicalPool`).
   - Rejects unrelated, unused, duplicate-within-scope, and out-of-order choices (`InvalidExplicitChoice`, `UnusedExplicitChoice`, `DuplicateExplicitChoice`, `OutOfOrderExplicitChoice`).
   - **How callers safely reconstruct choices on retry:**
     1. On `NeedsTargetPlanClarification`, present `Clarification.PoolKey` and `Clarification.CandidatePlanIds` to the user.
     2. Build the next `ExplicitAffectedPlanChoices` as `[.. result.Clarification.ResolvedChoicePrefix, new ScopedPlanChoice(result.Clarification.PoolKey, selectedPlanId)]`.
     3. Re-run `Project(...)` with that combined list. Auto-selected higher ranks and prior scopes stay locked in exact deterministic order without being bypassed, while intentional explicit alternate ordering (passing a different plan directly at the head of a scope) continues to work.

## RED Evidence (before C1 fixes)

- Log: `.artifacts/usage-509/red/red-tests.log`
- TRX: `.artifacts/usage-509/red/Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_18_23_05_net10.0.trx`
- Counters: `total=18 executed=18 passed=15 failed=3 skipped=0` (`exit=1`, elapsed `6.03s`)
- Behavioral failures:
  1. `C1_pinned_reversal_checks_current_package_canonical_pool_not_reservation_canonical`: `Assert.Equal() Failure: Values differ Expected: 0 Actual: 10`.
  2. `C1_mixed_precision_does_not_invent_local_date_from_utc_and_cycle_never_returns_empty_candidates`: `Assert.Equal() Failure: Values differ Expected: NeedsTargetPlanClarification Actual: Valid`.
  3. `C1_strict_validation_rejects_missing_targets_nonpositive_required_bad_unit_overflow_missing_pin_and_terminal_active`: `Assert.Equal() Failure: Values differ Expected: Invalid Actual: Valid`.

## Final Verification Gates

- Logical processors: `16`
- Concurrency: build `-m`; test `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`

| Gate | Command | Exit | Elapsed | Log |
| --- | --- | --- | --- | --- |
| Tool restore | `dotnet tool restore` | 0 | 0.35s | `.artifacts/usage-509/gates/01-tool-restore.log` |
| Format style | `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | 0 | 30.59s | `.artifacts/usage-509/gates/02-format-style.log` |
| CSharpier | `dotnet csharpier format .` | 0 | 1.39s | `.artifacts/usage-509/gates/03-csharpier.log` |
| Code style | `./scripts/check-code-style.ps1` | 0 | 38.09s | `.artifacts/usage-509/gates/04-check-style.log` |
| Diff check | `git diff --check` | 0 | 0.05s | `.artifacts/usage-509/gates/05-diff-check.log` |
| Build | `dotnet build server/BrewBotApp.slnx -c Release -m` | 0 | 12.52s | `.artifacts/usage-509/gates/06-build.log` (0 warnings, 0 errors) |
| App tests | `dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release --no-build --logger trx --results-directory .artifacts/usage-509/gates/trx-20261223-152424 -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | 0 | 3.72s | `.artifacts/usage-509/gates/07-app-tests.log` |

Test summary line:
`BrewBotApp.Application.Tests (Release, --no-build): PASS passed=1218 failed=0 skipped=0 total=1218 executed=1218 elapsed=3.72s exit=0`

Current-run TRX:
`D:\Projects\brewbotappfromscratch\.artifacts\usage-509\gates\trx-20261223-152424\Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_18_25_50_net10.0.trx`
- All 19 tests in `BrewSessionUsageProjectionTests` verified `Passed` (`19/19`).

## Scope Exclusions & Limitations

- Per `docs/decisions/2026-10-11-targeted-integration-tests.md` and the plan: no GET path or database schema changed, so no GET or mutating PostgreSQL integration suites were run.
- Pure Application utility only; wiring into `BrewSessionUsageWriteRepository` remains a subsequent bounded slice.

## Cleanup & Retained Evidence

- No stray files created outside the allowlist and `.artifacts/usage-509/`.
- Retained under ignored `.artifacts/usage-509/` (and preserved `.artifacts/usage-505/`):
  - `red/` (C1 RED log and TRX)
  - `gates/` (tool/format/style/diff/build/test logs and final TRX)
- No cleanup failures.

## Stop Confirmation

All task commands, builds, test runs, and file writes for `P2-USAGE-PROJECTION-C1` have stopped. No Git commit, merge, or push was performed.
