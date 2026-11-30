# Brew session detail fixture batch plan

**Goal** — prepare the exact, disconnected PostgreSQL commands that can add the accepted 20-row BrewSession detail dataset in a future authorized test fixture operation.

**Baseline** — `6348743783846c223b772ff3c26d73fe693951fd` on `feat/application`. Antigravity implements through the existing file session. Codex owns tests, acceptance and the commit.

[Accepted fixture facts](2026-11-30-brew-session-detail-fixtures.md) · [Brewing schema](../../architecture/schema/modules/06-brewing.md) · [Operation schema](../../architecture/schema/modules/01-identity.md#domain_operation) · [GET and maintenance policy](../../decisions/2026-10-11-targeted-integration-tests.md)

## PREP-BREW-DETAIL-01B

`IBrewSessionDetailFixtureBatchFactory.CreateBatch()` returns a fresh `NpgsqlBatch` with no connection, transaction or error barriers. Every call returns new mutable commands and parameters. Each command contains one statement on a fixed `brew` table. Table and column names come from the four reviewed schema shapes. All data values are typed parameters. Commands are constructed and inspected in memory in this step. An eventual executor will attach its separately authorized transaction and require one affected row per command.

The 24 commands use this exact dependency order. Each group is in ascending fixture ID order.

| Group | Count | Required behavior |
| --- | --- | --- |
| `INSERT brew.domain_operation` | 6 | All persisted columns in documented order, including target plan and target session. Candidate and confirmation pointers remain SQL NULL |
| `INSERT brew.brew_session_step` | 3 | All persisted columns. Insert the parent before its child. Save estimate, actual and unknown times as given |
| `INSERT brew.brew_ingredient_usage` | 5 | All persisted columns. Insert a typed SQL NULL as `current_revision_id` for every header because the FK is immediate |
| `INSERT brew.brew_usage_revision` | 6 | All persisted columns. Preserve amount, precision, unit, history, saved snapshots and the void flag |
| `UPDATE brew.brew_ingredient_usage` | 4 | Set exactly the selected `current_revision_id` on the four owned headers listed below |

Missing values use `DBNull.Value`. Map `uuid` to `Uuid`, `text` to `Text`, `varchar(40)` to `Varchar`, `char(64)` to `Char`, `integer` to `Integer`, `bigint` to `Bigint`, `numeric(18,6)` to `Numeric`, `timestamptz` to `TimestampTz`, `boolean` to `Boolean`, and `bytea` to `Bytea`. The fixtures supply `Guid`, nullable values, `DateTimeOffset`, `decimal`, and the other existing typed scalars. No serialization to strings for typed scalars. Construct names in physical field order. The existing preflight and prior profile assets are outside the change.

Each update uses the one statement below and six UUID parameters. Apply header IDs 1–4 with selected revision IDs 2, 3, 5 and 6 respectively. Usage 3 links to the void revision so its prior positive quantity stays in history. Usage 5 receives no update. Use the exact owner, session, plan and frozen revision from the accepted fixture header. The update requires the current FK still be SQL NULL.

```sql
UPDATE brew.brew_ingredient_usage
SET current_revision_id = @current_revision_id
WHERE id = @id
  AND user_id = @user_id
  AND brew_session_id = @brew_session_id
  AND brew_plan_id = @brew_plan_id
  AND plan_revision_id = @plan_revision_id
  AND current_revision_id IS NULL
```

## Test-first ownership and handoff

- Codex adds `server/tests/BrewBotApp.TestSupport/Postgres/Reads/IBrewSessionDetailFixtureBatchFactory.cs`, an empty compiling scaffold in `BrewSessionDetailFixtureBatchFactory.cs` in the same directory, and `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewSessionDetailFixtureBatchTests.cs`.
- Exact Antigravity write scope is `server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewSessionDetailFixtureBatchFactory.cs` and `docs/superpowers/reports/2026-11-30-brew-session-detail-fixture-batch-antigravity.md`. Keep the interface, tests, plan, RED report and accepted dataset frozen. Use the established disconnected `NpgsqlBatch` pattern with the new scoped table shapes. Keep command construction reviewable, with no generic cross-profile migration refactor.
- Compose no manifest, profile, registry or CLI. Run no command against a database. The existing persistent test store and its configuration stay out of scope. No integration cases are selected for this factory-only operation. A later rollout needs separate authorization.

## Verification

- Build and run fixtures against the empty compiling factory to record meaningful RED. `BrewSessionDetailFixtureDataTests` validates the accepted source rows as a control. The new tests derive column order and Npgsql types from the reviewed physical catalogue and compare every parameter to the accepted source data. They verify guarded updates and batch independence. [Confirmed RED](../reports/2026-11-30-brew-session-detail-fixture-batch-red-codex.md).
- Run `dotnet tool restore`, `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`, `dotnet csharpier format .`, `powershell -File scripts/check-code-style.ps1`, and `dotnet build server/BrewBotApp.slnx -c Release -m`.
- Run `dotnet test server/tests/BrewBotApp.Infrastructure.Tests -c Release --no-build --no-restore --filter 'FullyQualifiedName~BrewSessionDetailFixtureBatchTests|FullyQualifiedName~BrewSessionDetailFixtureDataTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`. Record exact commands, processor count, results, timings and cleanup. Save the report and stop writes and commands before publishing RESULT.
