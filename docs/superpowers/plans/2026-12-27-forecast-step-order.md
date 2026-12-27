# P2-FORECAST-STEP-ORDER — BRE-12 29710d5dc2d7 P2 #3
Authority: 2026-12-26-forecast-timing first usable candidate by Position;
BrewPlanStepConfiguration ck_brew_plan_step_value_kind; current read repository.
Follow AGENTS/GEMINI, handoff, test-first, architecture, C#, verification,
database, review and cleanup rules. Test-only; no commits. Exact allowlist:
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionAnalysisReadRepositoryTests.cs
docs/superpowers/reports/2026-12-27-forecast-step-order-antigravity.md

- RED on invalid fixture first: in existing LoadForecastSourceAsync timing
  test, assert the ingredient-linked children in this scenario use valid
  Action rows. Current Addition is not a valid persisted kind. Report this
  accurately as fixture RED, not a production or SQL defect.
- GREEN: fix all eight Addition children to Action. Retain existing coverage
  for unusable offset, parent temperature, explicit zero, languages and
  intentionally impossible foreign-parent negative data (clearly mark that
  as defensive, not a valid database fixture).
- Pin existing candidate order via public repository: for piRuBoil add
  a second USABLE Action at position 20 under same valid parent, offset
  2700 of 3600 => 900s, inserted BEFORE position 10 (3000 => 600s).
  Give both distinct valid temperatures and stable IDs with lower ID for
  the later position. Assert 600 and its temperature for uRu. Then swap
  positions only (not registration order), reload and require 900 and its
  own temperature. Assert no double-subtraction fields and unchanged uEn.
  Preserve all prior assertions. Ordering part should pass against existing
  implementation; no mutation of production to force RED. No DB/SQL change
  or proof claimed. No new dependencies or production edits.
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
--filter "FullyQualifiedName~BrewSessionForecast|FullyQualifiedName~BrewSessionActualForecast|FullyQualifiedName~BrewSessionAnalysisRead" and unique directories.
Capture stdout/stderr under .artifacts/forecast-step-order-685/ per run.
Report files, commands, CPU, parallelism, elapsed, exit codes, TRX counters,
focused evidence, gaps, cleanup and evidence retained. Stop all writes/commands
before RESULT then scripted wait. Codex owns only ignored
.artifacts/phase2-685-prep/ for planning from committed HEAD while running.

File protocol: RESULT is a state, not DONE. Use result.outcome="completed"
on success ("incomplete" or "blocked" otherwise), result.message (not
summary), result.commands_stopped=true and exact result.report_path.
Wait using scripted monitor.
