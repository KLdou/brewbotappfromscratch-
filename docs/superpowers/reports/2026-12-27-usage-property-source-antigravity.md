# P2-USAGE-PROPERTY-SOURCE Report (Antigravity)

- **Task**: `P2-USAGE-PROPERTY-SOURCE` (sequence `797` -> `798` -> `799`)
- **Branch / Baseline HEAD**: `feat/application` / `63929cb`
- **Plan**: `docs/superpowers/plans/2026-12-27-usage-property-source.md`
- **tests_final**: `true` (all final assigned checks passed with exit `0` on unchanged final inputs)

## Changed Files (exact allowlist)
1. `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.Corrections.cs` (`+84/-54`): replaced the 15 repeated `isReplacement` ternaries (`OriginalName` through `GrainState`) with one local typed generic resolver `ResolveUsageProperty<T>(patch, replacementValue, currentValue)` that chooses source strictly by `replacementPackage is not null`, preserving `explicit patch incl null > replacement incl null > current revision`, static field pairing, `OriginalName!` non-null contract, and all surrounding code (`OccurredAt`, `Notes`, constraints, quantities, identity, valuation, terminal checks, standalone association).
2. `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageIngredientIdentityTests.cs` (`+178/-0`, formatted by CSharpier): added 6 characterization cases (no artificial RED for pure refactor):
   - `Package_replacement_selects_IngredientKind_by_patch_then_replacement_presence_including_nulls` (5 rows: B=`null`/unspecified→`null`, B=`Adjunct`/unspecified→`Adjunct`, B=`null`/explicit `"Other"`→`"Other"`, B=`Adjunct`/explicit `"Other"`→`"Other"`, B=`Adjunct`/explicit `null`→`null`; checks both returned DTO and persisted `UsageRevisions`, null AA, and immutable revision A=`Hop`).
   - `Ordinary_edit_retains_revision_IngredientKind_when_stock_differs_and_explicit_null_clears_it` (mutates stock A to `"Malt"` after recording `"Hop"`, asserts ordinary unspecified edit retains `"Hop"` on DTO + persisted revision, then explicit `null` clears both).
3. `docs/superpowers/reports/2026-12-27-usage-property-source-antigravity.md` (this report).

## Verification Evidence
Environment: `16` logical CPUs; tests run with `--no-build -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`. All logs, `.exit`, `.elapsed`, and unique TRX directories retained under `.artifacts/usage-property-source-797/`.

### Baseline (before production edit)
- `dotnet build server/BrewBotApp.slnx -c Release -m` — exit `0`, `14.86s` (`baseline/build.log`, `.exit`, `.elapsed`)
- Focused `Infrastructure.Tests --filter "FullyQualifiedName~BrewSessionUsage"` — exit `0`, `18.54s`, TRX `baseline/trx-focused/Kanstantsin_DESKTOP-GC5CBVH_2026-12-27_22_48_33_net10.0.trx` (`106/106` passed, `0` failed, `0` error, `0` notExecuted)

### Final (unchanged final inputs; `.artifacts/usage-property-source-797/final/`)
- `dotnet tool restore` — exit `0`, `0.45s` (`tool-restore.log`)
- `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` — exit `0`, `34.87s` (`dotnet-format.log`)
- `dotnet csharpier format .` — exit `0`, `1.53s` (`csharpier.log`)
- `./scripts/check-code-style.ps1` — exit `0`, `41.98s` (`check-style.log`)
- `git diff --check` — exit `0`, `0.06s` (`diff-check.log`)
- `git status --short` — only the 2 modified allowlisted source/test files plus pre-existing untracked files (`git-status.txt`)
- `dotnet build server/BrewBotApp.slnx -c Release -m` — exit `0`, `11.86s`, `0 Warning(s)`, `0 Error(s)` (`build.log`)
- Focused `Infrastructure.Tests --filter "FullyQualifiedName~BrewSessionUsage"` — exit `0`, `18.8s`, TRX `trx-focused/Kanstantsin_DESKTOP-GC5CBVH_2026-12-27_22_50_56_net10.0.trx` (`106/106` passed, `0` failed, `0` error, `0` notExecuted)
- Concurrent full suites via `Start-Job` (wall `203.92s`, `full-wall.elapsed`):
  - `Application.Tests` — exit `0`, `4.67s`, TRX `trx-app/Kanstantsin_DESKTOP-GC5CBVH_2026-12-27_22_51_17_net10.0.trx` (`1304/1304` passed, `0` failed, `0` error, `0` notExecuted)
  - `Infrastructure.Tests` — exit `0`, `201.75s`, TRX `trx-infra/Kanstantsin_DESKTOP-GC5CBVH_2026-12-27_22_51_18_net10.0.trx` (`3241/3241` passed, `0` failed, `0` error, `0` notExecuted)

## Gaps, Unselected Checks & Cleanup
- Offline tests only; live PostgreSQL/integration suites, commits, pushes, schema/API/index edits were intentionally not run per task scope.
- Rule files (`AGENTS.md`, `GEMINI.md`, `docs/agent-file-protocol.md`, `docs/agent-rules/verification.md`) verified zero diff vs `7e2dead`.
- Initial inline shell invocation hit a PowerShell function-stream return bug after `tool-restore`; fixed immediately before rerunning all final gates cleanly in `final/`.
- Retained `.artifacts/usage-property-source-797/` through review. No pre-existing untracked files modified.
- All task writes and background commands have stopped.

## Codex acceptance 800
Reviewed all 15 field mappings and explicit nullable patch precedence, replacement selection by package presence and unchanged ordinary-edit behavior. The six characterization cases verify persisted revisions and returned DTOs. Verified Gemini tests_final=true, unchanged final inputs, style and Release -m build clean, per-run exit codes 0 and TRX: focused 106 before and 106 after, final Application 1304 and Infrastructure 3241 executed/passed, no skips or failures. No duplicate Codex runs. Pair stops at this accepted task at user request.
Removed scoped usage-property-source-797 evidence after review.
