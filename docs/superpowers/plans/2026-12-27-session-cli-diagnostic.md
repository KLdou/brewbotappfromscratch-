# P2-SESSION-CLI-DIAGNOSTIC — 1677d528b094 P3 #1
AGENTS/GEMINI handoff, test-first, C#, database, verification, cleanup.
Exact allowlist:
server/tests/BrewBotApp.TestSupport/Postgres/Reads/SessionAnalysisGetCommands.cs
server/tests/BrewBotApp.Infrastructure.Tests/Postgres/SessionAnalysisGetCommandTests.cs
docs/superpowers/reports/2026-12-27-session-cli-diagnostic-antigravity.md

- RED exercise RunPrepareAsync with valid arguments and injected runner
  throwing ActualResultGetOperationException as from a shared component
  with a foreign operation label (actual-results-get or predecessor CLI).
  Verify exit 1, empty stdout, exact sanitized diagnostic on stderr:
  operation=prepare-session-analysis-get and original stage, failure and
  nonempty valid SQLSTATE. Ensure no leakage of inner details.
- GREEN bind the operation in the typed exception handler to the outer
  PrepareCommand. Preserve other fields, safe formatting, other commands,
  success, invalid arguments and generic errors. Offline only: no real
  settings, DB, integration, provisioning, Git index changes or commits.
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
Capture stdout/stderr under .artifacts/session-cli-diagnostic-773/ per run.
Report files, commands, CPU, parallelism, elapsed, exit codes, TRX counters,
focused evidence, gaps, cleanup and evidence retained. Stop all writes/commands
before RESULT then scripted wait. Codex owns only ignored
.artifacts/phase2-773-prep/ for planning from committed HEAD while running.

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
