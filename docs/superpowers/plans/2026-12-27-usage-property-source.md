# P2-USAGE-PROPERTY-SOURCE — 2a30be59c878 P3
Behavior-preserving refactor. AGENTS/GEMINI handoff, architecture, C#,
test-first, database, verification and cleanup.
Exact allowlist:
server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.Corrections.cs
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageIngredientIdentityTests.cs
docs/superpowers/reports/2026-12-27-usage-property-source-antigravity.md

- Characterization FIRST: extend existing repository tests with nullable
  IngredientKind variation (current A = Hop; B has null kind and, in a
  separate valid control, known kind). Check unspecified on replacement
  selects B even when null, explicit value wins, explicit null clears known
  value, ordinary unspecified edit retains revision even if stock differs.
  Verify revision persisted in fake plus returned DTO. Keep AA and all
  existing property, validation, replay, inventory and IBU checks. Run
  focused tests before production changes; no artificial RED for pure
  refactoring. Report any unexpected baseline failures.
- Corrections.cs only: centralize the 15 repeated ternaries OriginalName
  through GrainState in correction merge. Prefer one local typed generic
  resolver taking patch, replacement value, current value; use presence of
  replacementPackage (not nullable field value) to select source. Single
  precedence rule: explicit patch incl null > B incl null when replacing >
  current revision otherwise. No fallback via ??, reflection, dynamic or
  duplicated snapshot types. Keep each field statically paired. Preserve
  OriginalName validation and existing downstream constraints; keep
  OccurredAt, Notes, quantities, canonical identity, valuation, terminal
  checks, standalone association and other workflows outside this change.
  No new public API, schema, live DB, integration, index edits or commits.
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
--filter "FullyQualifiedName~BrewSessionUsage" and unique directories.
Capture stdout/stderr under .artifacts/usage-property-source-797/ per run.
Report files, commands, CPU, parallelism, elapsed, exit codes, TRX counters,
focused evidence, gaps, cleanup and evidence retained. Stop all writes/commands
before RESULT then scripted wait. Codex owns only ignored
.artifacts/phase2-797-prep/ for planning from committed HEAD while running.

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
