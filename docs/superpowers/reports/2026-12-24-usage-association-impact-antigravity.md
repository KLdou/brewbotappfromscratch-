# P2-USAGE-ASSOCIATION-IMPACT | BRE-06 Antigravity Report

- **Date:** 2026-12-24
- **Session ID:** `a9529df5-9dba-4400-ba0a-c3a8398527b3`
- **Task ID:** `P2-USAGE-ASSOCIATION-IMPACT` (mailbox READY #545 -> RUNNING #546 -> RESULT #547)
- **Branch / Base:** `feat/application` @ `dd01b5d503dc972f480fda0eed461d3891596108`
- **Plan:** `docs/superpowers/plans/2026-12-24-usage-association-impact.md`
- **Environment:** 16 logical CPUs, Release `-m`, `RunConfiguration.MaxCpuCount=0`, `xUnit.MaxParallelThreads=0`

## Summary of Changes

Replaced `FulfillOwnPlanReservationOnAssociationAsync` in `AssociateStandaloneTransactionAsync` with strict single-query source-transaction allocation validation and zero-delta `BuildUsageProjectionAsync` (`OperationKind = Associate`, `PackageDeltas = [(package.Id, 0m)]`) applied once via `ApplyProjectedReservationEffectsAsync`, removing the obsolete private helper chain in `.Helpers.cs` after verifying zero remaining consumers.

### Modified / Added Files (strictly within allowlist)

- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.AssociationImpact.cs` (new) — `LoadAndValidateSourceTransactionAllocationAsync` performing one scoped query on `UsageLedgerAllocationRow` (`ownerId` + `txRow.Id`), rejecting `StockEffect`-backed writes with `Conflict("InventoryTransactionId")` and inconsistent/corrupt ledgers (empty/duplicate IDs, wrong user/tx/item, `ReversesId` mismatch on `UsageId`/item, bad signs, unknown `Kind`, over-reversal, over-allocated/negative net, overflow, fractional `each` ledger) with `InvalidData("UsageLedgerAllocation")`.
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.Corrections.cs` — in `AssociateStandaloneTransactionAsync`: added `VerifySessionNotStaleAsync`; replaced `SumAsync` + `Math.Max(0m, ...)` with `LoadAndValidateSourceTransactionAllocationAsync` (preserving `Conflict("Amount")` for valid excess requests); replaced `FulfillOwnPlanReservationOnAssociationAsync` with `BuildUsageProjectionAsync` (`Associate`, `ExistingUsageId: null`, resolved line incl. `null`, `ProposedAmount`, single zero delta `(package.Id, 0m)`, no choices), failing closed on non-`Valid` status (`InvalidData("ProjectionResult")`) or unexpected other/sibling changes or consent requirements (`Conflict("InventoryReservation")`); staged once via `ApplyProjectedReservationEffectsAsync` using the same `operationId` and `now` as `DomainOperation` and audit.
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.Helpers.cs` — removed obsolete private methods `FindMatchingOwnPlanReservationAsync`, `ApplyReservationImpactPlanAsync`, and `FulfillOwnPlanReservationOnAssociationAsync` (verified zero remaining callers in `server/src/`). Preserved `CreateGateResult` and public `BrewSessionReservationImpactCalculator`.
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageAssociationImpactTests.cs` (new) — 3 comprehensive end-to-end tests covering: 20g standalone tx on 0g package (15 + 5 succeed with zero physical delta/version change, extra 1g `Conflict("Amount")`), reverse 5g via BRE-05 then re-associate 5g with zero physical return, replay of original key returning exact 9 preview fields after subsequent allocations; all 11 corrupt-ledger / `StockEffect` / fractional-`each` rejection cases with zero writes; discrepant prior `FulfilledAmount` failing closed with `InvalidData("ProjectionResult")`, consistent tracked-history own cap (12 + 10 capped at 20 -> +8 delta) leaving sibling & future reservations untouched even with 0g pool supply, wrong owner, stale session, explicit `outsidePlan = true`, and corrupt active positive own reservation on terminal session.
- `docs/agent-tools/sessions/usage-and-analysis.md` — updated `brew_session_associate_transaction` card for BRE-06 strict ledger validation and zero-delta projection.

## RED Evidence (before implementation edits)

- `RED build`: exit `0`, `13.73s`
- `RED-Infra` (`--filter "FullyQualifiedName~Association_"`): `Failed` executed=5 passed=2 failed=3 skipped=0 elapsed=9.05s exit=1:
  - `Association_rejects_corrupt_source_ledger_...`: `Expected rejection for orphan-reversal` (negative orphan `-30` bypassed `SumAsync` capacity check).
  - `Association_uses_tracked_history_for_own_cap_...`: `Expected: 20 Actual: 15` (used stale `FulfilledAmount=5 + 10` instead of tracked history).
  - `Association_zero_delta_allows_0g_package_...`: test assertion called `AssertZeroWrites` which expected empty `session.Transactions` even though fixture seeded 1 standalone tx (subsequently updated to assert `Assert.Single(session.Transactions)` and zero new writes).

## Verification Gates (final build & concurrent runs)

- `dotnet tool restore`: exit `0`, `0.45s`
- `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`: exit `0`, `32.22s`
- `dotnet csharpier format .`: exit `0` (final pass after test update)
- `git diff --check`: exit `0`
- `./scripts/check-code-style.ps1`: exit `0`, `39.60s`
- `dotnet build server/BrewBotApp.slnx -c Release -m`: exit `0`, `6.19s` (16 CPUs)
- `APP` (`BrewBotApp.Application.Tests`, `-c Release --no-build --logger trx`, `MaxCpuCount=0 xUnit.MaxParallelThreads=0`): `Completed` 1221/0/0 passed/failed/skipped, 3.84s, exit 0
- `INFRA` (`BrewBotApp.Infrastructure.Tests`, `-c Release --no-build --logger trx`, `MaxCpuCount=0 xUnit.MaxParallelThreads=0`): `Completed` 3051/0/0 passed/failed/skipped, 159.44s, exit 0

Notes on intermediate fixes before final green:
1. Added missing `using BrewBotApp.Infrastructure.Persistence.Models.Brewing;` in `BrewSessionUsageWriteRepository.AssociationImpact.cs`.
2. Updated `Association_uses_tracked_history_for_own_cap_...` to assert **both** that a discrepant prior `FulfilledAmount` (`5g` vs actual tracked `12g`) fails closed with `InvalidData("ProjectionResult")` and zero writes, and that once aligned (`12g` fulfilled / `8g` reserved), associating `10g` caps at `20g` (`+8g` delta) with siblings/futures untouched on `0g` supply.

## Scope Exclusions & Limitations

- No public contract, request hash, confirmation protocol, schema, migration, GET, forecast, or runtime AI adapter changes.
- No PostgreSQL / integration / DB tests run (not selected per targeted integration policy). In-memory tests do not verify PostgreSQL locking or triggers.
- No commit, merge, push, or agent automation performed.

## Cleanup & Retained Evidence

Removed superseded intermediate logs/TRX (`final-build.log`, `final-app*`, `final-infra*`, `gate-check-code-style-2.log`, `gate-git-diff-check-2.log`).

Retained under `.artifacts/usage-association-next/` for Codex acceptance:
- RED: `red-build.log`, `red-infra.log`, `red-infra-trx/`
- Gates: `gate-tool-restore.log`, `gate-format-style.log`, `gate-csharpier.log`, `gate-csharpier-2.log`, `gate-check-code-style.log`, `gate-check-code-style-3.log`, `gate-git-diff-check.log`, `gate-git-diff-check-3.log`, `final-build-2.log`
- Verified concurrent test runs: `verify-app.log`, `verify-infra.log`, `verify-app-trx/`, `verify-infra-trx/`

## Stop Confirmation

All task commands and file writes have stopped cleanly before publishing `RESULT`.
