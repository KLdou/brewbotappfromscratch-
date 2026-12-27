# P2-BOIL-CLEAR-FIXTURES — c26831f558b0 P3 #3-4
Offline tests only. AGENTS/GEMINI handoff, C#, test-first, database,
verification and cleanup.
Exact allowlist:
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionBoilStepIntegrityTests.cs
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionBoilStepTestData.cs
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionBoilStepWriteTests.cs
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionBoilStepHistoricalPreviewTests.cs
docs/superpowers/reports/2026-12-27-boil-clear-fixtures-antigravity.md

- Clear with requested ID distinct from dangling BoilStepId: cover missing
  AND existing foreign step (same owner other session, other owner same
  session) separately. Actually seed and verify matching foreign row for
  each case with valid version. Require same NotFound(StepId), no writes
  or selection/version change. Retain matching-dangling InvalidData and
  Set controls; unique operation keys.
- Consolidate duplicate repository construction across the three test
  classes into BrewSessionBoilStepTestData. Preserve supplied time provider
  (including delayed replay), confirmation context, caller-owned db overrides
  and lock capture setup. Share one EfUnitOfWork and db with real auto
  recalculator per repository. Thin adapters fine to avoid churn; don't
  change positional bindings, lifetime or weaken test assertions.
- Verify delayed replay and lock-order tests included in focused run.
  No artificial RED for tests. No production, actual DB, integration,
  settings, index edits or commits.
Final gates:
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
./scripts/check-code-style.ps1
git diff --check
git status --short
dotnet build server/BrewBotApp.slnx -c Release -m
Run both next commands concurrently after final build:
dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release --no-build --logger trx --results-directory <unique-app> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --logger trx --results-directory <unique-infra> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
Focused: build Release -m first, then Infrastructure.Tests only with
--filter "FullyQualifiedName~BrewSessionBoilStep" and unique directories.
Capture stdout/stderr under .artifacts/boil-clear-fixtures-781/ per run.
Report files, commands, CPU, parallelism, elapsed, exit codes, TRX counters,
focused evidence, gaps, cleanup and evidence retained. Stop all writes/commands
before RESULT then scripted wait. Codex owns only ignored
.artifacts/phase2-781-prep/ for planning from committed HEAD while running.

File protocol: RESULT is a state, not DONE. Use result.outcome="completed"
on success ("incomplete" or "blocked" otherwise), result.message (not
summary), result.commands_stopped=true and exact result.report_path.
Wait using scripted monitor.
Before implementation reread changed AGENTS.md, GEMINI.md,
docs/agent-file-protocol.md and docs/agent-rules/verification.md
(commit 7e2dead). Report tests_final and include result.tests_final
as JSON Boolean true only for passing tests on unchanged final inputs.
Retain logs, per-run exit codes and TRX through review.
For concurrent test runners use Start-Job with explicit per-run
$LASTEXITCODE saved in .exit files alongside logs and TRX from the
first run. Avoid repeating successful suites due to blank ExitCode.
