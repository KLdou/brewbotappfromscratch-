# Brew session detail fixture RED report

Codex prepared `PREP-BREW-DETAIL-01A` at `c315ac415d9c00e9ca38c566086543d3d27bfb2b` on `feat/application`, 2026-11-30. The [fixture plan](../plans/2026-11-30-brew-session-detail-fixtures.md) defines 20 synthetic rows and their references. The user approved showing voided usage only in history. The product decision and query roadmap record that behavior.

The four factory scaffolds compile and return empty collections. Each of the six new cases failed an assertion for missing rows. The cases specify deterministic owned IDs, step timing and hierarchy, session and frozen plan links, explicit current pointers, a void revision with a prior positive revision, independent nullable properties, committed operations, and fresh row instances. The expected values come from the plan and the existing reviewed fixture anchors.

| Command | Result |
| --- | --- |
| `dotnet tool restore`, `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`, `dotnet csharpier format .` | Exit 0, 19.97 s total |
| `dotnet build server/BrewBotApp.slnx -c Release -m` | Exit 0, 0 warnings, 0 errors, 16.90 s wall time |
| `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | Exit 0, 510 files checked, 21.58 s wall time |
| Infrastructure pure tests | Exit 1, 6 expected failed, 226 passed, 0 skipped, 9.75 s wall time |

The actual test command ran on .NET SDK 10.0.401 with 16 logical processors and `net10.0` Release output.

```powershell
dotnet test server/tests/BrewBotApp.Infrastructure.Tests -c Release --no-build --no-restore --filter 'FullyQualifiedName~BrewSessionDetailFixtureDataTests|FullyQualifiedName~BrewPlanResourcesFixtureCoreTests' --results-directory .artifacts/brew-session-detail-fixtures-codex-red --logger 'trx;LogFileName=fixture-red.trx' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

The completed TRX and logs remain under `.artifacts/brew-session-detail-fixtures-codex-red/` until acceptance. No integration runs, SQL or database maintenance were selected for a disconnected dataset. Codex stopped preparation writes and commands before the new assignment.
