# P2-FORECAST-COLD-HOPS — BRE-12 29710d5dc2d7 P2 #2
Authority: 2026-12-26-forecast-timing and existing cold-side with malt
behavior. Follow AGENTS/GEMINI, handoff, test-first, architecture, C#,
verification, review and cleanup rules. No commits. Exact allowlist:
server/src/BrewBotApp.Application/BrewSessions/BrewSessionActualForecastCalculator.cs
server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionActualForecastCalculatorTests.cs
docs/superpowers/reports/2026-12-27-forecast-cold-hops-antigravity.md

Decision: when the entire non-empty actual ingredient list consists of known
cold-side hop usages (Fermentation or Packaging) and a safe positive normalized
fermenter basis is available, the known hot-side IBU contribution is zero,
not unknown. Do not infer other metrics or call summary with empty inputs.
- RED first: actual hop-only Fermentation, Packaging and mixed cold rows
  without AA/timing/gravity; assert 0 IBU, complete, no exclusions or spurious
  missing-hop diagnostics. No predicted volume, color, FG or ABV invented;
  use existing real delegating spy to prove no summary request. Include safe
  converted PostBoil target. Verify null IBU for no usages, missing/unsafe
  volume and mixed unresolved or unusable hot hop (latter incomplete with
  exact excluded usage). Preserve malt+cold and valid hot+cold contracts.
- GREEN: track known cold-only state during existing iteration, no second
  scan. Only supply 0 for above narrow fallback. Respect existing
  MashExtraction missing-loss protection. Never treat an empty accepted-hop
  list alone as proof. No public shape, shared calculations, persistence,
  volume normalization or dependency changes. Offline only.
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
Capture stdout/stderr under .artifacts/forecast-cold-hops-681/ per run.
Report files, commands, CPU, parallelism, elapsed, exit codes, TRX counters,
focused evidence, gaps, cleanup and evidence retained. Stop all writes/commands
before RESULT then scripted wait. Codex owns only ignored
.artifacts/phase2-681-prep/ for planning from committed HEAD while running.

File protocol: RESULT is a state, not DONE. Use result.outcome="completed"
on success ("incomplete" or "blocked" otherwise), result.message (not
summary), result.commands_stopped=true and exact result.report_path.
Previous RESULT 679 used unsupported DONE. Wait using scripted monitor.
