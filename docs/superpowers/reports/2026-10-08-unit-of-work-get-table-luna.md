# GetTable Unit of Work implementation report

- Assignment: Task 1, query access and affected verification, from `docs/superpowers/plans/2026-10-08-unit-of-work-get-table.md`.
- Executor: Luna (`gpt-6-luna`, medium); branch `feat/full-persistence`; baseline `1e90f26`.
- Contract: add `IQueryable<T> GetTable<T>() where T : class` to the Application UoW and return the mapped EF set through the same session/context used by saves and transactions.
- Scope: changed only the allowlisted API, Infrastructure, tests and usage guide files listed below. No schema, migrations, packages, identity, harness configuration, ownership logic, or transaction lifecycle behavior changed.

## Changes

- `server/src/BrewBotApp.Application/Persistence/IUnitOfWork.cs`: added the provider-neutral generic query contract.
- `server/src/BrewBotApp.Infrastructure/Persistence/IUnitOfWorkSession.cs` and `EfUnitOfWorkSession.cs`: exposed `context.Set<T>()` through the existing context session.
- `server/src/BrewBotApp.Infrastructure/Persistence/EfUnitOfWork.cs`: delegates query acquisition to the session and rejects acquisition during an active operation, after disposal, or after persistence failure.
- `server/tests/BrewBotApp.Infrastructure.Tests/Persistence/UnitOfWorkQueryTests.cs`: added same-context mapped-set/provider identity and disposed/faulted lifecycle tests.
- `server/tests/BrewBotApp.Infrastructure.Tests/Persistence/UnitOfWorkPhaseTests.cs` and `server/tests/BrewBotApp.Postgres.IntegrationTests/Persistence/UnitOfWorkDatabaseTests.cs`: updated session test doubles for interface compatibility. Added PostgreSQL LINQ filter/order/projection/async and targeted `Include` coverage, tracked-query save verification, and uncommitted transaction rollback verification.
- `docs/architecture/2026-10-08-unit-of-work.md`: documented provider-backed LINQ, projected reads, targeted navigation loading, tracking/no-tracking, borrowed scope lifetime, and no lazy-loading enablement.

## TDD and verification

- RED: before implementation, ran `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj --no-restore --framework net10.0 --filter FullyQualifiedName~UnitOfWorkQueryTests`. Exit 1; compiler reported the missing `GetTable` API. The first test draft also incorrectly accessed `Provider` and `Expression` on `DbSet`; those assertions were corrected before the passing focused run. Raw output: `.artifacts/unit-of-work-get-table/red/red.log`.
- Focused GREEN: reran the same test command after implementation. Exit 0; 3 passed, 0 failed. Output: `.artifacts/unit-of-work-get-table/red-green/green.log`.
- Final build command: `dotnet build server/BrewBotApp.slnx -c Release -m`. Exit 0, 0 warnings, 0 errors.
- Final Infrastructure command: `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --no-restore --framework net10.0 --filter "FullyQualifiedName~UnitOfWorkQueryTests|FullyQualifiedName~UnitOfWorkPhaseTests|FullyQualifiedName~UnitOfWorkDependencyInjectionTests" --logger "trx;LogFileName=infrastructure-uow.trx" --results-directory <run-dir> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`. Exit 0; 29 passed, 0 failed.
- Final PostgreSQL command: `dotnet test server/tests/BrewBotApp.Postgres.IntegrationTests/BrewBotApp.Postgres.IntegrationTests.csproj -c Release --no-build --no-restore --framework net10.0 --filter "FullyQualifiedName~UnitOfWorkDatabaseTests" --logger "trx;LogFileName=postgres-uow.trx" --results-directory <run-dir> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`. Exit 0; 27 passed, 0 failed. The owned PostgreSQL fixture created its isolated database, migrated it, granted its restricted runtime role and ran the query checks against real Npgsql/PostgreSQL.
- The independent test projects ran concurrently. Available logical processor count: 16. Build used bare `-m`; VSTest and xUnit used automatic max settings (`RunConfiguration.MaxCpuCount=0`, `xUnit.MaxParallelThreads=0`). Final runner elapsed time including build, tests and cleanup: 24.105 seconds.
- Touched-file whitespace check: `git diff --check`, exit 0.

The first full gate run's PostgreSQL assertion included the test's parent/child fixture rows because they shared the prefix. That run exited 1 with 26 passing tests and one failed assertion. The filter was narrowed to the two intended keys, and the complete final build/test/cleanup run then passed as reported above.

## Cleanup, evidence and handoff

- Integration configuration was loaded from the existing external `.env` via `BREWBOT_TEST_ENV_FILE`; credentials were not printed or copied into evidence.
- Runner identity: `700f86ecf66c4d1199175eeafbaa1818`. The owned cleanup command was run in `finally` after the test jobs. Exit 0; cleanup report contains no findings (`HasFailures: false`). Test-created resources were managed by the existing ownership harness; no unowned resources were targeted.
- Final logs, TRX files, summary and cleanup report: `.artifacts/unit-of-work-get-table/700f86ecf66c4d1199175eeafbaa1818/`. Initial RED/GREEN evidence is under `.artifacts/unit-of-work-get-table/red/` and `red-green/`.
- Limitations: query instances borrow the scoped context. Retaining them past scope disposal or executing them concurrently is unsupported by this contract. The method does not enable lazy-loading proxies or `ILazyLoader`; callers should project known fields and request known relationships explicitly.
- No commit was created. All source and report writes are complete, and all commands have stopped. STOP.
