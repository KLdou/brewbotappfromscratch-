# P2-MEASUREMENT-DURABILITY — 9c6e117ab6d2 P2 #3 (measurements)
Authority: external-reviews-followup-for-codex 2026-12-25 §1.3,
EfUnitOfWork, BrewMeasurementWriteRepository, BrewActualResultAutoRecalculator.
Follow AGENTS/GEMINI, handoff, test-first, C#, verification and review rules.
Offline tests only, no commits. Exact allowlist:
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteAutoRecalculationTests.cs
docs/superpowers/reports/2026-12-27-measurement-durability-antigravity.md

- Strengthen StageAsync_failure_inside_ChangeSelection_Revise_and_Correct...
  for all three commands. Same real EfUnitOfWork and dummy context for repo
  and real auto-recalculator. Inject failing writer only. Assert writer
  reached once after domain flush, unchanged error, one rollback and no
  commit or subsequent flush relative to setup. Dispose new contexts.
- Compact independent scalar snapshots (no shared row or JSON references).
  Seed durable baseline after successful setup before failing command:
  include explicit CurrentCalculationId=null setup in Correct baseline.
  Only successful flush updates tentative; commit publishes last successful
  flush ONLY (never live rows). Rollback discards tentative. Check actual
  tentative domain changes at writer entry and baseline unchanged through
  fresh durable reader after rollback. Include session version/pointer, OG
  role/selection, measurement and revision pointers, revisions, corrections,
  events, operations, audits, calculations and input links. Preserve real
  non-null prior calculation for Revise. No poisoned UoW reuse.
- Also fail final pointer flush on a selected measurement path: real writer
  successfully flushed new calculation + measurement input, then throw a
  distinct unmapped exception when pointer is being saved, before storing
  that flush. Verify exact exception, one rollback, zero new commits, prove
  preceding tentative snapshot had calculation and link but previous pointer;
  verify full durable rollback. Include durable success control with exact
  published calculation, pointer, selection and input revision.
- Behavioral RED before fixes against original fake (e.g. inspect lists
  as reader after rollback). No manufactured failures. Report limitations.
  No production edits, SQL, integrations, DB writes or unrelated changes.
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
--filter "FullyQualifiedName~BrewMeasurementWriteAutoRecalculationTests|FullyQualifiedName~BrewMeasurementCommandsTests" and unique directories.
Capture stdout/stderr under .artifacts/measurement-durability-653/ per run.
Report files, commands, CPU, parallelism, elapsed, exit codes, TRX counters,
focused evidence, gaps, cleanup and evidence retained. Stop all writes/commands
before RESULT then scripted wait. Codex owns only ignored
.artifacts/phase2-653-prep/ for planning from committed HEAD while running.
