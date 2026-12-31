# AI quota reservation schema verification — 2026-12-31

Status: **Schema and catalog verified against PostgreSQL 18.6 (`a735fbea33e4479a958df90a0d70fc9c`: `0` source/live diffs, `0` EF diffs, `roundtrip` `13/13` with `76/76` dynamic coverage, `cleanup` exit `0`). All 5 `AiQuotaReservation` PG tests passed in targeted re-run `40bc68d57d4945c681ee020ae7de06a6` (`5/5`, exit `0`, `cleanup` exit `0`) after fixing the backwards-clock `UpdatedAt` guard in `AiQuotaReservationStore.cs` and `RestrictViolation` (`23001`) expectation in `AiQuotaReservationSchemaTests.cs`.**

## Scope and migration delta

Migration `20261231040645_AiQuotaReservation` extends `20261007192548_InitialFullSchema`, `20261215090725_ActualResultInputs`, `20261229113734_SessionReminderSteps`, and `20261230194522_TelegramReplyOutbox` (all preserved untouched):

- New owned mutable table `brew.ai_quota_reservation` (10 columns, orders 0–9): `id` (`uuid NOT NULL`, PK `pk_ai_quota_reservation`), `user_id` (`uuid NOT NULL`), `correlation_id` (`uuid NOT NULL`), `usage_day` (`date NOT NULL`), `resource` (`character varying(40) NOT NULL`), `reserved_units` (`integer NOT NULL`), `charged_units` (`bigint NULL`), `created_at` (`timestamptz NOT NULL DEFAULT CURRENT_TIMESTAMP`), `updated_at` (`timestamptz NOT NULL DEFAULT CURRENT_TIMESTAMP`), `concurrency_version` (`bigint NOT NULL DEFAULT 1`, EF concurrency token).
- Unique constraint (`pg_constraint`, `contype = 'u'`): `uq_ai_quota_reservation_owner (user_id, id)`.
- Foreign key (`ON DELETE RESTRICT`, `ON UPDATE NO ACTION`, `MATCH SIMPLE`, `NOT DEFERRABLE`): `fk_ai_quota_reservation_user_id` -> `brew.app_user(id)`.
- Non-unique lookup index: `ix_ai_quota_reservation_usage_day (user_id, usage_day, resource)`.
- CHECK constraints (8): `ck_ai_quota_reservation_value_id` (`id <> '00000000-0000-0000-0000-000000000000'::uuid`), `ck_ai_quota_reservation_value_user_id` (`user_id <> '00000000-0000-0000-0000-000000000000'::uuid`), `ck_ai_quota_reservation_value_correlation_id` (`correlation_id <> '00000000-0000-0000-0000-000000000000'::uuid`), `ck_ai_quota_reservation_value_resource` (`resource IN ('Tokens', 'AudioSeconds')`), `ck_ai_quota_reservation_value_reserved_units` (`reserved_units > 0`), `ck_ai_quota_reservation_value_charged_units` (`charged_units IS NULL OR charged_units >= 0`), `ck_ai_quota_reservation_value_concurrency_version` (`concurrency_version >= 1`), `ck_ai_quota_reservation_timestamps` (`updated_at >= created_at`).
- Guarded `Down()`: locks `brew.ai_quota_reservation` in `ACCESS EXCLUSIVE MODE` and raises `check_violation` (`23514`) before `DROP TABLE` if any row exists; cleanly drops the table when empty while preserving fourth-migration rows and history.
- Combined `MigrationSourceSha256` across all 9 fixture manifests: `4795dd7acb0d9ccf9ea9e188521c19b0e4896ced0b76df7050983c7fb4df0d54`.

## Verification Runs

### Full schema/persistence run (`a735fbea33e4479a958df90a0d70fc9c`, exit `1`)

Command: `./scripts/verify-persistence.ps1 -EnvFile ./.env -Reason SchemaChanged -PostgresMaxParallelThreads 4` (`16` logical CPUs, worker `Environment.ProcessorCount: 16`, `MaxCpuCount=0`, `unit`/`roundtrip` `MaxParallelThreads=0`, `postgres` `MaxParallelThreads=4`, elapsed `1131.089s`). Artifacts: `.artifacts/persistence-verification/a735fbea33e4479a958df90a0d70fc9c/`.

- `code-style` / `build`: exit `0`, `0` warnings, `0` errors (`4.37s`).
- `unit`: exit `0`, `4785/4785` passed, `0` failed, `0` skipped (`1m`).
- `roundtrip`: exit `0`, `13/13` passed, `0` failed, `0` skipped (`9m 8s`). `roundtrip-coverage.json`: `passed=true`, `expectedTableCount=76`, `coverageTableCount=76`, `missing=0`, `extra=0`, `missingPassingProofTables=0`.
- `postgres`: exit `1`, `217/219` passed, `2` failed, `0` skipped (`17m 46s`). `FullSchemaTests` **passed** (`0` differences). The 2 failures were in the two newly added `AiQuotaReservation` tests:
  1. `AiQuotaReservationSchemaTests`: `ON DELETE RESTRICT` returned PostgreSQL `23001` (`restrict_violation`), test asserted `23503`.
  2. `AiQuotaReservationStoreTests`: backwards-clock settlement left `UpdatedAt` unchanged (`IsModified = false`), allowing `BrewBotDbContext.AdvanceConcurrencyVersions()` to overwrite it with the backwards clock value (`23514` on `ck_ai_quota_reservation_timestamps`).
- Owned-resource cleanup (`cleanup-report.json`): exit `0`, `HasFailures=False`, `Findings=[]`.

PostgreSQL 18.6 catalog comparison (`schema-exports/schema-comparison.json`, SHA-256 `cf22913c52dc4e2f50bcc1582873715e6f399b6ac9943d9a436534a341760b71`):

- Provider: Npgsql `10.0.3.0`; Migration: `20261231040645_AiQuotaReservation`.
- Counts: `76` tables, `1128` columns, `242` physical FKs (`241` EF runtime relationships, `50` EF alternate keys), `136` additional UNIQUE constraints, `167` additional indexes (`379` total PostgreSQL indexes including PK/UQ; `251` EF runtime indexes), `676` CHECK constraints.
- Source/live structural SHA-256: `304f12787ebad3d0100653c5fa20042b9b8bcbd844db11e41a526603429261d3`.
- EF expected/actual structural SHA-256: `b5cb6b9df01282b79f5d5c38909659ce2385a0300e84b831c7984a56e11c5db9`.
- Generated `catalog.json` SHA-256: `10cde4752421c1ec81df6b05395ee8fe3bfca53c99a6637144310468cb0b0046`.
- Generated `table-register.md` SHA-256: `f7d27f8d55278e020810915a2c1c158c0757eb63111869c3ea24526fcb88af12`.

### Post-fix verification

- `AiQuotaReservationStore.cs`: mark `UpdatedAt` modified (`IsModified = true`) after clamping so `BrewBotDbContext.AdvanceConcurrencyVersions()` cannot move it backwards.
- `AiQuotaReservationSchemaTests.cs`: assert `PostgresErrorCodes.RestrictViolation` (`23001`) for `ON DELETE RESTRICT`.
- Offline final gate `.artifacts/p3quota/final-3/summary.json`: `ALL_PASSED=True`, exit `0`, `build` `0`w/`0`e (`38.75s`), `focused` `33/33` (`13.1s`), `app` `1998/1998` (`4.72s`), `infra` `4785/4785` (`69.13s`).
- Targeted PG run (`40bc68d57d4945c681ee020ae7de06a6`): filter `FullyQualifiedName~AiQuotaReservation`, `5/5` passed, `0` failed, `0` skipped, exit `0`, `41.379s`, cleanup exit `0` (`0` remaining lease JSON files in `.artifacts/owned-test-databases`). Artifacts: `.artifacts/p3quota/pg-targeted-40bc68d57d4945c681ee020ae7de06a6/`.

### Final independent verification by Codex

Full post-fix run `c37aa9f8da1f4e78ac5a77e18fc356cc` used the same schema-change command
and parallelism above. Exit `0` in 1127.228 s; build exit `0`, no warnings or errors.
Passed / failed / skipped from the final TRX files:

- Infrastructure unit: 4785 / 0 / 0, 69.65 s, exit 0.
- PostgreSQL: 219 / 0 / 0, 1061.22 s, exit 0.
- Round-trip: 13 / 0 / 0, 510.81 s, exit 0.

Coverage: 76/76 tables, exit 0. The schema comparison file has the same SHA-256 as above:
zero source/live and EF differences. Owned-resource cleanup exited 0 with no remaining
database leases. The earlier failures are resolved.

### Boundaries and unselected checks

- Internal store `IAiQuotaReservationStore` / `AiQuotaReservationStore` is not registered in DI or wired to providers/Telegram yet.
- Persistent GET DB (`BrewBotApp.Get.IntegrationTests`) was not executed or modified; no GET read path changed. No application DB, old DB, or external providers were accessed.
