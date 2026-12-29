# P2-STOCK — Inventory Acceptance A, Hop Replacement B, and Fractional Stock (Antigravity)

- **Task**: `P2-STOCK` (`docs/superpowers/plans/2026-12-30-stock.md`)
- **Outcome**: `completed`
- **tests_final**: `true`

## Changed Files
- `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/StockAcceptanceDatabaseTests.cs` (new)
- `docs/superpowers/reports/2026-12-30-stock-antigravity.md` (new)

## Coverage Summary (Test-Only Proof, No Production Changes)
1. **Example A — Magnum inventory question**: Resolves canonical `Magnum` via `ICanonicalIngredientQueries.SearchAsync`; seeds owner A packages (80 g @ 12% AA, 100 g @ 14.2% AA, 50 g @ 11.5% AA), foreign owner B package (500 g @ 13% AA), and real FK-consistent recipe/draft plan `BrewPlan X` with 40 g active reservation. Proves via `IInventoryQueries.GetDetailedAsync`, `IInventoryPackageQueries`, `IInventoryReservationQueries`, and `IInventoryMatchingQueries.MatchPackagesAsync` that owner A total = 230 g, reserved = 40 g, free = 190 g, all three AA% package details are preserved, and foreign stock is excluded.
2. **Example B — Hop replacement**: Uses `IInventoryMatchingQueries.MatchPackagesAsync` on 20 g of 12% AA Magnum vs 14.2% AA stock; proves exact rounding contract (`AdjustedAmount = 16.90 g`, `MassRatio = 0.8451`, `EffectiveRequiredAmount = 16.90 g`, `FormulaKey = hop_substitution_ibu_preserving`). Proves unknown original AA returns `UnavailableMissingReference` with null adjustment and explanatory reason, and fresh-context DB inspection confirms stock and ledger remain intact.
3. **Fractional stock deductions**: Executes repeated fractional `IInventoryWasteCommands.RecordWasteAsync` across mass (`kg`/`g`: 1.5 kg -> -250.25 g -> -0.5 kg -> -749.75 g -> 0 g) and volume (`l`/`ml`: 1.5 l -> -333.33 ml -> -0.5 l -> -666.67 ml -> 0 ml) with idempotency replay checks confirming no double decrement, verified in fresh `BrewBotDbContext` and via `IInventoryPackageQueries.ListPackageHistoryAsync`.

## Verification Evidence
- **Run ID**: `28e1147beca74195a6122e5f1f41a8c1`
- **Attempt directory**: `.artifacts/p2stock/28e1147beca74195a6122e5f1f41a8c1/`
- **Environment**: Dedicated PowerShell process mirroring `scripts/verify-persistence.ps1` (`BREWBOT_TEST_RUN_ID`, `BREWBOT_TEST_OWNERSHIP_DIR`, `BREWBOT_TEST_RUNNER_PID`, `BREWBOT_TEST_RUNNER_START_UTC_TICKS`, `BREWBOT_TEST_SCHEMA_EVIDENCE_DIR`, `BREWBOT_TEST_ENV_FILE` pointing to root `.env`; no secrets printed).
- **CPU / Concurrency**: 16 logical CPUs; `dotnet build -m`; `RunConfiguration.MaxCpuCount=0`; `xUnit.MaxParallelThreads=0`.
- **Commands & Results**:
  - `scripts/check-code-style.ps1` -> exit `0` (44,604 ms) — `.artifacts/p2stock/28e1147beca74195a6122e5f1f41a8c1/code-style.log`
  - `dotnet build server/BrewBotApp.slnx -c Release -m` -> exit `0` (3,495 ms) — `.artifacts/p2stock/28e1147beca74195a6122e5f1f41a8c1/build.log`
  - `dotnet test server/tests/BrewBotApp.Postgres.IntegrationTests/BrewBotApp.Postgres.IntegrationTests.csproj --filter FullyQualifiedName~StockAcceptance --framework net10.0 -c Release --no-build --no-restore --logger trx;LogFileName=stock-acceptance.trx --results-directory ... -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` -> exit `0` (15,596 ms; 3/3 passed, 0 failed, 0 skipped, 3 s test duration) — `.artifacts/p2stock/28e1147beca74195a6122e5f1f41a8c1/stock-acceptance.log`, `.artifacts/p2stock/28e1147beca74195a6122e5f1f41a8c1/results/stock-acceptance.trx`
  - `dotnet server/tests/BrewBotApp.TestSupport/bin/Release/net10.0/BrewBotApp.TestSupport.dll cleanup --report ...` (in `finally`) -> exit `0`, `HasFailures=False`, `FindingsCount=0` — `.artifacts/p2stock/28e1147beca74195a6122e5f1f41a8c1/cleanup.log`, `.artifacts/p2stock/28e1147beca74195a6122e5f1f41a8c1/cleanup-report.json`
- **Total elapsed**: 63,863 ms.

## Limitations & Pending Checks
- Only the assigned focused `StockAcceptance` Postgres integration filter was executed; unfiltered persistence suites and other test projects were intentionally not run per plan.
- No staging or commit performed.

## Stop Confirmation
All task file writes and verification commands have stopped before publishing `RESULT`.
