# Report: `P2-USAGE-PROJECTION-APPLY` (Antigravity / Gemini)

## Metadata

- **Task ID:** `P2-USAGE-PROJECTION-APPLY` (round `0`)
- **Base commit / branch:** `f808d526ac18bee229b16d76deced0f93f4e81c2` on `feat/application`
- **Session ID:** `a9529df5-9dba-4400-ba0a-c3a8398527b3`
- **Mailbox sequence claimed:** `READY #533` -> `RUNNING #534`
- **Plan:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-23-usage-projection-apply.md`
- **Author:** Gemini (Antigravity)
- **Date:** `2026-12-23`
- **Logical CPUs:** `16` (`[Environment]::ProcessorCount`)

## Scope and Changed Files

Only the three allowlisted new files were created. Zero tracked files were modified (`git diff --name-only` is empty). No changes were made to public routes, commands, contracts, DI, database schema, agent tools, existing tests, or Git commits.

- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.ApplyProjection.cs` (871 lines)
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageProjectionApplyTests.cs` (1048 lines)
- `docs/superpowers/reports/2026-12-23-usage-projection-apply-antigravity.md` (this report)

## Implementation Summary

Added internal partial helper `ApplyProjectedReservationEffectsAsync(Guid ownerId, Guid operationId, BrewUsageProjectionEvidence evidence, DateTimeOffset nowUtc, CancellationToken cancellationToken = default)` returning `CommandResult<BrewUsageProjectionApplyResult>`:

1. **Strict pre-load validation (before any DB query or mutation):**
   - Rejects empty `ownerId`/`operationId`, non-UTC `nowUtc` (`Offset != TimeSpan.Zero`), null inputs, non-`Valid` projection statuses (`NeedsTargetPlanClarification` / `Invalid`), and non-null `Clarification`, `ErrorCode`, or `ErrorField` with `CommandFailureKind.InvalidData`.
   - Verifies categorized change lists (`OwnChanges`, `OtherPlanChanges`, `SiblingChanges`) match their kinds and concatenate identically to `AllChanges`.
   - Validates every reservation snapshot in `evidence.Reservations` (unique IDs, identity, allowed unit/status, non-negative/bounded balances, inactive => `ReservedAmount == 0`, `each` integer constraints, `ConcurrencyVersion >= 1`).
   - Short-circuits valid no-op projections (`AllChanges.Count == 0`) with 0 queries, 0 mutations, and 0 staged rows.
   - Validates sequential per-reservation transitions across `AllChanges`: unresolved `ReservationId`, matching plan/line/schedule/name, non-whitespace `Reason`, non-zero deltas, category/order rules (`Own*` only when active & own plan & `Scope == null` & before any pool cut; `OtherPlanReduction`/`SiblingReduction` only `FulfilledDelta == 0`, `ReservedDelta < 0`, valid `Scope`, `NewStatus == "Active"`), balance/status continuity, overflow-checked arithmetic, `each` integer constraints, and exact `ResultingDeficitAmount`.
   - Rejects `ConcurrencyVersion >= long.MaxValue` with `CommandFailureKind.Conflict`.

2. **Single scoped batch load + anti-dirty/stale EF identity-map protection:**
   - Inspects `dbContext.ChangeTracker.Entries<InventoryReservationRow>()` for **touched IDs only** (never detaches unrelated entries). Any duplicate, non-`Unchanged` state (`Added`/`Modified`/`Deleted`), or `CurrentValues`/`OriginalValues` mismatch fails closed with `CommandFailureKind.Conflict("InventoryReservation")`.
   - When `trackedById.Count == 0`: executes **1** tracked batch query (`UserId == ownerId && touchedIds.Contains(Id)`).
   - When `trackedById.Count > 0`: executes **1** `AsNoTracking` fresh-snapshot projection query across all touched IDs (preventing stale identity-map entries from hiding concurrent DB drift), plus at most **1** tracked query for any remaining untracked IDs.
   - Compares all 13 fields (`UserId`, `Id`, `BrewPlanId`, `PlanRevisionId`, `PlanIngredientId`, `CanonicalIngredientId`, `InventoryItemId`, `RequiredUnit`, `RequiredAmount`, `FulfilledAmount`, `ReservedAmount`, `Status`, `ConcurrencyVersion`) and `ConcurrencyVersion < long.MaxValue` across the **entire batch** before mutating or staging any row.

3. **Atomic staging (no locks, saves, commits, version bypass, or unrelated mutations):**
   - Mutates each affected reservation once (`FulfilledAmount`, `ReservedAmount`, `Status`, `UpdatedAt = nowUtc`).
   - Follows the repository concurrency pattern: calls `this.MarkUpdatedAtModified(row)` when attached (so `BrewBotDbContext.AdvanceConcurrencyVersions()` advances `ConcurrencyVersion` once on save without suppression and preserves `UpdatedAt`), or increments `row.ConcurrencyVersion` once directly when detached (fake `IUnitOfWorkSession`). Untouched rows are never modified.
   - Emits one `ReservationEventRow` per actual transition (unique `Id`, `ownerId`, `operationId`, exact signed deltas + `Reason`, `CreatedAt = nowUtc`).
   - Emits exactly **one** `OperationPlanImpactRow` per reservation with `TotalPoolReduction > 0` (`SiblingReduction` / `OtherPlanReduction`), aggregating positive reduction and **final** `ResultingDeficit`. No impact row is emitted for pure own fulfillment/reversal.
   - Never alters stock, allocations, plans, sessions, usages, history, or actual result calculations.

## TDD RED Evidence (Before Implementation)

- Initial scaffold returned `CommandFailureKind.InvalidData("NotImplemented")`. Two quick missing `using` directives in the new test file (`BrewBotApp.Infrastructure.Persistence`, `BrewBotApp.Application.BrewMeasurements`, `BrewBotApp.BrewingCalculations.*`) were fixed before running RED.
- **Build:** `RED_BUILD exit=0` (`.artifacts/usage-533/red/build.log`)
- **Log:** `.artifacts/usage-533/red/red.log`
- **TRX:** `D:\Projects\brewbotappfromscratch\.artifacts\usage-533\red\Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_19_41_33_net10.0.trx`
- **Counters:** `total=3 executed=3 passed=0 failed=3 skipped=0`, `elapsed=3.74s`, `exit=1`:
  1. `Apply_projection_stages_100g_30g_and_70g_examples_with_exact_events_impacts_and_single_batch`: `apply30 failed: CommandError { Kind = InvalidData, Field = NotImplemented }`
  2. `Apply_projection_handles_overuse_reversal_partial_capacity_prior_shortage_and_combined_own_plus_sibling`: `revApply failed: CommandError { Kind = InvalidData, Field = NotImplemented }`
  3. `Apply_projection_is_noop_when_empty_and_rejects_invalid_clarification_stale_dirty_foreign_or_missing_last_row_atomically`: `Assert.True() Failure Expected: True Actual: False`

## Final Verification Gates

All gates ran after the final edit with `-c Release`, bare `-m` build, and `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` on 16 logical CPUs. Raw stdout/stderr logs and TRX files are under `.artifacts/usage-533/`.

| Gate | Command | Result | Log |
| --- | --- | --- | --- |
| Tool restore | `dotnet tool restore` | `exit=0 elapsed=0.35s` | `.artifacts/usage-533/gates/01-tool-restore.log` |
| Format style | `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | `exit=0 elapsed=32.18s` | `.artifacts/usage-533/gates/02-format-style.log` |
| CSharpier | `dotnet csharpier format .` | `exit=0 elapsed=1.47s` | `.artifacts/usage-533/gates/03-csharpier.log` |
| Style check | `./scripts/check-code-style.ps1` | `exit=0 elapsed=38.55s` | `.artifacts/usage-533/gates/04-check-style.log` |
| Diff check | `git diff --check` | `exit=0 elapsed=0.07s` | `.artifacts/usage-533/gates/05-diff-check.log` |
| Solution build | `dotnet build server/BrewBotApp.slnx -c Release -m` | `exit=0 elapsed=11.46s (Build 00:00:11.06, 0 Warning(s), 0 Error(s))` | `.artifacts/usage-533/gates/06-build.log` |
| Selected tests | `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --filter 'FullyQualifiedName~Apply_projection_' --logger trx --results-directory .artifacts/usage-533/selected -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | `PASS passed=3 failed=0 skipped=0 total=3 executed=3 elapsed=8.66s exit=0` | `.artifacts/usage-533/selected/selected.log` |
| Infrastructure tests | `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --logger trx --results-directory .artifacts/usage-533/gates/trx-20261223-164213 -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | `PASS passed=3038 failed=0 skipped=0 total=3038 executed=3038 elapsed=157.08s exit=0` | `.artifacts/usage-533/gates/07-infra-tests.log` |

- **Selected TRX:** `D:\Projects\brewbotappfromscratch\.artifacts\usage-533\selected\Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_19_43_45_net10.0.trx`
- **Full TRX:** `D:\Projects\brewbotappfromscratch\.artifacts\usage-533\gates\trx-20261223-164213\Kanstantsin_DESKTOP-GC5CBVH_2026-12-23_19_43_49_net10.0.trx`
- **All `3/3` new tests verified `Passed` in final TRX:**
  - `Apply_projection_stages_100g_30g_and_70g_examples_with_exact_events_impacts_and_single_batch` (real projector output, 100g 30g/70g, single reservation batch query, exact events/impacts, untouched sibling/stock)
  - `Apply_projection_handles_overuse_reversal_partial_capacity_prior_shortage_and_combined_own_plus_sibling` (real overuse reversal restoring only 4g free capacity, combined own + 2 sibling cuts with prior shortage aggregated into 1 impact row and single version bump, net-zero reserved across 2 actual transitions advancing version once)
  - `Apply_projection_is_noop_when_empty_and_rejects_invalid_clarification_stale_dirty_foreign_or_missing_last_row_atomically` (no-op 0 queries, `Invalid`/`NeedsTargetPlanClarification` rejection, stale/foreign/missing last row, `long.MaxValue` overflow, dirty `Modified` tracked row leaving unrelated entry attached, and `Unchanged` stale identity-map entry detecting fresh DB drift via single `AsNoTracking` batch)
- **Targeted integration policy (`docs/decisions/2026-10-11-targeted-integration-tests.md`):** No GET route, public contract, or database schema changed, so no GET or mutating/round-trip integration suites were run.

## Limitations

- Not yet wired into live command/route execution; caller owns transaction, advisory locks, preview/confirmation gates, proof of all cuts, `SaveChanges`, commit, and discard on rejection.
- Unit tests run against the fake in-memory `UsageAutoRecalcTestSession` (`CountingUnitOfWorkSession`) and dummy `BrewBotDbContext`; PostgreSQL SQL execution, `UNIQUE (user_id, operation_id, reservation_id)` enforcement, check constraints, and real `SaveChanges` concurrency-token `WHERE` clauses are not exercised in this step.
- Note: when `trackedById.Count > 0` and some touched IDs are untracked, the loader issues 2 constant queries (`AsNoTracking` snapshot check across all touched IDs + 1 tracked query for untracked IDs); when `trackedById.Count == 0`, it issues 1 tracked query. No N+1 or per-row reloads exist.

## Cleanup and Retained Evidence

- **Retained for acceptance:** `.artifacts/usage-533/` (`red/`, `selected/`, `gates/`, logs and current-run TRX files).
- **Cleaned up:** No temporary files left outside ignored `.artifacts/`. No pre-existing untracked files or Codex drafts were touched.

## Stop Confirmation

All task commands, builds, tests, and file writes for `P2-USAGE-PROJECTION-APPLY` have stopped. No commit, merge, or push was performed. Ready for Codex independent acceptance.
