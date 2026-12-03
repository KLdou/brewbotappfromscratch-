# Inventory History Profile Data Preparation (`PREP-INV-HISTORY-01B`)

- **Task ID:** `PREP-INV-HISTORY-01B`
- **Branch / Baseline:** `feat/application` at `f350e569b5574d87aee0d616b653a89f57f49db1`
- **Workspace:** `D:\Projects\brewbotappfromscratch`
- **Plan:** [2026-12-03-inventory-history-profile-data.md](../plans/2026-12-03-inventory-history-profile-data.md)
- **Status:** Completed within allowlist; ready for Codex independent review and commit.

---

## 1. Changed Files

| Action | File | Purpose |
| --- | --- | --- |
| Added | [`server/tests/BrewBotApp.TestSupport/Fixtures/Reads/InventoryHistoryFixtureEncoder.cs`](../../../server/tests/BrewBotApp.TestSupport/Fixtures/Reads/InventoryHistoryFixtureEncoder.cs) | `EncodeTransaction(InventoryTransactionRow)` delegating to `DeterministicRowEncoder.EncodeRow` across all 11 schema columns in physical order (`Id`, `UserId`, `InventoryItemId`, `OperationId`, `LineNumber`, `Kind`, `AmountDelta`, `CorrectionOfId`, `OccurredAt`, `Reason`, `CreatedAt`) with `ArgumentNullException` guard. |
| Added | [`server/tests/BrewBotApp.TestSupport/Postgres/Reads/InventoryHistoryFixtureQueries.cs`](../../../server/tests/BrewBotApp.TestSupport/Postgres/Reads/InventoryHistoryFixtureQueries.cs) | `Transactions(BrewBotDbContext)` returning `IQueryable<InventoryTransactionRow>` with `AsNoTracking()` and explicit 11-column scalar projection (no filters, ordering, joins, or navigation loads). |
| Added | [`server/tests/BrewBotApp.TestSupport/Fixtures/Reads/InventoryHistoryFixtureProfileData.cs`](../../../server/tests/BrewBotApp.TestSupport/Fixtures/Reads/InventoryHistoryFixtureProfileData.cs) | `ComputeTableManifests()` and `Compose(predecessor, operations, transactions)` validating the 29-table predecessor (`brew-measurement-v1` shape), preserving 28 tables verbatim, replacing `domain_operation` (via `BrewSessionDetailFixtureEncoder.EncodeOperation`), and adding `inventory_transaction` for 30 ordinally sorted table manifests. |
| Added | [`server/tests/BrewBotApp.Infrastructure.Tests/Postgres/InventoryHistoryFixtureProfileDataTests.cs`](../../../server/tests/BrewBotApp.Infrastructure.Tests/Postgres/InventoryHistoryFixtureProfileDataTests.cs) | Offline behavioral tests covering schema column alignment, signed decimals, nulls, UTC offset normalization, verbatim reasons, independent 22-row/28-row/6-row SHA-256 verification, predecessor pass-through/drift/validation, supplied-row sensitivity, and closed-connection Npgsql SQL translation. |
| Added | [`docs/superpowers/reports/2026-12-03-inventory-history-profile-data-antigravity.md`](2026-12-03-inventory-history-profile-data-antigravity.md) | This task report. |

Pre-existing modifications (`AGENTS.md`, `GEMINI.md`, `docs/agent-collaboration.md`) and untracked files/directories (`Calculators/`, `docs/architecture/2026-10-09-infrastructure-review.md`, `docs/superpowers/plans/2026-12-03-inventory-history-discovery.md`, `docs/superpowers/plans/2026-12-03-inventory-history-profile-data.md`, `external knowledge/`, `transcriber/`) were preserved untouched. No manifests, profile registrations, or predecessor files were modified.

---

## 2. Independent Digest Confirmation

Confirmed independently of `Compose` against [`brew-measurement-fixtures.manifest.json`](../../../server/tests/BrewBotApp.TestSupport/Fixtures/Reads/brew-measurement-fixtures.manifest.json) and verified via `InventoryHistoryFixtureProfileData.ComputeTableManifests()` (`30` tables total):

| Table | Row Count | SHA-256 Digest |
| --- | ---: | --- |
| `domain_operation` (predecessor 22 rows verified) | 22 | `e7db69f57dcce625d50e8fc53df6b6121776663dcd52494ebdc28ae3b472376b` |
| `domain_operation` (combined `22 + 6` rows) | 28 | `803ebf825ed6ef4dc51056184291d54ace712050a35462dea832d1956faa5279` |
| `inventory_transaction` | 6 | `6b4f06cffcfc6069fc35a66ddb5b33c26764aa0f049afcd2f91203031ca62af1` |

---

## 3. TDD Cycle (RED -> GREEN) and Verification Commands

All test commands ran on `16` logical processors (`Environment.ProcessorCount = 16`) with `-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.

### 3.1 Behavioral RED (compiling incomplete scaffolds)

- **Command:**
  `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --filter 'FullyQualifiedName~InventoryHistoryFixture|FullyQualifiedName~BrewMeasurementFixtureProfileDataTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
- **Result:** Exit `1` in `24.705 s`; `Failed: 7, Passed: 27, Skipped: 0, Total: 34` (test host duration `5 s`). All 7 tests in `InventoryHistoryFixtureProfileDataTests` failed behaviorally across `InventoryHistoryFixtureEncoder`, `InventoryHistoryFixtureQueries`, and `InventoryHistoryFixtureProfileData`; the 27 pre-existing tests passed.
- **Evidence:** `.artifacts/inventory-history-profile-data/red-infrastructure.txt`.

### 3.2 Formatting, Style, Build, and GREEN

| Step | Command | Result & Timing |
| --- | --- | --- |
| Tool restore | `dotnet tool restore` | Exit `0` in `0.405 s` (`dotnet-ef 10.0.12`, `csharpier 1.3.0`) |
| Solution style fix | `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | Exit `0` in `22.679 s` |
| Server format | `dotnet csharpier format server` | Exit `0` in `1.41 s` (`785` files formatted) |
| Root style check | `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | Exit `1` in `27.885 s`. `160` pre-existing findings exclusively in `Calculators/`; `0` findings outside `Calculators/` (`NonCalcCount=0`). |
| Server CSharpier check | `dotnet csharpier check server` | Exit `0` in `2.941 s` (`785` files checked) |
| Solution style verify | `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --verify-no-changes --no-restore` | Exit `0` in `23.613 s` |
| Final Release build | `dotnet build server/BrewBotApp.slnx -c Release -m` | Exit `0` in `6.824 s` (`00:00:06.40` MSBuild, `0` warnings, `0` errors) |
| Test discovery | `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~InventoryHistoryFixture|FullyQualifiedName~BrewMeasurementFixtureProfileDataTests' --list-tests` | Exit `0`; `34` tests discovered (`7` `InventoryHistoryFixtureProfileDataTests`, `3` `InventoryHistoryFixtureDataTests`, `4` `InventoryHistoryFixtureBatchTests`, `20` `BrewMeasurementFixtureProfileDataTests`) |
| GREEN unit run | `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~InventoryHistoryFixture|FullyQualifiedName~BrewMeasurementFixtureProfileDataTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | Exit `0` in `6.667 s` (`34` passed, `0` failed, `0` skipped, `Total: 34`, test host duration `4 s`; `16` logical processors) |
| Whitespace check | `git diff --check` | Exit `0` *(re-verified after report creation)* |

- **GREEN evidence:** `.artifacts/inventory-history-profile-data/green-infrastructure.txt`.

---

## 4. Integration Policy Selection, SQL Translation vs. Live DB Gap, and Cleanup

- **Targeted integration selection:** None selected under [the targeted integration policy](../../decisions/2026-10-11-targeted-integration-tests.md). `InventoryHistoryFixtureQueries.Transactions` is disconnected preflight support code with no registered profile or live caller yet.
- **SQL translation vs. live database evidence:** `Transactions_query_translates_complete_untracked_scalar_select_on_closed_connection` verifies EF Core / Npgsql SQL generation (`SELECT` of all 11 columns from `brew.inventory_transaction`, no joins/filters/ordering/tracking) against a closed `NpgsqlConnection`; it does **not** prove live PostgreSQL execution, role permissions, or persisted row materialization, which wait for profile registration and an authorized database refresh.
- **Context7 MCP:** Unavailable in this Gemini environment; EF Core 10 / Npgsql query projection and encoder rules were verified directly against committed [`BrewMeasurementFixtureQueries.cs`](../../../server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewMeasurementFixtureQueries.cs), [`BrewMeasurementFixtureProfileDataTests.cs`](../../../server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewMeasurementFixtureProfileDataTests.cs), and [`05-inventory.md`](../../architecture/schema/modules/05-inventory.md#inventory_transaction).
- **Cleanup:** Retained only `red-infrastructure.txt` and `green-infrastructure.txt` under `.artifacts/inventory-history-profile-data/` for Codex acceptance; no temporary scripts, files, or database resources were created.
- **Stop confirmation:** All task commands and repository writes have stopped before publishing `RESULT` with `commands_stopped=true`.
