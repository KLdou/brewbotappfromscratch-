# APP-INV-01 implementation report

**Executor:** Luna, session `8de39634-c182-4c3c-9a46-e1d5dfe3d8ff`
**Branch/base:** `feat/application-inventory` at `c75785d6bc573fa73b24cc1f8a45c59b3d3a49cb`
**Design:** `docs/superpowers/specs/2026-10-10-application-inventory-queries-design.md`
**Plan:** `docs/superpowers/plans/2026-10-10-application-inventory-queries.md`

Implemented authorized Application inventory summary reads in scenario folders. The trusted actor supplies one owner ID and `InventoryRead`; query arguments contain no identity or permission data. Detailed requests aggregate each mapped canonical ingredient or preserve each unmapped package and unit. Common requests cover only the whole inventory, resolve used canonical parent chains to their top roots, and group unmapped balances separately by kind and unit. Both modes validate before repository access, sort deterministically, and page after all grouping. Corrupt used hierarchy returns `InvalidData` without a partial result.

Infrastructure adds owner-filtered scalar EF aggregation and a four-column hierarchy projection using the current UoW. No schema, migration, endpoint, authentication adapter, write operation, or package version was added. The Application project remains BCL-only.

## Changed files

- `server/BrewBotApp.slnx`
- `server/src/BrewBotApp.Application/Common/Identity/IApplicationActorContext.cs`
- `server/src/BrewBotApp.Application/Common/Identity/ApplicationPermission.cs`
- `server/src/BrewBotApp.Application/Common/Queries/QueryResult.cs`
- `server/src/BrewBotApp.Application/Common/Queries/QueryError.cs`
- `server/src/BrewBotApp.Application/Common/Queries/QueryFailureKind.cs`
- `server/src/BrewBotApp.Application/Canonical/ICanonicalHierarchyRepository.cs`
- `server/src/BrewBotApp.Application/Canonical/CanonicalHierarchyNode.cs`
- `server/src/BrewBotApp.Application/Inventory/IInventoryRepository.cs`
- `server/src/BrewBotApp.Application/Inventory/InventoryBalanceFilter.cs`
- `server/src/BrewBotApp.Application/Inventory/InventoryIngredientBalance.cs`
- `server/src/BrewBotApp.Application/Inventory/Queries/IInventoryQueries.cs`
- `server/src/BrewBotApp.Application/Inventory/Queries/InventoryQueries.cs`
- `server/src/BrewBotApp.Application/Inventory/Queries/InventorySummaryQuery.cs`
- `server/src/BrewBotApp.Application/Inventory/Queries/InventorySummaryPage.cs`
- `server/src/BrewBotApp.Application/Inventory/Queries/InventoryCommonBalance.cs`
- `server/src/BrewBotApp.Application/packages.lock.json` (lockfile generated; no dependency/version change)
- `server/src/BrewBotApp.Infrastructure/DependencyInjection.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/InventoryRepository.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/CanonicalHierarchyRepository.cs`
- `server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj`
- `server/tests/BrewBotApp.Application.Tests/packages.lock.json`
- `server/tests/BrewBotApp.Application.Tests/Usings.cs`
- `server/tests/BrewBotApp.Application.Tests/Common/QueryResultTests.cs`
- `server/tests/BrewBotApp.Application.Tests/Inventory/InventoryQueriesTests.cs`
- `server/tests/BrewBotApp.Application.Tests/Inventory/InventoryQueryTestDoubles.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/InventoryRepositoryTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/CanonicalHierarchyRepositoryTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/InventoryQueriesRegistrationTests.cs`
- `server/tests/BrewBotApp.Postgres.IntegrationTests/Repositories/InventoryBalanceDatabaseTests.cs`
- `artifacts/reusable/verify-inventory-queries.ps1`
- `artifacts/reusable/README.md`
- `docs/superpowers/plans/2026-10-10-application-inventory-queries.md` (verified implementation checkboxes only)
- `docs/superpowers/reports/2026-10-10-application-inventory-queries-luna.md`

## TDD evidence

Application RED:

```text
dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release --no-restore --filter FullyQualifiedName~Common_uses_top_root_and_aggregates_before_paging -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
Exit 1: compiler reported the expected missing Application Canonical, Common, and Inventory.Queries contracts.
```

Application GREEN:

```text
Same focused command after adding contracts and query implementation.
Exit 0: Passed 1, Failed 0.
```

Infrastructure aggregate RED:

```text
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-restore --filter FullyQualifiedName~InventoryBalanceRepositoryTests -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
Exit 1: both new behavior tests failed with the deliberate temporary NotImplementedException (Passed 0, Failed 2).
```

Infrastructure aggregate GREEN:

```text
Same focused command after implementing the owner/filter/group/sum/count projection.
Exit 0: Passed 2, Failed 0.
```

## Final verification

Final correction-round command (Windows PowerShell):

```text
powershell -File artifacts/reusable/verify-inventory-queries.ps1 -EnvFile D:/Projects/brewbotappfromscratch/.env
```

Exit 0; elapsed 35.61 seconds. The runner performed one Release solution build with bare `-m` (0 warnings, 0 errors), then ran independent test projects concurrently with `--no-build --no-restore --framework net10.0 -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.

- Application: exit 0, 34 passed, 0 failed, 0 skipped. Added exact supported-kind forwarding, invalid empty/whitespace/unknown kind and zero-limit errors, one-read actor behavior, detailed hierarchy non-use, common hierarchy token and exception identity, and null root identity for null/unknown unmapped kinds.
- Infrastructure: exit 0, 139 passed, 0 failed, 0 skipped.
- Focused PostgreSQL: exit 0, 5 passed, 0 failed, 0 skipped. Filter was `FullyQualifiedName~InventoryBalanceDatabaseTests|FullyQualifiedName~InventoryRepositoryDatabaseTests`. Added actual canonical-ID plus kind matching, kind mismatch, and other-owner canonical filters. `GetCommonAsync` against a no-stock actor and a user with only an unmapped package each executed exactly one SELECT; both verified result semantics, no tracked entries and no writes.
- Available logical processors: 16; .NET test worker `Environment.ProcessorCount`: 16.
- Owned PostgreSQL cleanup: exit 0.
- `git diff --check`: exit 0.

PostgreSQL evidence came from Npgsql against the configured PostgreSQL test server, with no fallback. The inventory integration test verified 61 packages totaling 610 g plus the seeded balance, owner isolation, canonical kind overriding a different valid raw kind, canonical+kind filter combinations, same-name unmapped package identity, g/ml/each separation, archive/zero filters, an inactive ancestor, a multi-level parent chain, `GROUP BY`/`SUM`/`COUNT` SQL, one detailed query, two mapped common queries, one no-stock common query and one all-unmapped common query, no tracked entities and no writes.

Infrastructure DI now constructs two coexisting scopes from independently configured hosts with immutable actors. Repeated filtered calls retained the same scoped query/repository instances and each actor's owner without cross-scope result leakage. The runner duplicate worker-count initialization was removed; README prerequisites now match the test harness (`BREWBOT_TEST_ADMIN_CONNECTION` only) and include the owned cleanup rerun command for interrupted executions. Original step descriptions in the plan were restored; only evidence-backed implementation steps are checked.

No library/framework documentation questions arose during this correction round; Context7 was not queried.

## Cleanup and retained evidence

The final correction-round evidence is retained at `.artifacts/application-inventory/5a328aec342c46d8bbf5a3d6d63aad4c`, including build/test logs, TRX files and the owned-resource cleanup report. It contains no connection values. The runner also invoked owned-resource cleanup after earlier build/test failures; those cleanup calls exited 0.

Six older run directories were created by this task during resolved build/test iterations. After verifying their exact locations under this worktree's `.artifacts/application-inventory` folder, two attempts to remove them with PowerShell `Remove-Item -Recurse` were rejected by the command safety policy before execution. They remain there for Codex cleanup after acceptance; no other project or database resources were targeted. The final evidence directory was preserved for independent review.

No limitations remain in the authorized task scope. Unneeded intermediate artifacts remain for Codex cleanup because recursive deletion was rejected by command safety before execution. No commands or writes remain running, and no commit was made. Codex may now inspect the stopped worktree and report.
