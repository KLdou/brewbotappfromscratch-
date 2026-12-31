# P3-RECEIPT-ACK-C1 — Antigravity report (2026-12-31)

Outcome: **completed** (`tests_final=true`). Both Codex C1 findings are resolved with behavioral RED verified first, offline gates green (`ALL_PASSED=True`), schema docs and EF model checks green, and full live PostgreSQL verification (`7788300b3a3b42c8b6330a09c1617b19`) passed 100% with clean owned-resource teardown. Prior report [2026-12-31-phase3-receipt-ack-antigravity.md](2026-12-31-phase3-receipt-ack-antigravity.md) and run `c27ac02a504d4485835283362baaec70` are retained for traceability.

## Changes in C1 (feat/telegram-ai, no commits)

- **Shared succeeded/pending predicate & max-version rejection before staging:** In `server/src/BrewBotApp.Infrastructure/Repositories/TelegramReplySourceValidation.cs`, extracted shared `IsMatchingSucceededPendingLinkedReceipt` requiring `ConcurrencyVersion >= 1L && ConcurrencyVersion < long.MaxValue` along with matching source, `Succeeded`/`Pending`, null lease/error/failure, valid timestamps, and valid `ReceiptResultJson`. Delegated both `IsMatchingLinkedReceiptForStage` and `IsMatchingLinkedReceiptForAck` to it (leaving `IsMatchingFailedReceiptForUnlinkedReply` untouched).
- **Focused unit test:** Added `Stage_validation_rejects_max_concurrency_version_before_send` in `server/tests/BrewBotApp.Infrastructure.Tests/Telegram/TelegramReceiptOutboxTests.cs`.
- **Historical migration 4/5 schema compatibility:** Added composable `QueryHistoricalOutbox(BrewBotDbContext)` using `FromSqlRaw` over the 12 historical `brew.telegram_reply_outbox` columns plus `NULL::uuid AS receipt_journal_id` in:
  - `server/tests/BrewBotApp.Postgres.IntegrationTests/Schema/TelegramReplyOutboxSchemaTests.cs` (replaced all 4 `Set<TelegramReplyOutboxRow>()` queries: `AsNoTracking().SingleAsync`, both tracked concurrency `SingleAsync` calls feeding EF `SaveChangesAsync`, and `CountAsync`).
  - `server/tests/BrewBotApp.Postgres.IntegrationTests/Schema/AiQuotaReservationSchemaTests.cs` (replaced both `AsNoTracking().SingleAsync` queries).
  - Historical migration targets, assertions, historical migrations, DB admin, timeouts, harness, shared config, and corrected `FullSchemaTests.cs` were preserved unchanged.
- **Verification docs:** Updated `docs/architecture/schema/verification-receipt-ack-2026-12-31.md` with C1 run `7788300b3a3b42c8b6330a09c1617b19` while retaining superseded run `c27ac02a504d4485835283362baaec70`.

## Verification commands and results (16 logical CPUs, MaxCpuCount=0)

- **Competing verifiers check:** Confirmed no competing `verify-persistence`, `run-task-gates`, or `dotnet test` processes before starting.
- **Behavioral RED** (historical PG failures from `c27ac02a504d4485835283362baaec70` `42703: column t.receipt_journal_id does not exist` plus offline `run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3ackc1/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~TelegramReceiptOutbox' -SkipFull`): build exit `0` (`25.63s`, `0` warnings/`0` errors), focused exit `1`, `6/7` passed (`Stage_validation_rejects_max_concurrency_version_before_send` failed `Expected: False, Actual: True`, `9.62s`). TRX: `.artifacts/p3ackc1/red/trx-focused/focused.trx`.
- **Format & schema docs:** `dotnet tool run csharpier format` on the 4 edited C# files exit `0` (`1069ms`); `python -B docs/architecture/schema/render.py --check` exit `0` (`0.042s`, `78` tables, `1152` cols, `245` FKs, `170` indexes).
- **Final offline** (`run-task-gates.ps1 -Phase final -OutDir .artifacts/p3ackc1/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~Telegram|FullyQualifiedName~InventoryReceipt|FullyQualifiedName~ModelContractTests|FullyQualifiedName~ReadProvisioningMigrationTargetTests'`): exit `0`, `ALL_PASSED=True`, build `0` warnings/`0` errors (`22.43s`), `focused` `1247/1247` (`17.98s`), `app` `2188/2188` (`4.93s`), `infra` `5323/5323` (`66.09s`), concurrent wall `66.08s`. TRX: `.artifacts/p3ackc1/final/trx-{focused,app,infra}/`.
- **EF model check** (`dotnet tool run dotnet-ef migrations has-pending-model-changes --project server/src/BrewBotApp.Infrastructure/BrewBotApp.Infrastructure.csproj --startup-project server/src/BrewBotApp.Infrastructure/BrewBotApp.Infrastructure.csproj --configuration Release --no-build` with offline placeholder `BREWBOT_DESIGN_CONNECTION`): exit `0`, `No changes have been made to the model since the last migration.`
- **Live PG** (`verify-persistence.ps1 -EnvFile ./.env -Reason SchemaChanged -PostgresMaxParallelThreads 4`, run `7788300b3a3b42c8b6330a09c1617b19`, elapsed `1271.171s`, exit `0`):
  - `code-style` / `build`: exit `0`, `2099` files checked (`9891ms`), `0` warnings/`0` errors (`4.56s`).
  - `unit`: exit `0`, `5323/5323` passed (`1m 6s`).
  - `postgres`: exit `0`, `237/237` passed (`20m`), incl. `FullSchemaTests` (`1m 53.87s`), `TelegramReplyOutboxSchemaTests` (`1m 18.54s`), `AiQuotaReservationSchemaTests` (`1m 33.33s`), `TelegramReceiptOutboxSchemaTests` (`1m 50.40s`), `InventoryReceiptJournalSchemaTests` (`1m 0.37s`), `TelegramReceiptOutboxDatabaseTests` (`5/5`), and `TelegramReceiptPreparationFenceTests` (`4/4`).
  - `roundtrip`: exit `0`, `13/13` passed (`8m 42s`), incl. `CommunicationRoundTripTests` (`4m 45.76s`) and `EquipmentWaterRoundTripTests` (`1m 22.35s`); `roundtrip-coverage.json` `passed=true`, `78/78`, `missingPassingProofTables=[]`.
  - `schema-comparison.json`: `Differences=[]`, `EfDifferences=[]` (SHA-256 `cc6a841744e2d6470b6e5cfd9a003dea7f3d783835454c0028ef3d7de28e58cd`); `ef-model-comparison.json` SHA-256 `17fc52729a6a99da3f68d12285f9d687ea08f48331f81de0a79e85f1944389b5`.
  - `cleanup-report.json`: exit `0`, `HasFailures=false`, `Findings=[]` (all 6 recent prior runs in `.artifacts/persistence-verification/` also have `HasFailures=False`, `Findings=0`).
  - Artifacts: `.artifacts/persistence-verification/7788300b3a3b42c8b6330a09c1617b19/`.

## Limitations & handoff

- Persistent GET DB (`BrewBotApp.Get.IntegrationTests`) was not executed or modified; no GET read path changed.
- No commits, pushes, external calls, or old app data access.
- `tests_final=true`: all assigned checks passed on unchanged final inputs.
- All task writes, builds, and commands have stopped.
