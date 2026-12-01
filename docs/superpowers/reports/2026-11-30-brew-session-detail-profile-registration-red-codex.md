# Brew session detail profile registration RED report

Codex prepared `PREP-BREW-DETAIL-01D` at `078959ad81f37751f9d05d14e63caf86a4ec0658` on `feat/application` on 2026-11-30. [Plan](../plans/2026-11-30-brew-session-detail-profile-registration.md)

The existing registry and generator compiled and exposed the missing behavior without a profile scaffold. The exact resource predecessor archive matches SHA-256 `677c9f6f8e9c33a545780deec578af1791b5d2e087996e969be636439f9ef33e`. In the pure run, 8 profile cases failed on absent registration or predecessor source provenance, and 5 CLI mirror cases failed on absent registration or new protected filenames. Only synthetic mirror files were overwritten by the RED generator cases. The other 84 pure cases passed. The new GET profile case failed at the missing registry entry before opening a connection. Both existing `fixture.profile` controls ran against the real `brew-plan-resources-v1` reader and passed.

| Gate | Actual result |
| --- | --- |
| `dotnet tool restore`, `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`, `dotnet csharpier format .` | Exit 0, 20.66 s combined |
| `dotnet build server/BrewBotApp.slnx -c Release -m` | Exit 0, 0 warnings/errors, 6.73 s |
| `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | Exit 0, 518 files checked, 26.43 s |
| [Selected pure Infrastructure tests](../plans/2026-11-30-brew-session-detail-profile-registration.md#verification) | Exit 1, 13 expected failures, 84 passed, 0 skipped, 24.52 s |
| Persistent PostgreSQL `fixture.profile` | Exit 1, 1 expected failure, 2 passed, 0 skipped, 12.49 s |

The two test projects ran concurrently on .NET SDK 10.0.401, `net10.0` Release, 16 logical processors. Both used `--no-build --no-restore -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`. The GET command was `dotnet test server/tests/BrewBotApp.Get.IntegrationTests -c Release --no-build --no-restore --filter 'GetScenario=fixture.profile' --results-directory .artifacts/brew-session-detail-profile-registration-codex-red --logger 'trx;LogFileName=profile-get-red.trx' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`. Both reader env file names pointed at the exact `.env.get-tests.local`. No conflicting process or user overrides were found. Its bytes matched before and after. No mutation, admin connection, migration or rollout was performed.

All preparation commands and writes stopped before publication. Exact raw evidence is retained under `.artifacts/brew-session-detail-profile-registration-codex-red/` for acceptance.
