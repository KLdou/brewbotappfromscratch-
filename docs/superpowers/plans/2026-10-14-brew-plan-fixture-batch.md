# PREP-PLAN-GET-01D — disconnected BrewPlan fixture batch

Status: Codex contract and RED preparation; one bounded Luna High task follows RED.

## Objective and authority

Prepare the write package needed by a later, separately approved in-place maintenance
command for the existing persistent GET database. This step does not execute that package.
The accepted fixture facts in `BrewPlanReadFixtureData`, the profile composition/manifest,
the actual persistence row configurations and migration are authoritative. See requirements
sections 35–38, the accepted BrewPlan boundaries, and the targeted integration policy.
Equipment and water stay outside the first BrewPlan query task. Current and explicitly
selected historical revisions and the detail-only session link remain agreed scope.

## Contract

Create `IBrewPlanFixtureBatchFactory.CreateBatch(): NpgsqlBatch` and its sealed implementation
in `server/tests/BrewBotApp.TestSupport/Postgres/Reads`. Every call returns a fresh batch
with no connection or transaction. The caller owns disposal, connection, explicit transaction,
execution, result verification, commit and rollback. The factory performs no I/O.

Use only the additional accepted fixture factories, never the combined baseline profile:
8 plans, 10 revisions, 10 ingredients, 10 steps, 5 sessions (43 INSERTs).
Exactly five additional UPDATEs restore the new plans' freeze links, giving 48 commands:

1. Insert plans, preserving every scalar except temporarily null `frozen_at` and
   `frozen_revision_id`. Preserve current revision IDs.
2. Insert revisions.
3. Restore the five nonnull freeze pairs with predicates on plan ID, owner and current
   revision matching the frozen revision. Update only the freeze pair.
4. Insert ingredients.
5. Insert steps in parent-before-child order.
6. Insert sessions after the freeze links exist.

The current-revision FK is DEFERRABLE INITIALLY DEFERRED; the frozen-revision FK and session
link to the frozen revision are immediate. All commands must therefore execute inside ONE
caller-owned explicit transaction. Do not use EF SaveChanges: its concurrency/timestamp
advancement would change the accepted fixture facts during freeze restoration.

Every INSERT explicitly names every scalar column, binding a separate named parameter for
each column. Parameter names equal snake_case column names. Bind null as DBNull.Value with
explicit NpgsqlDbType (Uuid/Text/Date/TimestampTz/Numeric/Integer/Bigint/Boolean as applicable).
Never substitute defaults for unknown values. Use parameterized SQL, schema `brew` with
every table explicitly qualified; no interpolated values, ON CONFLICT, DELETE, DDL, constraint
disabling, baseline updates, commands touching other tables, or transaction commands.
Freeze UPDATE column/predicate order is frozen_at, frozen_revision_id; id, user_id,
current_revision_id. Reflection or EF metadata must not drive production column mapping.

## Ownership and exclusions

Codex owns the new Infrastructure test file, this plan and acceptance report.
Luna may edit only:

- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/IBrewPlanFixtureBatchFactory.cs`
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewPlanFixtureBatchFactory.cs`
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewPlanFixtureBatchFactory.md`
- `docs/superpowers/reports/2026-10-14-brew-plan-fixture-batch-luna.md`

Do not edit existing sources/tests, manifests, source fingerprint closures, provisioners,
settings, CLI commands, schema, dependencies, client contracts or tool cards. No database,
credentials, provisioning, read-only runner, integration/mutating suite, Git commit or push.
No maintenance command is added in this step. All older retained artifacts are excluded.

Document prerequisites and transaction lifecycle, expected 48 affected rows (43 inserts and
five freeze updates), and the pending live PostgreSQL verification. The future maintenance
caller must verify command affected-row counts and full profile before committing; the
factory does not certify database identity or authorize writes. Duplicate execution must
fail rather than merge or overwrite baseline data. Internal test tooling needs no tool card.

## Verification

Codex first adds a compilable empty-batch scaffold and independently derived tests. Record
actual behavioral RED, not compilation/setup errors. Freeze those tests for handoff.
Target new batch tests plus BrewPlan fixture core/composition/projection controls. No GET
selection: this step changes no database read path and does not execute SQL.

Run required tool restore/style/CSharpier/style script, then one final Release solution
build with bare `-m`. Run selected Infrastructure tests Release/net10.0 with --no-build
and `-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`; record logical CPUs,
elapsed time, counts and limitations. A disconnected command test proves command shape,
parameters and dependency ordering, not PostgreSQL execution or FK success.

After stopped handoff Codex independently reviews requirements/diff and runs gates; at most
three correction rounds. Clean only verified step-owned temporary files, preserve existing
blocked cleanup resources and user changes, then make a focused Conventional Commit and
record its hash in the native exchange before another implementation assignment.

Context7: resolved Npgsql then queried `/websites/npgsql_doc` and `/npgsql/npgsql` for optional
batch connection/transaction and typed DBNull parameters. Corpus is not patch-specific;
compilation targets pinned Npgsql 10.0.3. No claim of live SQL validation.
