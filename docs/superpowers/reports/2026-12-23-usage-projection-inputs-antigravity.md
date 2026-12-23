# Report: `P2-USAGE-PROJECTION-INPUTS` (antigravity)

- **Task ID:** `P2-USAGE-PROJECTION-INPUTS`
- **Plan:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-23-usage-projection-inputs.md`
- **Branch / Base commit:** `feat/application` @ `78e747457055b35db97842f4c9f86a574f15d5ae`
- **Executor:** Antigravity/Gemini (`file` transport, session `a9529df5-9dba-4400-ba0a-c3a8398527b3`)
- **Date:** 2026-12-23
- **Outcome:** `completed` (all assigned gates passed; awaiting Codex independent acceptance)

## Changed Files (within allowlist)

Added:
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.Projection.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.ProjectionHistory.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageProjectionInputTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageProjectionHistoryTests.cs`
- `docs/superpowers/reports/2026-12-23-usage-projection-inputs-antigravity.md`

No live routes, commands, contracts, DI registrations, schema, migrations, tools, GET paths, existing tests, unrelated files, or Git commits were modified/created.

## Summary of Implementation

1. **`BrewSessionUsageWriteRepository.ProjectionHistory.cs` (read-only effective usage loader):**
   - Loads current non-void `Tracked` usages for `(ownerId, brewSessionId, brewPlanId, planRevisionId, unit)` via bounded batch `AsNoTracking()` explicit projections.
   - Fails closed (`InvalidData`) when `CurrentRevisionId` or `InventoryItemId` is null, when the current revision is missing/wrong-owner/wrong-session/wrong-usage, or when a null-line tracked usage lacks a unique `RevisionNumber == 1` row.
   - For pre-upgrade `PlanIngredientId == null` tracked usages, checks `ReservationEventRow` joined to `InventoryReservationRow` (`UserId == ownerId`, `OperationId == rev1.OperationId`, `Reason == "SessionUsageFulfillment"`, `FulfilledDelta > 0`, exact session plan/revision/unit):
     - `0` matching events: genuine unlinked extra (`null`).
     - `>1` distinct `(ReservationId, PlanIngredientId)` events: fail closed (`InvalidData`).
     - `1` event with `RevisionNumber > 1`: does **not** resurrect (avoids resurrecting associations potentially cleared in a later revision); records a diagnostic note in `LegacyNotes`.
     - `1` event with `RevisionNumber == 1` and `opUsageCounts[rev1OpId] == 1`: recovers `PlanIngredientId` and marks `RecoveredFromLegacyEvent = true`; if multiple `rev1` usages share `rev1OpId`, fails closed (`InvalidData`).
   - Zero DB writes and zero backfill.

2. **`BrewSessionUsageWriteRepository.Projection.cs` (read-only projection materializer):**
   - Internal `BuildUsageProjectionAsync(BrewUsageProjectionRequest)` executes zero writes, locks, saves, transactions, or EF tracking.
   - Validates request identity, unit (`g`/`ml`/`each`), fractional `each`, operation kind invariants (`Record`/`Associate` require `ExistingUsageId == null && ProposedAmount > 0`; `Correct`/`PackageSwap` require `ExistingUsageId != null && ProposedAmount > 0`; `Void` requires `ExistingUsageId != null && ProposedAmount == 0 && ProposedPlanIngredientId == null`; `Associate` rejects non-zero `PackageDeltas`; `Void` rejects negative `PackageDeltas`), unique non-empty `PackageDeltas`, and owned non-archived session matching `(BrewPlanId, PlanRevisionId, SessionIsActive)`.
   - Replaces only `ExistingUsageId` when computing `EffectiveUsageBefore` and `EffectiveUsageAfter` per touched own line (supporting same-line swap, overuse, void excess, reassignment, and unlink).
   - Bounded fixed-point pool expansion (`maxPoolExpansionIterations = 8`) using `AsNoTracking()` explicit batch projections:
     - Seeds packages from `PackageDeltas.Keys` and touched own-line reservations (even across different canonical pools on explicit substitution).
     - Excludes archived and foreign-owner supply; rejects missing/archived/wrong-unit packages for `PackageDeltas` or active pinned reservations.
     - Loads own-plan `Active`/`Fulfilled` reservations strictly on `(owner, plan, session.PlanRevisionId, unit)` and other-plan `Active` positive reservations strictly joined to non-archived `BrewPlanRow` on `(owner, plan, CurrentRevisionId)` plus `BrewPlanRevisionRow.NameSnapshot` (failing closed if a matched current plan revision row is missing).
   - Invokes `BrewSessionUsageProjection.Project(...)` on deterministically sorted inputs and returns `BrewUsageProjectionEvidence` containing package/reservation versions, schedules, exact before/after lines, `Result` (preserving `Valid`, `NeedsTargetPlanClarification`, or `Invalid`), and `LegacyNotes`.

## RED Evidence (before implementation)

- Log: `.artifacts/usage-521/red/red.log`
- TRX: `.artifacts/usage-521/red/Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_19_00_38_net10.0.trx`
- Counters: `total=4 passed=0 failed=4 skipped=0` (`exit=1`, elapsed `10.94s`)
- All 4 new behavioral tests failed against the `InvalidData("NotImplemented")` stubs.

## Intermediate Failure Fixed Before Final Run

- Initial full run (`.artifacts/usage-521/gates/07-infra-tests.log`): `total=3030 passed=3029 failed=1 skipped=0`. `Projection_input_handles_100g_decision_example_with_separate_categories_and_deterministic_versions` asserted `r30.Value.Packages.Single()` while `CreateStandardSession` already contained `package2Id` (`200 g`) in the same canonical pool. Updated the test fixture to remove `package2Id` for the exact `100 g` (and `80 g`) examples and explicitly assert archived supply is excluded, then re-ran style/build/full `BrewBotApp.Infrastructure.Tests`.

## Final Verification Gates

- Logical processors: `16`
- Concurrency: build `-m`; test `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`

Initial style/format pass (`.artifacts/usage-521/gates/`):
- `dotnet tool restore`: `exit=0`, `0.35s`
- `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`: `exit=0`, `31.89s`
- `dotnet csharpier format .`: `exit=0`, `1.40s`
- `./scripts/check-code-style.ps1`: `exit=0`, `38.23s`
- `git diff --check`: `exit=0`, `0.05s`

Final pass (`.artifacts/usage-521/gates-final/`):
- `dotnet csharpier format server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageProjectionInputTests.cs`: `exit=0`, `1.10s`
- `./scripts/check-code-style.ps1`: `exit=0`, `38.88s`
- `git diff --check`: `exit=0`, `0.05s`
- `dotnet build server/BrewBotApp.slnx -c Release -m`: `exit=0`, `5.59s` (`0 Warning(s)`, `0 Error(s)`)
- `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --logger trx --results-directory .artifacts/usage-521/gates-final/trx-20261223-160553 -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`: `exit=0`, `158.95s`

Test summary line:
`BrewBotApp.Infrastructure.Tests (Release, --no-build): PASS passed=3030 failed=0 skipped=0 total=3030 executed=3030 elapsed=158.95s exit=0`

Current-run TRX:
`D:\Projects\brewbotappfromscratch\.artifacts\usage-521\gates-final\trx-20261223-160553\Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_19_06_42_net10.0.trx`
- All 4 new projection input & history tests verified `Passed` (`4/4`).

## Scope Exclusions & Legacy Limitations

- Internal read-only preparation only; not yet wired into live `RecordIngredientUsageAsync`, `CorrectIngredientUsageAsync`, or `AssociateStandaloneTransactionAsync` routes.
- Because `BrewUsageRevisionRow` does not store historical `PlanIngredientId`, legacy `PlanIngredientId == null` usages that have `RevisionNumber > 1` cannot be unambiguously distinguished from explicitly cleared associations and are never resurrected (failing closed in `BrewSessionUsageProjection` if reservation fulfillment disagrees).
- Multi-usage operations sharing the same `rev1.OperationId` cannot unambiguously attribute a fulfillment event to a single usage and fail closed (`InvalidData`).
- No GET path or schema changed; no GET or mutating PostgreSQL integration suites run per targeted integration policy.

## Cleanup & Retained Evidence

- No stray files created outside the allowlist and `.artifacts/usage-521/`.
- Retained under ignored `.artifacts/usage-521/` for Codex independent acceptance:
  - `red/` (RED log and TRX)
  - `gates/` (initial format/style/build/test logs and TRX)
  - `gates-final/` (final style/diff/build/test logs and TRX)
- No cleanup failures.

## Stop Confirmation

All task commands, builds, test runs, and file writes for `P2-USAGE-PROJECTION-INPUTS` have stopped. No Git commit, merge, or push was performed.
