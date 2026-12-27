# P2-SESSION-AUTODETECT — 9b865c6daab3 P2 #1
Authority: 2026-12-25 external-reviews-followup-for-codex §1.3,
BrewSessionTransactionGuard, BrewBotDbContext and BrewActualResultAutoRecalculator.
Follow AGENTS/GEMINI, handoff, test-first, architecture, C#, verification,
review and cleanup rules. No commits. Exact allowlist:
server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionTransactionGuard.cs
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionStepsAutoRecalculationTests.cs
docs/superpowers/reports/2026-12-27-session-autodetect-antigravity.md

Decision: reject unsupported scoped EF configuration before shared session
transactions, rather than changing global SaveChanges semantics or toggling a
caller's setting. Session step, lifecycle, postbrew and usage commands rely on
ordinary CLR mutations being detected at each flush, including suppressed
version advance for calculation pointers. A clean tracker on entry does not
guarantee those later changes would be detected. No Application/API change.
- RED first: add focused theory cases for CorrectStepTimingAsync on selected
  completed boil step in Brewing and Cancelled with valid prior ActualResult
  and CurrentCalculationId (seed via successful completion on default settings).
  Start disabled attempt with CLEAN tracker and unrelated Unchanged tracked
  entity. Assert InvalidOperationException identifying AutoDetectChangesEnabled,
  no transaction start, flush, commit, rollback or new domain writes vs setup,
  versions/timing and pointer unchanged (check independent durable snapshot
  and working state), tracker and caller flag intact. Ensure Cancelled setup
  is reflected in independent working baseline (CaptureSnapshot after setup);
  also compare durable store against its own before-attempt snapshot. Re-enable detection
  explicitly and retry same valid command on same UoW: success, correct
  time and version, new calculation and pointer for Brewing, cleared pointer
  without new calculation for Cancelled. Preserve dirty tracker coverage.
- GREEN only after observing RED on valid commands. Keep explicit DetectChanges
  and pending-change rejection first (even disabled); next reject disabled
  detection with actionable InvalidOperationException before BeginTransactionAsync.
  Do not detach, clear, change flags, alter version behavior or suppress writes.
  No unrelated guards, shared test store edits, global EF changes, SQL, DB, integrations.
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
For focused coverage build Release -m first, then same test commands with
--filter "FullyQualifiedName~BrewSessionStepsAutoRecalculationTests|FullyQualifiedName~BrewSessionPostBrewAutoRecalculationTests|FullyQualifiedName~BrewSessionUsageAutoRecalculationTests|FullyQualifiedName~BrewSessionStepCommandsTests" and unique directories.
Capture stdout/stderr under .artifacts/session-autodetect-661/ per run.
Report files, commands, CPU, parallelism, elapsed, exit codes, TRX counters,
focused evidence, gaps, cleanup and evidence retained. Stop all writes/commands
before RESULT then scripted wait. Codex owns only ignored
.artifacts/phase2-661-prep/ for planning from committed HEAD while running.
