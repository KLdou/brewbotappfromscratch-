# P2-FORECAST-681 — Recover Missing Fermentable Kind from Current Mapping

- **Task:** `P2-FORECAST-681` (base `8496e79`, plan `docs/superpowers/plans/2026-12-29-forecast-681.md`)
- **Status:** Completed; all writes and commands stopped before `RESULT`. `tests_final = true`.

## Changes (Allowlist Only)
- `server/src/BrewBotApp.Application/BrewSessions/Models/Results/BrewSessionForecastSourceContext.cs`: added optional trailing `string? CurrentCanonicalIngredientKind = null` to `BrewSessionForecastUsageInput` (preserving historical `IngredientKind` and `CanonicalAtUseId`).
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionAnalysisReadRepository.cs`: added single batched `AsNoTracking()` projected lookup (`BuildCanonicalKindsQuery` on `CanonicalIngredientRow`, materialized outside loops only when `u.IngredientKind is null && u.CurrentCanonicalIngredientId.HasValue`) and `ResolveEffectiveFermentableKind` (only `Malt`/`Adjunct`, no `Hop` inference, no recorded-kind override, no fallback to `CanonicalAtUseId` or missing `B`); applied to `refIdsNeeded`, `refVals` assignment, and `CurrentCanonicalIngredientKind`.
- `server/src/BrewBotApp.Application/BrewSessions/BrewSessionActualForecastCalculator.cs`: added defense-in-depth `ResolveEffectiveFermentableKind` (requires `IngredientKind is null`, `CurrentCanonicalIngredientId.HasValue`, and `Malt`/`Adjunct`) used in fermentable classification and `AffectedByMashEfficiency`; `Hop` branch stays strictly on historical `usage.IngredientKind`.
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionAnalysisReadRepositoryTests.cs`: added repository-through-real-calculator tests (4000g null-kind/null-at-use mapped to B:`Malt` @ 80% AsIs, 75% IntoFermenter, 20000ml -> `1.04616 SG` / `11.472 °Brix` matching known Malt control; `CanonicalReference` provenance; own lot extract + zero color preserved with 0 ref queries; `Adjunct` non-Mash `1.06144 SG` / `15.076 °Brix`; negative controls for unmapped, `Hop`/`Yeast`, missing `B`, recorded conflicting kind, void/foreign isolation; EF SQL translation of `BuildCanonicalKindsQuery`).
- `server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionActualForecastCalculatorTests.cs`: added calculator tests for `Malt` / `Adjunct` (non-Mash vs `Mash`) recovery and defense-in-depth guards.
- `docs/agent-tools/sessions/usage-and-analysis.md`: documented `#68.1` fallback contract under `brew_session_forecast_actual`.

## Verification Evidence
- **Behavioral RED (`.artifacts/forecast681/red2`):**
  - `scripts/run-task-gates.ps1 -OutDir .artifacts/forecast681/red2 -Phase baseline -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~BrewSessionAnalysisReadRepositoryTests'`
  - `diff-check` exit 0 (0.11s), `build` exit 0 `0 warnings / 0 errors` (6.65s), `focused` exit 1 (11.37s): `25/27` passed, `2` failed (both new missing-kind tests). (Initial `.artifacts/forecast681/red` failed build with 5 CS1061 property-name typos in new tests, fixed before `red2`.)
- **CSharpier:** `dotnet csharpier format` + `dotnet csharpier check` on all 5 modified C# files -> exit 0 (1.22s).
- **Final Release Gate (`.artifacts/forecast681/final2`, `ALL_PASSED=True`):**
  - `scripts/run-task-gates.ps1 -OutDir .artifacts/forecast681/final2 -Phase final -FocusedProject both -FocusedFilter 'FullyQualifiedName~BrewSessionAnalysisReadRepository|FullyQualifiedName~BrewSessionActualForecast'`
  - `diff-check` exit 0 (0.11s), `git-status` exit 0 (0.06s), `build` exit 0 `0 warnings / 0 errors` (6.84s)
  - `focused-app`: `32/32` passed (2.51s, `.artifacts/forecast681/final2/trx-focused-app/focused-app.trx`)
  - `focused-infra`: `37/37` passed (10.63s, `.artifacts/forecast681/final2/trx-focused-infra/focused-infra.trx`)
  - `Application.Tests`: `1356/1356` passed (3.94s, `.artifacts/forecast681/final2/trx-app/app.trx`)
  - `Infrastructure.Tests`: `3604/3604` passed (58.79s, `.artifacts/forecast681/final2/trx-infra/infra.trx`)
  - `CONCURRENT_WALL = 60.78s`; `summary.json`: `.artifacts/forecast681/final2/summary.json`. (Initial `final` caught Brix 3-decimal rounding `11.472` vs `11.47` in new test assertion; updated to `11.472` / `15.076` matching raw oracle `11.47200` / `15.07616`.)
- **Targeted SELECT-only GET (`BrewSessionAnalysisReadTests`):**
  - `dotnet test server/tests/BrewBotApp.Get.IntegrationTests/BrewBotApp.Get.IntegrationTests.csproj -c Release --no-build --filter 'GetScenario=sessions.forecast|GetScenario=sessions.forecast.analysis'`
  - Result: `2/3` passed, `1` failed (19.22s, `.artifacts/forecast681/final2/get-forecast.log`, `.artifacts/forecast681/final2/trx-get/get-forecast.trx`).
  - Passing: `ForecastActualCompositionAsync_reads_live_postgresql_session_and_enforces_ownership_and_archival`, `Forecast_source_selects_owner_c_preboil_gravity_and_computes_selected_measurement_provenance`.
  - **Gap (not a code regression):** `Forecast_uses_latest_reference_for_late_mapped_usage_preserves_zero_color_and_enforces_isolation` requires the `session-analysis-v1` persistent profile (`SessionAnalysisFixtureIds.UsageNullCanonical`), whereas active `.env.get-tests.local` points to `actual-results-v1` (zero provisioning, refresh, or profile switching performed per policy). No secrets logged.

## Cleanup & Confirmation
- `git status -sb` confirms only the 6 allowlisted files + this report modified; nothing staged or committed.
- Note on batching: `CountingUnitOfWork` counts table access (`CanonicalIngredientQueryCount == 1` when null-kind mapped usages exist, `0` otherwise), not SQL round trips; batching is verified by single outside-loop `ToListAsync` materialization and EF `.ToQueryString()` check.
- All writes and commands stopped prior to publishing `RESULT`.

## Codex acceptance
Verified both RED failures and final2 Release summary, per-run exits 0 and TRX counters
for all four offline batches (0 failures/skips). Treat tests_final as offline only:
the original GET batch did not pass in full. No repeat of passing cases.
Initial child variable override failed reader identity validation before testing
(.artifacts/forecast681/codex-get-b). Used the documented B settings file instead:
BREWBOT_TEST_READ_ENV_FILE pointing to the session-analysis-v1 reader in child only;
same Release --no-build GET project, FullyQualifiedName~Forecast_uses_latest_reference_for_late_mapped_usage:
1 passed / 0 failed / 0 skipped, 11.10 s, exit 0 (.artifacts/forecast681/codex-get-profile-b).
All three selected scenarios now covered. No shared settings changes or DB mutations.
This GET covers known historical Malt; null-kind behavior verified offline.
The design oracle used two decimal places for Brix; actual API uses three as tested.
Gate evidence retained; no temporary source or generated fixtures to remove.

Cleanup follow-up: automatic command policy rejected removal of reviewed gate
artifacts under .artifacts/forecast681 and .artifacts/pack19. Retained locally;
remove only those step-owned logs when permitted. No DB resources were created.
