# Calculators 5.1 Integration Report (`CALC-51-01`)

- **Task ID:** `CALC-51-01`
- **Branch / Worktree:** `feat/application` in `D:\Projects\brewbotappfromscratch`
- **Plan:** `D:\Projects\brewbotappfromscratch\docs\superpowers\plans\2026-12-01-calculators-51-integration.md`
- **Executor:** Antigravity/Gemini (`antigravity/file`, session `f640ff85-181b-406d-af6d-f43a41948874`)
- **Date (UTC):** `2026-12-01`

## Summary of Implementation

1. **Imported Calculators 5.1 baseline into `server/`:**
   - Verified `Calculators/BrewingCalculations-Stage1-v5.1.zip` SHA-256 (`F69791E299ED91C4114E215CD1116AC623F25B0E29ED1A9EC5688E944300E3B4`, 164 files), imported 149 library `.cs` files + `FORMULAS.md` into `server/src/BrewBotApp.BrewingCalculations/` and 8 test `.cs` files into `server/tests/BrewBotApp.BrewingCalculations.Tests/` using `BrewBotApp.BrewingCalculations.*` namespaces and repo-pinned central package/SDK settings (no standalone props/editorconfig/bin/obj imported; library has zero external or project dependencies).
   - Verified baseline build and all 161 imported tests passed (`261 ms`) prior to behavioral edits.
2. **Fixed IBU scaling validation and nested invalid fallback (`BrewRecipeAndBatchCalculator.cs`):**
   - Extracted shared `ValidateHopAdditions` helper reused by both `CalculateBitterness` and `ScaleRecipe` (validates `CustomUtilizationMultiplier` `> 0` and `<= 3.00`, `TargetId`, and all hop bounds regardless of zero mass/boil time or missing alpha acid/gravity).
   - Guarded nested `CalculateBitterness` calls in `ScaleRecipe`: when `origHopIbu` or `targetUnitHopIbu` returns `CalculationStatus.InvalidInput`, `ScaleRecipe` merges their diagnostics and returns `CalculationStatus.InvalidInput` with `Data = null` instead of falling back to linear zero-IBU scaling.
   - Normalized `baseIbuFormula` usage across `CalculateBitterness` (including `Rager` empty/zero/missing paths) and merged `LowWhirlpoolTemperatureWarning` on zero-utilization fallbacks.
3. **Typed acid concentration basis and explicit solution density (`AcidConcentrationBasis.cs`, `AcidAdditionInput.cs`, `MashPhCorrectionRequest.cs`, `DiagnosticCodes.cs`, `WaterChemistryCalculator.cs`, `FORMULAS.md`):**
   - Added `AcidConcentrationBasis` (`MassFraction`, `VolumeFraction`, `Unknown`), extended `AcidAdditionInput` (`ConcentrationBasis`, `DensityGPerMl`) and `MashPhCorrectionRequest` (`AcidConcentrationBasis`, `AcidDensityGPerMl`), and added diagnostic codes (`MissingAcidConcentrationBasis`, `MissingAcidDensity`, `VolumeFractionRequiresMassEquivalent`, `NonPositiveDensity`).
   - Removed implicit density correlation polynomials (`ComputeAcidDensityGPerMl`). Volume acid additions require explicit `MassFraction` and positive `DensityGPerMl`; mass additions require `MassFraction` without needing density; zero doses remain zero without requiring strength, basis, or density; supplied density `<= 0` fails with `InvalidInput` even for zero doses.
   - `VolumeFraction` emits `VolumeFractionRequiresMassEquivalent` preserving the reported `% v/v` value and never feeds raw volume fraction into the mass formula. Incomplete sulfuric/hydrochloric acids mark `So4Ppm`/`ClPpm`, `Hco3Ppm`, alkalinity, RA, and `SO4:Cl` ratio unavailable while preserving unaffected ions.
   - In `CalculateMashPhCorrection`, confirmed `MassFraction` without `AcidDensityGPerMl` yields `Partial` with calculated `RequiredAcidMassG`, unavailable `RequiredAcidVolumeMl`, and `MissingAcidDensity`; unknown or volumetric basis yields unavailable acid doses in both `g` and `ml`.
   - Updated formula versions to `2.0.0` for `water_acid_alkalinity` and `troester_mph_mash_ph_correction` in `WaterChemistryCalculator.cs` and updated only the affected entries in `server/src/BrewBotApp.BrewingCalculations/FORMULAS.md`.
4. **Application mash pH correction guard, DI composition, and future tool card:**
   - Added `IMashPhCorrectionService` and `MashPhCorrectionService` in `server/src/BrewBotApp.Application/WaterChemistry/` injecting `IWaterChemistryCalculator` via constructor DI.
   - Returns `CalculationStatus.Unavailable`, `Data = null`, and `UnknownWaterSource` (with ordinary-language explanation and retry-measurement hint) when `sourceProfile` is `null` or all six chemical ions are `null` (including pH-only profiles), while allowing known `0 ppm` and partially known profiles to pass through to `IWaterChemistryCalculator.CalculateMashPhCorrection`.
   - Registered all eight calculator implementations by interface and `IMashPhCorrectionService` in `AddBrewBotApplication` (`server/src/BrewBotApp.Infrastructure/DependencyInjection.cs`).
   - Added `docs/agent-tools/water/mash-ph-correction.md` and linked it in `docs/agent-tools/README.md` (documented future tool only; no runtime transport/AI adapter implemented).

## Changed and Added Files

- `server/BrewBotApp.slnx` (added `BrewBotApp.BrewingCalculations` and `BrewBotApp.BrewingCalculations.Tests`)
- `server/src/BrewBotApp.BrewingCalculations/**` (150 `.cs` files including `Water/AcidConcentrationBasis.cs`, `FORMULAS.md`, `BrewBotApp.BrewingCalculations.csproj`, `packages.lock.json`)
- `server/tests/BrewBotApp.BrewingCalculations.Tests/**` (8 `.cs` test files with explicit baseline assumptions + new IBU/acid regressions, `BrewBotApp.BrewingCalculations.Tests.csproj`, `packages.lock.json`)
- `server/src/BrewBotApp.Application/BrewBotApp.Application.csproj` and `server/src/BrewBotApp.Application/packages.lock.json` (project reference to `BrewBotApp.BrewingCalculations`)
- `server/src/BrewBotApp.Application/WaterChemistry/IMashPhCorrectionService.cs`
- `server/src/BrewBotApp.Application/WaterChemistry/MashPhCorrectionService.cs`
- `server/src/BrewBotApp.Infrastructure/DependencyInjection.cs`
- `server/tests/BrewBotApp.Application.Tests/WaterChemistry/MashPhCorrectionServiceTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/MashPhCorrectionRegistrationTests.cs`
- `server/src/BrewBotApp.Infrastructure/packages.lock.json`, `server/tests/BrewBotApp.Application.Tests/packages.lock.json`, `server/tests/BrewBotApp.Get.IntegrationTests/packages.lock.json`, `server/tests/BrewBotApp.Infrastructure.Tests/packages.lock.json`, `server/tests/BrewBotApp.Postgres.IntegrationTests/packages.lock.json`, `server/tests/BrewBotApp.RoundTrip.IntegrationTests/packages.lock.json`, `server/tests/BrewBotApp.TestSupport/packages.lock.json` (generated project-reference additions only; verified via `git diff` that no external package version or contentHash changed)
- `docs/agent-tools/README.md`
- `docs/agent-tools/water/mash-ph-correction.md`
- `docs/superpowers/plans/2026-12-01-calculators-51-integration.md` (updated checklist)
- `docs/superpowers/reports/2026-12-01-calculators-51-integration-antigravity.md` (this report)

## TDD RED Evidence (Before Fixes)

- Build of compiling scaffold:
  - Command: `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m`
  - Exit code: `0` (`0 Warning(s), 0 Error(s)`, `11.76 s`), log: `.artifacts/calc-51-01-antigravity/red-build.log`
- Targeted RED test runs:
  1. `dotnet test server/tests/BrewBotApp.BrewingCalculations.Tests/BrewBotApp.BrewingCalculations.Tests.csproj -c Release -f net10.0 --no-build --filter "..." --logger "trx;LogFileName=red-calc.trx" --results-directory D:\Projects\brewbotappfromscratch\.artifacts\calc-51-01-antigravity -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
     - Exit code: `1` (`Failed: 21, Passed: 0, Skipped: 0, Total: 21`, `102 ms`), log: `.artifacts/calc-51-01-antigravity/red-calc.log`, TRX: `.artifacts/calc-51-01-antigravity/red-calc.trx`
     - Behavioral failures included: `ScaleRecipe` returning `Partial` instead of `InvalidInput` for invalid `CustomUtilizationMultiplier`; `10%` phosphoric `1 ml` returning `153.34` (implicit density polynomial) instead of `152.42` (`1.2 g/ml`); missing density / absent / `Unknown` / `VolumeFraction` basis returning `Success` instead of `Partial`; zero/negative density returning `Success` instead of `InvalidInput`.
  2. `dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release -f net10.0 --no-build --filter "FullyQualifiedName~MashPhCorrectionServiceTests" --logger "trx;LogFileName=red-app.trx" --results-directory D:\Projects\brewbotappfromscratch\.artifacts\calc-51-01-antigravity -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
     - Exit code: `1` (`Failed: 6, Passed: 0, Skipped: 0, Total: 6`, `201 ms`, `System.NotImplementedException : RED scaffold.`), log/TRX: `.artifacts/calc-51-01-antigravity/red-app.{log,trx}`
  3. `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --filter "FullyQualifiedName~MashPhCorrectionRegistrationTests" --logger "trx;LogFileName=red-infra.trx" --results-directory D:\Projects\brewbotappfromscratch\.artifacts\calc-51-01-antigravity -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
     - Exit code: `1` (`Failed: 1, Passed: 0, Skipped: 0, Total: 1`, `185 ms`, `System.InvalidOperationException : No service for type '...ICarbonationCalculator' has been registered.`), log/TRX: `.artifacts/calc-51-01-antigravity/red-infra.{log,trx}`

## Verification Gates (After Final Edits)

- **Restore & lock verification:**
  - `dotnet restore server/BrewBotApp.slnx -p:RestoreLockedMode=false` -> exit `0`
  - `dotnet restore server/BrewBotApp.slnx` -> exit `0`
  - `git diff` across all 8 modified `packages.lock.json` files confirmed only `BrewBotApp.BrewingCalculations` project-reference entries were added; external package versions and `contentHash` values are unchanged.
- **Formatting and code style:**
  - `dotnet tool restore` -> exit `0` (`dotnet-ef 10.0.12`, `csharpier 1.3.0`)
  - `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` -> exit `0`
  - `dotnet csharpier format server` -> exit `0` (`Formatted 707 files in 1270ms`)
  - `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/check-code-style.ps1` -> exit `1` solely due to 156 pre-existing CSharpier formatting differences inside `Calculators\BrewingCalculations\**` (`inside_server=0`); log: `.artifacts/calc-51-01-antigravity/style-root.log`.
  - Independent server-scoped style checks:
    - `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --verify-no-changes --no-restore` -> exit `0` (`.artifacts/calc-51-01-antigravity/style-format-verify.log`)
    - `dotnet csharpier check server` -> exit `0` (`Checked 707 files in 2238ms`, `.artifacts/calc-51-01-antigravity/style-csharpier-server.log`)
  - `git diff --check` -> exit `0`
- **Final Release build & parallel unit tests (`LogicalProcessors = 16`):**
  - Build: `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` -> exit `0` (`0 Warning(s), 0 Error(s)`, `00:00:06.94`, wall `7346 ms`), log: `.artifacts/calc-51-01-antigravity/green-build.log`
  - Parallel test execution (`--no-build -c Release -f net10.0 -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`, parallel wall `75092 ms`):
    - `BrewBotApp.BrewingCalculations.Tests`: exit `0`, `Passed: 188, Failed: 0, Skipped: 0, Total: 188`, test duration `183 ms` (process wall `3076 ms`), log/TRX: `.artifacts/calc-51-01-antigravity/green-calc.{log,trx}`
    - `BrewBotApp.Application.Tests`: exit `0`, `Passed: 288, Failed: 0, Skipped: 0, Total: 288`, test duration `327 ms` (process wall `3145 ms`), log/TRX: `.artifacts/calc-51-01-antigravity/green-app.{log,trx}`
    - `BrewBotApp.Infrastructure.Tests`: exit `0`, `Passed: 1791, Failed: 0, Skipped: 0, Total: 1791`, test duration `1 m 7 s` (process wall `71859 ms`), log/TRX: `.artifacts/calc-51-01-antigravity/green-infra.{log,trx}`
- **Unselected / deferred checks:**
  - Per `docs/decisions/2026-10-11-targeted-integration-tests.md`, no database read paths, write paths, or PostgreSQL schema/mapping changed; therefore `BrewBotApp.Get.IntegrationTests`, `BrewBotApp.Postgres.IntegrationTests`, and `BrewBotApp.RoundTrip.IntegrationTests` were not executed.

## Cleanup, Preservation, and Limitations

- **Cleanup:** Deleted temporary extraction directory `.artifacts/calc-51-01-antigravity/extracted/`. Retained raw logs and TRX files under `.artifacts/calc-51-01-antigravity/` (`red-*.{log,trx}`, `style-*.log`, `green-*.{log,trx}`) for Codex independent acceptance.
- **Preservation:** Verified `Calculators/BrewingCalculations-Stage1-v5.1.zip` SHA-256 remains `F69791E299ED91C4114E215CD1116AC623F25B0E29ED1A9EC5688E944300E3B4` and `Calculators/BrewingCalculations/` retains 164 non-bin/obj files untouched; `transcriber/`, `external knowledge/`, and pre-existing user changes were preserved; no commits, staging, pushes, or merges were performed.
- **Limitations:** No PostgreSQL runtime checks or AI/HTTP transport adapter tests exist for `water_calculate_mash_ph_correction` (tool card is documentary until adapter implementation).
- **Confirmation:** All task commands and file writes have stopped before publishing `RESULT`.
