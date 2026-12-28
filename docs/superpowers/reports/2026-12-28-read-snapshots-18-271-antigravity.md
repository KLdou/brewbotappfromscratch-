# P2-READ-SNAPSHOTS-18-271 — Coherent Session List Snapshots (Antigravity)

- **Task ID:** `P2-READ-SNAPSHOTS-18-271` (session `84eb78fe-8fae-4c6a-a9f1-f0de146f2c16`, base `feat/application` at `66a819d`)
- **Outcome:** `completed`
- **`tests_final`:** `true` (no code, test, build-input, config, or fixture edits after `.artifacts/read18271/final`)
- **Commands/writes stopped:** `true`

## Findings Validation

Both P2 observations confirmed against current code:
- **#1.8 (`ExternalReview/brewbot-review-997868254e11.md:82`):** `BrewSessionPostBrewReadRepository.ListEquipmentUsesAsync` and `ListPackagingEntriesAsync` each executed two separate Read Committed SELECTs (session header, then child rows), allowing concurrent mutations between queries to return mismatched session status/version and rows.
- **#27.1 (`ExternalReview/brewbot-review-17df85455de1.md` first P2):** `BrewActualResultReadRepository.ListHistoryAsync` executed three separate Read Committed SELECTs (visible session pointer, `CountAsync`, then paginated rows), allowing concurrent recalculation to mix `CurrentCalculationId`, `TotalRows`, `HasMore`, and `Items`.

## Changed Files

- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionPostBrewReadRepository.cs`: replaced split header/child reads in `ListEquipmentUsesAsync` and `ListPackagingEntriesAsync` with single Npgsql-translatable `LEFT JOIN` snapshot queries (`BuildEquipmentUsesSnapshotQueryable`, `BuildPackagingSnapshotQueryable`) preserving owner isolation, archived visibility, empty visible sessions, deterministic ordering, `ActiveOnly` vs all-use counts, equipment metadata left-join, and volume/container totals.
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultReadRepository.cs`: replaced the 3-query `ListHistoryAsync` path with a single Npgsql-translatable `BuildHistorySnapshotQueryable` (`LEFT JOIN` lateral paginated subquery + scalar `Count` + outer deterministic `ORDER BY`, narrow flat projection) preserving session visibility, plan/revision/scope constraints, `CurrentCalculationId`, `TotalRows`, `Offset`/`Limit`, and `HasMore` including beyond-end with nonzero total without materializing unbounded history.
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionPostBrewSqlTranslationTests.cs`: updated to verify Npgsql single-statement SQL translation (`LEFT JOIN`, `ORDER BY`, no split `SELECT`) of `BuildEquipmentUsesSnapshotQueryable` and `BuildPackagingSnapshotQueryable`.
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionReadSnapshotTests.cs`: added behavioral RED/GREEN snapshot tests (intercepting `IUnitOfWork` executing concurrent mutation between queries and asserting single execution + coherent snapshots for packaging, equipment uses, and history limit=50/1), offline edge-case tests (empty/foreign/archived/ordered/beyond-end/totals), and Npgsql single-statement SQL translation test for `BuildHistorySnapshotQueryable` (`count(`, `LEFT JOIN`, `ORDER BY`, `LIMIT`, `OFFSET`).

## Verification & Evidence

Environment: `CPU_COUNT=16`, `CONFIG=Release`, `MAX_CPU_COUNT=0`, `MAX_PARALLEL_THREADS=0`, `PS_VERSION=5.1.26100.9168`.

- **RED command:** `./scripts/run-task-gates.ps1 -OutDir .artifacts/read18271/red-v2 -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionPostBrew|FullyQualifiedName~BrewActualResultRead|FullyQualifiedName~BrewSessionReadSnapshot'`
  - `build` (Release, `-m`): passed, 0 warnings / 0 errors, 6.83s, exit 0
  - `focused` (infra): failed (expected behavioral RED), 137 passed / 3 failed / 0 skipped (140 executed), 9.86s, exit 1 — failures: `ListHistoryAsync_executes_single_snapshot_query_and_prevents_torn_pointer_total_and_items` (Expected 1, Actual 3), `ListEquipmentUsesAsync_executes_single_snapshot_query_and_prevents_torn_header_and_uses` (Expected 1, Actual 2), `ListPackagingEntriesAsync_executes_single_snapshot_query_and_prevents_torn_header_and_entries` (Expected 1, Actual 2), log `.artifacts/read18271/red-v2/focused.log`
- **Final command:** `./scripts/run-task-gates.ps1 -OutDir .artifacts/read18271/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionPostBrew|FullyQualifiedName~BrewActualResultRead|FullyQualifiedName~BrewSessionReadSnapshot'`
  - `diff-check`: passed, 0.07s, exit 0; `git-status`: passed, 0.09s, exit 0
  - `build` (Release, `-m`): passed, 0 warnings / 0 errors, 2.45s, exit 0
  - `focused` (infra): passed, 141 passed / 0 failed / 0 skipped (141 executed), 9.14s, exit 0
  - `app` (`Application.Tests`, concurrent): passed, 1345 passed / 0 failed / 0 skipped (1345 executed), 4.62s, exit 0
  - `infra` (`Infrastructure.Tests`, concurrent): passed, 3586 passed / 0 failed / 0 skipped (3586 executed), 67.43s, exit 0 (`CONCURRENT_WALL=69.52s`)
- **Retained evidence:**
  - RED: `.artifacts/read18271/red-v2/{summary.json,env.txt,git-status.txt,build.log,focused.log,trx-focused/focused.trx}`
  - Final: `.artifacts/read18271/final/{summary.json,env.txt,git-status.txt,diff-check.log,build.log,focused.log,app.log,infra.log,trx-focused/focused.trx,trx-app/app.trx,trx-infra/infra.trx}`

## Cleanup, Limitations & Unselected Checks

- Removed superseded intermediate directories `.artifacts/read18271/{red,focused-check,focused-check-v2}`; retained `.artifacts/read18271/red-v2/` and `.artifacts/read18271/final/` for Codex review.
- No live PostgreSQL / persistent GET DB execution performed (deferred to Codex per plan). Formatting runs at pre-commit. No P3 changes, schema/config edits, staging, or commits.
- All task commands and file writes have stopped before publishing `RESULT`.

## Codex acceptance — persistent GET

After handoff, the SELECT-only actual-results-v1 profile (GetScenario=actualresults.history)
returned one SELECT instead of the two expected by both empty-page assertions. Updated
BrewActualResultHistoryReadTests to require exactly one SELECT for populated, beyond-end
and empty history. Rebuilt the GET test project and reran that filter: 2/2 passed,
0 skipped (.artifacts/read18271/get-final/history.trx). No persistent GET scenarios found for
the two post-brew lists; these were checked offline and via Npgsql SQL translation only.
No database writes, provisioning or round-trip suite.
