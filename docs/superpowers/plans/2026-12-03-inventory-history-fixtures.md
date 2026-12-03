# Inventory movement history fixture plan

**Task** `PREP-INV-HISTORY-01A` on `feat/application` at `d7bd38c0468ead2846a3043cabc8a458ffc37093` in `D:\Projects\brewbotappfromscratch`.

**Goal** Prepare deterministic movement fixtures and a disconnected insert batch for the `INV-04` package history GET tests. The executor owns test-first RED and GREEN. Codex owns independent acceptance and the commit.

**Architecture** Build fresh instances of the existing EF rows. A test-support batch factory translates them into parameterized Npgsql insert commands. Use the current package anchors so that the next fixture profile can inherit existing stock balances and reservations.

**Sources** Reviewed [history design](2026-12-03-inventory-history-discovery.md), [inventory transaction schema](../../architecture/schema/modules/05-inventory.md#inventory_transaction), [operation schema](../../architecture/schema/modules/01-identity.md#domain_operation), and [test selection policy](../../decisions/2026-10-11-targeted-integration-tests.md). Read committed `ReadFixtureIds.cs`, `ReadFixtureData.cs`, and `BrewMeasurementFixtureBatchFactory.cs` before writing tests. Use Context7 first for any library questions and record the lookup or official fallback if needed.

## Fixture contract

Use existing package IDs and owners from `ReadFixtureIds`. `T1` through `T4` belong to `OwnerAEmptyPackage` and `OwnerA`. `T5` belongs to `OwnerAArchivedPackage` and `OwnerA`. `T6` belongs to `OwnerBPackage` and `OwnerB`. `OwnerAPilsnerPackage1` still has no ledger rows. Do not add or change any package or reservation rows.

Movement ID `Tn` is `0000003b-0000-0000-0000-nnnnnnnnnnnn` and operation ID `On` is `0000003c-0000-0000-0000-nnnnnnnnnnnn`, where `n` is the zero-padded decimal row number. Set `B` to `2026-10-17T09:00:00Z`. Each movement uses its corresponding operation and `LineNumber = 0`.

| ID | Kind | Signed delta (g) | Recording time | Physical event time | Corrects | Exact reason |
| --- | --- | ---: | --- | --- | --- | --- | --- |
| T1 | Receipt | 500 | B | null | null | Fixture receipt |
| T2 | ManualAdjustment | −400.125 | B + 2 min | B + 1 min | null | Fixture recount |
| T3 | Correction | +0.125 | B + 2 min | null | T2 | Fixture correction of recount |
| T4 | Waste | −100 | B + 3 min | 2026-10-16T10:30:00Z | null | Fixture discard |
| T5 | Receipt | 500 | B | null | null | Fixture archived package receipt |
| T6 | Receipt | 3000 | B | null | null | Fixture other owner receipt |

The four deltas for the zero-balance package sum to `0 g`. Its history order is `T4, T2, T3, T1` by recorded time descending and UUID ascending. At limit 2 the tied rows fall on different pages. T4 was entered late and remains first on recorded order. T3 references the same-owner, same-package T2. These are stored facts for later tests and no application command is invoked to construct them.

For operation `On`, use the owner and recording time of `Tn` and set `Kind = FixtureInventoryHistory`, `Status = Committed`, `ConcurrencyVersion = 1`, and `CreatedAt = UpdatedAt = CommittedAt = Tn.CreatedAt`. Set `IdempotencyKey = fixture-inventory-history:n` (unpadded `n`) and set `RequestHash` to lowercase SHA-256 hex of the key's UTF-8 bytes. All other nullable operation fields remain null.

`InventoryHistoryFixtureData.CreateOperations()` and `.CreateTransactions()` return fresh `IReadOnlyList<DomainOperationRow>` and `IReadOnlyList<InventoryTransactionRow>` instances, respectively, in ascending fixture ID order. Keep this deterministic across calls and cultures. `IInventoryHistoryFixtureBatchFactory.CreateBatch()` returns a fresh disconnected `NpgsqlBatch` with no connection or transaction and error barriers disabled. Emit six `INSERT` statements into `brew.domain_operation`, then six into `brew.inventory_transaction`, with rows in ascending fixture ID order so T2 precedes T3. Supply the operation columns `id`, `user_id`, `kind`, `idempotency_key`, `request_hash`, `status`, `committed_at`, `created_at`, `updated_at`, `concurrency_version` in that order and the eleven transaction columns in schema order. The omitted operation columns are nullable with no default. Use one statement per command with named, typed parameters. `kind` is Text in the operation and Varchar in the movement. Use Uuid for IDs, Bigint for concurrency, Integer for line number, Char for hash, Varchar for status, Text for key and reason, Numeric for delta, TimestampTz for times, and typed `DBNull.Value` for nullable command parameters. Do not put literal fixture data into the SQL.

## Test-first acceptance and write scope

- [ ] Add `InventoryHistoryFixtureDataTests` and `InventoryHistoryFixtureBatchTests` first. Use compiling minimal scaffolds and record expected assertion failures in both test classes before the production fixture builders. Assert the literal deltas, reasons, timestamps, correction and owner links, matching operation ID and time, immutable expected ID order, and independent instances. Verify that the batch starts disconnected with the expected flags, exact statement and parameter order and types, correction insertion order, typed null timestamp and UUID, numeric precision, and mutable command/parameter isolation across calls.
- [ ] Implement the fixture builders, verify GREEN, and run the final checks below. Record commands, durations, exits, discovered and executed test counts, CPU count and cleanup. Preserve task-owned RED/GREEN evidence in ignored `.artifacts/inventory-history-fixtures/` for Codex review. Clear temporary material that does not support acceptance.
- [ ] Write only `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/InventoryHistoryFixtureData.cs`, `server/tests/BrewBotApp.TestSupport/Postgres/Reads/IInventoryHistoryFixtureBatchFactory.cs`, `server/tests/BrewBotApp.TestSupport/Postgres/Reads/InventoryHistoryFixtureBatchFactory.cs`, `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/InventoryHistoryFixtureDataTests.cs`, `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/InventoryHistoryFixtureBatchTests.cs`, and `docs/superpowers/reports/2026-12-03-inventory-history-fixtures-antigravity.md`, plus task-owned evidence and mailbox bookkeeping. Preserve all existing tracked and untracked changes. Read `AGENTS.md`, `GEMINI.md`, and the collaboration and file protocols. Stop all tasks and writes, publish `RESULT` with the assigned report path and `commands_stopped=true`, and continue shared scripted wait.

```powershell
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format server
powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1
dotnet csharpier check server
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --verify-no-changes --no-restore
dotnet build server/BrewBotApp.slnx -c Release -m
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~InventoryHistoryFixtureDataTests|FullyQualifiedName~InventoryHistoryFixtureBatchTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
git diff --check
```

For RED run the filtered unit tests with building enabled. For the final style check, preserve prior root findings confined to `Calculators/` and report any new finding. The selected integration set is empty because the step prepares disconnected support code and changes no GET read path. Profile registration, refreshing or connecting to a database, altering manifests or schemas, implementing queries, and staging or committing are outside the assignment.

## Codex acceptance

Reviewed the stopped [executor handoff](../reports/2026-12-03-inventory-history-fixtures-antigravity.md) and all five C# files against the source tables. The six immutable row facts, corresponding committed operations, exact signed deltas, typed nulls, correction dependency and insert order match the plan. The executor's report describes the discovery plan as untracked. It was already included in the pinned `d7bd38c` baseline.

- The retained RED log showed 7 assertion failures from the expected empty scaffold results. The retained GREEN log showed 7 passes. Independent Release build with bare `-m` succeeded in 3.886 s with zero warnings and errors. Both fixture test classes passed independently (7 passed, 0 failed or skipped) in 2.637 s with `--no-build --no-restore` on 16 logical processors and `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.
- `dotnet csharpier check server` and solution style verification for `IDE0011 IDE0009 IDE1006` passed in 25.584 s combined. The executor's root check reported the existing 160 findings under `Calculators/`. No database path changed and no integration suite ran.
- The verified `red-infrastructure.txt` (`2b802d72f9c286ba64bf21c7efbab5617253bf5eb9ac8dcc503c4b0f08722ca4`) and `green-infrastructure.txt` (`4cf650bea722151e4b29b8e7af3623e616abe0ff43879837e45a81dd772aaaf8`) remain in ignored `.artifacts/inventory-history-fixtures/`. Automatic command review rejected the cleanup command that would remove those files and their empty folder. Unrelated files and database resources were not part of cleanup.
