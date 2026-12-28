# P2-PACKAGE-SWAP-101 — Implementer Report (Antigravity/Gemini)

- **Branch / Base:** `feat/application` at `d5adc2541a7f2123f6a7a0392b5d7fa08b3880d5` (`d5adc25`)
- **Plan:** `docs/superpowers/plans/2026-12-28-package-swap-history.md`
- **Status:** `completed` | `tests_final=true` | `commands_stopped=true`

## Independent Finding Verdicts (at Reviewed SHAs & `d5adc25`)
- **101.1 (`ExternalReview/brewbot-review-b1be918105b0.md:7`) — Confirmed production bug:** In `BrewSessionAnalysisReadRepository.Timeline.cs`, both typed v1 `PackageSwap` (`CollectValidatedV1Correction`) and legacy null-metadata `PackageSwap` (`CollectLegacyPackageSwapIfUnambiguous`) failed to enforce the writer's invariant (`afterImmutableInv.HasValue && afterImmutableInv != beforeImmutableInv`), allowing contradictory `P -> P` and `P -> null` histories across distinct usages to become trusted `PackageSwap` corrections. Verified via 4 RED failures (typed & legacy `P -> P` and `P -> null`).
- **101.2 (`ExternalReview/brewbot-review-b1be918105b0.md:10`) — Confirmed production bug:** `LoadRevisionCorrectionsAsync` performed two separate $O(N)$ scans over `revById.Values` per legacy swap event (`Any(...)` for missing-predecessor detection and `Where(...)` inside `CollectLegacyPackageSwapIfUnambiguous`), duplicating the legacy structural predicate and causing $O(N^2)$ work across `N` independent legacy swaps.
- **46.1 (`ExternalReview/brewbot-review-7b608e110f0b.md:9`) — Confirmed PG test-coverage gap (separate from previously fixed FK/PropertyBasis setup):** `BrewSessionSlice7BDatabaseTests.cs:23` named `package_swap` and commented reservation fulfillment, but only seeded Package A (20g -> 15g) with no `InventoryReservationRow` and no `ReplacementInventoryItemId`. Corrected the existing test's name/comment and added a dedicated owned PG test covering active reservation fulfillment + `A -> B` swap + idempotent replay + fresh-context verification (built only; NOT executed).

## Changes (Allowlist Only)
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionAnalysisReadRepository.Timeline.cs`:
  - Added `private sealed class NonVoidRevisionPredecessorIndex` keyed on `(Guid UsageId, int RevisionNumber)` retaining distinct non-void revision IDs and ambiguity (`Count > 1`), populated once from `revById.Values` and updated with batched fetched predecessors; exposed `internal int LastLegacyPredecessorLookupCount` for deterministic $O(N)$ verification (zero new public APIs).
  - Added `IsValidPackageSwapInventory` (`TryGetValue` on both usages, requiring `afterInv.HasValue && afterInv != beforeInv` so `null -> P` and `P -> Q` pass, `P -> P`, `P -> null`, `null -> null`, and unloaded usages fail closed) and applied to both typed v1 and legacy `PackageSwap` (preserving raw events and leaving legacy `BeforeInventoryItemId`/`AfterInventoryItemId` as `null`).
  - Unified legacy structural matching in `TryMatchLegacyPackageSwapStructure` reused across both missing-predecessor detection and claim collection. Preserved `101.3` frozen-plan verification and both `IncludeVoidedUsages` modes.
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionAnalysisReadRepositoryPackageSwapTests.cs` (new): 10 offline test cases covering typed & legacy `P -> P` / `P -> null` rejection (raw event preserved), writer-valid `P -> Q` & `null -> P` controls (no inferred legacy fields), and 7 independent legacy swaps + predecessor ambiguity across both `IncludeVoidedUsages` modes with deterministic `LastLegacyPredecessorLookupCount == 14`.
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionAnalysisReadRepositoryTests.cs`: Updated 2 existing legacy swap positive fixtures (`lines 1834, 2346`) to use writer-valid distinct `InventoryItemId`s so positive & ambiguity tests remain meaningful.
- `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/BrewSessionSlice7BDatabaseTests.cs`: Renamed existing example test to `Slice7B_usage_example_e_amount_correction_associate_forecast_and_timeline_work_in_postgres` (corrected comment) and added `Slice7B_active_reservation_fulfillment_and_package_a_to_b_swap_with_idempotent_replay_work_in_postgres` (packages A & B, active reservation fulfillment, `A -> B` swap, same-key replay, fresh-context balance/usage/revision/reservation/ledger/event/timeline assertions).

## Verification & Evidence
- **Host / Concurrency:** `cpu_count=16`, `Configuration=Release`, `max_cpu_count=0`, `max_parallel_threads=0`, `skip_style=true` (formatted touched C# files via `dotnet csharpier format`; pre-commit style only per plan).
- **RED (`.artifacts/swap101/red`):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/swap101/red -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionAnalysisReadRepository'` — `build` `EXIT=0` (`0W/0E`, `41.3s`), `focused` `EXIT=1` (`11.41s`, `31/35` passed, `4` failed: typed & legacy `P -> P` and `P -> null`).
- **Final retries:** `final` (`CS0051` accessibility on `NonVoidRevisionPredecessorIndex`), `final2` (`CS0266`/`CS8629` nullable `swap.Value.OperationId` in PG test), `final3` (`build` `0W/0E`, `focused` `183/185` -> 2 existing legacy fixtures updated to writer-valid `P -> Q`).
- **Final 4 (`.artifacts/swap101/final4`):** `./scripts/run-task-gates.ps1 -OutDir .artifacts/swap101/final4 -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionAnalysisReadRepository|FullyQualifiedName~BrewSessionUsage'` — `ALL_PASSED=True`:
  - `diff-check`: `EXIT=0` (`0.11s`), `git-status`: `EXIT=0` (`0.07s`), `build`: `EXIT=0` (`20.7s`, `0W/0E` — includes `BrewBotApp.Postgres.IntegrationTests`)
  - `focused`: `EXIT=0` (`23.27s`, `185/185`, `0` failed, `0` skipped) — `.artifacts/swap101/final4/trx-focused/focused.trx`
  - `app`: `EXIT=0` (`4.64s`, `1307/1307`, `0` failed, `0` skipped) — `.artifacts/swap101/final4/trx-app/app.trx`
  - `infra`: `EXIT=0` (`55.8s`, `3557/3557`, `0` failed, `0` skipped) — `.artifacts/swap101/final4/trx-infra/infra.trx`
  - `CONCURRENT_WALL=57.93s`; summary at `.artifacts/swap101/final4/summary.json`.

## Cleanup & Deferred Checks
- `.artifacts/swap101/{red,final,final2,final3,final4}` preserved for Codex inspection. No DB, real settings, staging, or commits touched.
- **Deferred (mutating PG):** `BrewSessionSlice7BDatabaseTests` compiled with `0W/0E` in Release solution build, but was **NOT executed** against PostgreSQL per plan (no fake PG claim; execution requires separate Codex/user integration authorization).
- All task writes and commands stopped prior to `RESULT` publication.

## Codex acceptance
Release GET filter GetScenario=sessions.timeline against persistent session-analysis-v1 B (child environment only): exit 0; 1 passed, 0 failed/skipped (.artifacts/swap101/get-b/timeline.trx). B covers timeline reads, not a live swap. Mutating 7B remains build-only per integration policy.
