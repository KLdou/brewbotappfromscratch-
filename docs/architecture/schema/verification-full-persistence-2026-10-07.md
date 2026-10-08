# Full persistence verification — 2026-10-07

Status: **verified persistence schema for all 74 storage tables**. This evidence records the accepted PostgreSQL and transaction gates, not product feature completion.

## Reproduction and environment

From the full-persistence worktree, with the locally supplied `.env` outside Git:

```powershell
./scripts/verify-persistence.ps1 -EnvFile D:/Projects/brewbotappfromscratch/.env
```

The accepted run was `3f8796d27eca484a9c7ecf9e258b964a`, stored under ignored `.artifacts/persistence-verification/`. It ran against PostgreSQL 18.6 with Npgsql.EntityFrameworkCore.PostgreSQL 10.0.3.0, EF Core 10.0.12, .NET SDK 10.0.401 / runtime 10.0.12, and migration `20261007192548_InitialFullSchema`. The schema source was at pre-Task-4 HEAD `89c3ed5477c536832ee5fa1ad03154c5731b980a`; the initial migration was not edited during Task 4 (SHA-256 `3fa60c15e8f940292292f448a292afdb5b54e4cf8b3d4cf08e1a3db860b44a2f`).

The runner performed one Release solution build with bare `-m` (0 warnings, 0 errors), then ran the three independent projects concurrently with `--no-build --no-restore --framework net10.0`, `RunConfiguration.MaxCpuCount=0`, and `xUnit.MaxParallelThreads=0`. There were 16 logical processors and the test process reported `Environment.ProcessorCount=16`. Elapsed runner time, including the build and owned-resource cleanup, was 289.173 seconds.

| Project | Result |
| --- | ---: |
| Infrastructure unit tests | 31 passed, 0 failed, 0 skipped |
| PostgreSQL integration tests | 47 passed, 0 failed, 0 skipped |
| All-model round trips | 10 passed, 0 failed, 0 skipped |
| Total | 88 passed, 0 failed, 0 skipped |

The round-trip runner validated every table manifest entry against a passing module test: 74/74 covered, none missing. Per-module counts are 01 identity 10 tables / 115 columns; 02 dictionary 6 / 86; 03 equipment and water 5 / 69; 04 recipes and plans 11 / 230; 05 inventory 7 / 93; 06 brewing 15 / 234; 07 communication 7 / 98; 08 stores 6 / 98; and 09 knowledge and sharing 7 / 73.

## PostgreSQL catalog evidence

A fresh exact-owned database was migrated through Npgsql. The independent source SQL catalog, EF design model, and live PostgreSQL catalog matched with empty difference lists. Catalog counts were 74 tables, 1096 columns, 234 foreign keys, 132 additional unique constraints, 163 additional indexes, and 655 CHECK constraints. PostgreSQL reports 369 total indexes when the 74 primary-key and 132 unique-constraint indexes are included.

- Source/live structural SHA-256: `599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b`.
- EF expected/actual structural SHA-256: `5b494ed072bcc65d5f9b9807e4011fbb76b794315e7a68367e4281f51be4570a`.
- Live catalog export SHA-256: `599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b`.
- Catalog comparison report SHA-256: `4e6cd37781d20de15c06c3cedf413679c30f295e8e8b3cf1850df05a0d919bdd`.

The actual export and comparison JSON are preserved under `.artifacts/persistence-verification/3f8796d27eca484a9c7ecf9e258b964a/schema-exports/`. The frozen initial migration remains intact. No old application database or data was read.

## Runtime transaction and constraint gates

All domain DML in these tests used each exact-owned unprivileged runtime role. The runtime privilege test confirmed `current_user` equals the lease role; domain SELECT/INSERT/UPDATE/DELETE work; schema/table DDL, migration-history reads, database/role creation, superuser/createdb/createrole flags, and privileged role memberships are absent. Permission probes used existing names, so a surprising grant could not create unowned resources.

Real EF/PostgreSQL UoW tests proved that SQL flushed inside the transaction is visible to SQL in that transaction and invisible from a separate runtime connection until commit. Callback failure and cancellation after flush rolled back the multi-module graph. Stock and ledger changes were checked after real SQL flush both on successful atomic commit and on later callback failure; fresh contexts confirmed the committed pair or that every affected row retained its previous value. A caught PostgreSQL CHECK failure poisoned the scope; nested, reused, completed, and failed scopes were rejected. A deferred missing plan revision failed at COMMIT with SQLSTATE `23503` and `fk_brew_plan_user_id_id_current_revision_id`.

The commit-response fault adapter delegated to a real COMMIT and then threw: the caller received `CommitOutcomeUnknownException`, while a fresh context found exactly one persisted row. No retry or compensating delete occurred. Separate delegated real rollback and disposal faults did not mask either the callback exception after flush or the PostgreSQL CHECK/`DbUpdateException` raised during flush; cleanup errors remained attached to the primary failure. A confirmed commit also remained successful when session disposal faulted.

Two actual runtime contexts contended on the same inventory row. The first transaction acquired `SELECT ... FOR UPDATE`; the second attempted a conflicting update. A separate PostgreSQL observer saw the second backend in `pg_blocking_pids`, then the update completed after either first-transaction COMMIT or ROLLBACK. Both tests recorded `SHOW transaction_isolation` as `read committed`; waits were bounded and synchronization used task signals plus server lock evidence.

The 14 constraint cases asserted SQLSTATE and the intended named constraint. They covered duplicate canonical key (`23505`, `uq_canonical_ingredient_key`), wrong owner (`23503`, `fk_operation_stock_line_user_id_operation_id`), invalid amount/unit/grain state (`23514`, exact named CHECKs), RESTRICT deletion (`23001`, `fk_inventory_transaction_user_id_inventory_item_id`), and stale optimistic update (the winning concurrency version remains stored). Existing-target context negatives also reached their exact physical foreign keys (`23503`): `fk_operation_stock_line_user_id_inventory_item_id__7e01b4613dd7`, `fk_calculation_usage_input_user_id_brew_session_id_409b50a1ad75`, `fk_operation_stock_line_user_id_inventory_item_id__a09514e30104`, `fk_usage_ledger_allocation_user_id_inventory_item_id_usage_id`, `fk_brew_session_user_id_brew_plan_id_plan_revision_id`, `fk_brew_session_user_id_id_current_calculation_id`, and `fk_calculation_measurement_input_user_id_brew_sess_76228d82ca43`. The fixtures confirmed referenced rows existed before each invalid insert.

An isolated owned schema-drift fixture mutated nullability, a scalar default, a generated expression, a CHECK definition, FK match/actions/deferral, and index method/key order/predicate. The verifier compared against canonical source SQL and reported exact table/object paths for each mutation, including the generated-column difference and PostgreSQL 18's synthesized NOT NULL constraint entry. The deliberately changed database was removed with its exact owned lease.

## Runner safety, documentation, and limits

Real PostgreSQL subprocess probes for missing, malformed, and placeholder configuration exited nonzero with redacted errors; no memory-provider fallback was accepted. Process-kill recovery passed for a verified worker and each durable allocation milestone (intent saved, role committed, database created). Cleanup independently handled owned database/role failures, ignored active workers, and did not delete foreign resources. Final runner cleanup report had `HasFailures=false` and an empty findings list.

The generated catalog, table register, nine module dictionaries/ER views, and ten browser-viewable SVG files now mark persistence verified for all 74 tables with the migration ID. `python -B docs/architecture/schema/render.py --check` passed after generation; the check is offline and did not change source code. The catalog JSON SHA-256 is `6c1117219d3ffc7c338a9c22a79a42cbd7e21a88679e007a4fa787995900cca9`; the table-register SHA-256 is `98b2804180db73ac891d5b12235fec2aaaffbc5565e70da0c54dc1bc369912726`.

These gates establish persistence shape, SQL constraints, PostgreSQL transaction behavior, runtime database privileges, and row round trips. They do not implement or prove actor authorization, confirmation of consequential commands, immutable lifecycle transitions, allocation/reservation aggregate rules, input parsing, authentication flows, or business calculations. Those remain Application/product work; schema existence alone does not complete those features.
## Task 4 fix round 1 scoped verification

After the worker-lifetime and missing PK/required-FK negative changes, the affected solution built once in Release using bare `-m`: 0 warnings, 0 errors, 3.54 seconds. Only the changed PostgreSQL test classes were then run with `--no-build --no-restore --framework net10.0`, `RunConfiguration.MaxCpuCount=0`, and `xUnit.MaxParallelThreads=0`; no unrelated unit, round-trip, or schema suite was repeated.

Run ID: `008b01ec9d0f4f6ba7fa2cc764c42954`; test TRX: `.artifacts/persistence-verification/008b01ec9d0f4f6ba7fa2cc764c42954/fix1-results/task4-fix1.trx`.

- `UnitOfWorkDatabaseTests`: 18 passed.
- `ConstraintTests`: 16 passed.
- Scoped result: 34 passed, 0 failed, 0 not-executed; VSTest/xUnit were configured to use all available test workers. `Environment.ProcessorCount` was 16. Test command elapsed 33.111 seconds including dotnet startup; VSTest reported 5 seconds test duration.
- Newly added focused subset: 7/7 passed, including the controlled post-flush worker failure, post-`pg_blocking_pids` contention failure, early first-lock startup fault, commit/rollback lock-release cases, duplicate PK, and required-FK NULL.
- Final owned cleanup CLI: exit 0, `HasFailures=false`, findings empty, report `.artifacts/persistence-verification/008b01ec9d0f4f6ba7fa2cc764c42954/fix1-cleanup-report.json`.
- Offline `python -B docs/architecture/schema/render.py --check`: passed (74 tables, 1096 columns, 234 FKs); no schema metadata or migration changed in this fix.

The earlier full run above remains the schema/74-table acceptance evidence. This scoped run supplements it for the test-only fix; no PostgreSQL schema re-verification was needed because no physical schema, EF model, or migration source changed.

## Final acceptance

Implementation committed at `b62c93e`. The independent
[whole-branch review](review-full-persistence-2026-10-08.md) approved the persistence scope:
no Critical or Important findings remain. One nonblocking diagnostic improvement in the
test-only schema verifier is deferred: a reference-build/export failure can be replaced by
a simultaneous reference-DROP failure. The gate still fails closed; production UoW and
exact-owned database cleanup are unaffected. See the recorded disposition and all execution
decisions in [persistence execution decisions](../../decisions/2026-10-08-persistence-execution.md).
