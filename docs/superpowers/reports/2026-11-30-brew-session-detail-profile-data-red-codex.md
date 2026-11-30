# Brew session detail profile data RED report

Codex prepared `PREP-BREW-DETAIL-01C` on 2026-11-30 at `6a2f241e0f41eae294ec7e45a3fd462ced9d9a9a` on `feat/application`. [Plan](../plans/2026-11-30-brew-session-detail-profile-data.md)

The Release solution compiled with the three preparatory scaffolds. The new class discovered 13 tests, all failing for expected missing behavior. Empty codec output failed field framing and byte-digest equality. Empty manifests failed expected table count, observed-row and malformed/null input checks. Real Npgsql translated the four stub queries, and their tests failed at the missing `AsNoTracking` contract. No live SQL was executed. All 27 control tests for existing snapshot data and batch behavior passed.

| Gate | Result |
| --- | --- |
| `dotnet tool restore`, `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`, `dotnet csharpier format .` | Exit 0, 20.07 s combined |
| `dotnet build server/BrewBotApp.slnx -c Release -m` | Exit 0, 0 warnings/errors, 17.11 s |
| `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | Exit 0, 517 files checked, 23.72 s |
| Infrastructure pure tests | Exit 1, 13 expected assertion failures, 27 passed, 0 skipped, 9.53 s |

```powershell
dotnet test server/tests/BrewBotApp.Infrastructure.Tests -c Release --no-build --no-restore --filter 'FullyQualifiedName~BrewSessionDetailFixtureProfileDataTests|FullyQualifiedName~BrewSessionDetailFixtureDataTests|FullyQualifiedName~BrewSessionDetailFixtureBatchTests|FullyQualifiedName~BrewPlanResourcesFixtureProfileTests' --results-directory .artifacts/brew-session-detail-profile-data-codex-red --logger 'trx;LogFileName=profile-data-red.trx' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

.NET SDK 10.0.401, `net10.0`, 16 logical processors. All Codex preparation writes and commands stopped before publication. Raw evidence remains under `.artifacts/brew-session-detail-profile-data-codex-red/` until acceptance. Active profiles, real reader settings and database contents were outside this test scope.
