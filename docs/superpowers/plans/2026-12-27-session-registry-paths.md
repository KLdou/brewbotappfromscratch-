# P2-SESSION-REGISTRY-PATHS — 1677d528b094 P2 #6
Isolated session-analysis-v1 prepare writes lifecycle.lock and registry.json.
Same ignored/untracked requirements as other affected paths, before writes.
AGENTS/GEMINI handoff, test-first, C#, database, verification, cleanup.
Exact allowlist:
server/tests/BrewBotApp.TestSupport/Postgres/Reads/SessionAnalysisGetPaths.cs
server/tests/BrewBotApp.Infrastructure.Tests/Postgres/SessionAnalysisGetGuardTests.cs
server/tests/BrewBotApp.Infrastructure.Tests/Postgres/SessionAnalysisGetMaintenanceTests.cs
docs/superpowers/reports/2026-12-27-session-registry-paths-antigravity.md

- RED via temp PrepareAsync fixtures and injected validator rejecting
  exactly lifecycle.lock or registry.json inside the registry directory.
  Assert each refusal happens before lock creation/truncation, settings or
  registry mutation, marker or fake provisioning. Verify missing and
  already-present lock cases (preserve sentinel), exact absolute path and
  root passed even when the file is missing. Retain successful controls.
- GREEN add both canonical file paths in SessionAnalysisGetPaths.ValidateAll
  using validated registry path, existing reparse guard and ignored/untracked
  validator. Check before lock acquisition. Keep existing guards, shared
  APIs and diagnostics. No real credentials or settings, no live database,
  integration, provisioning, Git index edits, or commits. Synthetic only.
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
--filter "FullyQualifiedName~SessionAnalysisGet" and unique directories.
Capture stdout/stderr under .artifacts/session-registry-paths-765/ per run.
Report files, commands, CPU, parallelism, elapsed, exit codes, TRX counters,
focused evidence, gaps, cleanup and evidence retained. Stop all writes/commands
before RESULT then scripted wait. Codex owns only ignored
.artifacts/phase2-765-prep/ for planning from committed HEAD while running.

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
