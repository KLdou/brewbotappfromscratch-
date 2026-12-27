# P2-STEP-PREFLIGHT — d306c3c6a929 P3-4
Authority: 2026-12-25 external-reviews-followup-for-codex §1.3, Slice 7A
step commands and schedule, EfUnitOfWork.RollbackCleanCoreAsync.
Follow AGENTS/GEMINI, handoff, test-first, architecture, database, verification,
C#, review rules. Context7 first if needed. No commits. Exact allowlist:
server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionWriteRepository.Steps.cs
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionStepsAutoRecalculationTests.cs
docs/superpowers/reports/2026-12-27-step-preflight-antigravity.md

- CommitStepTransitionAsync checks changed versions AFTER applying updates
  to tracked steps and returns conflict by disposal (poisons EfUnitOfWork).
  For StartStep, CompleteStep, ReportTemperatureReached incl. auto-start,
  CorrectStepTiming, plan changes locally incl. cascade, preflight versions
  and apply to the actual tracked rows only after all checks pass. Use one
  shared staging path, keep scheduler and transition rules single-sourced.
  No blanket rejection of unchanged max steps, tracker clearing, reattaching,
  restoring already-mutated rows or rollback workarounds.
- Keep target/explicit errors and validation order. Changed dependent or
  auto-start sibling max: Conflict/ExpectedSessionConcurrencyVersion via
  RollbackCleanAndFailAsync; preserve ExpectedStepConcurrencyVersion on target.
  Preserve event order, atomic saves, selected boil recalc, replay, timing,
  version advancement once per changed row, owner scope, terminal correction.
- Behavioral RED through actual commands: auto-start max sibling and real
  changed pending cascade at max; cover each entry point. Assert original
  values including timestamps/status/versions unchanged for all, no additions,
  flush/recalc/commit, one clean rollback, reusable same UoW (retry success).
  Verify unchanged max sibling succeeds and normal versions/cascade/replay.
- No stale tracking fix in this task, no other writers, public contracts,
  GET, DB changes or integrations.
Behavioral RED then GREEN; no compilation-only RED. Final gates:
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
For RED build Release -m first, then same test commands with
--filter "FullyQualifiedName~BrewSessionStepsAutoRecalculationTests|FullyQualifiedName~BrewSessionStepCommandsTests" and unique directories.
Capture stdout/stderr under .artifacts/step-preflight-625/ per run.
Report files, commands, CPU, parallelism, elapsed, exit codes, TRX counters,
RED evidence, gaps, cleanup and evidence retained. Stop all writes/commands
before RESULT then scripted wait. Codex owns only ignored
.artifacts/phase2-625-prep/ for planning from committed HEAD while running.
