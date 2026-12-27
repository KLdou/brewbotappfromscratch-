# P2-SESSION-REGISTRY-PRESERVATION — 1677d528b094 P2 #5
Authority: isolated prepare B must not repair or consolidate earlier
generations as a side effect of adding B. Existing LoadEntries reconciles
central and journal; SaveEntry writes that merged list back to registry.json.
AGENTS/GEMINI handoff, test-first, C#, database, verification, cleanup.
Exact allowlist:
server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadDatabaseRegistry.cs
server/tests/BrewBotApp.TestSupport/Postgres/Reads/SessionAnalysisGetMaintenance.cs
server/tests/BrewBotApp.Infrastructure.Tests/Postgres/SessionAnalysisGetMaintenanceTests.cs
docs/superpowers/reports/2026-12-27-session-registry-preservation-antigravity.md

- RED via PrepareAsync synthetic A, absent B, fake reader/provisioner.
  After normal Ready save, set A central stage only to AclConfigured
  (same identity, journal Ready); also test journal-only prior generation.
  Prove existing normal load still reconciles, but isolated create must
  refuse before calling provisioner. Assert specific sanitized preflight
  error, zero provisioning, unchanged registry and journals by file bytes
  (except lifecycle lock), unchanged A, no B settings or recovery marker.
  Control consistent registry continues to work. No modifying real files.
- GREEN add opt-in preflight to existing registry load core, preserving
  existing public signatures and all normal reconciliation/recovery rules.
  Under lifecycle lock on isolated create path before provisioning, fail
  closed if merged entries would add or alter prior central records.
  Compare full typed values by generation, not order or JSON formatting.
  Preserve centralized validation and diagnostics; no second JSON parser.
  Do not change ordinary registry writes, reuse paths, earlier generations,
  fixture fingerprints, schema, migrations or live settings. Offline only;
  no real DB, provisioning, integration or commits.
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
Capture stdout/stderr under .artifacts/session-registry-preservation-761/ per run.
Report files, commands, CPU, parallelism, elapsed, exit codes, TRX counters,
focused evidence, gaps, cleanup and evidence retained. Stop all writes/commands
before RESULT then scripted wait. Codex owns only ignored
.artifacts/phase2-761-prep/ for planning from committed HEAD while running.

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
