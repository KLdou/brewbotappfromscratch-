# Telegram receipt outbox link schema verification — 2026-12-31

Status: **Verified green in C1 run `7788300b3a3b42c8b6330a09c1617b19` (`0` source/live schema diffs, `0` EF diffs, `5323/5323` unit, `237/237` postgres, `13/13` roundtrip, `78/78` coverage proof, `cleanup` exit `0`).** Prior incomplete run `c27ac02a504d4485835283362baaec70` is retained below for traceability.

## Scope and migration delta

Migration `20261231103857_TelegramReceiptOutboxLink` extends `20261007192548_InitialFullSchema`, `20261215090725_ActualResultInputs`, `20261229113734_SessionReminderSteps`, `20261230194522_TelegramReplyOutbox`, `20261231040645_AiQuotaReservation`, and `20261231085617_InventoryReceiptJournal` (all preserved untouched):

- Added nullable column `brew.telegram_reply_outbox.receipt_journal_id` (`uuid`, column order `12`, no default, no backfill).
- Added composite FK `fk_telegram_reply_outbox_user_id_receipt_journal_id (user_id, receipt_journal_id)` -> `brew.inventory_receipt_journal (user_id, id)` `ON DELETE RESTRICT`.
- Promoted `uq_inventory_receipt_journal_owner` in EF metadata from unique index to alternate key (no duplicate index). Note: `20261231085617_InventoryReceiptJournal.cs` already created `uq_inventory_receipt_journal_owner` as a PostgreSQL `UNIQUE CONSTRAINT` (`contype = 'u'`), so the migration `Up()` and `Down()` preserve that constraint untouched instead of issuing invalid `DropIndex`/`DropUniqueConstraint` DDL.
- Added partial unique index `ix_telegram_reply_outbox_receipt_journal` on `(receipt_journal_id) WHERE receipt_journal_id IS NOT NULL` (one outbox per receipt; multiple unlinked `NULL` rows allowed).
- Added FK support index `ix_telegram_reply_outbox_ref_user_id_receipt_journal_id` on `(user_id, receipt_journal_id)`.
- Guarded `Down()`: locks `brew.telegram_reply_outbox` in `ACCESS EXCLUSIVE MODE` and raises `check_violation` (`23514`) if any row has `receipt_journal_id IS NOT NULL` before dropping FK, indexes, and column.
- Updated `MigrationSourceSha256` across all 9 read fixture manifests and 5 `*FixtureProfileTests.cs` files to `a90b9fe6e4829febaf0fbae6ecefc1bad2f45dbc37606f7aacaac5e4799abef3`.

## Verification Run — C1 Final (`7788300b3a3b42c8b6330a09c1617b19`)

Command: `./scripts/verify-persistence.ps1 -EnvFile ./.env -Reason SchemaChanged -PostgresMaxParallelThreads 4` (`16` logical CPUs, `MaxCpuCount=0`, `unit`/`roundtrip` `MaxParallelThreads=0`, `postgres` `MaxParallelThreads=4`, elapsed `1271.171s`, wrapper exit `0`). Artifacts: `.artifacts/persistence-verification/7788300b3a3b42c8b6330a09c1617b19/`.

- `code-style` / `build`: exit `0`, `csharpier` checked `2099` files (`9891ms`), `0` warnings, `0` errors (`4.56s`).
- `unit`: exit `0`, `5323/5323` passed, `0` failed, `0` skipped (`1m 6s`).
- `postgres`: exit `0`, `237/237` passed, `0` failed, `0` skipped (`20m`).
  - `FullSchemaTests.Owned_postgresql18_database_migrates_and_matches_independent_source_ddl`: **Passed** (`1m 53.87s`).
  - `TelegramReplyOutboxSchemaTests.Upgrade_enforces_fks_uniqueness_checks_concurrency_and_guarded_then_clean_downgrade`: **Passed** (`1m 18.54s`, historical `FromSqlRaw` projection incl. tracked concurrency `SaveChangesAsync`).
  - `AiQuotaReservationSchemaTests.Upgrade_enforces_defaults_checks_fk_uniqueness_concurrency_and_guarded_then_clean_downgrade`: **Passed** (`1m 33.33s`, historical `FromSqlRaw` projection).
  - `TelegramReceiptOutboxSchemaTests.Upgrade_from_sixth_preserves_rows_enforces_owner_and_uniqueness_and_guards_downgrade`: **Passed** (`1m 50.40s`).
  - `InventoryReceiptJournalSchemaTests`: **Passed** (`1m 0.37s`).
  - `TelegramReceiptOutboxDatabaseTests` (`5/5`): **Passed** (`0.14s`, `0.07s`, `0.20s`, `0.10s`, `0.63s`).
  - `TelegramReceiptPreparationFenceTests` (`4/4` from `da594eb`): **Passed** (`0.09s`, `0.30s`, `0.11s`, `0.06s`).
- `roundtrip`: exit `0`, `13/13` passed, `0` failed, `0` skipped (`8m 42s`).
  - `CommunicationRoundTripTests.Conversation_and_delivery_graph_round_trips`: **Passed** (`4m 45.76s`).
  - `EquipmentWaterRoundTripTests.Equipment_and_water_graph_round_trips`: **Passed** (`1m 22.35s`).
  - `roundtrip-coverage.json`: `passed=true`, `expected=78`, `covered=78`, `missing=0`, `extra=0`, `missingPassingProofTables=[]`.
- Owned-resource cleanup (`cleanup-report.json`): exit `0`, `HasFailures=false`, `Findings=[]`.

PostgreSQL 18.6 catalog comparison (`schema-exports/schema-comparison.json`, SHA-256 `cc6a841744e2d6470b6e5cfd9a003dea7f3d783835454c0028ef3d7de28e58cd`; `ef-model-comparison.json`, SHA-256 `17fc52729a6a99da3f68d12285f9d687ea08f48331f81de0a79e85f1944389b5`):

- Migration: `20261231103857_TelegramReceiptOutboxLink`.
- Counts: `78` tables, `1152` columns, `245` physical FKs (`244` EF runtime relationships, `52` EF alternate keys), `141` additional UNIQUE constraints, `170` additional indexes (`389` total PostgreSQL indexes including PK/UQ; `257` EF runtime indexes), `697` CHECK constraints.
- Source/live structural SHA-256: `1989273003775f0164ed8a3ce563165c88572968fabe9833b91fc2ced451e865` (`Differences=[]`).
- EF expected/actual structural SHA-256: `4c4fb16c753c7349405e30cdddd0ef6d5c5f04972063af9241dd88511c84e7a6` (`EfDifferences=[]`).
- Generated `catalog.json` SHA-256: `79696c258f2082db73665c1f3348bd3ccbdbbafa5e59daf44291172ee89e6359`.
- Generated `table-register.md` SHA-256: `03c79fa111f92bfb26a19b558ce604e6f774e35fcbebaf06cd340ff04f777dfc`.

## Prior Verification Run (`c27ac02a504d4485835283362baaec70`, superseded by C1)

Command: `./scripts/verify-persistence.ps1 -EnvFile ./.env -Reason SchemaChanged -PostgresMaxParallelThreads 4` (`16` logical CPUs, `MaxCpuCount=0`, `unit`/`roundtrip` `MaxParallelThreads=0`, `postgres` `MaxParallelThreads=4`, elapsed `1342.966s`, wrapper exit `1`). Artifacts: `.artifacts/persistence-verification/c27ac02a504d4485835283362baaec70/`.

- `code-style` / `build`: exit `0`, `0` warnings, `0` errors (`13.67s`).
- `unit`: exit `0`, `5322/5322` passed, `0` failed, `0` skipped (`1m 8s`).
- `postgres`: exit `1`, `234/237` passed, `3` failed, `0` skipped (`20m 34s`).
  - `TelegramReceiptOutboxSchemaTests.Upgrade_from_sixth_preserves_rows_enforces_owner_and_uniqueness_and_guards_downgrade`: **Passed** (`2m 9.9s`).
  - `InventoryReceiptJournalSchemaTests`: **Passed** (`1m 5.9s`).
  - `TelegramReceiptOutboxDatabaseTests` (5 tests including concurrent stage vs immediate claim race): **Passed** (`1.06s`, `0.11s`, `1.70s`, `0.25s`, `0.63s`).
  - `TelegramReceiptPreparationFenceTests` (4 tests from `da594eb`): **Passed** (`1.40s`, `2.00s`, `1.41s`, `1.75s`).
  - Failed: `FullSchemaTests` line 126 expected `20261231085617_InventoryReceiptJournal` (updated in allowlist to `20261231103857_TelegramReceiptOutboxLink`, `1152` cols, `245` FKs, `389` indexes after run).
  - Failed (out of allowlist): `TelegramReplyOutboxSchemaTests` line 81 and `AiQuotaReservationSchemaTests` line 53 threw `42703: column t.receipt_journal_id does not exist` when querying `Set<TelegramReplyOutboxRow>()` against migration 4/5 databases.
- `roundtrip`: exit `1`, `12/13` passed, `1` failed, `0` skipped (`8m 16s`).
  - `CommunicationRoundTripTests.Conversation_and_delivery_graph_round_trips`: **Passed** (`5m 30.4s`).
  - Failed: `EquipmentWaterRoundTripTests.Equipment_and_water_graph_round_trips` (`OwnedDatabaseMaintenanceGateTimeoutException`, `5m 1s`).
  - `roundtrip-coverage.json`: `passed=False`, `expected=78`, `covered=78`, `missing=0`, `extra=0`, `missingProof=5` (from the timed-out test).
- Owned-resource cleanup (`cleanup-report.json`): exit `0`, `HasFailures=false`, `Findings=[]`.

PostgreSQL 18.6 catalog comparison (`schema-exports/schema-comparison.json`, SHA-256 `cc6a841744e2d6470b6e5cfd9a003dea7f3d783835454c0028ef3d7de28e58cd`):

- Migration: `20261231103857_TelegramReceiptOutboxLink`.
- Counts: `78` tables, `1152` columns, `245` physical FKs (`244` EF runtime relationships, `52` EF alternate keys), `141` additional UNIQUE constraints, `170` additional indexes (`389` total PostgreSQL indexes including PK/UQ; `257` EF runtime indexes), `697` CHECK constraints.
- Source/live structural SHA-256: `1989273003775f0164ed8a3ce563165c88572968fabe9833b91fc2ced451e865` (`diffs=0`).
- EF expected/actual structural SHA-256: `4c4fb16c753c7349405e30cdddd0ef6d5c5f04972063af9241dd88511c84e7a6` (`efDiffs=0`).
- Generated `catalog.json` SHA-256: `79696c258f2082db73665c1f3348bd3ccbdbbafa5e59daf44291172ee89e6359`.
- Generated `table-register.md` SHA-256: `03c79fa111f92bfb26a19b558ce604e6f774e35fcbebaf06cd340ff04f777dfc`.

## Boundaries and pending checks

- Internal `TryStageReceiptAsync` is not registered or wired into Application/host/DI/Telegram workers.
- Full green rerun of `verify-persistence.ps1` completed in C1 run `7788300b3a3b42c8b6330a09c1617b19`.
- Persistent GET DB (`BrewBotApp.Get.IntegrationTests`) was not executed or modified; no GET read path changed.
