# Telegram reply outbox schema verification — 2026-12-30

Status: **Passed in C2 (`a4abe704e3144dd5b07ebf35019ada0a`, exit `0`, `986.317s`). `code-style` exit `0`, `build` exit `0` (`0`w/`0`e), `unit` `4556/4556`, `postgres` `194/194` (PG `18.6`, Npgsql `10.0.3.0`, `0` source/live diffs, `0` EF diffs), `roundtrip` `13/13` with dynamic `catalog.json` exact-set coverage `75/75` (`missingFromCoverage=0`, `extraInCoverage=0`, `missingProof=0`, `passed=true`, exit `0`), `cleanup` exit `0` (`HasFailures=false`, `0` remaining owned files). Prior C0/C1 evidence preserved below.**

## Scope and migration delta

Migration `20261230194522_TelegramReplyOutbox` extends `20261007192548_InitialFullSchema`, `20261215090725_ActualResultInputs`, and `20261229113734_SessionReminderSteps` (all preserved untouched):

- New owned mutable table `brew.telegram_reply_outbox` (12 columns, orders 0–11): `id` (PK `pk_telegram_reply_outbox`), `user_id` (`uuid NOT NULL`), `message_id` (`uuid NOT NULL`), `plain_text` (`text NOT NULL`), `status` (`varchar(40) NOT NULL`), `attempts` (`integer NOT NULL DEFAULT 0`), `lease_token` (`uuid NULL`), `lease_until` (`timestamptz NULL`), `sent_telegram_message_id` (`bigint NULL`), `created_at` (`timestamptz NOT NULL DEFAULT CURRENT_TIMESTAMP`), `updated_at` (`timestamptz NOT NULL DEFAULT CURRENT_TIMESTAMP`), `concurrency_version` (`bigint NOT NULL DEFAULT 1`, EF concurrency token).
- Unique constraints (`pg_constraint`, `contype = 'u'`): `uq_telegram_reply_outbox_owner (user_id, id)` and `uq_telegram_reply_outbox_message (message_id)`.
- Foreign keys (`ON DELETE RESTRICT`, `ON UPDATE NO ACTION`, `MATCH SIMPLE`, `NOT DEFERRABLE`): `fk_telegram_reply_outbox_user_id` -> `brew.app_user(id)` and `fk_telegram_reply_outbox_user_id_message_id` -> `brew.conversation_message(user_id, id)`. Both FK prefixes are covered by `uq_telegram_reply_outbox_owner` / `uq_telegram_reply_outbox_message` with no duplicate `ref_*` indexes.
- Scheduling index: `ix_telegram_reply_outbox_work (status, lease_until, created_at, id)`.
- CHECK constraints (8): `ck_telegram_reply_outbox_value_plain_text` (`btrim(plain_text) <> '' AND char_length(plain_text) <= 4096`), `ck_telegram_reply_outbox_value_status` (`status IN ('Pending', 'Claimed', 'Sent', 'Suppressed')`), `ck_telegram_reply_outbox_value_attempts` (`attempts >= 0`), `ck_telegram_reply_outbox_value_concurrency_version` (`concurrency_version >= 1`), `ck_telegram_reply_outbox_timestamps` (`updated_at >= created_at`), `ck_telegram_reply_outbox_attempts_by_status` (`status = 'Pending' OR attempts >= 1`), `ck_telegram_reply_outbox_lease_state` (explicit `IS NOT NULL` and nonzero UUID / `lease_until > updated_at` for `Claimed`; both `NULL` otherwise), `ck_telegram_reply_outbox_sent_message_id` (explicit `IS NOT NULL` and `> 0` for `Sent`; `NULL` otherwise).
  - Note: matching repository `catalog.py` convention, `btrim(plain_text) <> ''` rejects empty and ASCII-space-only strings at DB level; `\t`/`\n`/Unicode whitespace and strict UTF-16 length checks belong to stores/formatters.
- Guarded `Down()`: locks `brew.telegram_reply_outbox` in `ACCESS EXCLUSIVE MODE` and raises `check_violation` (`23514`) before `DROP TABLE` if any row exists; cleanly drops the table when empty while preserving history and `conversation_message` rows.
- Combined `MigrationSourceSha256` across all 9 fixture manifests: `4f19fd237e75a24726a467cabcefc391d0bffefad0ec82fe38ffe3e334740922` (all schema/fixture/table hashes unchanged).

## Verification Runs

### Full schema/persistence run (`bc541f85210c40108efa78c306017942`, exit `1`)

Command: `./scripts/verify-persistence.ps1 -EnvFile ./.env -Reason SchemaChanged -PostgresMaxParallelThreads 4` (logical CPUs: `16`, `MaxCpuCount=0`, `unit`/`roundtrip` `MaxParallelThreads=0`, `postgres` `MaxParallelThreads=4`). Artifacts: `.artifacts/persistence-verification/bc541f85210c40108efa78c306017942/`.

| Check | Result | Duration |
| --- | --- | ---: |
| `code-style` / `build` | exit `0`, `0` warnings, `0` errors | `11.67s` |
| `BrewBotApp.Infrastructure.Tests` (`unit`) | exit `0`, `4547` passed, `0` failed, `0` skipped | `57s` |
| `BrewBotApp.RoundTrip.IntegrationTests` (`roundtrip`) | exit `0`, `13` passed, `0` failed, `0` skipped (`75/75` coverage) | `7m 2s` |
| `BrewBotApp.Postgres.IntegrationTests` (`postgres`) | `189` passed, `5` failed, `0` skipped (exit masked by script line `123`) | `?` |
| `FullSchemaTests` | **Passed** (`0` differences) | — |
| Owned-resource cleanup (`cleanup-report.json`) | `HasFailures = false`, `Findings = []` | — |

PostgreSQL 18.6 catalog comparison (`schema-comparison.json`, SHA-256 `da98c6298f3d86277f66537e14393b2318da4a392c76aafbffe83c56f6dbaf53`):

- Provider: Npgsql `10.0.3.0`; Migration: `20261230194522_TelegramReplyOutbox`.
- Counts: `75` tables, `1118` columns, `241` physical FKs (`240` EF runtime relationships, `50` EF alternate keys), `135` additional UNIQUE constraints, `166` additional indexes (`376` total PostgreSQL indexes including PK/UQ; `249` EF runtime indexes), `668` CHECK constraints.
- Source/live structural SHA-256: `64929b82c92744b917e1dc40943cd0b2f9a80bb9b412cfe1a07eade7716047fc`.
- EF expected/actual structural SHA-256: `f17ce83d2908eba4fef76a36b4f0d2a5cfced4088b41ef2f05df31168e4a0e1d`.
- Generated `catalog.json` SHA-256: `cf0d387367b82a96d7aa9e54e33a35a7e9b9b9a683fe5b4d45596c6e9cbfff9c`.
- Generated `table-register.md` SHA-256: `195b6f8c446288af00afbf370eff3e48ecae04251e56c118988ecd6d1e31d61c`.

### Targeted `TelegramReplyOutboxSchemaTests` re-run (`8039590cfa0e49bdbcaf6af2a353addc`, exit `0`)

After fixing the test-only `unknown_status` (`attempts: 0 -> 1`) and `spaces_only_text` (`"   \t\n "` -> `"   "`) inputs in `TelegramReplyOutboxSchemaTests.cs`:

- `TelegramReplyOutboxSchemaTests`: exit `0`, `1` passed, `0` failed, `0` skipped, `10s`; owned cleanup exit `0`.
- Artifacts: `.artifacts/p3schema/outbox-schema-pg-8039590cfa0e49bdbcaf6af2a353addc/`.

### Unrelated failures left out of scope (pre-C1)

- `TelegramSlashScopeDatabaseTests` (3 tests: `Receive_then_process_status_clarifies_stores_one_row_denies_live_retry_and_expired_reclaim_reuses_same_history`, `Concurrent_process_same_message_different_update_ids_returns_one_result_dispatches_once_and_stores_one_row`, `Receive_synthetic_update_quarantines_without_metadata_ignores_changed_replay_then_processor_executes_status`) failed identically in runs `08775092281b4900b06f2599669bc2e0` and `bc541f85210c40108efa78c306017942` (`TryProcessAsync` returned `null`).
- `InventoryPackageReservationDatabaseTests` hit a transient Windows `UnauthorizedAccessException` in `OwnedDatabaseRegistry.Save` under parallel execution (passed in run `08775092281b4900b06f2599669bc2e0`; `BrewSessionSlice7ADatabaseTests` hit the same transient error there and passed in `bc541f85210c40108efa78c306017942`).
- `scripts/verify-persistence.ps1:123` uses `foreach ($reason in $child.FailureReasons)`, shadowing the script's `[ValidateSet]` parameter `$Reason`.

### C1 recovery run (`5c224c7a280743049ac87e0f926612e8`, exit `1`)

After fixing `BuildSlashProvider` (`TimeProvider` passed to `BrewBotDbContext`), `OwnedDatabaseRegistry` (`FileShare.Read | FileShare.Delete` + `File.Replace`), and `scripts/verify-persistence.ps1:123` (`$failureReason`):

- Command: `./scripts/verify-persistence.ps1 -EnvFile ./.env -Reason SchemaChanged -PostgresMaxParallelThreads 4` (`16` logical CPUs, worker `Environment.ProcessorCount: 16`, `978.804s`). Artifacts: `.artifacts/persistence-verification/5c224c7a280743049ac87e0f926612e8/`.
- `code-style`: exit `0` (`1981` files, `9.75s`); `build`: exit `0` (`0` warnings, `0` errors, `4.07s`).
- `unit`: exit `0`, `4551/4551` passed, `0` skipped (`1m 3s`).
- `roundtrip`: exit `0`, `13/13` passed, `0` skipped (`6m 36s`). `roundtrip-coverage.json` reported `expectedTableCount: 75`, `missingPassingProofTables: []`, `passed: false` (exit `1`) solely because `scripts/verify-persistence.ps1:148` still asserts `@($coverage.tables).Count -eq 74`.
- `postgres`: `190/191` passed, `1` failed, `0` skipped, exit `missing` (`Wait-Job -Timeout 900` stopped before 3 remaining `OwnedDatabaseTests`: `Cleanup_cli_reports_independent_database_and_role_identity_failures`, `Cleanup_reports_corrupt_entry_and_still_cleans_valid_stale_sibling_and_skips_active_sibling`, `Recovery_cleans_a_verified_lease_after_its_worker_process_is_killed`). All `TelegramSlashScopeDatabaseTests` (`6/6`), `TelegramReplyOutboxSchemaTests` (`1/1`), `FullSchemaTests` (`1/1`), `InventoryPackageReservationDatabaseTests`, and `BrewSessionSlice7ADatabaseTests` **passed**; zero `UnauthorizedAccessException` in `Save`.
- Single `postgres` failure: `OwnedDatabaseTests.Recovery_cleans_a_killed_worker_at_each_durable_allocation_milestone(stage: "RoleCommitted")` threw `InvalidOperationException` at `OwnedDatabaseRegistry.LoadAll():199` (`The owned PostgreSQL registry contains unreadable evidence.`) under concurrent registry churn.
- `schema-comparison.json`: PG `18.6`, Npgsql `10.0.3.0`, migration `20261230194522_TelegramReplyOutbox`, `75` tables / `1118` cols / `241` FKs / `135` UQs / `376` indexes / `668` CHECKs, `0` source/live diffs (`64929b82...`), `0` EF diffs (`f17ce83d...`).
- Owned-resource cleanup: exit `0`, `HasFailures = false` (all 4 leases dropped/absent).
- No GET suite was executed (`BrewBotApp.Get.IntegrationTests` not run; no GET read path changed; no provision/refresh performed). No application DB, old DB, or persistent GET DB was accessed.

### C2 final verification run (`a4abe704e3144dd5b07ebf35019ada0a`, exit `0`)

After updating `scripts/verify-persistence.ps1` (ordinal exact-set coverage comparison against `docs/architecture/schema/catalog.json`, PS 5.1 array serialization fix via `List[string]` + `@($list.ToArray())`, parallel job timeout `900s -> 1800s`), `scripts/tests/test-verify-persistence-failure.ps1` (AST-extracted coverage cases), and `OwnedDatabaseRegistry.cs` (skip `FileNotFoundException` only when confirmed absent by a fresh successful `Directory.GetFiles` enumeration; fail closed for all other errors):

- Command: `./scripts/verify-persistence.ps1 -EnvFile ./.env -Reason SchemaChanged -PostgresMaxParallelThreads 4` (`16` logical CPUs, worker `Environment.ProcessorCount: 16`, `MaxCpuCount=0`, `unit`/`roundtrip` `MaxParallelThreads=0`, `postgres` `MaxParallelThreads=4`, parallel job timeout `1800s`, elapsed `986.317s`, exit `0`). Artifacts: `.artifacts/persistence-verification/a4abe704e3144dd5b07ebf35019ada0a/`.
- `code-style`: exit `0` (`1981` files, `9.70s`); `build`: exit `0` (`0` warnings, `0` errors, `4.36s`).
- `unit`: exit `0`, `4556/4556` passed, `0` failed, `0` skipped (`1m 6s`).
- `postgres`: exit `0`, `194/194` passed, `0` failed, `0` skipped (`15m 18s`).
- `roundtrip`: exit `0`, `13/13` passed, `0` failed, `0` skipped (`8m 18s`).
- `roundtrip-coverage.json`: exit `0`, `expectedTableCount: 75`, `coverageTableCount: 75`, `catalogBlankCount: 0`, `catalogDuplicateNames: []`, `coverageBlankCount: 0`, `coverageDuplicateNames: []`, `missingFromCoverageTables: []`, `extraInCoverageTables: []`, `missingPassingProofTables: []`, `passedRoundTripTestNames` serialized as a `13`-element JSON array, `passed: true`.
- `schema-comparison.json` (SHA-256 `da98c6298f3d86277f66537e14393b2318da4a392c76aafbffe83c56f6dbaf53`): PG `18.6`, Npgsql `10.0.3.0`, migration `20261230194522_TelegramReplyOutbox`, `75` tables / `1118` cols / `241` FKs / `135` UQs / `376` indexes / `668` CHECKs, `0` source/live diffs (`64929b82c92744b917e1dc40943cd0b2f9a80bb9b412cfe1a07eade7716047fc`), `0` EF diffs (`f17ce83d2908eba4fef76a36b4f0d2a5cfced4088b41ef2f05df31168e4a0e1d`).
- Owned-resource cleanup: exit `0`, `HasFailures = false`, `Findings = []`, `0` remaining files in `.artifacts/owned-test-databases`.
- Intermediate run `cd8563d0cb3e423d9543b16f2d9d6af2` (preserved) also exited `0` (`1040.078s`, `unit` `4556/4556`, `postgres` `194/194`, `roundtrip` `13/13`, `cleanup` exit `0`), and surfaced the PS 5.1 `New-Object string[]` JSON wrapper on `passedRoundTripTestNames` fixed before `a4abe704e3144dd5b07ebf35019ada0a`.
- Offline final gate `.artifacts/p3schemac2/final/summary.json`: `ALL_PASSED=True`, `build` `0`w/`0`e (`33.66s`), `focused` `756/756` (`12.48s`), `app` `1965/1965` (`6.41s`), `infra` `4556/4556` (`76.93s`).
- Script regression (`powershell.exe -NoProfile -NonInteractive -File ./scripts/tests/test-verify-persistence-failure.ps1`): exit `0` (child failure loop + 9 coverage validation cases including JSON array shape check).
- No GET suite was executed (`BrewBotApp.Get.IntegrationTests` not run; no GET read path changed; no provision/refresh performed). No application DB, old DB, or persistent GET DB was accessed.
