# PREP-PLAN-RESOURCES-01E — Codex RED evidence

2026-11-30 Europe/Minsk. Primary checkout `D:\Projects\brewbotappfromscratch`, branch
`feat/application`, baseline `7deea3cc4353167070cff0cd0da9dc2eb73e2589`.
[Assigned plan](../plans/2026-10-15-plan-resources-transition-recovery.md)

The existing scaffold delegates to the accepted Legacy transition. Codex reconciled the two
prepared test suites with the approved resource profile and added separate exact baseline and
candidate checks, a valid 28-row control for per-command rejection, and byte-level settings
checks for quoting, key case, whitespace, BOM and line endings. The tests also check missing,
incorrect and duplicate profile keys. Updater and CLI remain outside this assignment.

## Commands and results

16 available logical processors. Release/net10.0 build with bare `-m`. VSTest and xUnit
maximum parallelism both set to `0` by the run settings. Wall times were measured per command.

| Command | Exit | Wall time |
| --- | ---: | ---: |
| `dotnet tool restore` | 0 | 0.402 s |
| `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | 0 | 26.338 s |
| `dotnet csharpier format .` | 0 | 1.550 s |
| `powershell -NoProfile -File scripts/check-code-style.ps1` | 0 | 21.682 s |
| `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` | 0 | 20.268 s |
| Focused Infrastructure test run below | 1 | 26.138 s |

The build reported zero warnings and zero errors. The test run produced 142 results in the TRX,
with 23 expected failures, 119 passes and zero skips.

```powershell
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj `
  -c Release -f net10.0 --no-build --no-restore `
  --filter 'FullyQualifiedName~BrewPlanResourcesTransitionTests|FullyQualifiedName~BrewPlanResourcesRecoveryTests|FullyQualifiedName~BrewPlanFixtureMaintenanceGuardTests|FullyQualifiedName~BrewPlanFixtureRecoveryStoreTests|FullyQualifiedName~BrewPlanFixtureMaintenanceExtraTests|FullyQualifiedName~BrewPlanFixtureReaderGateTests' `
  --logger 'trx;LogFileName=transition-recovery-red.trx' `
  --results-directory .artifacts/plan-resources-transition-recovery-red `
  -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

| Test class | Passed | Failed |
| --- | ---: | ---: |
| BrewPlanResourcesTransitionTests | 32 | 10 |
| BrewPlanResourcesRecoveryTests | 2 | 13 |
| BrewPlanFixtureMaintenanceGuardTests | 48 | 0 |
| BrewPlanFixtureRecoveryStoreTests | 25 | 0 |
| BrewPlanFixtureMaintenanceExtraTests | 3 | 0 |
| BrewPlanFixtureReaderGateTests | 9 | 0 |

The transition tests show the Legacy source profile returned in place of `brew-plan-v1`, the
exact 18-table resource source manifest rejected against the 16-table Legacy source, the two
22-table resource states rejected, and the Legacy 48-command rule still applied. Recovery tests
show resource preimages rejected against Legacy settings, a missing explicit profile accepted,
and a valid Legacy marker accepted through the Resources store. Resource publication, rollback,
foreign-metadata and completion checks depend on successful resource preparation and currently
stop at that behavioral gate. The duplicate and wrong profile controls already reject their inputs.

## Frozen tests and cleanup

SHA-256 of the final source files under `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/`:

| File | SHA-256 |
| --- | --- |
| `BrewPlanResourcesTransitionTests.cs` | `4a555205dfc6d8be9c79605a2d74df722ecb6c221a129a5f3441fd2d409509da` |
| `BrewPlanResourcesRecoveryTests.cs` | `857574d20dfaa764de1bd06c82ec7558d27e8ca4bf5d2be591830f04dd2ce218` |

Synthetic recovery test roots were disposed. Codex verified and removed the empty test-owned
parent from the Release test output. Raw logs and TRX remain under
`.artifacts/plan-resources-transition-recovery-red/` until independent acceptance. Shared build
outputs and previously retained artifacts were preserved. All preparation commands and writes
stopped before handoff.

The targeted integration policy selects zero integration tests for this change to guards and
synthetic-file recovery. Positive verification of the live resource profile is deferred to the
separately approved maintenance operation. No database connections or changes were made.
