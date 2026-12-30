# P3-REPLY-SCHEMA — Antigravity worker report

- Task: `P3-REPLY-SCHEMA` (branch `feat/telegram-ai`, base `a88c357`, no commits, no external calls).
- Outcome: `incomplete` (`tests_final=false` because the full `verify-persistence.ps1` wrapper exited `1` on 3 out-of-scope `TelegramSlashScopeDatabaseTests` failures, 1 transient `OwnedDatabaseRegistry` race, and a `scripts/verify-persistence.ps1:123` variable-shadowing error; **all in-scope schema, catalog, offline, round-trip, and targeted outbox PostgreSQL checks passed**).

## Deliverables

- Persistence: `TelegramReplyOutboxRow`, `TelegramReplyOutboxConfiguration`, navigations on `AppUserRow` (`TelegramReplyOutboxItems`) and `ConversationMessageRow` (`TelegramReplyOutboxItems`, matching `EfSourceSchemaContract` fixed policy for composite FK with subset unique constraint), `navigation-manifest.json` (`241` physical FKs / `240` runtime relationships), `BrewBotDbContextModelSnapshot.cs`, and migration `20261230194522_TelegramReplyOutbox` (`table.UniqueConstraint` for `uq_telegram_reply_outbox_owner` and `uq_telegram_reply_outbox_message`, `ix_telegram_reply_outbox_work`, 8 CHECK constraints with explicit `IS NOT NULL`, guarded `ACCESS EXCLUSIVE` `Down()` rejecting nonempty rows with `23514` before `DROP TABLE`). Historical migrations untouched.
- Schema docs/catalog: updated `docs/architecture/schema/catalog.py`, replaced hardcoded `74` with `len(TABLES)` in `render.py`, regenerated all 21 catalog/module/SVG outputs (`render.py --check` exit `0`), updated `database-map.md` and `schema/README.md`, and recorded `docs/architecture/schema/verification-telegram-reply-outbox-2026-12-30.md`.
- Tests & manifests: `TelegramReplyOutboxMappingTests`, `TelegramReplyOutboxDowngradeTests`, `TelegramReplyOutboxSchemaTests`, `ModelContractTests`, `FullSchemaTests`, `CoverageTests` (`75` / `Communication = 8`), `persistence-coverage.json`, `CommunicationGraph`, `CommunicationRoundTripTests`, `ReadProvisioningMigrationTarget` (+ 4-migration chain tests, gap/reorder/unknown-suffix rejection, absence of outbox DDL in pinned 2-migration SQL), `ReadFixtureSourceDriftTests`, `*GetSeedTests`, 5 `*FixtureProfileTests`, and all 9 fixture manifests recomputed via `BrewBotApp.TestSupport.dll generate-manifest` (`migrationSourceSha256 = 4f19fd237e75a24726a467cabcefc391d0bffefad0ec82fe38ffe3e334740922` only; target/schema/fixture hashes untouched).

## Verification Evidence (logical CPUs: 16)

- RED baseline (`.artifacts/p3schema/red/summary.json`, `trx-focused/focused.trx`): `build` exit `0` (0w/0e, `15.83s`); `focused` exit `1` (`0/1` passed, failed specifically on missing `brew.telegram_reply_outbox`, `9.21s`).
- `python -B docs/architecture/schema/render.py --check`: exit `0` (`75` tables, `1118` cols, `241` FKs, `166` extra indexes, `0.043s`).
- `dotnet ef migrations has-pending-model-changes`: exit `0` (`No changes have been made to the model since the last migration.`).
- Offline final `final3` (`.artifacts/p3schema/final3/summary.json`, `MaxCpuCount=0`, `MaxParallelThreads=0`): `diff-check` exit `0`, `build` exit `0` (0w/0e, `4.61s`), `focused` exit `0` (`20/20`, `12.27s`), `app` exit `0` (`1965/1965`, `4.7s`), `infra` exit `0` (`4547/4547`, `64.73s`), `ALL_PASSED=True`.
- Live PostgreSQL `verify-persistence.ps1 -EnvFile ./.env -Reason SchemaChanged -PostgresMaxParallelThreads 4` (`.artifacts/persistence-verification/bc541f85210c40108efa78c306017942/`): `code-style` exit `0`, `build` exit `0` (0w/0e, `11.67s`), `unit` exit `0` (`4547/4547`, `57s`), `roundtrip` exit `0` (`13/13`, `7m 2s`, `75/75` coverage), `FullSchemaTests` Passed (`0` source/EF/live diffs, PG `18.6`, Npgsql `10.0.3.0`), `cleanup-report.json` `HasFailures=false`. `postgres`: `189/194` passed (5 failed: `TelegramReplyOutboxSchemaTests`, 1 transient `InventoryPackageReservationDatabaseTests`, 3 out-of-scope `TelegramSlashScopeDatabaseTests`).
- Targeted `TelegramReplyOutboxSchemaTests` after fixing test-only `unknown_status` (`attempts: 1`) and `spaces_only_text` (`"   "`) cases (`.artifacts/p3schema/outbox-schema-pg-8039590cfa0e49bdbcaf6af2a353addc/outbox-schema.trx`): exit `0` (`1/1`, `10s`), `cleanup.log` exit `0`.
- Structural SHA-256: source/live `64929b82c92744b917e1dc40943cd0b2f9a80bb9b412cfe1a07eade7716047fc`; EF expected/actual `f17ce83d2908eba4fef76a36b4f0d2a5cfced4088b41ef2f05df31168e4a0e1d`; `schema-comparison.json` `da98c6298f3d86277f66537e14393b2318da4a392c76aafbffe83c56f6dbaf53`.

## Limitations & Out-of-Scope Observations

- `btrim(plain_text) <> ''` follows `catalog.py` convention (rejects empty and ASCII-space-only strings at DB; `\t`/`\n`/Unicode whitespace and UTF-16 length checks stay in stores/formatters).
- 3 `TelegramSlashScopeDatabaseTests` (`TryProcessAsync` returning `null`) failed identically in runs `08775092...` and `bc541f85...` (untouched files outside task scope).
- `OwnedDatabaseRegistry.Save` hit a transient Windows `UnauthorizedAccessException` under parallel PG execution (`BrewSessionSlice7ADatabaseTests` in `08775092...`, `InventoryPackageReservationDatabaseTests` in `bc541f85...`; each passed in the other run).
- `scripts/verify-persistence.ps1:123` shadows `[ValidateSet]$Reason` with `foreach ($reason in $child.FailureReasons)` (out of scope; not edited).
- Unselected checks: `BrewBotApp.Get.IntegrationTests` (no GET read path changed; no provision/refresh performed).
- All owned test databases cleaned up (`HasFailures=false`). Prior `.artifacts/p3schema/{red,final,final2,final3,outbox-schema-pg-*}` and `.artifacts/persistence-verification/{08775092...,bc541f85...}` retained for review.

## Stop Confirmation

- All task file writes, builds, and commands have stopped before publishing `RESULT`.
