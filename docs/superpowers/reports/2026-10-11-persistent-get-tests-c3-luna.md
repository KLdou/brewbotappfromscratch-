# TEST-GET-01-C3 — Luna final correction report

Date: 2026-10-11
Assignment: final correction round 3, `docs/superpowers/plans/2026-10-11-persistent-get-tests-c3.md`, against the stopped C2 source and independently reviewed defects. Branch: `feat/application`. No Refresh, fixture change, schema change, dependency change, commit, or worktree was used.

## Corrections

Registry changes are in `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadDatabaseRegistry.cs`. `SaveEntry` loads and validates all central/journal history before writing any journal bytes. Same-generation histories must agree on immutable names, server identity, nonce, hashes, creation time and any already-observed OIDs. OIDs may move from zero to observed values but cannot be cleared or replaced. Reconciliation rejects conflicting identity/stage histories and only resolves a valid forward transition. Ready and CleanedUp cannot regress; Failed only proceeds to CleanedUp. A verified early cleanup may record CleanedUp with zero OIDs.

Cleanup changes in `ReadCleanupCoordinator.cs` and `ReadTestDatabaseProvisioner.cs` query existence, OID, and nullable marker in one row observation for both database and role. A missing row is `absent`; an existing row with NULL or mismatched marker/OID is retained. The same pure identity decision used by cleanup is tested for absent, unmarked and owned resources. Existing independent role cleanup remains covered after a database OID mismatch and a database cleanup exception. No live DROP probe was used.

`ReadSettingsPublisher.cs` now checks the final registry directory itself for a reparse point, including a dangling reparse target, before lock/registry use. The pure test directly verifies the final-target reparse branch. The host denied actual directory symlink creation with Windows error “A required privilege is not held by the client”; this is retained in the initial failure log. The test records this host limitation while still running the explicit reparse-attribute guard test.

`ReadTestDatabaseProvisioner.PrepareAsync` now asynchronously disposes the reused `ReadTestDatabase` data source. `ReadLifecycleLock.AcquireAsync` disposes any opened stream when metadata initialization fails or is cancelled and retains the stable lock file. Its extracted initialization boundary is tested with a failing stream; the lifecycle lock test also verifies serialization and stable-file retention.

`ReadTestDatabase.cs` adds PostgreSQL 18 `MAINTAIN` to the effective table privilege denial query. No privilege grant changed. The final canonical GET run executed that SELECT-only preflight against the existing Ready database successfully.

Pure regressions are in `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ReadDatabaseRegistryTests.cs`, `ReadLifecycleLockTests.cs`, and new `ReadRegistryPathTests.cs`.

## Verification

Logical processor count was 16. Targeted VSTest runs used `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`. The final pure suite and canonical GET ran concurrently after the final build.

- Prescribed style chain passed after source freeze: `dotnet tool restore`; `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`; `dotnet csharpier format .` (327 files); `scripts/check-code-style.ps1` (327 checked).
- One final solution build: `dotnet build server/BrewBotApp.slnx -c Release -m`; exit 0, 0 warnings, 0 errors, 3.54s. Log: `.artifacts/get-verification/c3/build.log`.
- Final pure guards: `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --framework net10.0 --no-build --no-restore --filter "FullyQualifiedName~ReadDatabaseManifestTests|FullyQualifiedName~ReadDatabaseRegistryTests|FullyQualifiedName~ReadLifecycleLockTests|FullyQualifiedName~ReadRegistryPathTests|FullyQualifiedName~ReadTestDatabaseSettingsTests" --logger "trx;LogFileName=c3-pure-final.trx" --results-directory .artifacts/get-verification/c3/pure-final -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`; exit 0, 47 passed, 0 failed/skipped, 262ms. Log/TRX: `.artifacts/get-verification/c3/pure-final.log`, `.artifacts/get-verification/c3/pure-final/c3-pure-final.trx`.
- Final existing canonical GET only: `powershell -NoProfile -ExecutionPolicy Bypass -File artifacts/reusable/verify-get-queries.ps1 -Scenarios 'canonical.search' -ReadEnvFile '.env.get-tests.local' -Configuration Release -NoBuild`; exit 0, 8/8, discovery 2.238s, test 9.120s, total 11.449s, CPU 16. Evidence run ID `a8ec0a143f9c4bd2a91724dc6b989f53`; log `.artifacts/get-verification/c3/canonical.log`; TRX in that run directory. No inventory/selection run was repeated.
- Final independent catalog identity audit was SELECT-only: `.artifacts/get-verification/c2-final/catalog-audit/bin/Release/net10.0/CatalogAudit.exe`, log `.artifacts/get-verification/c3/registry-audit.log`. It confirms all four Ready generations `c1ae1a146c03bd01f55b1f890d7ba98c`, `a4415b83e7a1d660b9ea8eef93f7538c`, `c8ac509479c91747c42eb4ca9a1f2706`, and `e0d9c288aa6fb662dd1a37695fc84d2f` have their matching database/role OIDs and generation/nonce marker. All other recorded cleaned generations show both database and role absent.
- An initial targeted run exposed two test issues (not product regressions): Windows symlink privilege was unavailable, and the fake stream overrode the wrong `WriteAsync` overload. The exact red evidence is retained at `.artifacts/get-verification/c3/pure-initial.log` and `.artifacts/get-verification/c3/pure-initial/c3-pure-initial.trx`. Both tests were corrected; an intermediate run passed 16/16 and the final 47/47 run passed. The initial evidence was not overwritten.

## Limits and handoff

No Refresh or other provisioning command ran in C3. All four Ready stores are retained and independently identity-checked. No broad legacy mutating suite, disposable fallback, inventory rerun or selection benchmark was run. Actual directory symlink creation could not be exercised on this Windows host due the stated privilege denial; the pure final-path reparse guard branch was exercised directly. C2's four earlier unsuccessful refresh raw logs remain unavailable as disclosed in the C2 report and its summary; C3 did not reconstruct them.

The C3 evidence is retained under `.artifacts/get-verification/c3/`. No commit was made. All C3 source/report writes and task commands are stopped at handoff.
