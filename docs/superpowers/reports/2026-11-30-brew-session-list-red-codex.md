# Brew session list RED report

Codex preparation for `APP-BREW-GET-01A` on `feat/application` at `bdad89a68b36b38d36c2f7bec884c3a9d35c5987`, 2026-11-30. The [implementation plan](../plans/2026-11-30-brew-session-list.md) records the contract and exact ownership. Both compilable implementation scaffolds return `InvalidData`. The expected values for the six PostgreSQL tests were derived from the reviewed five session rows and asserted as independent constants. The stored session names in those fixtures are all null. Ordering under tied times is verified through the returned IDs and the SELECT's explicit sort.

## Evidence

16 logical processors. Pure and GET tests ran concurrently after the same .NET 10.0.401 Release build, with `MaxCpuCount=0` and `MaxParallelThreads=0`.

| Gate | Result |
| --- | --- |
| `dotnet tool restore` and `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | Exit 0 |
| `dotnet csharpier format .` and `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | Exit 0. Checked 508 files. The final style check took 24.97 s |
| `dotnet build server/BrewBotApp.slnx -c Release -m` | Exit 0, no warnings or errors, 18.00 s wall time |
| Application `BrewSessionQueriesTests` | Exit 1, 11 expected failures, 0 passed, 0 skipped, 3.72 s wall time. Assertions saw the scaffold result in place of cancellation, authentication, first-field validation or a repository result |
| Infrastructure `BrewSessionRegistrationTests` | Exit 0, 1 passed, 0 skipped, 4.48 s wall time. Both DI registrations resolve in the expected scope |
| PostgreSQL `sessions.list`, `plans.list`, `plans.detail` | Exit 1, 6 expected failures, 16 passed, 0 skipped, 13.41 s wall time via VSTest. The 5 list scenarios received the scaffold `InvalidData`; the invalid plan test received `InvalidData` in place of `InvalidRequest/BrewPlanId`. All prior plan GET cases passed |

The `verify-get-queries.ps1 -Scenarios 'sessions.list,plans.list,plans.detail' -EnvFile .env.get-tests.local -NoBuild` wrapper discovered and executed the scenarios. Windows PowerShell 5.1 surfaced the first expected xUnit failure on stderr as a terminating `NativeCommandError` before the wrapper summary. The direct VSTest run completed and its TRX recorded all 22 results. The same persistent GET fixture performed its Npgsql SELECT-only identity, schema, reader ACL and `brew-plan-resources-v1` preflight. The process reader environment used the exact `.env.get-tests.local` file with no connection, generation or fixture profile overrides. There were no fixture updates or mutating tests.

```powershell
dotnet test server/tests/BrewBotApp.Application.Tests -c Release --no-build --no-restore --filter 'FullyQualifiedName~BrewSessionQueriesTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test server/tests/BrewBotApp.Infrastructure.Tests -c Release --no-build --no-restore --filter 'FullyQualifiedName~BrewSessionRegistrationTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
$env:BREWBOT_TEST_READ_ENV_FILE = (Resolve-Path -LiteralPath '.env.get-tests.local').Path
$env:BREWBOT_TEST_GET_ENV_FILE = $env:BREWBOT_TEST_READ_ENV_FILE
dotnet test server/tests/BrewBotApp.Get.IntegrationTests -c Release --no-build --no-restore --filter 'GetScenario=sessions.list|GetScenario=plans.list|GetScenario=plans.detail' --results-directory .artifacts/brew-session-list-codex-red --logger 'trx;LogFileName=postgres.trx' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

All Codex preparation commands and source writes stopped before publication. RED evidence is kept for acceptance under `.artifacts/brew-session-list-codex-red/` and `.artifacts/get-verification/5780c8c65fb64935a13a5b3121c37b0f/`. The first exact-string profile check was tightened to parse the quoted value, with no settings edits. The staged index was empty and the existing unrelated working-tree changes were preserved.
