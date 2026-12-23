# ER-ACTUAL-CODES — acceptance 2026-12-23

Accepted stopped #466 against 3749e19. Reviewed the full writer change, tests and tool note. Clarified only the card wording at acceptance. The inherited b198a9161271 observation is fixed: null list, null/empty/blank item or exact duplicate now fails CalculationSnapshot before any Add. Empty lists, distinct case variants and submitted order survive in receipt and calculation. The ordinal predicate matches TryReadStringArray; historical audit formats unchanged. Checked all four original assertion failures and the green TRX. See companion report for executor commands and usage-history-filter acceptance for P3 #1 and #2.

Codex verification: 16 logical processors. dotnet tool restore 0.38s; dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore 32.33s; dotnet csharpier format . 1.14s; scripts/check-code-style.ps1 43.90s; dotnet build server/BrewBotApp.slnx -c Release -m 2.98s. All exit 0. Tests: dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --logger trx --results-directory <unique> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0.

- Infrastructure | FAIL 2984/1/0 passed/failed/skipped | 168.58s TRX | wrapper exit 1, native exit ?
  ReadFixtureSourceDriftTests.Candidate_generation_detects_source_drift_without_changing_fixture_data (actual-profile-data), line 51: initial generator child exit -1073741502 before drift comparison.
  Evidence: .artifacts/codex-codes-467/ (TRX and logs retained for unexplained child exit).
- Retry --filter FullyQualifiedName~ReadFixtureSourceDriftTests.Candidate_generation_detects_source_drift_without_changing_fixture_data | PASS 24/0/0 | 37.61s | exit 0
- Infrastructure retry | PASS 2985/0/0 | 159.00s | exit 0

PowerShell stopped on native stderr on first run. Both reruns used the same binaries and concurrency, with output captured and native exit saved. No change to generator, fixture or test. No affected GET or schema; no database integration selected. Removed verified er-codes-464 and codex-codes-467-retry logs/TRX and directories; both absent.
