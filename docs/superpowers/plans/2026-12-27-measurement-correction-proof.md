# P2-MEASUREMENT-CORRECTION-PROOF — 2ae179007e86 P2/P3
Offline test-only; AGENTS/GEMINI handoff, C#, database, test-first,
verification and cleanup.
Exact allowlist:
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultWriterTests.cs
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteSqlTranslationTests.cs
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionBoilStepSqlTests.cs
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewActualResultCommandSqlTests.cs
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/ConfirmationEvidenceSqlGuard.cs
docs/superpowers/reports/2026-12-27-measurement-correction-proof-antigravity.md

- Writer StageAsync with distinct selected OG/FG revisions, no persisted
  correction. Keep current outer MeasurementRevisionId mutation test.
  Add isolated mutation of ONLY FG CorrectionOutcome.MeasurementRevisionId
  to OG revision; outer FG unchanged. Require InvalidData(MeasurementInputs)
  and zero staged entities. Fresh matched positive control must stage
  correction and calculation input referencing the same FG revision;
  assert exact links. Do not weaken other guards.
- Separate extracting the SELECT list from classifying direct raw confirmation
  projections for the simple EF SQL under test. Share a small test helper
  across measurement, boil-step (digest and confirmation_source_message_id)
  and actual-result (digest only). Preserve other assertions incl separate
  source_message_id and query shape checks. No general SQL parser needed.
- No ThrowsAny passing on parse failure. Prove parse success and exact
  classification separately for forbidden vs allowed pairs with spaces,
  LF/CRLF incl newline BEFORE AND AFTER FROM. Both raw fields, quoted and
  unquoted, comma, AS and final positions; keep derived expressions allowed.
  Missing/invalid boundary must fail extraction distinctly. Real translated
  SQL tests must fail closed on extraction failure. Preserve digest-only policy.
- No artificial RED. No production or query changes, integration, live DB,
  settings, staging Git files or commits. Report any genuine defects.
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
--filter "FullyQualifiedName~BrewActualResultWriterTests|FullyQualifiedName~BrewMeasurementWriteSqlTranslationTests|FullyQualifiedName~BrewSessionBoilStepSqlTests|FullyQualifiedName~BrewActualResultCommandSqlTests" and unique directories.
Capture stdout/stderr under .artifacts/measurement-correction-proof-789/ per run.
Report files, commands, CPU, parallelism, elapsed, exit codes, TRX counters,
focused evidence, gaps, cleanup and evidence retained. Stop all writes/commands
before RESULT then scripted wait. Codex owns only ignored
.artifacts/phase2-789-prep/ for planning from committed HEAD while running.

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
