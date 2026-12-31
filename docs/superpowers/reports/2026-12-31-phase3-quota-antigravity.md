# P3-QUOTA report (Antigravity)

- Branch: `feat/telegram-ai` (base `f433acc`); no commits, pushes, secrets, external calls, old data, or GET DB edits.
- Migration: `20261231040645_AiQuotaReservation` (`brew.ai_quota_reservation`, 10 cols, 8 CHECKs, `uq_ai_quota_reservation_owner`, `ix_ai_quota_reservation_usage_day`, FK `RESTRICT` to `brew.app_user`, guarded `Down()`).
- Store (internal, unregistered): `Repositories/{AiQuotaResource,AiQuotaReservationStatus,AiQuotaReservationResult,AiQuotaSettlementStatus,AiQuotaSettlementResult,IAiQuotaReservationStore,AiQuotaReservationStore}.cs` (scoped `IUnitOfWork` + `BrewBotDbContext` + `TimeProvider`, `READ COMMITTED`, parameterized `SELECT ... FOR UPDATE` on `brew.app_user` without mutating tracked owner, UTC day after lock, exact `numeric` aggregate, `Tokens` min / `AudioSeconds` exact-or-deny, `ON CONFLICT (id) DO NOTHING`, owner-bound idempotent settlement on original day with no backwards timestamps).
- Schema docs/SVGs/manifests: updated `catalog.py`, `database-map.md`, `schema/README.md`, `verification-ai-quota-2026-12-31.md`, generated 21 files via `render.py`, updated `navigation-manifest.json`, `CommunicationGraph.cs`, `ReadProvisioningMigrationTarget.cs`, 9 read manifests (`MigrationSourceSha256`: `4795dd7acb0d9ccf9ea9e188521c19b0e4896ced0b76df7050983c7fb4df0d54`), 5 profile tests, 3 seed tests, drift test, `ModelContractTests`, `FullSchemaTests`, `CoverageTests`, `persistence-coverage.json`, `CommunicationRoundTripTests`.
- `tests_final`: `false` (full `verify-persistence.ps1` was not re-run after fixing the 2 newly-added tests/store clamp; schema/migration/model/manifests are unchanged since `a735fbea33e4479a958df90a0d70fc9c`, and both offline `final-3` and targeted PG `5/5` passed on final binaries).

## Verification results

Logical CPUs: `16`; `MaxCpuCount=0`, `unit`/`app`/`roundtrip` `MaxParallelThreads=0`, `postgres` `MaxParallelThreads=4`.

- RED `.artifacts/p3quota/red` (`run-task-gates.ps1 -Phase baseline -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~AiQuota'`): build exit `0` (`0`w/`0`e, `47.58s`); focused `0/3` passed, `3` failed (`9.63s`, exit `1`) — missing `brew.ai_quota_reservation` mapping and migration.
- `python -B docs/architecture/schema/render.py`: exit `0` (`76` tables, `1128` cols, `242` FKs, `167` extra indexes, `21` files, `0.055s`). `--check`: exit `0` (`0.195s`).
- `dotnet ef migrations has-pending-model-changes`: exit `0` (no pending changes).
- `final-2` `.artifacts/p3quota/final-2` (superseded by `final-3`): `ALL_PASSED=True`, exit `0` (`build` `24.46s`, `focused` `33/33` `12.92s`, `app` `1998/1998` `5.36s`, `infra` `4785/4785` `68.92s`).
- Full PG `.artifacts/persistence-verification/a735fbea33e4479a958df90a0d70fc9c` (`./scripts/verify-persistence.ps1 -EnvFile ./.env -Reason SchemaChanged -PostgresMaxParallelThreads 4`, `1131.089s`, exit `1`):
  - `code-style` / `build`: exit `0`, `0`w/`0`e (`4.37s`); `unit`: exit `0`, `4785/4785` (`1m`); `roundtrip`: exit `0`, `13/13` (`9m 8s`, `roundtrip-coverage.json` `passed=true`, `76/76`).
  - `schema-exports/schema-comparison.json`: PG `18.6`, Npgsql `10.0.3.0`, `76` tables / `1128` cols / `242` FKs / `136` UQs / `379` indexes / `676` CHECKs, `0` source/live diffs (`304f1278...`), `0` EF diffs (`b5cb6b9d...`).
  - `postgres`: exit `1`, `217/219` passed, `2` failed (`17m 46s`). First failures: `AiQuotaReservationSchemaTests` expected `23503`, got `23001` (`RestrictViolation` for `ON DELETE RESTRICT`); `AiQuotaReservationStoreTests` hit `23514` (`ck_ai_quota_reservation_timestamps`) because `BrewBotDbContext.AdvanceConcurrencyVersions()` overwrote an unchanged clamped `UpdatedAt`. Log: `.artifacts/persistence-verification/a735fbea33e4479a958df90a0d70fc9c/postgres.log`.
  - `cleanup-report.json`: exit `0`, `HasFailures=False`, `Findings=[]`.
- Post-fix offline `.artifacts/p3quota/final-3`: `ALL_PASSED=True`, exit `0`; `diff-check` exit `0`, `diff-check-staged` exit `0`, `build` exit `0` (`0`w/`0`e, `38.75s`), `focused` exit `0` `33/33` (`13.1s`), `app` exit `0` `1998/1998` (`4.72s`), `infra` exit `0` `4785/4785` (`69.13s`).
- Post-fix targeted PG `.artifacts/p3quota/pg-targeted-40bc68d57d4945c681ee020ae7de06a6` (`--filter 'FullyQualifiedName~AiQuotaReservation'`, `MaxParallelThreads=4`): exit `0`, `5/5` passed, `0` failed, `0` skipped (`41.379s`), `cleanup.exit=0` (`0` JSON lease files left in `.artifacts/owned-test-databases`).

## Fixes applied after `a735fbea33e4479a958df90a0d70fc9c`

- `AiQuotaReservationStore.cs`: set `Entry(row).Property(e => e.UpdatedAt).IsModified = true` after clamping so `BrewBotDbContext.AdvanceConcurrencyVersions()` cannot regress `UpdatedAt` when the clock steps backwards.
- `AiQuotaReservationSchemaTests.cs`: expect `PostgresErrorCodes.RestrictViolation` (`23001`) for `ON DELETE RESTRICT`.
- Earlier compile fix (`final` -> `final-2`): changed `[Theory]` parameter `AiQuotaResource` to `int` in `Infrastructure.Tests/Repositories/AiQuotaReservationStoreTests.cs` (`CS0051`).

## Evidence, cleanup, and limitations

- Retained: `.artifacts/p3quota/{red,final,final-2,final-3,pg-targeted-40bc68d57d4945c681ee020ae7de06a6}/` and `.artifacts/persistence-verification/a735fbea33e4479a958df90a0d70fc9c/`.
- Cleanup: `0` owned DB lease JSON files remain in `.artifacts/owned-test-databases` (`resource-gates/` mutex files preserved).
- Unselected: `BrewBotApp.Get.IntegrationTests` (no GET path changed), full `verify-persistence.ps1` re-run after the 2 targeted fixes (recommended if Codex requires `tests_final=true`).
- Note: `final` `.artifacts/p3quota/final/build.log` failed with 2 `CS0051` errors before the `final-2` fix; `csharpier check` passed on all edited files before `final-3` and `pg-targeted`.
- Confirmation: all task writes and background commands have stopped.
