# P2-SESSION-PUBLISH-TESTS — 1677d528b094 P3 #2
Offline test-only. AGENTS/GEMINI handoff, C#, database, verification and cleanup.
Exact allowlist:
server/tests/BrewBotApp.Infrastructure.Tests/Postgres/SessionAnalysisGetMaintenanceTests.cs
docs/superpowers/reports/2026-12-27-session-publish-tests-antigravity.md

- Match real provisioner in all simulations: marker callback with Ready
  candidate BEFORE saving Ready, then publish settings. Split interrupted
  publication at both gaps (after callback with prior non-Ready stage
  persisted; after Ready before B settings). Check exact stage and failure
  kind, marker content/generation retained, B settings absent, prior records
  and A preserved, retry refuses for recovery and no repeat provisioning.
- FakeReader must not consult registry. Supply fixture live identities
  independently, check expected manifest (profile and hashes as applicable)
  and calls, including success A/B/A. Vary live identity alone for A and B
  with otherwise matching registry/settings. Assert intended failures,
  stages and no unwanted writes or provisioning; keep positive controls.
- Split different server from same-server collision(s): B database OID
  identical to A and separately reader role OID identical, all other
  fields valid. Check exact refusal rather than incidental fixture errors.
- No artificial RED for test coverage. If production defect, report evidence,
  do not weaken assertions. No production changes, live DB, integration,
  real settings, provisioning, index edits or commits.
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
Capture stdout/stderr under .artifacts/session-publish-tests-769/ per run.
Report files, commands, CPU, parallelism, elapsed, exit codes, TRX counters,
focused evidence, gaps, cleanup and evidence retained. Stop all writes/commands
before RESULT then scripted wait. Codex owns only ignored
.artifacts/phase2-769-prep/ for planning from committed HEAD while running.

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
