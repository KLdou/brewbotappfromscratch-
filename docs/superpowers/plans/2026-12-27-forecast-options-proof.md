# P2-FORECAST-OPTIONS-PROOF — 210c536cfd54 P2 #1-2 and P3
Offline test-only. AGENTS/GEMINI handoff, C#, test-first, verification, cleanup.
Exact allowlist:
server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastOptionsTests.cs
docs/superpowers/reports/2026-12-27-forecast-options-proof-antigravity.md

- DryBasis + 4% moisture already fixed. Prove that malt usage is not
  excluded, predicted into-fermenter volume present and equal between
  padded and canonical MashExtraction/Rager. Same valid source with 1000 ml
  loss: IntoFermenter basis must predict 1000 ml MORE into fermenter than
  MashExtraction. Verify actual IBU method request, not null/null as proof.
- Distinguish single-option overrides from defaults: plan IntoFermenter +
  padded MashExtraction only -> MashExtraction/Tinseth; plan MashExtraction
  + padded Rager only -> MashExtraction/Rager; plan MashExtraction without
  overrides -> MashExtraction/Tinseth. Assert both calculator requests
  (basis, method as applicable) and both canonical DTO labels per case.
  Keep null plan defaults, validation before repo, immutability, empty
  usages and current distinct coverage.
- Use fresh spy + Assert.Single per call or verify exact +1 deltas BEFORE
  reading latest from existing BrewSessionForecastCalculatorSpy. Empty
  usages and invalid options: zero batch/summary calls. No artificial RED,
  production edits, live DB, integration or commits.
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
Focused: build Release -m first, then Application.Tests only with
--filter "FullyQualifiedName~BrewSessionForecastOptions" and unique directories.
Capture stdout/stderr under .artifacts/forecast-options-proof-785/ per run.
Report files, commands, CPU, parallelism, elapsed, exit codes, TRX counters,
focused evidence, gaps, cleanup and evidence retained. Stop all writes/commands
before RESULT then scripted wait. Codex owns only ignored
.artifacts/phase2-785-prep/ for planning from committed HEAD while running.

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
