# Brew measurement fixture acceptance

Codex independently accepted `PREP-MEASURE-GET-01A` on 2026-12-01 in the primary checkout on `feat/application`, based on `eead9ad6370ba745f784d0dcd6ddf42f95fefa23`. Antigravity confirmed all task writes and commands had stopped before review. [Assignment](../plans/2026-12-01-brew-measurement-fixtures.md) · [Antigravity report](2026-12-01-brew-measurement-fixtures-antigravity.md)

## Diff review

The dataset matches the assigned 10 measurement headers, 11 revisions, four corrections, three role selections and 14 operations. It preserves exact owner and session links, current and superseded revisions, a void revision, an unset current pointer, observed and recording dates, raw precision, zero, calibration snapshots and an unavailable correction. The saved FG selection points to M2 even though M3 was observed later.

The 51-command batch has fresh parameter instances, an unset connection and transaction, and typed SQL nulls. It inserts all headers with null current pointers, inserts the dependent revisions, then updates exactly nine owned headers with a null-pointer guard. Corrections and selections follow their dependencies. An independent static check compared all 78 inserted columns, their order and parameter types against the five documented physical table definitions. Batch tests check the SQL shape, actual parameter values, dependencies and independence of calls. The separate data tests use expectations derived from the assignment. No source corrections were required for acceptance.

## Independent verification

.NET SDK 10.0.401, Release / `net10.0`, 16 logical processors. The two Antigravity TRX files contain the same 30 discovered tests. RED had 16 expected assertion failures on empty factory results, eight from each new class, and GREEN had 30 passes. No tests were skipped.

| Command | Result |
| --- | --- |
| `dotnet tool restore` | Exit 0, 0.342 s |
| `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | Exit 0, 16.917 s |
| `dotnet csharpier format .` | Exit 0, 536 files, 0.927 s wall time |
| `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | Exit 0, 536 files, 22.181 s wall time |
| `dotnet build server/BrewBotApp.slnx -c Release -m` | Exit 0, zero warnings and errors, 3.434 s wall time |
| Selected Infrastructure tests below | Exit 0, 30 passed, zero failed or skipped, 2.805 s wall time |
| `git diff --check` and `git diff --cached --check` | Exit 0 |

```powershell
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~BrewMeasurementFixtureDataTests|FullyQualifiedName~BrewMeasurementFixtureBatchTests|FullyQualifiedName~BrewSessionDetailFixtureDataTests|FullyQualifiedName~BrewSessionDetailFixtureBatchTests' --results-directory .artifacts/prep-measure-get-01a --logger 'trx;LogFileName=fixture-codex-green.trx' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

Codex's independent run executed the same 30 tests as the implementer's run, including 17 new cases and 13 predecessor cases. Zero integration scenarios were selected because this step builds fixtures and SQL commands in memory without changing a database read path. Execution against PostgreSQL awaits the separately authorized fixture rollout. [Integration policy](../../decisions/2026-10-11-targeted-integration-tests.md)

## Cleanup

Codex checked both implementer TRX files and the independent TRX, then removed those three task-owned files and their empty directory. The durable reports and unrelated local files remain. No cleanup failures remain and all task commands have stopped.
