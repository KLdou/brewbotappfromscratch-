# P2-MEASUREMENT-AUTODETECT — 9b865c6daab3 P2 #1 measurement sibling path
Follow-up §1.3 and existing BrewMeasurementWriteScopeTests disabled-mode
recovery contract. Follow AGENTS/GEMINI, handoff, test-first, architecture,
C#, verification, review and cleanup rules. No commits. Exact allowlist:
server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.cs
server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.Corrections.cs
server/src/BrewBotApp.Infrastructure/Repositories/BrewActualResultAutoRecalculator.cs
server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementFlush.cs
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteScopeTests.cs
docs/superpowers/reports/2026-12-27-measurement-autodetect-antigravity.md

Decision: preserve measurement writes with clean tracker and automatic
detection disabled, unlike session gates. Existing dirty guard theory requires
successful retry in this mode. The identity-map fake currently calls
DetectChanges inside FlushAsync even when disabled, masking missed EF updates.
- RED first: extend the existing offline scope fixture to observe EF change
  flags at flush entry BEFORE fake DetectChanges or AcceptAllChanges. Use real
  EfUnitOfWork, dummy BrewBotDbContext and real auto recalculation. When
  disabled avoid triggering detection in the probe. Exercise RecordAsync
  (track newly added measurement as Added then accept it on domain flush in
  the fake, so CurrentRevisionId mutation at next flush is observable) and
  ChangeSelectionAsync (first OG Set on valid data, producing an ActualResult).
  Check specific pointer IsModified, original and exact new values at their
  flush, prior phase without that update, persisted-in-fake version progression
  and committed outcome. Assert caller flag remains false, unrelated clean
  entity intact. No assertions based solely on CLR mutation, call count or
  EF queries after flush. Keep existing enabled, dirty/single-pass and retry
  tests. Both RED failures must demonstrate missed detection.
- GREEN: local internal BrewMeasurementFlush helper taking scoped context,
  UoW and cancellation token. Honor cancellation; only if auto detection is
  disabled explicitly DetectChanges before delegating to UoW SaveChangesAsync.
  Use at existing measurement domain/revision flushes (incl. correction and
  selection) and shared auto-recalculator flushes including Cancelled clear
  and suppressed pointer. Preserve phases, version suppression, guard order,
  rollback and flag ownership. No direct DbContext save, global EF, UoW,
  session gate, API, schema, dependency or integration changes.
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
--filter "FullyQualifiedName~BrewMeasurement|FullyQualifiedName~BrewActualResult" and unique directories.
Capture stdout/stderr under .artifacts/measurement-autodetect-669/ per run.
Report files, commands, CPU, parallelism, elapsed, exit codes, TRX counters,
focused evidence, gaps, cleanup and evidence retained. Stop all writes/commands
before RESULT then scripted wait. Codex owns only ignored
.artifacts/phase2-669-prep/ for planning from committed HEAD while running.
