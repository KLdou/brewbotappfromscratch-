# P2-USAGE-IDENTITY-PROOF — 2a30be59c878 P2 #1-3
Offline tests only; AGENTS/GEMINI handoff, C#, test-first, database,
verification and cleanup.
Exact allowlist:
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageIngredientIdentityTests.cs
docs/superpowers/reports/2026-12-27-usage-identity-proof-antigravity.md

- AssumedAvailable RecordIngredientUsageAsync: retain missing ID case,
  seed actual rows matching requested PlanIngredientId for foreign owner
  and their plan, same owner another plan, and same owner + same plan
  previous revision. Verify fixture distinctions. Require NotFound on
  PlanIngredientId with unchanged session version, no operations/usages
  or new writes. Positive control own frozen line with same valid inputs.
- Preserve A record -> ordinary edit -> all-null B snapshot chain. Verify
  MassFraction for A at creation and edit and B null concentration basis;
  no Weight fixture. Retain existing explicit-null and replay coverage.
- Separate real auto-recalculation cases for package replacement:
  A WholeLeaf 12% AA 30g -> 41.52 IBU. B same known form, mass, timing
  but null AA, no AA override. Verify persisted calculation usage input
  references B's exact new revision, EffectiveAlphaAcidPercent null,
  source Unknown, USAGE_ALPHA_ACID_MISSING:<usageBId>, no form warning
  (USAGE_HOP_FORM_UNKNOWN), null IBU. Matched positive control B with
  explicit 12% -> B input, known source, 41.52 IBU. Isolate AA as
  only material difference. Do not mix in production P3 refactoring.
- No production, integration, live DB or Git index/commits. No artificial
  RED; if unexpected defect, report rather than weakening assertions.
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
--filter "FullyQualifiedName~BrewSessionUsageIngredientIdentityTests" and unique directories.
Capture stdout/stderr under .artifacts/usage-identity-proof-793/ per run.
Report files, commands, CPU, parallelism, elapsed, exit codes, TRX counters,
focused evidence, gaps, cleanup and evidence retained. Stop all writes/commands
before RESULT then scripted wait. Codex owns only ignored
.artifacts/phase2-793-prep/ for planning from committed HEAD while running.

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
