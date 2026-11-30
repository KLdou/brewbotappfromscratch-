# Brew session detail fixture batch RED report

Codex prepared `PREP-BREW-DETAIL-01B` on 2026-11-30 at `6348743783846c223b772ff3c26d73fe693951fd` on `feat/application`. The [batch plan](../plans/2026-11-30-brew-session-detail-fixture-batch.md) defines 24 disconnected commands over the accepted 20 fixture rows.

The factory stub compiles and returns an empty `NpgsqlBatch`. All six new command-behavior cases failed at `Expected: 24 / Actual: 0`. The seventh batch case passed the disconnected, unbound, no-error-barriers checks. All six accepted dataset cases also passed. These tests compare every INSERT's field order, parameter name, physical PostgreSQL type and value against independent schema order and accepted source facts. The UPDATE cases cover exact IDs, context predicates, a fresh null pointer precondition, the void pointer and omission of the unset pointer. The freshness test verifies independent commands and parameters across calls.

| Gate | Actual result |
| --- | --- |
| `dotnet tool restore`, `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`, `dotnet csharpier format .` | Exit 0, 20.02 s combined |
| `dotnet build server/BrewBotApp.slnx -c Release -m` | Exit 0, 0 warnings/errors, 17.96 s |
| `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | Exit 0, 513 files checked, 23.46 s |
| Selected Infrastructure pure tests | Exit 1, 6 expected failures, 7 passed, none skipped, 3.86 s |

```powershell
dotnet test server/tests/BrewBotApp.Infrastructure.Tests -c Release --no-build --no-restore --filter 'FullyQualifiedName~BrewSessionDetailFixtureBatchTests|FullyQualifiedName~BrewSessionDetailFixtureDataTests' --results-directory .artifacts/brew-session-detail-fixture-batch-codex-red --logger 'trx;LogFileName=fixture-batch-red.trx' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

16 logical processors, .NET 10.0.401, Release / `net10.0`. Raw test evidence is retained under `.artifacts/brew-session-detail-fixture-batch-codex-red/` for acceptance. Integration tests, database connections and fixture rollout were outside the test selection. Codex stopped source writes and shared build/test commands before handoff.
