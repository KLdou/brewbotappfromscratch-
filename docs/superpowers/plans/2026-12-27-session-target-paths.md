# P2-SESSION-TARGET-PATHS — 1677d528b094 P2 #2-3
Isolated session-analysis-v1 command; target directory B exclusively
contains the canonical settings and recovery marker names if present.
AGENTS/GEMINI handoff, test-first, C#, database, verification, cleanup.
Exact allowlist:
server/tests/BrewBotApp.TestSupport/Postgres/Reads/SessionAnalysisGetPaths.cs
server/tests/BrewBotApp.Infrastructure.Tests/Postgres/SessionAnalysisGetGuardTests.cs
server/tests/BrewBotApp.Infrastructure.Tests/Postgres/SessionAnalysisGetMaintenanceTests.cs
docs/superpowers/reports/2026-12-27-session-target-paths-antigravity.md

- RED: synthetic temp fixture, regular file in place of B directory;
  exercise PrepareAsync with valid A and fake provisioner to demonstrate
  failure before provisioning, target bytes unchanged. Test wrong-case
  sibling names individually for B settings and recovery state using real
  directory enumeration (works even without coexisting case variants).
  Positive controls missing directory, empty and exact canonical names.
- GREEN: EnsureNoUnexpectedFilesInTargetDirectory fails closed for
  regular file instead of directory, compare enumerated filenames ordinal
  exactly; use existing target-dir diagnostic; preserve other paths and
  recovery, Git and reparse checks. No platform-wide path changes.
  No real settings/credentials/DB, integration, provisioning, fingerprint
  edits or commits. Only test-local temp fixtures/fakes.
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
Capture stdout/stderr under .artifacts/session-target-paths-757/ per run.
Report files, commands, CPU, parallelism, elapsed, exit codes, TRX counters,
focused evidence, gaps, cleanup and evidence retained. Stop all writes/commands
before RESULT then scripted wait. Codex owns only ignored
.artifacts/phase2-757-prep/ for planning from committed HEAD while running.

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
