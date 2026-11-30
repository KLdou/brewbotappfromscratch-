# PREP-PLAN-RESOURCES-01E-C1 — Antigravity correction report

- **Date:** 2026-11-30 (Europe/Minsk)
- **Task ID:** `PREP-PLAN-RESOURCES-01E-C1` (Correction round 1)
- **Executor:** Antigravity / Gemini
- **Repository / Branch:** `D:\Projects\brewbotappfromscratch`, `feat/application`
- **Baseline Commit:** `7deea3cc4353167070cff0cd0da9dc2eb73e2589`
- **Correction Plan:** [2026-11-30-plan-resources-transition-recovery-c1.md](file:///d:/Projects/brewbotappfromscratch/docs/superpowers/plans/2026-11-30-plan-resources-transition-recovery-c1.md)
- **Original Plan:** [2026-10-15-plan-resources-transition-recovery.md](file:///d:/Projects/brewbotappfromscratch/docs/superpowers/plans/2026-10-15-plan-resources-transition-recovery.md)
- **Correction RED Report:** [2026-11-30-plan-resources-transition-recovery-c1-red-codex.md](file:///d:/Projects/brewbotappfromscratch/docs/superpowers/reports/2026-11-30-plan-resources-transition-recovery-c1-red-codex.md)

## Implemented changes

1. **[BrewPlanFixtureRecoveryStore.cs](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewPlanFixtureRecoveryStore.cs)**
   - Added `DetectSettingsEncoding` in `ReplaceSettingsProfileValue` to match `ReadTestDatabaseSettings` BOM detection in longest-prefix order so UTF-32 LE (`FF FE 00 00`) and UTF-32 BE (`00 00 FE FF`) are checked before UTF-8 BOM (`EF BB BF`) and UTF-16 LE/BE (`FF FE`, `FE FF`), falling back to unprefixed strict UTF-8 (`throwOnInvalidBytes: true` / `throwOnInvalidCharacters: true`).
   - Decoded settings bytes after the detected preamble, replaced only the `BREWBOT_TEST_READ_FIXTURE_PROFILE` value span (`brew-plan-v1` -> `brew-plan-resources-v1`), re-encoded in the original encoding, and prepended the exact original preamble bytes without altering any non-profile bytes, comments, credentials, quotes, spacing, or line endings.
   - Preserved `Legacy` append behavior and all existing guard/marker/image checks.
2. **[BrewPlanResourcesRecovery.md](file:///d:/Projects/brewbotappfromscratch/server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewPlanResourcesRecovery.md)**
   - Updated the recovery store documentation to reflect BOM-marked UTF-32 LE/BE, UTF-8 BOM, UTF-16 LE/BE, and unprefixed UTF-8 preservation.

## Frozen test and workspace integrity

All three frozen Infrastructure test suites remained untouched; verified exact SHA-256 hashes after formatting and build:

- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewPlanResourcesTransitionTests.cs`: `4a555205dfc6d8be9c79605a2d74df722ecb6c221a129a5f3441fd2d409509da`
- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewPlanResourcesRecoveryTests.cs`: `857574d20dfaa764de1bd06c82ec7558d27e8ca4bf5d2be591830f04dd2ce218`
- `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewPlanResourcesRecoveryAdditionalTests.cs`: `7b5a487e68074bbda0974668e2a40e549228317bd286cadef56de83c52b5fa95`

## Verification commands and results

- **Logical CPUs:** `16`
- **Build / Test concurrency:** `dotnet build` with bare `-m`; `dotnet test` with `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` (Release / `net10.0`, `--no-build --no-restore`).
- **Context7 MCP:** Not invoked (changes use only standard .NET 10 `System.Text.Encoding` APIs).

| Step / Command | Exit | Wall Time | Result |
| --- | ---: | ---: | --- |
| `dotnet tool restore` | 0 | 0.378 s | Restored `dotnet-ef` `10.0.12`, `csharpier` `1.3.0` |
| `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | 0 | 17.873 s | Clean |
| `dotnet csharpier format .` | 0 | 1.411 s | Formatted 476 files |
| `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | 0 | 22.302 s | Checked 476 files |
| `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` | 0 | 4.362 s | 0 warnings, 0 errors |
| Focused `dotnet test` (command below) | 0 | 22.748 s | 159 passed, 0 failed, 0 skipped |
| `git diff --check` | 0 | <1 s | Clean |

Focused test command:

```powershell
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj `
  -c Release -f net10.0 --no-build --no-restore `
  --filter 'FullyQualifiedName~BrewPlanResourcesTransitionTests|FullyQualifiedName~BrewPlanResourcesRecoveryTests|FullyQualifiedName~BrewPlanResourcesRecoveryAdditionalTests|FullyQualifiedName~BrewPlanFixtureMaintenanceGuardTests|FullyQualifiedName~BrewPlanFixtureRecoveryStoreTests|FullyQualifiedName~BrewPlanFixtureMaintenanceExtraTests|FullyQualifiedName~BrewPlanFixtureReaderGateTests' `
  --logger 'trx;LogFileName=transition-recovery-c1.trx' `
  --results-directory .artifacts/plan-resources-transition-recovery-c1-antigravity/58f4a5870ba343309a3a4829a98d3a9c `
  -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

Per-class test counts (`transition-recovery-c1.trx`):

| Test Class | Passed | Failed | Skipped |
| --- | ---: | ---: | ---: |
| `BrewPlanFixtureMaintenanceExtraTests` | 3 | 0 | 0 |
| `BrewPlanFixtureMaintenanceGuardTests` | 48 | 0 | 0 |
| `BrewPlanFixtureReaderGateTests` | 9 | 0 | 0 |
| `BrewPlanFixtureRecoveryStoreTests` | 25 | 0 | 0 |
| `BrewPlanResourcesRecoveryAdditionalTests` | 17 | 0 | 0 |
| `BrewPlanResourcesRecoveryTests` | 15 | 0 | 0 |
| `BrewPlanResourcesTransitionTests` | 42 | 0 | 0 |
| **Total** | **159** | **0** | **0** |

## Targeted integration policy and limitations

- **Selected integration tests:** None (0 selected per targeted integration policy; pure guard and synthetic-file recovery only).
- **Deferred / limitations:** Updater and CLI wiring and live `brew-plan-resources-v1` database verification remain out of scope and deferred to separate approved tasks. No PostgreSQL connections, SQL, provisioning, or grant changes were executed.

## Cleanup and completion confirmation

- **Removed:** Empty test-owned synthetic parent directories in Release test output (`D:\Projects\brewbotappfromscratch\server\tests\BrewBotApp.Infrastructure.Tests\bin\Release\net10.0\.artifacts\plan-resources-recovery-tests` and `...\plan-resources-recovery-additional-tests`).
- **Retained:** `.artifacts/plan-resources-transition-recovery-c1-antigravity/58f4a5870ba343309a3a4829a98d3a9c/` (`build.log`, `test.log`, `transition-recovery-c1.trx`) for independent Codex acceptance; prior initial and RED `.artifacts/` directories remain untouched.
- **Cleanup failures:** None.
- **Stop confirmation:** All task builds, test commands, and source/report writes have stopped before publishing `RESULT`.
