# Phase 2 | measurement transaction evidence and entry guard
Base 502beb8 feat/application. External review 2ea129b38c04 #2-3 verified at original
and baseline. Follow AGENTS.md, GEMINI.md, docs/decisions/2026-10-11-targeted-integration-tests.md.
Only edit:
- server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/BrewMeasurementSlice8BDatabaseTests.cs
- server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteScopeTests.cs
- server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.Transaction.cs
- docs/superpowers/reports/2026-12-23-measurement-final-commit-guard-antigravity.md
No register/plan edits, commits, schema, dependencies, general UoW, detach refactor or other domains.
1. Two-scope selection regression: retain all prior stale-state and response checks.
Read persisted OG version after B in fresh isolated AsNoTracking context for owner/session,
assert unique OG -> m2. After A commit independently reread in another fresh context
(no tracker resets on A/B): persisted session v7, unique OG -> m3 and OG version exactly B+1.
Build-only integration test extension; explicitly defer execution, no live DB.
2. Unit TDD: prove one detection pass at transaction entry on ordinary attached CLR mutation
for auto enabled and disabled (EF events or equivalent, isolate guard from setup/assertions).
Reject before transaction, preserve pending state, retain existing cancellation and recovery tests.
Run and record actual RED for double detection before production edits. Then avoid redundant
explicit DetectChanges when auto is enabled; ensure explicit detection if disabled, no toggling.
Run targeted GREEN. No test weakening, no production instrumentation.
Final gates (scope all formatting changes to allowlist; record unexpected drift):
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
./scripts/check-code-style.ps1
git diff --check
git status --short
dotnet build server/BrewBotApp.slnx -c Release -m
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --logger trx --results-directory <unique> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
One final build after last edit. No affected GET or schema, no integration or DB runs.
Capture stdout/stderr under .artifacts/measurement-scope-469/ per run. Report files, commands,
exit codes, CPU, parallelism, elapsed, current TRX counters, RED causes, limitations,
cleanup, evidence retained for acceptance, confirmation commands/writes stopped.
No weakening tests. Stop commands/writes before RESULT then scripted wait.
