# PREP-PLAN-GET-01C correction 1 — independent RED

Codex wrote regression tests from the accepted current-source/exact-profile/legacy-generator
requirements after both independent two-day reviewers stopped. No implementation fixes were made.

Initial isolated pure generator reproduction changed a copied baseline source and copied migration
file independently. Both current candidate fingerprints stayed identical, while table/schema hashes
and migration IDs stayed unchanged. Actual protected sources and the database were not modified.

New tests: Infrastructure/Postgres `ReadFixtureSourceDriftTests.cs` (real pure generator in an owned
source/binary mirror) and `ReadFixtureProfileEnvironmentTests.cs` (synthetic identity file, process
values restored in finally, nonparallel collection). Candidate eight-file drift and two exact profile
controls pass. Baseline/migration source drift, five malformed process values, three malformed quoted
file values and legacy baseline explicit filename fail for the expected observable behavior.

Exact commands from the primary checkout:

```powershell
dotnet csharpier format server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ReadFixtureSourceDriftTests.cs server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ReadFixtureProfileEnvironmentTests.cs
dotnet build server/BrewBotApp.slnx -c Release --no-restore -m
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --no-restore --filter 'FullyQualifiedName~ReadFixtureSourceDriftTests|FullyQualifiedName~ReadFixtureProfileEnvironmentTests' --logger 'trx;LogFileName=source-settings-red.trx' --results-directory .artifacts/read-fixture-profiles/codex-c1-red -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

Build exit0, 0 warnings/errors, reported build7.04s (combined format/build host9.819s).
Test exit1: **14 discovered, 11 behavioral failures, 3 pass, 0 skipped**; host7.618s, test duration4s.
Available logical processors16; VSTest/xUnit both0. Failures are equal before/after source hashes,
no exception for invalid configuration and generator exit1 for a formerly valid baseline output path.
No compile/setup/configuration failure or zero-test run was counted as RED.

Temporary evidence: `.artifacts/read-fixture-profiles/codex-c1-red/source-settings-red.trx` and
`codex-source-drift-78a344f3bc4340aa82e3b142046f55e6/result.json` plus its isolated mirror. Retained
until these failures are resolved; mirror test resources cleaned themselves. The initial `pwsh`
invocation was unavailable and did not execute; the successful reproduction used Windows PowerShell.

No DB connection/mutation, actual environment-file inspection, migration/source mutation, cleanup
of existing databases or source implementation edit. All Codex commands and writes stopped before
the correction handoff. Existing user changes remain excluded.

## Codex acceptance amendment — Windows protected filename casing

Security review's stopped C1 recheck identified case-sensitive baseline protected-name checks.
Codex added four independent cases to its source-drift regression class after all writers/reviewers
stopped. Exact lowercase protected names are controls; uppercase aliases must also reject because
Windows filesystem names are case-insensitive. Tests operate only on owned marker files/mirrors.

After CSharpier and `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` (exit0,0W0E),
actual command `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~Baseline_generator_cannot_overwrite_protected_assets_using_filename_casing' --logger 'trx;LogFileName=manifest-case-red.trx' --results-directory .artifacts/read-fixture-profiles/codex-c1-case-red -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
returned exit1: 4 discovered, 2 expected failures (uppercase generator exit0 and overwrite),
2 controls pass,0 skipped. CPU16, build3.24s, test2s. Codex then made the permitted trivial fix:
the two protected-name comparisons use OrdinalIgnoreCase. No expectations were weakened; frozen
test hash amendment records added coverage. Program is outside candidate source closure, so this
fix does not invalidate the regenerated candidate fingerprint. Fresh full gates follow the edit.
