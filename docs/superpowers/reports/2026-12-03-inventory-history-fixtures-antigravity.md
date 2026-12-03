# Inventory Movement History Fixture Preparation (`PREP-INV-HISTORY-01A`)

- **Task ID:** `PREP-INV-HISTORY-01A`
- **Branch / Baseline:** `feat/application` at `d7bd38c0468ead2846a3043cabc8a458ffc37093`
- **Workspace:** `D:\Projects\brewbotappfromscratch`
- **Plan:** [2026-12-03-inventory-history-fixtures.md](../plans/2026-12-03-inventory-history-fixtures.md)
- **Status:** Completed within allowlist; ready for Codex independent review and commit.

---

## 1. Changed Files

| Action | File | Purpose |
| --- | --- | --- |
| Added | [`server/tests/BrewBotApp.TestSupport/Fixtures/Reads/InventoryHistoryFixtureData.cs`](../../../server/tests/BrewBotApp.TestSupport/Fixtures/Reads/InventoryHistoryFixtureData.cs) | Deterministic factories `CreateOperations()` (`O1..O6`) and `CreateTransactions()` (`T1..T6`) returning fresh row instances in ascending fixture ID order. |
| Added | [`server/tests/BrewBotApp.TestSupport/Postgres/Reads/IInventoryHistoryFixtureBatchFactory.cs`](../../../server/tests/BrewBotApp.TestSupport/Postgres/Reads/IInventoryHistoryFixtureBatchFactory.cs) | Disconnected `NpgsqlBatch` factory interface for the inventory history fixture rows. |
| Added | [`server/tests/BrewBotApp.TestSupport/Postgres/Reads/InventoryHistoryFixtureBatchFactory.cs`](../../../server/tests/BrewBotApp.TestSupport/Postgres/Reads/InventoryHistoryFixtureBatchFactory.cs) | Emits 6 parameterized `INSERT INTO brew.domain_operation` commands followed by 6 parameterized `INSERT INTO brew.inventory_transaction` commands with `EnableErrorBarriers = false`, typed parameters, `DBNull.Value` for nulls, and caller isolation. |
| Added | [`server/tests/BrewBotApp.Infrastructure.Tests/Postgres/InventoryHistoryFixtureDataTests.cs`](../../../server/tests/BrewBotApp.Infrastructure.Tests/Postgres/InventoryHistoryFixtureDataTests.cs) | Behavioral tests for `T1..T6` and `O1..O6` values, `0 g` balance sum and `T4, T2, T3, T1` order on `OwnerAEmptyPackage`, late-entered `T4`, correction link `T3 -> T2`, untouched `OwnerAPilsnerPackage1`, fresh instance isolation, and culture invariance. |
| Added | [`server/tests/BrewBotApp.Infrastructure.Tests/Postgres/InventoryHistoryFixtureBatchTests.cs`](../../../server/tests/BrewBotApp.Infrastructure.Tests/Postgres/InventoryHistoryFixtureBatchTests.cs) | Behavioral tests for disconnected batch flags, exact 12-command sequence and schema column/type order, FK prerequisite order, typed null parameters, numeric precision, and caller mutation isolation. |
| Added | [`docs/superpowers/reports/2026-12-03-inventory-history-fixtures-antigravity.md`](2026-12-03-inventory-history-fixtures-antigravity.md) | This task report. |

Pre-existing modified files (`AGENTS.md`, `GEMINI.md`, `docs/agent-collaboration.md`) and untracked files/directories (`Calculators/`, `docs/architecture/2026-10-09-infrastructure-review.md`, `docs/superpowers/plans/2026-12-03-inventory-history-discovery.md`, `docs/superpowers/plans/2026-12-03-inventory-history-fixtures.md`, `external knowledge/`, `transcriber/`) were preserved untouched.

---

## 2. Implemented Fixture Contract Summary

- **Rows `T1..T4`** (`0000003b-0000-0000-0000-000000000001`..`000000000004`): attached to `ReadFixtureIds.OwnerA` and `ReadFixtureIds.OwnerAEmptyPackage`, summing to `0 g` (`+500`, `-400.125`, `+0.125`, `-100`), ordered `T4, T2, T3, T1` by `CreatedAt DESC, Id ASC` (`B = 2026-10-17T09:00:00Z`), with `T4` entered late (`OccurredAt = 2026-10-16T10:30:00Z`, `CreatedAt = B + 3 min`) and `T3` referencing `T2` via `CorrectionOfId`.
- **Row `T5`** (`0000003b-0000-0000-0000-000000000005`): `Receipt +500 g` on `OwnerA` / `OwnerAArchivedPackage`.
- **Row `T6`** (`0000003b-0000-0000-0000-000000000006`): `Receipt +3000 g` on `OwnerB` / `OwnerBPackage`.
- **`OwnerAPilsnerPackage1`** has 0 ledger rows; no package or reservation rows were added or altered.
- **Operations `O1..O6`** (`0000003c-0000-0000-0000-000000000001`..`000000000006`): `Kind = "FixtureInventoryHistory"`, `Status = "Committed"`, `IdempotencyKey = "fixture-inventory-history:<n>"`, `RequestHash = sha256_hex(IdempotencyKey)`, `CommittedAt = CreatedAt = UpdatedAt = Tn.CreatedAt`, `ConcurrencyVersion = 1L`, all other nullable columns `null`.
- **Batch factory:** `CreateBatch()` produces 12 parameterized commands (`6` `brew.domain_operation` inserts, then `6` `brew.inventory_transaction` inserts) on a disconnected `NpgsqlBatch` (`Connection = null`, `Transaction = null`, `EnableErrorBarriers = false`).

---

## 3. TDD Cycle (RED -> GREEN) and Verification Commands

All tests ran on `16` logical processors (`Environment.ProcessorCount = 16`) with `-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.

### 3.1 Behavioral RED (compiling minimal scaffolds)

- **Command:**
  `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --filter 'FullyQualifiedName~InventoryHistoryFixtureDataTests|FullyQualifiedName~InventoryHistoryFixtureBatchTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
- **Result:** Exit `1` in `23.798 s`; `Failed: 7, Passed: 0, Skipped: 0, Total: 7` (test host duration `60 ms`). All 7 failures were behavioral `Assert.Equal` mismatches (`Expected: 6` or `12`, `Actual: 0`) against compiling empty scaffolds.
- **Evidence:** `.artifacts/inventory-history-fixtures/red-infrastructure.txt`.

### 3.2 Formatting, Style, Build, and GREEN

| Step | Command | Result & Timing |
| --- | --- | --- |
| Tool restore | `dotnet tool restore` | Exit `0` in `0.378 s` (`dotnet-ef 10.0.12`, `csharpier 1.3.0`) |
| Solution style fix | `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | Exit `0` in `21.296 s` |
| Server format | `dotnet csharpier format server` | Exit `0` in `1.18 s` (`781` files formatted) |
| Root style check | `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | Exit `1` in `26.584 s` (`944` files checked). Confirmed `160` pre-existing findings, all `0` outside `Calculators/` (`NonCalculatorsCount=0`). |
| Server CSharpier check | `dotnet csharpier check server` | Exit `0` in `3.044 s` (`781` files checked) |
| Solution style verify | `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --verify-no-changes --no-restore` | Exit `0` in `22.881 s` |
| Final Release build | `dotnet build server/BrewBotApp.slnx -c Release -m` | Exit `0` in `16.092 s` (`00:00:15.69` MSBuild, `0` warnings, `0` errors) |
| Test discovery | `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~InventoryHistoryFixtureDataTests|FullyQualifiedName~InventoryHistoryFixtureBatchTests' --list-tests` | Exit `0`; `7` tests discovered (`3` in `InventoryHistoryFixtureDataTests`, `4` in `InventoryHistoryFixtureBatchTests`) |
| GREEN unit run | `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~InventoryHistoryFixtureDataTests|FullyQualifiedName~InventoryHistoryFixtureBatchTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | Exit `0` in `2.833 s` (`7` passed, `0` failed, `0` skipped, `Total: 7`, test host duration `70 ms`; `16` logical processors) |
| Whitespace check | `git diff --check` | Exit `0` *(re-run after writing this report)* |

- **GREEN evidence:** `.artifacts/inventory-history-fixtures/green-infrastructure.txt`.

---

## 4. Integration Policy Selection, Limitations, and Cleanup

- **Targeted integration selection:** Empty under [the targeted integration policy](../../decisions/2026-10-11-targeted-integration-tests.md). This task prepares disconnected test-support fixture rows and a disconnected `NpgsqlBatch` factory; it changes no GET read path, profile registration, manifest, or database schema. No PostgreSQL database was connected, provisioned, migrated, or queried.
- **Context7 MCP:** Unavailable in this Gemini environment; Npgsql batch and schema types were verified against committed [`BrewMeasurementFixtureBatchFactory.cs`](../../../server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewMeasurementFixtureBatchFactory.cs), [`05-inventory.md`](../../architecture/schema/modules/05-inventory.md#inventory_transaction), and [`01-identity.md`](../../architecture/schema/modules/01-identity.md#domain_operation).
- **Cleanup:** Removed temporary logs `build-release.txt` and `root-style-check.txt` from `.artifacts/inventory-history-fixtures/`; retained `red-infrastructure.txt` and `green-infrastructure.txt` for Codex independent review. No other temporary files or database leases were created.
- **Stop confirmation:** All task commands and repository writes have stopped before publishing `RESULT` with `commands_stopped=true`.
