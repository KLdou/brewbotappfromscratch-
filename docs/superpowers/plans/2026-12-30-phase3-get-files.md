# ER-GET-FILES — S2-034.01 and S2-033.03

Antigravity, feat/telegram-ai. Handoff, test-first, C#, database, verification, review-and-cleanup.
Only server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadDatabaseRegistry.cs,
server/tests/BrewBotApp.Infrastructure.Tests/Postgres/SessionAnalysisGetMaintenanceRegistryHistoryTests.cs
and ActualResultGetRollbackRecheckTests.cs in same test folder. Report
docs/superpowers/reports/2026-12-30-phase3-get-files-antigravity.md.

Only offline temporary test fixtures. Never access real DBs or change real registry/marker files.
S2-034.01: extend unknown-field test with contradictory earlier duplicate stage inserted into
raw central registry before authoritative member. Ordinary loader must still accept last stage;
strict maintenance must refuse, preserve bytes, avoid leaking values. First demonstrate RED.
Set AllowDuplicateProperties=false only on strictCentralJsonOptions; no other loader changes.
S2-033.03: coverage only. For interrupted rollback A=R async validation add whitespace-only
drift (one ASCII space appended to valid marker). Prove refusal and exact changed bytes retained.
Expected green before implementation; don't weaken assertions. No wholesale patch.
scripts/run-task-gates.ps1 -FocusedProject infra
-FocusedFilter 'FullyQualifiedName~SessionAnalysisGetMaintenanceRegistryHistoryTests|FullyQualifiedName~ActualResultGetRollbackRecheckTests'
-Phase baseline -OutDir .artifacts/ergetfiles/red -SkipFull then -Phase final
-OutDir .artifacts/ergetfiles/final without -SkipFull. Report tests_final, RED and TRX evidence.
Stop commands and writes before RESULT, no commit, resume scripted file wait.

Prior 1856dfa passed 184 focused, 1945 Application, 4009 Infrastructure and 4 PG.
Removed reviewed p3bound gates, retained p3boundpg evidence.
