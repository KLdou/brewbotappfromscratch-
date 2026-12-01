# Brew measurement fixture profile registration acceptance

Codex accepted `PREP-MEASURE-GET-01C` after reviewing correction `PREP-MEASURE-GET-01C-C1` on `feat/application` against `4ceb1ebc240353cef07c86d4e957bf376366b692`. Antigravity confirmed that task commands and writes had stopped before review. [Plan](../plans/2026-12-01-brew-measurement-profile-registration.md) · [Initial report](2026-12-01-brew-measurement-profile-registration-antigravity.md) · [Codex review](2026-12-01-brew-measurement-profile-registration-review-codex.md) · [Correction report](2026-12-01-brew-measurement-profile-registration-c1-antigravity.md)

## Correction review

The manifest generator keeps exact profile filename selection and checks the basename of the same resolved absolute path it uses for the write. The isolated marker tests cover the canonical and Windows-normalized paths for both new protected assets. Normal custom baseline output and exact candidate generation remain covered. Codex adjusted the test expectation for Unix paths, where a final period or space identifies a distinct file. The Windows assertions are unchanged. Execution was on Windows.

The disconnected mirror test runs the same filtered loader check before and after changing measurement source. Fresh assets load. For both the encoder and query source, the unchanged snapshot is refused with the stale-manifest exception. The executor TRX files record eight expected Windows path failures before the fix, two expected failures when the loader's stale check was bypassed in the isolated copy, and 380 passing cases after correction. The candidate, archive and three predecessor asset hashes and reader settings bytes matched the reviewed values independently.

## Independent verification

SDK 10.0.401, Release / `net10.0`, 16 logical processors. The C1 source change affects the CLI manifest-generation branch and disconnected tests. The independently verified 104 GET checks across 15 scenarios from the initial review still apply to the identical reader and manifests. This correction selected zero integration scenarios. Positive live verification of the measurement dataset awaits separate fixture rollout. [Targeted integration policy](../../decisions/2026-10-11-targeted-integration-tests.md)

| Command | Result |
| --- | --- |
| `dotnet tool restore` | Exit 0, 0.460 s |
| `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | Exit 0, 20.128 s |
| `dotnet csharpier format server` | Exit 0, 540 files, 2.879 s |
| Same analyzer command with `--verify-no-changes` | Exit 0, 20.703 s |
| `dotnet csharpier check server` | Exit 0, 540 files, 2.528 s |
| `dotnet build server/BrewBotApp.slnx -c Release -m` | Exit 0, zero warnings/errors, 11.470 s |
| Selected Infrastructure command below | Exit 0, 380 passed, 0 failed or skipped, 56.054 s |
| `git diff --check` and staged diff check | Exit 0 |

Before the user narrowed the scope, the root-wide CSharpier check flagged formatting only in the separate untracked `Calculators/` folder. Codex applied and verified formatting within `server/` and verified the solution diagnostics. No calculator files were changed, built or tested for this task.

```powershell
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~BrewMeasurement|FullyQualifiedName~BrewSessionDetail|FullyQualifiedName~BrewPlanResourcesFixtureProfileTests|FullyQualifiedName~ReadFixtureProfile|FullyQualifiedName~ReadFixtureSourceDriftTests' --results-directory .artifacts/prep-measure-get-01c/codex-c1 --logger 'trx;LogFileName=infra-codex-c1.trx' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

The acceptance TRX SHA-256 is `6e705c03853d43ea235b38af44ef3912a4cb6769dbaec535289b853d71029297`. It records 56 passing `ReadFixtureSourceDriftTests` cases. All review and verification commands stopped.

## Cleanup

The independent mirror runs left no new directories in the shared mirror location. Codex identified the task-owned evidence under `.artifacts/prep-measure-get-01c/` and four corresponding run directories under `.artifacts/get-verification/`. Automatic tool review blocked the command to remove those exact logs, TRX files and empty directories with a policy rejection. The artifacts remain ignored and were excluded from staging. Older shared mirror directories were preserved because they predate this task.
