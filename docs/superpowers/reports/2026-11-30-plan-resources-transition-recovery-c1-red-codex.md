# PREP-PLAN-RESOURCES-01E-C1 — settings encoding review and RED evidence

2026-11-30 Europe/Minsk. Checkout `D:\Projects\brewbotappfromscratch`, branch `feat/application`.
The review covered the stopped Antigravity working tree on `7deea3cc4353167070cff0cd0da9dc2eb73e2589`.
[Original plan](../plans/2026-10-15-plan-resources-transition-recovery.md) · [Correction plan](../plans/2026-11-30-plan-resources-transition-recovery-c1.md)

The scoped GPT-6.1 Sol High review identified one significant gap. `ReadTestDatabaseSettings`
accepted settings with UTF-16 or UTF-32 BOMs via `File.ReadAllLines`. The resource recovery store
decoded those bytes as strict UTF-8 and threw `DecoderFallbackException`. The reviewer found the
closed definitions, selected marker hashes, exact state classification, legacy scalar transcode,
shared marker family and immutable image checks otherwise consistent with the plan.

Before adding the four new encoding cases, Codex independently ran
`powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` (exit 0, 25.553 s),
`dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` (exit 0, 1.896 s, zero warnings
and errors), and the original Task 2 focused Infrastructure gate with the additional suite
(exit 0, 22.879 s, 155 passed, zero failed or skipped). That suite covered UTF-8 with and without
BOM. Its previous success did not cover the other supported encodings.

## Correction RED

Codex added four cases in the additional suite. Each proves the established settings reader can
open the source and requires byte-exact candidate publication and baseline rollback in the
same encoding. All four stopped at `ReplaceSettingsProfileValue` with `DecoderFallbackException`
after successful loading of the source. UTF‑16LE, UTF‑16BE, UTF‑32LE and UTF‑32BE each reproduced
the same defect. VSTest discovered four cases. Four failed, zero passed or skipped.

16 logical processors. Release/net10.0. Bare `-m` for the build. VSTest and xUnit concurrency
each configured as `0` through run settings. Exact verification commands and wall times follow.

| Command | Exit | Wall time |
| --- | ---: | ---: |
| `dotnet tool restore` | 0 | 0.390 s |
| `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | 0 | 18.094 s |
| `dotnet csharpier format .` | 0 | 1.374 s |
| `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | 0 | 22.372 s |
| `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` | 0 | 3.056 s |
| Focused RED below | 1 | 2.778 s |

```powershell
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj `
  -c Release -f net10.0 --no-build --no-restore `
  --filter FullyQualifiedName~Resource_recovery_preserves_bom_marked_settings_accepted_by_the_reader `
  --logger 'trx;LogFileName=transition-recovery-c1-red.trx' `
  --results-directory .artifacts/plan-resources-transition-recovery-c1-red `
  -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

| Frozen file in `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/` | SHA-256 |
| --- | --- |
| `BrewPlanResourcesTransitionTests.cs` | `4a555205dfc6d8be9c79605a2d74df722ecb6c221a129a5f3441fd2d409509da` |
| `BrewPlanResourcesRecoveryTests.cs` | `857574d20dfaa764de1bd06c82ec7558d27e8ca4bf5d2be591830f04dd2ce218` |
| `BrewPlanResourcesRecoveryAdditionalTests.cs` | `7b5a487e68074bbda0974668e2a40e549228317bd286cadef56de83c52b5fa95` |

Removed both verified empty, step-owned synthetic recovery parent directories from the test
output. Retained initial acceptance evidence and correction RED logs/TRX under ignored
`.artifacts/` until the corrected acceptance. Zero selected integration tests or database
access. All steps and source edits stopped before handing back to Antigravity.
