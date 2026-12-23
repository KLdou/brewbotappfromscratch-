# ER-BOIL — Codex acceptance, 2026-12-23

Reviewed stopped #458 against 406cd18 and review c91b31df6618, all source, fixture, tests, tool card and plan. Accepted.

1. Reject empty CurrentCalculationId after ownership/status/version checks before preview or flush. The current writer already rejected it after flush; the preview and late failure still needed correction.
2. Confirmed replay now requires issued <= confirmed <= committed < expires, UTC historical values only. Checked one microsecond before, equality and after expiry, and delayed retry.
3. Staged vs durable fixture proves phase-two failure rolls back the first flush; successful advance and commit exception with unknown outcome covered using EfUnitOfWork, no automatic retry. This is not PostgreSQL durability evidence.
4. Clear of the stored dangling step returns InvalidData(BoilStepId); arbitrary and foreign IDs retain NotFound(StepId).
5. Reject parser consolidation as a separate refactor: strict UTC checks in BrewSessionBoilStepAuditSnapshots and BrewMeasurementSelectionAuditSnapshots have no demonstrated behavioral disagreement.

Checked executor RED and GREEN TRX against the three behavioral failures in the companion report. Independent verification (16 logical processors, seconds, exit 0 each):

- dotnet tool restore 0.38; dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore 33.54
- dotnet csharpier format . 1.27; scripts/check-code-style.ps1 41.18; dotnet build server/BrewBotApp.slnx -c Release -m 2.74
- Infrastructure.Tests Release --no-build -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0 | PASS 2978/0/0 passed/failed/skipped | 151.79s | exit 0

No GET or schema change; no integration suite selected. Removed verified er-boil-456 and codex-boil-459 logs/TRX and directories; both absent. No outstanding cleanup.
