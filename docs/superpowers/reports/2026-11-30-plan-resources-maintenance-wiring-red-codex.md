# PREP-PLAN-RESOURCES-01F — test preparation and RED evidence

2026-11-30 Europe/Minsk. Primary checkout `D:\Projects\brewbotappfromscratch`, branch
`feat/application`, baseline `0fce0d288b55ae2cb010ffc15bab2f0940de959e`.
[Assigned plan](../plans/2026-11-30-plan-resources-maintenance-wiring.md)

Codex prepared tests for actual CLI routing, input rejection, precise updater selection and
options, disconnected batch selection, and exact full table set and grant scope. The new
signatures compile with Legacy/no-op scaffolds. Existing production dispatch still uses the
Legacy handler. The changed plan-detail assertions use the validated manifest fingerprint to
select one of two exact ID sequences at each affected revision.

An initial compile attempt failed with CS0411 on enumeration of Npgsql batch commands. Codex
used the existing typed-cast pattern from the accepted batch tests and rebuilt. The compilation
error was a test setup issue and is excluded from the RED counts below.

## Verified commands and results

16 logical processors. Release/net10.0. Bare `-m` for the build. Two test projects started
concurrently after the build with VSTest and xUnit run setting limits both `0`.

| Command | Exit | Wall time |
| --- | ---: | ---: |
| `dotnet tool restore` | 0 | 0.371 s |
| `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | 0 | 19.061 s |
| `dotnet csharpier format .` | 0 | 1.255 s |
| `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | 0 | 22.392 s |
| `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` | 0 | 4.671 s |
| Disconnected Infrastructure RED below | 1 | 3.517 s |
| Existing-profile, SELECT-only `plans.detail` below | 0 | 20.873 s |

The final build emitted zero warnings and errors. The TRX reports 16 Infrastructure test cases,
seven expected failures, nine passing controls and zero skips. The new command returns usage
instead of reaching the registry guard. Three valid invocations return `2` instead of forwarding
options and returning `0`. Resource composition obtains 48 Legacy commands instead of 28,
18 Legacy lock tables instead of 22, and Legacy grants instead of the four resource grants.
The existing CLI, Legacy composition, and invalid-argument controls passed.

All 10 existing `plans.detail` cases passed, with zero skips. The run used real PostgreSQL
through the current `brew-plan-v1` fixture and 14-step SELECT-only preflight (10203 ms).
Both process-local environment file selectors pointed to the ignored root `.env.get-tests.local`.
There were no configured connection, generation or profile overrides. This verifies the old
profile's exact expectations. The new profile branch requires the later approved fixture update.

```powershell
$results = '.artifacts/plan-resources-maintenance-wiring-red/verified'
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj `
  -c Release -f net10.0 --no-build --no-restore `
  --filter 'FullyQualifiedName~BrewPlanResourcesMaintenanceWiringTests' `
  --logger 'trx;LogFileName=red.trx' --results-directory $results `
  -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test server/tests/BrewBotApp.Get.IntegrationTests/BrewBotApp.Get.IntegrationTests.csproj `
  -c Release -f net10.0 --no-build --no-restore --filter 'GetScenario=plans.detail' `
  --logger 'trx;LogFileName=old-profile-get.trx' --results-directory $results `
  -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

## Frozen paths and cleanup

| File | SHA-256 |
| --- | --- |
| `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewPlanResourcesMaintenanceWiringTests.cs` | `24f0bb574ae5436f69f2a18e6edccbe41de82adddc49fc60745f3e6371f37f98` |
| `server/tests/BrewBotApp.Get.IntegrationTests/Queries/BrewPlanDetailReadTests.cs` | `f56f376d08d2ff35a03e18292f2d75083113848c720eef7c15184bad82381503` |

Retained raw build and test evidence in the ignored step directory for independent acceptance.
The disconnected tests created no synthetic roots or settings files. The read-only test fixture
disposed its sessions. No fixture maintenance, admin connection, schema or ACL work, broader
GET checks or mutating suites were run. All preparation commands and source writes have stopped.
