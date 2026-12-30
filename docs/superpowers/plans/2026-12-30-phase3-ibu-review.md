# ER-IBU-REVIEW — S2-070.01 and S2-071.03
Staging accepted 76e3078 (586 Telegram, 1961 Application, 4384 Infrastructure,
17 correction focused; reviewed p3stage/p3stagec1 outputs removed).
Antigravity feat/telegram-ai; handoff, architecture, C#, test-first, verification, cleanup.
Only:
server/src/BrewBotApp.BrewingCalculations/Recipes/BrewRecipeAndBatchCalculator.cs
server/tests/BrewBotApp.BrewingCalculations.Tests/Recipes/BrewRecipeAndBatchCalculatorTests.cs
server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastInputsTests.cs
docs/superpowers/reports/2026-12-30-phase3-ibu-review-antigravity.md

Small changes only, no bulk patch:
- S2-070.01 calculator CalculateBitterness hardcodes Tinseth in missing boil gravity
  diagnostic even on Rager. Tighten existing two-method test near line 1810 to check
  single MissingBoilGravity and exact method-specific message, prove Rager RED before
  interpolating selected method. Preserve Tinseth wording, codes and all calculation logic.
- S2-071.03 noTargetSource at 1634 already null/null. Fix remaining lone invalidWp
  fixture near 3980 by setting TargetVolumeBasis = null alongside null TargetVolumeMl.
  Preserve checks of TargetVolumeMissing and SummaryVolumeUnavailable. Test-only green.

Use Release dotnet test server/tests/BrewBotApp.BrewingCalculations.Tests
with matching project path and --filter FullyQualifiedName~BrewRecipeAndBatchCalculatorTests
save RED TRX .artifacts/eribu/red. Final scripts/run-task-gates.ps1 -Phase final
-OutDir .artifacts/eribu/final -FocusedProject app -FocusedFilter
'FullyQualifiedName~BrewSessionForecastInputsTests' without -SkipFull; also full
BrewingCalculations.Tests matching Release --no-build with TRX .artifacts/eribu/calc
after final build. Follow verification.md. No DB/network. Report tests_final, RED,
TRX, cleanup. Stop writes/commands before RESULT, no commits, resume scripted wait.
