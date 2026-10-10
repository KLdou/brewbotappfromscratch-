# Application inventory preflight — Codex

Task APP-INV-01, 2026-10-10. User approved design and implementation, including scenario folders.
Executor selected in this continuous session: Luna/native, gpt-6-luna medium, isolated context.
Session: `8de39634-c182-4c3c-9a46-e1d5dfe3d8ff`.

Worktree `D:/Projects/brewbotappfromscratch/.worktrees/application-inventory`, branch
`feat/application-inventory`. Source baseline `aa09e77`; only approved design/plan documents
are changed during preparation. Root workspace's unrelated AGENTS modifications and untracked
infrastructure review are preserved. No implementation, schema or remote changes yet.

## Baseline evidence

- `dotnet build server/BrewBotApp.slnx -c Release -m`: exit 0, zero warnings/errors, 15.50s.
- Independent projects ran concurrently with Release/net10.0, `--no-build --no-restore`,
  `--logger trx`, `-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`:
  - `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj`:
    exit 0, 134 passed, zero failed/skipped.
  - `dotnet test server/tests/BrewBotApp.Postgres.IntegrationTests/BrewBotApp.Postgres.IntegrationTests.csproj`
    `--filter FullyQualifiedName~InventoryRepositoryDatabaseTests`: exit 0, 4 passed, zero failed/skipped.
- Actual logical processors and each worker Environment.ProcessorCount: 16. Concurrent test/cleanup
  elapsed 24.31s. Existing collection locks preserved.
- PostgreSQL used existing owned-database harness and valid root environment file through
  BREWBOT_TEST_ENV_FILE; no connection value printed or copied. Unique run ID and runner
  PID/start ticks supplied. Fresh Npgsql tests, no fallback.
- finally invoked `dotnet server/tests/BrewBotApp.TestSupport/bin/Release/net10.0/BrewBotApp.TestSupport.dll`
  `cleanup --report .artifacts/application-inventory/baseline/cleanup.json`: exit 0.
  Cleanup report inspected before removing raw evidence; no cleanup failures.

Baseline is proof of starting state only. New Application and SQL behavior require implementation
and independent acceptance. Raw baseline logs/TRX/cleanup report removed after durable summary;
ignored execution ledger retained until feature acceptance. No running baseline commands remain.

Codex self-reviewed plan against approved design: exact types, trusted identity, common only for
all stock, top-root grouping, units, pagination, projection/query counts and failure behavior covered.
One bounded task includes source, tests, DI and scoped reusable runner. No extra reviewer agents.
