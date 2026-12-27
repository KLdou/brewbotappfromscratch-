# P2-SESSION-REGISTRY-CLEANUP — 1677d528b094 P2 #4
Authority: isolated session-analysis-v1 prepare; ReadTestDatabaseProvisioner
writes Failed and CleanedUp with timestamps only after completed cleanup.
AGENTS/GEMINI handoff, test-first, C#, database, verification, cleanup rules.
Exact allowlist:
server/tests/BrewBotApp.TestSupport/Postgres/Reads/SessionAnalysisGetGuard.cs
server/tests/BrewBotApp.Infrastructure.Tests/Postgres/SessionAnalysisGetMaintenanceTests.cs
docs/superpowers/reports/2026-12-27-session-registry-cleanup-antigravity.md

- RED via synthetic PrepareAsync tests, valid active A, no settings B,
  target manifest matching prior B. Ready with cleanup date, Failed or
  CleanedUp missing cleanup date must not invoke fake provisioning or
  publish/alter settings, registry or recovery markers. Assert specific
  sanitized preflight-registry failure, not a downstream failure. Control
  Failed and CleanedUp with valid date still allow fake provisioning;
  keep valid Ready duplicate refusal and linked B reuse.
- GREEN only in SessionAnalysisGetGuard.EnsureNoExistingReadyTargetWithoutSettings:
  validate terminal state/date presence consistency on matching target
  entries before ignoring cleaned generations. Do not broaden to unrelated
  manifests, change shared registry or auto-repair. Preserve current checks.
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
Capture stdout/stderr under .artifacts/session-registry-cleanup-753/ per run.
Report files, commands, CPU, parallelism, elapsed, exit codes, TRX counters,
focused evidence, gaps, cleanup and evidence retained. Stop all writes/commands
before RESULT then scripted wait. Codex owns only ignored
.artifacts/phase2-753-prep/ for planning from committed HEAD while running.

File protocol: RESULT is a state, not DONE. Use result.outcome="completed"
on success ("incomplete" or "blocked" otherwise), result.message (not
summary), result.commands_stopped=true and exact result.report_path.
Wait using scripted monitor.
Before implementation reread changed AGENTS.md, GEMINI.md,
docs/agent-file-protocol.md and docs/agent-rules/verification.md
(commit 7e2dead). Report tests_final and include result.tests_final
as JSON Boolean true only for passing tests on unchanged final inputs.
Retain logs, per-run exit codes and TRX through review.
