# P2-HOP-IBU-582 — Implementer Report (Antigravity)

- **Branch / Base:** `feat/application` at `da6dea1` (no live DB, settings, migrations, staging, commits, or P3)
- **Plan:** `docs/superpowers/plans/2026-12-28-hop-ibu-582.md`
- **CPU / Concurrency:** `16` logical CPUs; `run-task-gates.ps1` (`-m`, `RunConfiguration.MaxCpuCount=0`, `xUnit.MaxParallelThreads=0`, concurrent `Application.Tests` + `Infrastructure.Tests`)
- **Final status:** `outcome=completed`, `tests_final=true`, `commands_stopped=true`

## Independent Audit & Verdicts (Reviewed SHA & Current HEAD `da6dea1`)

### 1. `58.2` (`ExternalReview/brewbot-review-3b3db3edcb4d.md:13`) — Confirmed defect; unified to single internal parser

- **Audit:** At `3b3db3edcb4d` and `da6dea1`, `BrewSessionHopForm.Parse` supported the full union (`pellet`/`pellets`, `plug`/`plugs`, `whole`/`wholecone`/`wholeleaf`/`whole leaf`/`cone`/`cones`/`leaf`), whereas `BrewPlanAdaptationQueries.ParseHopForm` and `RecipePreviewQueries.MapHopForm` missed `plugs`, `whole leaf`, and `cones`, and `InventoryPackageMatchEvaluator.ParseHopForm` missed `wholecone`.
- **Fix (no public enum, contract, hash, or persisted data changes):**
  - Delegated `BrewPlanAdaptationQueries.ParseHopForm`, `RecipePreviewQueries.MapHopForm`, and `InventoryPackageMatchEvaluator.ParseHopForm` to the single internal `BrewSessionHopForm.Parse` (trimmed, case-insensitive, union of all existing aliases, `null` for null/whitespace/unknown).
- **Tests:**
  - Added `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionHopFormTests.cs` covering the full alias table and unknown/blank cases via real `BrewActualResultCalculator`.
  - Added consumer tests in `BrewPlanAdaptationQueriesTests.cs`, `RecipePreviewQueriesTests.cs`, and `InventoryMatchingQueriesTests.cs` proving equal positive IBU for `WholeLeaf` vs `" cones "` (plus `" whole leaf "`, `" plugs "`, `" WholeCone "`, and unknown `"cryo"` rejection).

### 2. `93.1` (`ExternalReview/brewbot-review-8f00753b8d54.md:7`, `29710d5dc2d7` P2-3) — Confirmed test-only evidence gap (no product defect)

- **Audit:** At `8f00753b8d54` and `da6dea1`, `BrewSessionAnalysisReadRepositoryTests` verified DTO fields (`PlannedDurationSeconds` 600 -> 900, `PlannedWhirlpoolTemperatureC` 98 -> 94) without feeding the repository's loaded `uRu` into `BrewSessionActualForecastCalculator.Compute`. Also closed P3-1 (`uEn.PlannedWhirlpoolTemperatureC` asserted `null` before and after position swap).
- **Test update:** In `BrewSessionAnalysisReadRepositoryTests.cs`, added a tracked malt usage `uMalt` in the fixture and fed the repository's actual `byId[uRu]` / `swappedById[uRu]` unchanged (alongside `uMalt` and `PreBoilVolumeMl: 23000m`, excluding unrelated negative controls `uExcess`/`uForeignParent`) into real `BrewSessionActualForecastCalculator.Compute` wrapped with `CapturingForecastRecipeCalculator` around `new BrewRecipeAndBatchCalculator()`. Verified `uRu` identity (`Id`, `Name = "Cascade"`), `BoilTime` `600s -> 900s`, `!IsBitternessIncomplete`, `uRu` not excluded, and positive increasing `PredictedIbu` (`forecast900.PredictedIbu > forecast600.PredictedIbu > 0m`).
- **Sensitivity verification:** Temporarily changed `piRuBoil` stage from `"Boil"` to `"Unknown"` in the test fixture and ran `.artifacts/hop582/control2` (`24/25`, `1` failure), proving the new IBU assertion catches a lost stage even when DTO duration/temp checks stay green; restored `"Boil"` before final verification. No independent product defect found.

## Verification Evidence

- **`58.2` RED (pre-fix, after resolving test compile errors in `red`/`red2`):**
  - `./scripts/run-task-gates.ps1 -OutDir .artifacts/hop582/red3 -Phase red -SkipFull -FocusedProject app -FocusedFilter 'FullyQualifiedName~HopForm|FullyQualifiedName~RecipePreview|FullyQualifiedName~BrewPlanAdaptation|FullyQualifiedName~InventoryPackageMatch'`
  - Exit `1`, `build` `0W/0E` `10.53s`, `focused` `47/50` passed, `3` behavioral RED failures (one per diverging consumer) `3.02s` (`.artifacts/hop582/red3/summary.json`, `.artifacts/hop582/red3/trx-focused/focused.trx`).
- **`93.1` Reversible negative control (`piRuBoil` stage = `"Unknown"` with `PreBoilVolumeMl: 23000m`):**
  - `./scripts/run-task-gates.ps1 -OutDir .artifacts/hop582/control2 -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionAnalysisReadRepositoryTests'`
  - Exit `1`, `build` `0W/0E` `19.2s`, `focused` `24/25` passed, `1` failure `10.6s` (`.artifacts/hop582/control2/summary.json`, `.artifacts/hop582/control2/trx-focused/focused.trx`).
- **Formatting (touched C# files only):** `dotnet csharpier format` on all 8 touched C# files -> exit `0`.
- **Final (restored `"Boil"`, no subsequent edits):**
  - `./scripts/run-task-gates.ps1 -OutDir .artifacts/hop582/final2 -Phase final -FocusedProject both -FocusedFilter 'FullyQualifiedName~HopForm|FullyQualifiedName~RecipePreview|FullyQualifiedName~BrewPlanAdaptation|FullyQualifiedName~InventoryPackageMatch|FullyQualifiedName~BrewSessionAnalysisReadRepositoryTests|FullyQualifiedName~BrewSessionForecastInputsTests'`
  - Exit `0`, `ALL_PASSED=True`: `diff-check` `0.09s`, `git-status` `0.07s`, `build` `0W/0E` `19.43s`, `focused-app` `79/79` `2.6s`, `focused-infra` `40/40` `9.88s`, `app` `1335/1335` `3.91s`, `infra` `3564/3564` `56.62s`, `CONCURRENT_WALL=58.61s`.
  - Retained evidence: `.artifacts/hop582/final2/summary.json`, `.artifacts/hop582/final2/trx-focused-app/focused-app.trx`, `.artifacts/hop582/final2/trx-focused-infra/focused-infra.trx`, `.artifacts/hop582/final2/trx-app/app.trx`, `.artifacts/hop582/final2/trx-infra/infra.trx`.

## Cleanup & Stop Confirmation

- **Diff:** 7 modified files (`+385/-85`) + 1 new test file (`BrewSessionHopFormTests.cs`), `git diff --check` exit `0`; no live DB runs, no staging/commits, no out-of-scope edits.
- **Stop confirmation:** All task writes and verification commands have stopped before `RESULT` publication.
