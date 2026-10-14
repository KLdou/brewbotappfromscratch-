# PREP-PLAN-GET-01C-C1 — current source drift and exact profile selection

Executor: Luna/native (`gpt-6-luna`, high), session `31577e17-e018-4467-8223-3612192a31a8`.
Checkout: primary `feat/application`, baseline `eb1a1f9c68ffd071a2fdc9b4c47d88c12fe9219d`.
Correction round 1. Scope was limited to candidate current-source calculation, exact profile
environment/file values, and legacy baseline generator target compatibility. The separate evidence
junction and reusable log-redaction findings were left untouched.

## Changes

`BrewPlanReadFixtureProfile.CreateCurrentManifest` now calls the existing
`ReadDatabaseManifest.CreateCurrent` source computation with the accepted baseline fixture hash and
tables. It uses that computation's current migration-source and seven-file baseline fixture-source
hashes, then hashes the candidate's eight-file closure against the current baseline fixture-source
hash. Supplied migration IDs remain the current manifest IDs, while the checked-in candidate
snapshot remains an independent fixed expectation.

`ReadTestDatabaseSettings.Load` now selects the process value by presence, then the user value by
presence, preserving the selected bytes until the closed selector validates them. Whitespace and
padded IDs therefore reject instead of being discarded, trimmed or falling through. File parsing
preserves whitespace inside quotes for the profile key; a malformed file value still rejects even
when a valid process override is present. Existing normalization for connection and generation
settings remains.

The pure generator again accepts an arbitrary explicit output basename for the baseline profile.
Candidate generation still requires `brew-plan-fixtures.manifest.json`; baseline generation refuses
the candidate and predecessor asset names. The candidate manifest was regenerated after formatting
and the intermediate TestSupport build.

Only assigned source files were edited: `BrewPlanReadFixtureProfile.cs`,
`ReadTestDatabaseSettings.cs`, the pure `generate-manifest` branch in `Program.cs`, and the candidate
manifest asset. No code, tests, settings, database state, protected baseline files, or unrelated
review findings were changed.

## Verification

Actual available logical processors: 16. Intermediate TestSupport build succeeded with 0 warnings
and 0 errors; the pure candidate generator exited 0 and wrote only the candidate asset. The two new
regression classes first ran in isolation and passed 14/14, 0 skipped (host wall time 9.803 s).
Those cases cover current baseline-file drift, current migration-source drift, candidate closure
drift, five nonexact process-profile values, exact process selections, three malformed quoted file
values under a valid override, and the legacy custom baseline output path.

Final pipeline after source and asset edits, all exit 0:

| Command | Host elapsed | Result |
| --- | ---: | --- |
| `dotnet tool restore` | 1.122 s | Pinned tools restored |
| `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | 19.732 s | Clean |
| `dotnet csharpier format .` | 1.890 s | 412 files checked; no further source changes |
| `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | 21.676 s | 412 files checked, clean |
| `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` | 2.539 s host / 1.41 s build | 0 warnings, 0 errors |

Independent Release/net10.0 test projects ran concurrently with `--no-build --no-restore` and
`-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`:

- Infrastructure selection: 365 discovered, 365 passed, 0 failed, 0 skipped; host wall time 10.332 s (reported test duration 7 s). The exact filter was `FullyQualifiedName~ReadFixtureProfileTests|FullyQualifiedName~BrewPlanFixtureProjectionTests|FullyQualifiedName~ReadTestDatabaseSettingsTests|FullyQualifiedName~ReadDatabaseManifestTests|FullyQualifiedName~ReadRegistryPathTests|FullyQualifiedName~BrewPlanFixtureProfileDataTests|FullyQualifiedName~BrewPlanFixtureCoreTests|FullyQualifiedName~RecipeReadFixtureTests|FullyQualifiedName~EquipmentReadFixtureTests|FullyQualifiedName~UnifiedReadFixtureTests|FullyQualifiedName~ReadFixtureSourceDriftTests|FullyQualifiedName~ReadFixtureProfileEnvironmentTests`.
- GET selection: 65 discovered, 65 passed, 0 failed, 0 skipped; host wall time 14.783 s (reported test duration 11 s). The exact filter was `GetScenario=inventory.summary|GetScenario=inventory.detailed|GetScenario=inventory.packages|GetScenario=inventory.reservations|GetScenario=canonical.search|GetScenario=recipes.list|GetScenario=recipes.detail|GetScenario=equipment.list|GetScenario=equipment.detail|GetScenario=fixture.profile`. This used the existing persistent read-only reader.

The source-drift tests ran the real pure generator in owned mirrors and changed copied source bytes
only; the environment tests used synthetic settings and restored process environment values in
`finally`. No admin or disposable database path was used. All 18 protected/frozen hashes listed in
`.agent-exchange/native-task.json` matched. `git diff --check` reported no findings.

Final commands, in order: `dotnet tool restore`; `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`; `dotnet csharpier format .`; `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1`; `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m`; then the exact Infrastructure command was `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~ReadFixtureProfileTests|FullyQualifiedName~BrewPlanFixtureProjectionTests|FullyQualifiedName~ReadTestDatabaseSettingsTests|FullyQualifiedName~ReadDatabaseManifestTests|FullyQualifiedName~ReadRegistryPathTests|FullyQualifiedName~BrewPlanFixtureProfileDataTests|FullyQualifiedName~BrewPlanFixtureCoreTests|FullyQualifiedName~RecipeReadFixtureTests|FullyQualifiedName~EquipmentReadFixtureTests|FullyQualifiedName~UnifiedReadFixtureTests|FullyQualifiedName~ReadFixtureSourceDriftTests|FullyQualifiedName~ReadFixtureProfileEnvironmentTests' --logger 'trx;LogFileName=c1-final-infrastructure.trx' --results-directory '.artifacts/read-fixture-profiles/c1-luna-1083be8cf20947fdb4a1e2f73a03d31b' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`; and the exact GET command was `dotnet test server/tests/BrewBotApp.Get.IntegrationTests/BrewBotApp.Get.IntegrationTests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'GetScenario=inventory.summary|GetScenario=inventory.detailed|GetScenario=inventory.packages|GetScenario=inventory.reservations|GetScenario=canonical.search|GetScenario=recipes.list|GetScenario=recipes.detail|GetScenario=equipment.list|GetScenario=equipment.detail|GetScenario=fixture.profile' --logger 'trx;LogFileName=c1-final-get.trx' --results-directory '.artifacts/read-fixture-profiles/c1-luna-1083be8cf20947fdb4a1e2f73a03d31b' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.

## Limits and cleanup

The candidate full live materialization and 18-table hash proof remain deferred until a separately
authorized candidate database step. No provisioning, refresh, migration, seed, grant, database
creation/drop, pool cleanup, mutating suite or round-trip suite ran. The baseline GET database,
reader role, settings and registry state were preserved.

Retained three TRX files in
`.artifacts/read-fixture-profiles/c1-luna-1083be8cf20947fdb4a1e2f73a03d31b/` for root's independent
acceptance and review: the isolated 14-case regression run and the final Infrastructure/GET
selections. Both test-owned environment/source mirrors removed their temporary resources. No other
step-owned temp files were retained or cleanup failures observed. Shared build output, original C
evidence, other task artifacts and persistent database resources were left untouched.

All implementation writes and verification commands are stopped. No commit, merge or push was
performed.
