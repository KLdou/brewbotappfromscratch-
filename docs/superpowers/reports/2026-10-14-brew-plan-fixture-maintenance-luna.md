# PREP-PLAN-GET-01E — implementation handoff

Executor: Luna (`gpt-6-luna`, High), continuous session `31577e17-e018-4467-8223-3612192a31a8`, primary checkout on `feat/application`, base `a204939d9bbf5728ae9c71a59c2c1ca65e846e6e`. The bounded task adds the BrewPlan persistent GET maintenance command, fail-closed transition guard, immutable six-image recovery store, and runbook. It does not execute the maintenance command or SQL against PostgreSQL.

## Changed files

- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewPlanFixtureDataState.cs`
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewPlanFixtureUpdateGuard.cs`
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewPlanFixtureRecoveryRecord.cs`
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/IBrewPlanFixtureRecoveryStore.cs`
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewPlanFixtureRecoveryStore.cs`
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewPlanFixtureUpdateOptions.cs`
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewPlanFixtureUpdateResult.cs`
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/IBrewPlanReadFixtureUpdater.cs`
- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewPlanReadFixtureUpdater.cs`
- `server/tests/BrewBotApp.TestSupport/Program.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewPlanFixtureMaintenanceExtraTests.cs`
- `artifacts/reusable/update-brew-plan-get-fixtures.md`
- `docs/superpowers/reports/2026-10-14-brew-plan-fixture-maintenance-luna.md`

The frozen Codex-owned guard/store tests, fixed fixture assets, source fingerprints, manifests, equipment tooling, external knowledge, and root `.csharpierignore` were preserved. Existing user/root changes to `AGENTS.md`, the architecture review, task plan, and external knowledge remain untouched.

## Behavior delivered

The guard validates the fixed target identity, independent nonzero OIDs, server and ownership markers, strict baseline fixture/profile, schema fingerprint, fixed 16-table baseline manifest and 18-table candidate manifest against their generated current sources. Full database classification accepts only the exact 18-table scalar baseline (13 unchanged tables plus five complete BrewPlan tables) or the exact candidate; it rejects duplicate, missing, extra, mixed, partial-hash and unknown states. Batch row counts require exactly 48 individual results, each one row.

The recovery store saves six durable raw images and writes an immutable `CreateNew` marker last. It checks image hashes and transition semantics, requires the live journal/registry/settings to match exact before or after bytes, preserves unrelated registry entries, rejects metadata/evidence reparse paths, atomically publishes the selected saved images, and removes only the marker after all three live files agree. Evidence images may contain credentials and remain under ignored `.artifacts/`.

The command accepts `--settings-file`, `--env-file`, `--evidence-directory`, optional fixed `--registry-dir`, and `--recover`; argument validation runs before configuration access. Normal maintenance requires the full exact baseline, persists recovery evidence before role mutation, temporarily disables only the fixed reader LOGIN, rechecks competing connections, locks all 18 accepted tables, executes the accepted batch on the caller connection and transaction, validates all 48 row counts, grants only the two accepted SELECT privileges, verifies candidate state, restores LOGIN after live identity revalidation, checks reader least privilege and full candidate data, publishes metadata, then removes the marker. Recovery classifies live full data and does not replay inserts.

The fixed registry manifest contains 16 tables. During implementation, plan wording that called the manifest itself “13 tables” conflicted with the frozen test and fixed manifest. Root confirmed that 13 refers to the unchanged subset; the code preserves the accepted 16-table manifest and uses 13 unchanged tables plus five complete BrewPlan tables for 18-table state checks.

## Verification

Actual logical processor count: 16. VSTest configuration: `RunConfiguration.MaxCpuCount=0`; xUnit `MaxParallelThreads=0`. One Infrastructure test project was selected; no second project required concurrent execution.

Exact required commands and results:

| Command | Result |
| --- | --- |
| `dotnet tool restore` | Passed; pinned CSharpier 1.3.0 and dotnet-ef 10.0.12 restored. |
| `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | Passed. |
| `dotnet csharpier format .` | Passed; processed 428 files. |
| `scripts/check-code-style.ps1` | Passed; checked 428 files. |
| `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` | Passed; 0 warnings, 0 errors; 2.14 seconds. |
| `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --framework net10.0 --no-build --no-restore --filter "FullyQualifiedName~BrewPlanFixture|FullyQualifiedName~EquipmentFixture|FullyQualifiedName~EquipmentEvidence" --logger "trx;LogFileName=maintenance-final.trx" --results-directory .artifacts/brew-plan-fixture-maintenance/luna -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | Passed; 537 passed, 0 failed, 0 skipped; 9.93 seconds host elapsed, 6 seconds test duration. |
| `dotnet server/tests/BrewBotApp.TestSupport/bin/Release/net10.0/BrewBotApp.TestSupport.dll update-brew-plan-get-fixtures --unknown` | Returned expected exit code 2 and fixed argument error before reading settings or opening a database. |
| `git diff --check` | Passed. |

The selected tests cover the frozen maintenance/store tests, the extra independent OID and malformed nonce boundaries, BrewPlan fixture checks, and equipment maintenance/recovery guard controls. The extra reparse-point test attempted to create a Windows directory symlink, but the current token lacked the required privilege; it returned without following a link. Path boundary/ancestor checks ran; creating an actual symlink was not verified in this environment.

One exploratory `dotnet run --no-build` CLI smoke test selected the stale Debug output and printed the old usage. The final smoke test invoked the freshly built Release DLL directly and returned the expected code 2. An earlier build caught a missing fixture namespace import; it was corrected before the final style/build/test sequence. The final solution build passed.

No GET integration suite was selected because this task changes maintenance write tooling only, changes no database read path or schema, and the authorized work is code preparation. No PostgreSQL server, database, role, credentials or SQL execution were used. Live connection identity, transaction behavior, affected-row counts, constraint behavior and full persistence remain unverified until a separately approved maintenance run.

## Cleanup and stopped state

The task-owned TRX evidence files are `.artifacts/brew-plan-fixture-maintenance/luna/maintenance-final.trx` and `maintenance-green.trx`. A cleanup attempt using literal paths was rejected by the command execution policy; both files remain ignored for now as test evidence. No other temporary logs or generated fixtures were created. Test-local fixture directories were removed by their test disposers. No prior or unrelated artifacts were deleted. Build outputs remain in the shared `bin/obj` folders.

All source edits and commands have stopped. No commit, push, HEAD change, exchange-file edit, maintenance execution, or database write was performed.
