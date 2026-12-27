# P2-GET-ANALYSIS-PROFILE-CHECK Report (Antigravity)

- **Task:** `P2-GET-ANALYSIS-PROFILE-CHECK` (session `cc8ffed1-c995-4960-a96a-1085f478f736`, base `1677d52`)
- **Environment:** Windows 10 (build 26100), .NET SDK `10.0.401`, `16` logical CPUs; tests run with `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` (4 test suites concurrently after final Release build).
- **Evidence root:** `.artifacts/profile-check-597/` (logs and unique TRX per run, retained for Codex acceptance).

## Changed files
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ActualResultFixtureMismatch.cs` (+75/-1): added exact ordinal `session-analysis-v1` -> `inventory-history-v1` mapping in `ResolveUnselectedProfile` (all 7 existing mappings preserved) and private directional `IsExpectedSessionAnalysisRefusal` in `IsExpectedRefusal`. Verifies both passed manifests match pinned `session-analysis-v1` and `inventory-history-v1` manifests via `Matches(...)`, verifies differing schema and fixture hashes, and accepts only exact `InvalidOperationException` matching `Structural schema hash mismatch: expected '<inv>', live '<ses>'.`. `IsExpectedPairRefusal` remains restricted to `inventory-history-v1` <-> `actual-results-v1`.
- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ActualResultFixtureMismatchTests.cs` (+269): added behavioral unit tests covering the new mapping, case drift rejection, exact directional mismatch acceptance, and rejection of swapped direction, `IsExpectedPairRefusal`, `actual-results-v1`/unrelated profiles, modified/swapped/null manifests, arbitrary/subclass exceptions, foreign/swapped hashes, DML/ownership/privilege/drift/generic messages.
- `server/tests/BrewBotApp.Get.IntegrationTests/Queries/ReadFixtureProfileReadTests.cs`: unchanged (not needed; already validates live identity, schema/fixture hashes, connection string non-leak, and delegates to `ActualResultFixtureMismatch`).

## Behavioral RED (before implementation)
- Build: `dotnet build server/BrewBotApp.slnx -c Release -m` -> exit `0`, `8620 ms` (`.artifacts/profile-check-597/red/build.log`)
- RED: `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --filter FullyQualifiedName~ActualResultFixtureMismatchTests --logger trx --results-directory .artifacts/profile-check-597/red/trx -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` -> failed, 47/2/0 (49 total), `7073 ms`, exit `1` (`.artifacts/profile-check-597/red/test.log`)
  - First failure: `ResolveUnselectedProfile_maps_session_analysis_to_inventory_history` (`InvalidOperationException: The active read fixture profile is unsupported.`).
  - Second failure: `IsExpectedRefusal_accepts_exact_directional_schema_mismatch_for_session_analysis_against_inventory_history` (`Assert.True()` expected `True`, actual `False`).

## Style, build, and GREEN gates
- `dotnet tool restore` -> exit `0`, `492 ms` (`tool-restore.log`)
- `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` -> exit `0`, `33153 ms` (`format-style.log`)
- `dotnet csharpier format .` -> exit `0`, `1588 ms` (`csharpier.log`)
- `./scripts/check-code-style.ps1` -> exit `0`, `40110 ms` (`check-style.log`)
- `git diff --check` -> exit `0`, `76 ms` (`diff-check.log`)
- `git status --short` -> exit `0` (`git-status.log`; only the 2 scoped test files modified alongside pre-existing untracked docs/assets)
- `dotnet build server/BrewBotApp.slnx -c Release -m` -> exit `0`, `8750 ms` (`final-build.log`)
- `Application.Tests` (`--no-build`, Release, TRX `app/trx`) -> passed, 1266/0/0 (1266 executed), `5675 ms`, exit `0`
- `Infrastructure.Tests` (`--no-build`, Release, TRX `infra/trx`) -> passed, 3131/0/0 (3131 executed; `ActualResultFixtureMismatchTests` subset 49/49), `199465 ms`, exit `0`
- `GET fixture.profile` on **B** (child-only `BREWBOT_TEST_READ_ENV_FILE=...\.artifacts\persistent-get-databases\session-analysis-v1\.env.get-tests.local`, TRX `get-b/trx`) -> passed, 6/0/0 (6 executed), `19142 ms`, exit `0`
- `GET fixture.profile` on **A** (child-only `BREWBOT_TEST_READ_ENV_FILE=...\.env.get-tests.local`, TRX `get-a/trx`) -> passed, 6/0/0 (6 executed), `17926 ms`, exit `0`

## Cleanup, limitations, and unselected checks
- No production code, validator, profile, manifest, DB, seed, grant, environment file, or Git commit was modified. No admin access, provisioning, switching, or commits performed.
- Retained `.artifacts/profile-check-597/` (logs and 5 TRX files) for Codex independent acceptance; no temp files created outside `.artifacts/`.
- Limitation: `session-analysis-v1` and `actual-results-v1` share structural schema hash `3cce0145666383339f90eefd5e4266f2b385e8a3d33473395fb3e5e1f7a07ba8`, so `session-analysis-v1` is compared only directionally against pinned `inventory-history-v1` (`599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b`).
- Unselected/deferred: all other GET scenarios (including BRE-12 reference fallback) and any mutating/round-trip suites were intentionally not run per task plan.
- **All task commands and writes have stopped.**

## Codex independent acceptance — REVIEWING 600

Reviewed both diffs and five executor TRX files including behavioral RED (47/2/0).
Confirmed pinned directional refusal without changing the validator or the previous mappings.
Tool restore, style diagnostics, CSharpier, style script, diff check and Release -m build
(2.49s) exit 0. 16 CPUs, four concurrent Release --no-build jobs, both parallel settings 0:
- Application PASS 1266/0/0, 4.32s, exit 0.
- Infrastructure PASS 3131/0/0, 209.96s, exit 0.
- GET fixture.profile A PASS 6/0/0, 14.14s, exit 0.
- GET fixture.profile B PASS 6/0/0, 14.84s, exit 0.

Removed verified temporary logs/TRX for 597, 600, provisioning 596 and resolved GET failure
00f6efb00413496f947d5545724cf750. Persistent readers retained; no switch or write suites.
