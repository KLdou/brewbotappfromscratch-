# P3-RECEIPT-JOURNAL report (Antigravity)

- Branch: `feat/telegram-ai` (base `5579bfb`); no commits, pushes, secrets, external calls, host/DI wiring, old data, or GET DB edits.
- Migration: `20261231085617_InventoryReceiptJournal` (`brew.inventory_receipt_journal` 19 cols / 5 UQs / 18 CHECKs / FK `RESTRICT` to `app_user`; `brew.inventory_receipt_journal_update` 4 cols / composite PK `(bot_key, update_id)` / composite same-bot FK `RESTRICT` `(bot_key, journal_id)` -> `(bot_key, id)` / `ix_inventory_receipt_journal_update_journal` / 3 CHECKs; guarded `Down()` locking both tables).
- Store (internal, unregistered): `Repositories/{InventoryReceiptJournalSerializer,InventoryReceiptRecoveryStore}.cs` (strict bounded JSONB object serialization with invariant decimal string, `DateOnly`, exact roundtrip `DateTimeOffset`, `WasReplayed`, `CommandFailureKind`; fresh isolated `IServiceScopeFactory` scope + `IUnitOfWork` transaction per call; deterministic SHA-256 sorted transaction advisory locks in `READ COMMITTED` + fresh read; coherent single-CTE lookup without alias write; row lock before clock sample; 2-min UTC lease expired at equality; monotonic `concurrency_version` fencing token; actor/owner/route fail-closed; safe delivery failure codes only).
- Docs/SVGs/manifests: updated `catalog.py`, `database-map.md`, `schema/README.md`, `verification-receipt-journal-2026-12-31.md`, regenerated 21 files via `render.py`, updated `navigation-manifest.json`, `CommunicationGraph.cs`, `ReadProvisioningMigrationTarget.cs` (exact optional 6th chain), 9 read manifests (`MigrationSourceSha256`: `56be179a4a1508b92acede030cdee1dc7697a02e375289e5718e805c6c9af40a`), 5 profile tests, 3 seed tests, drift test, `ModelContractTests`, `FullSchemaTests`, `CoverageTests`, `persistence-coverage.json`, `CommunicationRoundTripTests`.
- `tests_final`: `false` (offline `final-2` passed completely, and every schema/journal/roundtrip test passed on PostgreSQL 18.6, but full `verify-persistence.ps1` exited `1` solely due to unrelated harness test `OwnedDatabaseTests.Recovery_cleans_a_killed_worker_at_each_durable_allocation_milestone(stage: "RoleCommitted")`).

## Verification results

Logical CPUs: `16`; `MaxCpuCount=0`, `unit`/`app`/`roundtrip` `MaxParallelThreads=0`, `postgres` `MaxParallelThreads=4`.

- RED `.artifacts/p3journal/red` (`run-task-gates.ps1 -Phase baseline -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~InventoryReceiptJournal'`): build exit `0` (`0`w/`0`e, `51.6s`); focused `0/4` passed, `4` failed (`12.08s`, exit `1`) — missing `brew.inventory_receipt_journal`/`_update` mappings and migration.
- `python -B docs/architecture/schema/render.py`: exit `0` (`78` tables, `1151` cols, `244` FKs, `168` extra indexes, `21` files, `0.048s`). `--check`: exit `0` (`0.207s`, re-verified `0.04s`).
- `dotnet tool run csharpier format/check` (24 modified/new C# files): exit `0`.
- `dotnet ef migrations has-pending-model-changes`: exit `0` (no pending changes, both before and after nav rename `Journal` -> `InventoryReceiptJournal`).
- Final offline `.artifacts/p3journal/final-2`: `ALL_PASSED=True`, exit `0`; `diff-check` exit `0`, `diff-check-staged` exit `0`, `build` exit `0` (`0`w/`0`e, `39.38s`), `focused` exit `0` `51/51` (`14.33s`), `app` exit `0` `2041/2041` (`4.74s`), `infra` exit `0` `5228/5228` (`65.7s`).
  - TRX: `.artifacts/p3journal/final-2/trx-{focused,app,infra}/*.trx`.
- Full PG `.artifacts/persistence-verification/6ad0a1615e924979916903c157033cb0` (`./scripts/verify-persistence.ps1 -EnvFile ./.env -Reason SchemaChanged -PostgresMaxParallelThreads 4`, `1193.143s`, exit `1`):
  - `code-style` / `build`: exit `0`, `0`w/`0`e (`4.45s`).
  - `unit`: exit `0`, `5228/5228` passed (`1m 3s`).
  - `roundtrip`: exit `0`, `13/13` passed (`10m 37s`); `roundtrip-coverage.json` `passed=true`, `78/78` tables, `0` missing/extra.
  - `schema-exports/schema-comparison.json`: PG `18.6`, Npgsql `10.0.3.0`, `78` tables / `1151` cols / `244` FKs / `141` UQs / `387` total indexes / `697` CHECKs, `0` source/live diffs (`273b5eee...`), `0` EF diffs (`35faa996...`), SHA-256 `9afff486...`.
  - `postgres`: exit `1`, `225/226` passed, `1` failed (`18m 25s`). Passed: `FullSchemaTests` (`53.47s`), `InventoryReceiptJournalSchemaTests` (`78.56s`), 4/4 `InventoryReceiptRecoveryStoreTests`, 6/6 `InventoryReceiptDatabaseTests`. Unrelated failure: `OwnedDatabaseTests.Recovery_cleans_a_killed_worker_at_each_durable_allocation_milestone(stage: "RoleCommitted")` (`System.InvalidOperationException : The owned PostgreSQL registry contains unreadable evidence.`). Log: `.artifacts/persistence-verification/6ad0a1615e924979916903c157033cb0/postgres.log`.
  - `cleanup-report.json`: exit `0`, `HasFailures=false`, `Findings=[]`, `0` remaining lease JSON files in `.artifacts/owned-test-databases`.

## Fixes made during task

- `InventoryReceiptRecoveryStoreTests.cs` (PG): implemented `GetDetailedAsync` / `ListPackageHistoryAsync` stubs on `FakeToolAdapter` (`CS0535` caught in `check1`).
- `InventoryReceiptJournalSerializer.cs`: captured `property.Name` before `document.Dispose()` (caught by serializer negative tests in `check2`).
- `InventoryReceiptJournalUpdateRow.cs` / config / `navigation-manifest.json` / snapshot / designer: renamed navigation `Journal` -> `InventoryReceiptJournal` (`EfSourceSchemaContractTests` in `final`), formatted 24 C# files, recomputed `MigrationSourceSha256`.
- `InventoryReceiptJournalSchemaTests.cs`: asserted `PostgresErrorCodes.RestrictViolation` (`23001`) for `ON DELETE RESTRICT`.

## Evidence, cleanup, and limitations

- Retained: `.artifacts/p3journal/{red,check1,check2,final,final-2}/` and `.artifacts/persistence-verification/6ad0a1615e924979916903c157033cb0/`.
- Unselected / pending: `BrewBotApp.Get.IntegrationTests` (no GET path changed); re-running `OwnedDatabaseTests.Recovery_cleans_a_killed_worker_at_each_durable_allocation_milestone(stage: "RoleCommitted")` (out-of-allowlist harness test) if required for a 226/226 postgres exit-0 wrapper.
- Note: durable journal state is not permission to directly send a Telegram reply; store remains unregistered in DI.
- Confirmation: all task writes and background commands have stopped.
