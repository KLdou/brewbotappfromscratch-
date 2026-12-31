# Inventory receipt journal schema verification — 2026-12-31

Status: **Passed in C1 rerun `f83a6d0da23c45f89f2b1f7a08b65e1f` (exit `0`, `0` source/live diffs, `0` EF diffs, `78/78` roundtrip coverage, `5253/5253` unit, `227/227` postgres including `OwnedDatabaseTests(stage: "RoleCommitted")` and new commit-fence/clock-regression PG test, `13/13` roundtrip, `cleanup` exit `0`, `0` remaining lease files). Initial run `6ad0a1615e924979916903c157033cb0` preserved below.**

## Scope and migration delta

Migration `20261231085617_InventoryReceiptJournal` extends `20261007192548_InitialFullSchema`, `20261215090725_ActualResultInputs`, `20261229113734_SessionReminderSteps`, `20261230194522_TelegramReplyOutbox`, and `20261231040645_AiQuotaReservation` (all preserved untouched):

- New owned mutable table `brew.inventory_receipt_journal` (19 columns, orders 0–18): `id` (PK `pk_inventory_receipt_journal`), `user_id` (FK `fk_inventory_receipt_journal_user_id` -> `brew.app_user(id)` `ON DELETE RESTRICT`), `bot_key`, `chat_key`, `thread_key`, `primary_update_id`, `telegram_message_id`, `correlation_id`, `arguments_json` (`jsonb`), `idempotency_key`, `execution_state`, `delivery_state`, `lease_until`, `receipt_result_json` (`jsonb`), `command_error_json` (`jsonb`), `delivery_failure_code`, `created_at`, `updated_at`, `concurrency_version` (EF concurrency token, fencing token).
- Unique constraints (5, `pg_constraint`, `contype = 'u'`): `uq_inventory_receipt_journal_owner (user_id, id)`, `uq_inventory_receipt_journal_bot_id (bot_key, id)`, `uq_inventory_receipt_journal_bot_chat_message (bot_key, chat_key, telegram_message_id)`, `uq_inventory_receipt_journal_idempotency_key (idempotency_key)`, `uq_inventory_receipt_journal_bot_primary_update (bot_key, primary_update_id)`.
- New alias table `brew.inventory_receipt_journal_update` (4 columns, orders 0–3): composite PK `pk_inventory_receipt_journal_update (bot_key, update_id)`, `journal_id`, `created_at`; composite FK `fk_inventory_receipt_journal_update_journal (bot_key, journal_id)` -> `brew.inventory_receipt_journal (bot_key, id)` `ON DELETE RESTRICT`; non-unique index `ix_inventory_receipt_journal_update_journal (bot_key, journal_id)`.
- CHECK constraints (21 total: 18 on `inventory_receipt_journal`, 3 on `inventory_receipt_journal_update`): positive IDs/version, non-empty UUIDs, trimmed non-blank route/key (`1..256` UTF-8 bytes), bounded strict JSONB snapshots (decimal as string, exact keys, no extra fields, wrapped in `IS TRUE` against PostgreSQL `UNKNOWN`), `delivery_failure_code IN ('delivery_failed', 'delivery_exception')`, timestamp monotonicity, and complete `(execution_state, delivery_state, lease_until, receipt_result_json, command_error_json, delivery_failure_code)` state matrix with `lease_until > updated_at` while `Executing`/`Delivering`.
- Guarded `Down()`: locks both tables in `ACCESS EXCLUSIVE MODE` and raises `check_violation` (`23514`) before dropping child then parent if either table contains any row; cleanly drops both tables when empty while preserving fifth-migration rows and history.
- Combined `MigrationSourceSha256` across all 9 read fixture manifests: `56be179a4a1508b92acede030cdee1dc7697a02e375289e5718e805c6c9af40a`.

## C1 Verification Rerun (`f83a6d0da23c45f89f2b1f7a08b65e1f`)

Command: `./scripts/verify-persistence.ps1 -EnvFile ./.env -Reason SchemaChanged -PostgresMaxParallelThreads 4` (`16` logical CPUs, `MaxCpuCount=0`, `unit`/`roundtrip` `MaxParallelThreads=0`, `postgres` `MaxParallelThreads=4`, elapsed `1216.631s`, wrapper exit `0`). Artifacts: `.artifacts/persistence-verification/f83a6d0da23c45f89f2b1f7a08b65e1f/`.

- `code-style` / `build`: exit `0`, `0` warnings, `0` errors (`4.53s`).
- `unit`: exit `0`, `5253/5253` passed, `0` failed, `0` skipped (`1m 4s`).
- `roundtrip`: exit `0`, `13/13` passed, `0` failed, `0` skipped (`6m 7s`). `roundtrip-coverage.json`: `passed=True`, `expected=78`, `coverage=78`, `missing=0`, `extra=0`, `missingProof=0`.
- `postgres`: exit `0`, `227/227` passed, `0` failed, `0` skipped (`18m 36s`).
  - `FullSchemaTests`: **Passed** (`99.756s`), `0` source/live diffs, `0` EF diffs.
  - `InventoryReceiptJournalSchemaTests`: **Passed** (`90.975s`).
  - `InventoryReceiptRecoveryStoreTests` (5 PG tests including new commit-fence/clock-regression test): **Passed** (`34.527s`, `57.886s`, `87.260s`, `54.362s`, `69.280s`).
  - `InventoryReceiptDatabaseTests` (6 PG tests): **Passed**.
  - `OwnedDatabaseTests.Recovery_cleans_a_killed_worker_at_each_durable_allocation_milestone(stage: "RoleCommitted")`: **Passed** (`0.873s`).
- Owned-resource cleanup (`cleanup-report.json`): exit `0`, `HasFailures=false`, `Findings=[]`, `0` remaining lease JSON files.
- `schema-exports/schema-comparison.json` SHA-256: `9afff486008f68c0c28070f616e5562650f0d8734503e71d0a909611438a8901` (unchanged from initial run; PG `18.6`, Npgsql `10.0.3.0`, migration `20261231085617_InventoryReceiptJournal`, `78` tables, `1151` cols, `244` FKs, `141` UQs, `387` indexes, `697` CHECKs, `0` diffs, `0` EF diffs).

## Initial Verification Run (`6ad0a1615e924979916903c157033cb0`, preserved)

Command: `./scripts/verify-persistence.ps1 -EnvFile ./.env -Reason SchemaChanged -PostgresMaxParallelThreads 4` (`16` logical CPUs, `MaxCpuCount=0`, `unit`/`roundtrip` `MaxParallelThreads=0`, `postgres` `MaxParallelThreads=4`, elapsed `1193.143s`, wrapper exit `1`). Artifacts: `.artifacts/persistence-verification/6ad0a1615e924979916903c157033cb0/`.

- `code-style` / `build`: exit `0`, `0` warnings, `0` errors (`4.45s`).
- `unit`: exit `0`, `5228/5228` passed, `0` failed, `0` skipped (`1m 3s`).
- `roundtrip`: exit `0`, `13/13` passed, `0` failed, `0` skipped (`10m 37s`). `roundtrip-coverage.json`: `passed=true`, `expectedTableCount=78`, `coverageTableCount=78`, `missing=0`, `extra=0`, `missingPassingProofTables=0`.
- `postgres`: exit `1`, `225/226` passed, `1` failed, `0` skipped (`18m 25s`).
  - `FullSchemaTests`: **Passed** (`53.466s`), `0` source/live diffs, `0` EF diffs.
  - `InventoryReceiptJournalSchemaTests`: **Passed** (`78.563s`).
  - `InventoryReceiptRecoveryStoreTests` (4 PG tests): **Passed** (`30.165s`, `119.981s`, `139.485s`, `31.854s`).
  - `InventoryReceiptDatabaseTests` (6 PG tests): **Passed**.
  - Unrelated failure: `OwnedDatabaseTests.Recovery_cleans_a_killed_worker_at_each_durable_allocation_milestone(stage: "RoleCommitted")` (`System.InvalidOperationException : The owned PostgreSQL registry contains unreadable evidence.`).
- Owned-resource cleanup (`cleanup-report.json`): exit `0`, `HasFailures=false`, `Findings=[]`, `0` remaining lease JSON files.

PostgreSQL 18.6 catalog comparison (`schema-exports/schema-comparison.json`, SHA-256 `9afff486008f68c0c28070f616e5562650f0d8734503e71d0a909611438a8901`):

- Provider: Npgsql `10.0.3.0`; Migration: `20261231085617_InventoryReceiptJournal`.
- Counts: `78` tables, `1151` columns, `244` physical FKs (`243` EF runtime relationships, `51` EF alternate keys), `141` additional UNIQUE constraints, `168` additional indexes (`387` total PostgreSQL indexes including PK/UQ; `256` EF runtime indexes), `697` CHECK constraints.
- Source/live structural SHA-256: `273b5eeefc336ee548b0a33bac6a6ec73253e0741fee9829793ebd5817a13a91`.
- EF expected/actual structural SHA-256: `35faa9964ccfc4cc065b91d5ccb198aaffd58447cd3a40e2dc245b79a27186af`.
- Generated `catalog.json` SHA-256: `3502f877573bce11e982d42f25dc00c63688c32f12c11277a4ece015051414be`.
- Generated `table-register.md` SHA-256: `3333e609bf74bfa806b277492e33c64d647c304e2e10b098941f919fa3132568`.

## Boundaries and unselected checks

- Internal `InventoryReceiptRecoveryStore` is not registered in DI or wired to Telegram/AI/host yet.
- Persistent GET DB (`BrewBotApp.Get.IntegrationTests`) was not executed or modified; no GET read path changed. No application DB, old DB, or external providers were accessed.
- Durable journal state is NOT permission to directly send a Telegram reply.
