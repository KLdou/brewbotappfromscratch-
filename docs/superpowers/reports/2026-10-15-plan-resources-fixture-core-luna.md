# PREP-PLAN-RESOURCES-01A implementation report

## Assignment and scope

Implemented the disconnected saved-plan resource fixture candidate and scalar encoders on
`feat/application` in the primary checkout. No application/client queries, profile registration,
schema/dependency changes, migrations, SQL, database access, maintenance operations or GET tests
were performed. No commit, push or merge was made.

## Changed files

- `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewPlanResourcesFixtureData.cs`
- `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewPlanResourcesFixtureCore.md`
- `docs/superpowers/reports/2026-10-15-plan-resources-fixture-core-luna.md`

No optional additional tests were added. Codex-owned frozen tests and fixture IDs were not edited.

## Implementation

Added fresh-row factories for the exact 28 candidate rows: eight equipment snapshots, two water
profiles, eight water groups, five saved treatment ingredients and five addition links. Rows use
accepted IDs, plans, revisions and owners. Saved unknown values remain null, distinct from known
zero values; new snapshots retain the specified timestamps and independent saved values.

Added the equipment, water-profile, water-group and water-addition scalar encoders in EF physical
column order. Ingredient manifest rows reuse the accepted 31-field ingredient encoder. The
additional manifests contain exactly the five new tables, sorted ordinally by table name, and hash
only the new fixture rows sorted by ID and joined by newline without a trailing newline.

## Verification

Initial pre-edit checks: `.agent-exchange/native-task.json` matched task
`PREP-PLAN-RESOURCES-01A`, session `31577e17-e018-4467-8223-3612192a31a8`, executor Luna,
model `gpt-6-luna`, high reasoning, state `RUNNING`; `.agent-exchange/STOP` was absent. All 104
protected-file hashes and both frozen-file hashes matched the task record. Current branch was
`feat/application`.

Available logical processors: **16**. Test concurrency settings: `RunConfiguration.MaxCpuCount=0`
and `xUnit.MaxParallelThreads=0`.

| Command | Result | Elapsed |
| --- | --- | ---: |
| `dotnet tool restore` | Exit 0; dotnet-ef 10.0.12 and CSharpier 1.3.0 restored | 0.840 s |
| `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | Exit 0 | 17.939 s |
| `dotnet csharpier format .` | Exit 0; formatted 463 files | 1.309 s |
| `scripts/check-code-style.ps1` | Exit 0; checked 463 files | 20.551 s |
| `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` | Exit 0; 0 warnings, 0 errors | 4.369 s |
| `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --framework net10.0 --no-build --no-restore --filter 'FullyQualifiedName~BrewPlanResourcesFixtureCoreTests|FullyQualifiedName~BrewPlanFixtureCoreTests' --results-directory .artifacts/plan-resources-core-luna --logger 'trx;LogFileName=fixture-core.trx' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | Exit 0; 458 passed, 0 failed, 0 skipped; test duration 5 s | 8.032 s |
| `git diff --check` | Exit 0 | — |

After verification, all 104 protected-file hashes and both frozen-file hashes still matched. No
database or integration gate was selected or claimed; physical PostgreSQL catalog, insert and ACL
verification remain pending their separately approved step.

## Cleanup and handoff

The test TRX was written under `.artifacts/plan-resources-core-luna/`. An attempt to remove this
step-owned directory was rejected by the automatic command policy. It remains as test evidence;
no alternate cleanup method was attempted. Other existing artifact directories were untouched.

All implementation and verification commands have stopped. No further writes or commands are
running for this assignment.
