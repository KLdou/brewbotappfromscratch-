# APP-PLAN-GET-02 — resource query behavioral RED

2026-11-30 Europe/Minsk. Codex preparation on `feat/application` in the primary checkout,
baseline `609b5650fa578ae1fd79ddcf995f3a0689227e8b`. The existing PostgreSQL test reader has
the approved `brew-plan-resources-v1` profile. [Assignment and contracts](../plans/2026-11-30-brew-plan-resource-queries.md)

Codex defined the query and typed result contracts and added scoped registrations and compiling
scaffolds that return `NotFound`. The new tests exercise the service ordering and request
forwarding, the production composition, and exact equipment, water, and linked ingredient read
expectations. The GET tests use the existing persistent PostgreSQL fixture and trace production
SQL. `plans.resources` was added to the GET scenario catalogue and its eight method names were
checked against source.

## Verified build and tests

16 logical processors in host and GET worker. Release/net10.0. Bare `-m` build. Three project
test commands started concurrently with VSTest and xUnit limits `0`.

| Command or selection | Exit | Wall time | Result |
| --- | ---: | ---: | --- |
| `dotnet tool restore` | 0 | 0.372 s | Pinned tools restored |
| `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | 0 | 17.595 s | Success |
| `dotnet csharpier format .` | 0 | 1.183 s | Success |
| `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | 0 | 20.859 s | Success |
| `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` | 0 | 18.063 s | 0 warnings and errors |
| Application `FullyQualifiedName~BrewPlan` | 1 | 4.859 s | 8 expected failures, 28 passes, 0 skips |
| Infrastructure registration/mapper checks | 0 | 3.684 s | 8 passes, 0 skips |
| Selected PostgreSQL GET | 1 | 14.791 s | 8 expected failures, 16 passes, 0 skips |

Each test invocation used `dotnet test <project.csproj> -c Release -f net10.0 --no-build
--no-restore --filter <filter> --logger 'trx;LogFileName=<name>' --results-directory
.artifacts/brew-plan-resource-queries-red -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.
Filters and results files are listed below.

| Project | Filter | TRX |
| --- | --- | --- |
| `BrewBotApp.Application.Tests` | `FullyQualifiedName~BrewPlan` | `application-red.trx` |
| `BrewBotApp.Infrastructure.Tests` | `FullyQualifiedName~BrewPlanResourcesRegistrationTests\|FullyQualifiedName~BrewPlanResourcesReadGuardTests\|FullyQualifiedName~BrewPlanQueriesRegistrationTests\|FullyQualifiedName~BrewPlanIngredientIdentityMapperTests` | `infrastructure.trx` |
| `BrewBotApp.Get.IntegrationTests` | `GetScenario=plans.resources\|GetScenario=plans.list\|GetScenario=plans.detail` | `get-red.trx` |

The eight Application failures are cancellation not being thrown, wrong authentication and
input error results, and missing repository forwarding for successful and error results. The
eight new GET failures are six positive resource reads returning `NotFound`, the missing/foreign
selector check observing zero SQL, and the validation check receiving `NotFound` in place of its
typed error. Existing list and detail GET cases and scoped DI checks passed. There were no setup,
discovery or compilation failures. The reader preflight completed 14 SELECT-only steps in
6884–6885 ms on the configured `brew-plan-resources-v1` store. The GET process used both explicit
local file selectors with no conflicting process or user overrides. No admin connection,
maintenance, mutating integration suite, fixture or configuration changes were made.

## Frozen paths and handoff

The mailbox includes hashes for all 18 frozen files covering the query/result contracts,
registrations, tests and scenario catalogue. The matching snapshot is retained in the ignored
RED evidence directory as `frozen-test-and-contract-sha256.json`. The test hashes are listed here.

| Test file | SHA-256 |
| --- | --- |
| `BrewPlanResourcesQueriesTests.cs` | `0949e1146ad3b5f7b419f7ccb0062b4c8bf66172485bc80f4a9aeb9e169773a0` |
| `BrewPlanResourcesRegistrationTests.cs` | `307cd2757679bef77338ff780e747b592d8c37b9eea39b2665bc8147a81ae8a8` |
| `BrewPlanResourcesReadTests.cs` | `ddd72ec1c325b526db306aba0d9b7b39c67e6a48574f6e728655ff3763c44e40` |

Raw logs and TRX remain in the ignored RED directory for acceptance. Preparation created no
disposable database or test settings. All commands and source writes finished before handoff.
