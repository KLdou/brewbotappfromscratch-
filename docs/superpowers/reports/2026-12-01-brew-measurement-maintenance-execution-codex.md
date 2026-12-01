# Brew measurement persistent GET fixture rollout

On 2026-12-01 Europe/Minsk, Codex applied the user-authorized transition from `brew-session-detail-v1` to `brew-measurement-v1` on the owned persistent GET PostgreSQL database. Maintenance used the reviewed implementation at `e4147a34c186427c54c173f2108dd1ce65835dfc` on `feat/application`. The Antigravity file task was already `DONE` at sequence 167. [Maintenance acceptance](2026-12-01-brew-measurement-maintenance-acceptance-codex.md) · [Runbook](../../../server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewMeasurementMaintenance.md)

## Rollout preparation

The existing `plans.detail` assertions recognized the fixture digests through session detail. The new profile preserves the plan resource rows, and three tests use the digest to determine which ingredients to expect. A disconnected probe compiled the existing switch and verified that the candidate hash was refused after the older and unknown-hash controls passed. Codex added the exact reviewed measurement digest to the existing resources branch. The same probe then accepted the candidate while preserving all four control outcomes. [Test adjustment](../../../server/tests/BrewBotApp.Get.IntegrationTests/Queries/BrewPlanDetailReadTests.cs)

The precheck verified the selected commit, absent STOP and recovery markers, a fresh evidence directory, matching reader settings and pinned OIDs, and the unique Ready registry entry among 20 entries. The source fixture SHA-256 was `60d0ce8119aa3a02241e1a0522ab97671d063191c421dd72cbe7aee451c42b6c`.

| Build gate | Result |
| --- | --- |
| `dotnet tool restore` | Exit 0, 0.456 s |
| `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | Exit 0, 18.329 s |
| `dotnet csharpier format server` | Exit 0, 1.273 s |
| `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | Exit 1, 24.615 s, 160 formatting findings confined to the independent `Calculators/` project |
| Solution diagnostics with `--verify-no-changes` | Exit 0, 17.878 s |
| `dotnet csharpier check server` | Exit 0, 2.501 s |
| `dotnet build server/BrewBotApp.slnx -c Release -m` | Exit 0, 14.180 s, zero warnings or errors |

## Transition

```powershell
dotnet exec server/tests/BrewBotApp.TestSupport/bin/Release/net10.0/BrewBotApp.TestSupport.dll `
  update-brew-measurement-get-fixtures --settings-file .env.get-tests.local --env-file .env `
  --evidence-directory .artifacts/brew-plan-fixtures-01/20261201-codex-brew-measurement-maintenance
```

The command exited 0 in 9.894 s and reported `recovered=False`. The transaction locked the 29 candidate tables, required one affected row for each of the 51 batch commands, and verified the full candidate digest and the four SELECT-only table grants. The command proved the source and candidate on fresh reader connections with 14-step SELECT-only preflights of 6759 ms and 558 ms. No recovery marker remained.

The active fixture SHA-256 is `ea1ea896af7f25f9d47515c43242a37ed977830c007d7d662713ed9ab89ee53a`. The schema SHA-256 is `599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b`. The database and reader OIDs stayed at `22994392` and `22994391`. Independent byte checks confirmed that each published file matched its after image and that the only settings edit was the profile value. The journal and registry changed only the target fixture hash, with all 20 registry entries in their original order.

## Read-only verification

The new active profile changes the shared PostgreSQL reader preflight for all 15 catalogued GET scenarios, so the run selected all 15. The runner loaded the published settings without ambient connection, generation or profile overrides. It used SDK 10.0.401, Release / `net10.0`, 16 logical processors in both host and worker, and `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`. [Targeted integration policy](../../decisions/2026-10-11-targeted-integration-tests.md)

```powershell
$catalog = Get-Content -Raw artifacts/reusable/get-test-scenarios.json | ConvertFrom-Json
$scenarios = $catalog.scenarios.PSObject.Properties.Name -join ','
powershell -NoProfile -NonInteractive -File artifacts/reusable/verify-get-queries.ps1 `
  -Scenarios $scenarios -ReadEnvFile .env.get-tests.local -Configuration Release -NoBuild
```

All 104 catalogued tests passed with no missing coverage, including the 10 plan detail cases and four profile rejection controls. Codex verified every method name and outcome against the catalog in the TRX. Discovery took 2.529 s, tests took 16.324 s and wall time was 21.005 s. The TRX recorded 14 positive reader preflights between 7486 and 7515 ms. Its SHA-256 was `a21ac89eb0ba1a6775036f12d81b833cdc74fbc49bb92cf99c7309ba62ba5a4e`. The published metadata retained the verified hashes throughout the GET run. Live fault injection and mutating or round-trip integration suites were outside this rollout.

## Cleanup

Codex removed the disconnected probe and its build outputs, the six before and after images, and the operation's logs and results. The ignored operation checkpoint retains the six image hashes, timing, coverage and TRX digest. The persistent database and its published settings, journal and registry remain in use. All commands finished and cleanup succeeded. `git diff --check` passed.
