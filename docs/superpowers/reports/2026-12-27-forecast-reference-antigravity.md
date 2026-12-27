# P2-FORECAST-REFERENCE Report (Antigravity)

- **Task:** `P2-FORECAST-REFERENCE` (BRE-12 #12, new forecasts only; session `cc8ffed1-c995-4960-a96a-1085f478f736`, base `336baff`)
- **Environment:** Windows 10 (build 26100), .NET SDK `10.0.401`, `16` logical CPUs; tests run concurrently with `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.
- **Evidence root:** `.artifacts/forecast-reference-601/` (logs and unique TRX per run, retained for Codex acceptance).

## Changed files (exact allowlist, 7 files + this report)
- `server/src/BrewBotApp.Application/BrewSessions/Models/Results/BrewSessionForecastSourceContext.cs` (+5/-1): added optional trailing fields `CurrentCanonicalIngredientId`, `ReferenceId`, `ReferenceRevisionNumber`, `ReferenceMoisturePercent` (preserving frozen `CanonicalAtUseId`).
- `server/src/BrewBotApp.Application/BrewSessions/BrewSessionActualForecastCalculator.cs` (+107/-15): resolves effective canonical (`CurrentCanonicalIngredientId ?? CanonicalAtUseId`), treats lot extract+basis as an indivisible pair (unknown basis never treated as `AsIs` and never borrows reference basis), resolves `DryBasis` moisture (known lot incl. `0` first, then applicable reference moisture with provenance; never assumes `0`), handles color independently (preserving known `0`), never infers hop AA, and emits invariant `CanonicalReference` assumptions (`Extract:<id>`, `Moisture:<id>`, `Color:<id>`) with `CanonicalIngredientId`, `ReferenceId`, and `ReferenceRevision` only when actually applied.
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionAnalysisReadRepository.cs` (+74/-36): projects `CurrentCanonicalIngredientId` separately from `CanonicalAtUseId`, triggers batched reference lookup for nonvoid owned `Malt`/`Adjunct` usages missing extract/color or `DryBasis` moisture (no package lookup, no N+1), uses `BuildLatestReferencesQuery` correlated subquery ordered by `(RevisionNumber DESC, EffectiveFrom DESC, Id ASC)` returning <=1 row per canonical, and never falls back to historical A when current B lacks a reference or data.
- `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionActualForecastCalculatorTests.cs` (+463): unit tests for culture-invariant provenance, lot extract+basis pairing, `DryBasis` 80% at 5% (76%) vs 0% (80%), ref moisture fallback (81.25% at 4.5% -> 77.59375%), missing moisture never assumed 0, color 0 preserved, excluded zero-mass emits no assumption, simulated remap leaves prior forecast unchanged.
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionAnalysisReadRepositoryTests.cs` (+340): shuffled ordering/tie-break tests, current B vs historical A (no stale A fallback), late-mapped/original-only/unmapped, `DryBasis` missing moisture lookup trigger, void/hop exclusions, single batched query count assertion, and Npgsql SQL translation check for `BuildLatestReferencesQuery`.
- `server/tests/BrewBotApp.Get.IntegrationTests/Queries/BrewSessionAnalysisReadTests.cs` (+283): kept `sessions.forecast`; added `sessions.forecast.analysis` verifying live B `UsageNullCanonical` rev2 (`50 g`, `Malt`, lot color `0`, late-mapped to `PilsnerMalt` `RefPilsner2` `81.25%` DryBasis at `4.5%` = `77.59375%` AsIs vs rev1 `78.5%`, provenance, owner/archive denials, zero mutations/tracking) and `OwnerC` `MainSession` `MeasPreBoilGravity` `RevPreBoil1` (`1.050 SG` at `20/20 C`, `hydrometer_temp_lyons`, `SelectedMeasurement` provenance).
- `docs/agent-tools/sessions/usage-and-analysis.md` (+1): updated `brew_session_forecast_actual` card with BRE-12 #12 reference-fallback behavior.

## Behavioral RED (before implementation, non-behavioral scaffold only)
- `RED_BUILD`: `dotnet build server/BrewBotApp.slnx -c Release -m` -> exit `0`, `4279 ms` (`red/build.log`)
- `RED_APP` (filter `BrewSessionAnalysisReadRepositoryTests|BrewSessionActualForecastCalculatorTests`, `red/app-trx`): failed, 14/3/0 (17 total), `3349 ms`, exit `1` — expected failures on extract basis/provenance format (`"80%"` vs `"80% (DryBasis)"`), missing ref moisture fallback (`null` vs `4.5`), and unchanged remap OG (`1.05048`).
- `RED_INFRA` (same filter, `red/infra-trx`): failed, 5/1/0 (6 total), `10214 ms`, exit `1` — expected failure (`CurrentCanonicalIngredientId` was `null`, expected `bbbbbbbb-0000-0000-0000-000000000002`).

## Final style, build, and GREEN gates
- `dotnet tool restore` -> exit `0`, `450 ms` (`final/tool-restore.log`)
- `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` -> exit `0`, `33302 ms` (`final/format-style.log`)
- `dotnet csharpier format .` -> exit `0`, `1398 ms` (`final/csharpier.log`)
- `./scripts/check-code-style.ps1` -> exit `0`, `41800 ms` (`final/check-style.log`)
- `git diff --check` -> exit `0`, `64 ms` (`final/diff-check.log`)
- `dotnet build server/BrewBotApp.slnx -c Release -m` -> exit `0`, `4166 ms` (`final/final-build.log`)
- `Application.Tests` (Release, `--no-build`, `final/app/trx`) -> passed, 1269/0/0 (1269 executed; calculator subset 17/17), `3900 ms`, exit `0`
- `Infrastructure.Tests` (Release, `--no-build`, `final/infra/trx`) -> passed, 3132/0/0 (3132 executed; repository subset 6/6), `194672 ms`, exit `0`
- `GET` `sessions.forecast|sessions.forecast.analysis` on **B** (child-only `BREWBOT_TEST_READ_ENV_FILE=...\.artifacts\persistent-get-databases\session-analysis-v1\.env.get-tests.local`, `final/get-b/trx`) -> passed, 3/0/0 (3 executed), `17478 ms`, exit `0`

## Fixture coverage gaps, limitations, cleanup, and stop confirmation
- **Fixture coverage gaps observed on B:**
  - `OwnerA` `Session1` (`Saved Revision 5`) seeds `TargetVolumeMl=0`, `TargetOgBrix=0`, `EfficiencyPercent=0`; live DB query verifies projection, provenance, color-0 preservation, and denials, while exact AsIs equivalence (`77.59375%` vs rev1 `78.5%`) uses positive target inputs on a `with { ... }` probe copy.
  - `OwnerC` `MainSession` (`Actual Results Main Plan Rev 1`) seeds `TargetVolumeMl=null` and `HopUsage.PlanIngredientId=null` (`UnresolvedHopStage`); live DB query verifies `SelectedPreBoilGravity` selection and `hydrometer_temp_lyons` correction (`1.050 SG` at `20/20 C`), while `SelectedMeasurement` assumption emission uses a probe fermentable + positive targets on a `with { ... }` copy.
  - `usage_ledger_allocation` remains empty in `session-analysis-v1` (unchanged from provisioning).
- **Out of scope / unselected:** write-side/actual-result history, schema, seeds, grants, env files, active A switch, and all other GET/write integration suites were untouched and not run. No commits performed.
- **Cleanup:** retained `.artifacts/forecast-reference-601/` (RED, initial test-probe, and final logs/TRX) for Codex acceptance; no temp files outside `.artifacts/`.
- **All task commands and writes have stopped.**

## Codex independent acceptance — 2026-12-27
- Reviewed all changed hunks and RED/final TRX. Verified current vs historical mapping, deterministic one-query reference selection, lot pair/known zero and invariant provenance. Actual-result history remains separate.
- Repeated plan gates on 16 logical CPUs: tool restore, style diagnostics, CSharpier, style script and diff check passed; Release -m build exit 0 (2.69 s).
- Concurrent plan commands, MaxCpuCount/MaxParallelThreads 0: Application 1269/0/0 (4.09 s), Infrastructure 3132/0/0 (195.16 s), B GET 3/0/0 (12.31 s), all exit 0. Confirmed baseline and both analysis cases by TRX name. Probe limits above apply.
- Removed reviewed temporary logs and TRX in forecast-reference-601 and forecast-reference-604. No database changes.
