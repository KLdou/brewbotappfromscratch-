# PREP-PLAN-RESOURCES-01F-C1 — independent review and correction RED

2026-11-30 Europe/Minsk. Primary checkout `D:\Projects\brewbotappfromscratch`, branch
`feat/application`, baseline `0fce0d288b55ae2cb010ffc15bab2f0940de959e`.
[Correction plan](../plans/2026-11-30-plan-resources-maintenance-wiring-c1.md)

Codex reviewed the stopped result and found the Resources-only new checks present on the
Legacy normal and locked recovery paths. This can reject a previously acceptable Legacy normal
state with a harmless pre-existing table SELECT under the historically idempotent GRANT. The
separate GPT-6.1 Sol review found table-only SELECT inspection misses column-level access in a
Resources baseline. This can accept a partial ACL before normal maintenance or when publishing
baseline recovery images. Context7 was unavailable. PostgreSQL 18 documents the relevant
distinction between table and column grants. [Official privilege functions](https://www.postgresql.org/docs/18/functions-info.html#FUNCTIONS-INFO-ACCESS-TABLE)

Before adding the correction tests, the separate Codex gate on the first result passed. Style
verification exited 0 in 23.596 s. The Release solution build with bare `-m` exited 0 in 1.935 s,
with zero warnings and errors. The original filtered Infrastructure suite had 487 passing tests
in 23.098 s. The concurrently selected `plans.detail` suite had 10 passing tests in 15.149 s,
with the 14-step SELECT-only preflight at 7832 ms on `brew-plan-v1`. Both had zero failures or
skips. The synthetic ACL cases below cover behavior missing from those gates.

## Correction RED

Codex added disconnected tests for Resources-only validation and exact baseline and candidate
ACL decisions. The compile scaffolds expose the first result's all-transition and table-only
decisions. The selected TRX confirms two expected failures, seven passes and zero skips. The
Legacy selection still returned `true` for the new checks, and the baseline accepted
`tableSelect=false` with `anyColumnSelect=true` instead of raising `InvalidOperationException`.
The valid baseline and candidate, wrong-state and non-SELECT rights controls behaved as expected.

16 logical processors. Release/net10.0, bare `-m`, VSTest and xUnit concurrency values `0`.

| Command | Exit | Wall time |
| --- | ---: | ---: |
| `dotnet tool restore` | 0 | 0.394 s |
| `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | 0 | 17.105 s |
| `dotnet csharpier format .` | 0 | 1.276 s |
| `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | 0 | 22.370 s |
| `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` | 0 | 7.111 s |
| Filtered ACL test command below | 1 | 3.247 s |

```powershell
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj `
  -c Release -f net10.0 --no-build --no-restore `
  --filter 'FullyQualifiedName~BrewPlanResourcesMaintenanceAclTests' `
  --logger 'trx;LogFileName=red.trx' `
  --results-directory .artifacts/plan-resources-maintenance-wiring-c1-red `
  -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

| Frozen file | SHA-256 |
| --- | --- |
| `BrewPlanResourcesMaintenanceWiringTests.cs` | `24f0bb574ae5436f69f2a18e6edccbe41de82adddc49fc60745f3e6371f37f98` |
| `BrewPlanDetailReadTests.cs` | `f56f376d08d2ff35a03e18292f2d75083113848c720eef7c15184bad82381503` |
| `BrewPlanResourcesMaintenanceAclTests.cs` | `36790a76239be80b778191564b303c585f62c7f4fc014b126056d67a6e624f7d` |
| `BrewPlanResourcesMaintenanceAdditionalTests.cs` | `5ea34f29e122eadc70c7fb46c318d965a4cac6e081437b81bdb33689ba5c3c37` |

Correction RED used disconnected tests with no database connections. Retained the raw evidence
for independent acceptance. All preparation commands and source writes stopped before handoff.
