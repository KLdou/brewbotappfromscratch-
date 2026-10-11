# Inventory contract folders implementation plan

> **For agentic workers:** Follow the repository's selected Antigravity/Gemini file-mode workflow. Use executing-plans for the single bounded task; do not spawn or launch agents. Repository ownership and commit rules override generic skill defaults.

**Goal:** Separate inventory filters, query input models and result models into explicit folders without changing inventory behavior.

**Architecture:** Keep `InventoryQueries`, `InventoryPackageQueries` and `InventoryReservationQueries` and their interfaces in their existing scenario folders. Move all thirteen inventory records to `Inventory/Models/Filters`, `Inventory/Models/Queries` or `Inventory/Models/Results`, with namespaces matching those directories. Keep `IInventoryRepository` at the inventory root.

**Tech stack:** Existing pinned .NET SDK 10.0.401, EF Core 10.0.12, Npgsql/provider 10.0.3, xUnit 2.9.3 and CSharpier 1.3.0. No dependency changes.

**Spec:** User's 2026-10-11 instruction to put models, query inputs and results in separate subfolders; earlier withdrawal of the request to consolidate handler classes. Existing behavior remains specified in [stock queries](../specs/2026-10-10-application-inventory-queries-design.md) and [packages/reservations](../specs/2026-10-10-application-inventory-packages-reservations-design.md).

## Global constraints

- Task ID: `APP-INV-STRUCT-01`, initial round 0. Root: `D:\Projects\brewbotappfromscratch`; ordinary branch: `feat/application`. Do not create worktrees.
- Executor: the already selected Antigravity/Gemini session, file transport. Read AGENTS.md, GEMINI.md and both collaboration protocols. Claim this exact READY atomically before editing.
- Preserve names, record properties, constructors/defaults, method names/signatures except namespaces, validation ordering, authentication, single trusted actor UserId read, cancellation propagation, scoped DI, ownership predicates, pagination, units and read-only semantics.
- Do not consolidate handlers, add alias search/descendant filters, implement tools/adapters, change SQL/schema/dependencies, or implement deferred Cloud work.
- Existing uncommitted AGENTS.md changes, infrastructure review and canonical search plan/spec belong to other work. Preserve them without editing, staging, formatting or attribution.
- Use Context7 MCP first only if library/framework/SDK/tool documentation is needed; resolve the library ID before querying. Report limitations honestly.
- Do not commit, merge, push or publish. Codex reviews after RESULT with all task writes/commands stopped.

## Task: Move records, adapt consumers and synchronize tool cards

All paths below are relative to the root. C# files below are relative to `server/src/BrewBotApp.Application/Inventory/` unless otherwise stated.

### Exact moves

| Existing file | New file |
| --- | --- |
| InventoryBalanceFilter.cs | Models/Filters/InventoryBalanceFilter.cs |
| InventoryPackageFilter.cs | Models/Filters/InventoryPackageFilter.cs |
| InventoryReservationFilter.cs | Models/Filters/InventoryReservationFilter.cs |
| Queries/InventorySummaryQuery.cs | Models/Queries/InventorySummaryQuery.cs |
| Packages/InventoryPackageQuery.cs | Models/Queries/InventoryPackageQuery.cs |
| InventoryIngredientBalance.cs | Models/Results/InventoryIngredientBalance.cs |
| InventoryPackageSummary.cs | Models/Results/InventoryPackageSummary.cs |
| InventoryPackageDetails.cs | Models/Results/InventoryPackageDetails.cs |
| InventoryReservationSnapshot.cs | Models/Results/InventoryReservationSnapshot.cs |
| Queries/InventoryCommonBalance.cs | Models/Results/InventoryCommonBalance.cs |
| Queries/InventorySummaryPage.cs | Models/Results/InventorySummaryPage.cs |
| Packages/InventoryPackagePage.cs | Models/Results/InventoryPackagePage.cs |
| Reservations/InventoryReservationPage.cs | Models/Results/InventoryReservationPage.cs |

Namespaces:

```csharp
namespace BrewBotApp.Application.Inventory.Models.Filters;
namespace BrewBotApp.Application.Inventory.Models.Queries;
namespace BrewBotApp.Application.Inventory.Models.Results;
```

Use only the relevant namespace in each file. Add explicit usings where one category references another, for example result pages use `Models.Queries` or `Models.Filters`. Consumers use explicit usings; do not add compatibility duplicate types, namespace aliases, global usings or forwarding wrappers.

### Allowed dependent edits

- Existing seven behavioral files in `server/src/BrewBotApp.Application/Inventory/`: namespace imports only; keep their paths/namespaces and logic.
- `server/src/BrewBotApp.Infrastructure/Repositories/InventoryRepository.cs`: namespace imports only.
- `server/src/BrewBotApp.Infrastructure/DependencyInjection.cs`: imports only if necessary; preserve registrations.
- Existing inventory-related tests/doubles under `server/tests/BrewBotApp.Application.Tests/`, `server/tests/BrewBotApp.Infrastructure.Tests/` and `server/tests/BrewBotApp.Postgres.IntegrationTests/`: namespace imports and fully qualified type references only. Discover actual consumers with `rg`; keep test logic/assertions unchanged.
- `docs/agent-tools/README.md`, `docs/agent-tools/inventory/stock-summaries.md`, `docs/agent-tools/inventory/packages-reservations.md`: update source links and namespace guidance to current contracts in this same change. Keep tool names, arguments, routing and behavior unchanged. Remove or qualify obsolete wording that claims current cards only reflect a historical source revision.
- Create `server/src/BrewBotApp.Application/Inventory/README.md`: document the folder tree, distinction between behavioral Queries and query input Models/Queries, preserved handler groups and rule to follow this organization for future inventory contracts. Link to the tool catalog synchronization rule.
- This plan: check completion items only with evidence. Assigned report below.
- Transport bookkeeping is permitted by the file protocol; no other business edits.

### Steps

- [x] Validate baseline branch/commit against mailbox, root, selection, STOP and claim; inventory actual consumers with `rg` before moving files.
- [x] Move the thirteen records using the exact mapping, update their namespaces and only necessary imports. Preserve record bodies byte-for-byte apart from required formatting/imports.
- [x] Adapt existing consumers and test imports. Do not add tests for a namespace-only refactor; the existing behavioral and PostgreSQL suites are the regression gate.
- [x] Update current tool cards/catalog links and add the inventory folder README. Check every local Markdown link in the changed documents against the filesystem.
- [x] Inspect `git diff` and confirm production/test bodies and public record shapes are unchanged. Keep unrelated local files intact.
- [x] Execute the final verification sequence below after the final C# edit. Do not run an extra final build outside the maintained runner.
- [x] Write the complete assigned report with exact moves, commands/exits/counts, CPU/concurrency/time, limitations and owned cleanup. Stop task writes/commands, publish RESULT atomically, then follow scripted wait. Report explicitly if the IDE cannot continue waiting.

### Final verification

Run from the primary root, sequentially:

```powershell
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
powershell -NoProfile -ExecutionPolicy Bypass -File artifacts/reusable/verify-inventory-queries.ps1 -EnvFile D:/Projects/brewbotappfromscratch/.env
git diff --check
```

The maintained runner checks code style, builds Release once with bare `-m`, and runs the three projects concurrently with `--no-build --no-restore`, net10.0 and `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`. Preserve collection locks and real owned PostgreSQL requirements. Expected current regression baseline: 116 Application + 156 Infrastructure + 6 PostgreSQL = 278 tests, with no new count target; report actual outcomes. Never print .env, credentials or connection strings.

Raw evidence belongs only under ignored `.artifacts/`; use the runner's unique run directory. Remove only verified task-owned unnecessary resources, retain evidence needed for independent acceptance, and record failures/retained items. No broad recursive cleanup.

**Assigned full report:** `docs/superpowers/reports/2026-10-11-inventory-contract-folders-antigravity.md`.

### Codex acceptance

After the stopped RESULT: inspect all moves, imports, record shapes, unchanged handler/repository/test bodies and synchronized tool cards; run independent final verification; record cleanup and actual evidence. Commit only reviewed task files with a focused Conventional Commit, record the hash before another assignment. Do not include unrelated AGENTS.md changes or canonical search drafts. No main merge without the user's explicit feature acceptance.
