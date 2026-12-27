# P2-POSTBREW-STEPS — 997868254e11 #10
Authority: 2026-12-25 external-reviews-followup-for-codex §1.2; Slice 7C
TransitionStageAsync, Slice 7A CompleteStep and BrewSessionStepScheduler,
EfUnitOfWork.RollbackCleanCoreAsync (requires no dirty changes).
Follow AGENTS/GEMINI, handoff, test-first, architecture, database, verification,
C#, review rules. Context7 first if needed. No commits. Exact allowlist:
server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionPostBrewWriteRepository.cs
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionPostBrewAutoRecalculationTests.cs
docs/superpowers/reports/2026-12-27-postbrew-steps-antigravity.md

- In TransitionStageAsync completion fill missing EstimatedStartAt with
  effective ActualStartAt (existing actual start, else effectiveOccurredAt)
  like Slice 7A. Never replace an existing estimate. Preserve actual-end,
  start-step, duration and status rules, timestamp precision, audit, replay.
- Currently a pending dependent whose cascade changes can have version
  long.MaxValue discovered AFTER mutating tracked rows and advancing earlier
  versions. That makes RollbackCleanAsync invalid. Plan prospective row values
  and scheduler cascade on local state before modifying any tracked row;
  preflight all and only changed steps. Preserve specific explicit target errors,
  guard order and Conflict/ExpectedSessionConcurrencyVersion for changed
  dependent overflow. No blanket rejection for unchanged max rows.
  Apply validated changes once, advance each changed step once and keep
  existing session advance, recalc and save ordering. No duplicated scheduler
  algorithm, no detaching/clearing caller state or rollback workarounds.
- Behavioral RED via TransitionStageAsync: complete pending and active
  (actual differs from occurrence), preserve existing estimate; a real
  schedule dependency changing at max version must fail cleanly, assert
  unchanged rows incl. timestamps/status/versions, no additions, no recalc,
  no save or commit, clean rollback. Unchanged max dependent succeeds;
  combined complete + start successful cascade and replay stay correct.
- No other writer, public contract, GET, DB changes or integrations.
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
--filter "FullyQualifiedName~BrewSessionPostBrewAutoRecalculationTests|FullyQualifiedName~BrewSessionPostBrewCommandsTests" and unique directories.
Capture stdout/stderr under .artifacts/postbrew-steps-621/ per run.
Report files, commands, CPU, parallelism, elapsed, exit codes, TRX counters,
RED evidence, gaps, cleanup and evidence retained. Stop all writes/commands
before RESULT then scripted wait. Codex owns only ignored
.artifacts/phase2-621-prep/ for planning from committed HEAD while running.
