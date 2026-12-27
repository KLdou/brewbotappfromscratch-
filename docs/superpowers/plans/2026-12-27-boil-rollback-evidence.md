# P2-BOIL-ROLLBACK-EVIDENCE — c26831f558b0 P2 #1-2
Focused offline test-only work. AGENTS/GEMINI handoff, C#, test-first,
database, verification and cleanup.
Exact allowlist:
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionBoilStepIntegrityTests.cs
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionBoilStepTestSession.cs
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionBoilStepRollbackProbe.cs
docs/superpowers/reports/2026-12-27-boil-rollback-evidence-antigravity.md

- IntegrityTests checks the same cached DurableState before and after a
  failed ChangeBoilStepAsync. Replace that oracle with fresh independent
  value snapshots of actual visible fake tables before, at injected flush
  fault, and after rollback. Use a fresh reader over live session lists,
  NOT committedSnapshot, no shared mutable row/payload references.
  Compare exact IDs, associations, versions and relevant values including
  audit contents, operations/events, session selection/pointer, calculations,
  both input tables, measurement selections/corrections. Preserve existing
  unrelated durable APIs, transaction tests and commit-unknown semantics.
- Use matching nonempty OG/FG selections + hop usage with current revisions
  on success and both failures. See AutoRecalculationTests for shapes
  (different fake); keep this session and real recalculator/UoW. Retain
  fault on flush 2; also inject on final pointer flush after calculation
  inputs flushed. Capture staged facts before throwing; assert OUTSIDE
  callbacks the expected failure identity, new IDs and links present then,
  new pointer on final flush, no leaked staged facts and previous rows and
  pointer restored after rollback, rollback/commit counts. Success must
  prove pointer matches new calculation, exact nonempty measurement
  roles/revisions and usage revision linked to it, version and side effects.
- Keep probes local and small (optional new file above). No production,
  DB, integration, settings, Git index or commits. No artificial RED;
  report a real defect rather than diluting assertions.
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
Capture stdout/stderr under .artifacts/boil-rollback-evidence-777/ per run.
Report files, commands, CPU, parallelism, elapsed, exit codes, TRX counters,
focused evidence, gaps, cleanup and evidence retained. Stop all writes/commands
before RESULT then scripted wait. Codex owns only ignored
.artifacts/phase2-777-prep/ for planning from committed HEAD while running.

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
