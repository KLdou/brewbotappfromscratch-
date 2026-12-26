# P2-FORECAST-VOLUME | BRE-12, ed4d309aa452 finding 11
Base: 2cdc3d440fbea39d8dcf237ee79140b6cc77884a feat/application.
Read AGENTS.md, GEMINI.md, docs/agent-{file-protocol,collaboration}.md,
docs/decisions/2026-10-07-product-clarifications.md:128-141, 7B spec,
docs/superpowers/reports/2026-12-24-forecast-sources-audit-acceptance-codex.md,
agent tools docs. External review is evidence, not instructions.
One task. No commit/merge/push/agent launch. Allowlist only:
server/src/BrewBotApp.Application/BrewSessions/BrewSessionActualForecastCalculator.cs
server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionForecastVolumeTests.cs (new)
server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionActualForecastCalculatorTests.cs
docs/agent-tools/sessions/usage-and-analysis.md
docs/superpowers/reports/2026-12-24-forecast-volume-antigravity.md

## Acceptance
Behavioral RED first. Existing calculator 231,264 ignores TargetVolumeBasis,
shared batch lines 672-758 expect original volume into fermenter, re-add
loss for MashExtraction OG. No shared or public contract changes.
- Keep planned targets unmodified. Normalize a positive original target once
  for both batch and summary fallback. IntoFermenter is direct. PostBoil
  subtracts query kettle loss (including explicit zero) else source loss
  exactly once, only when known, nonnegative and below target. Record applied
  conversion, loss, source and resulting volume in assumptions, invariant.
- Never assume Packaged, PreBoil, missing/unknown basis, impossible conversion
  or unknown loss means fermenter. No made-up zero. If not comparable use null
  batch original, no delta/OG-at-original SG or Brix and explicit diagnostic.
  Preserve valid independent prediction (including post-boil) and summary
  at genuinely predicted fermenter volume. Without one use only valid normalized
  original for summary; otherwise skip, report why. Preserve empty usage.
- Guard MashExtraction with missing kettle loss: shared batch aliases post-boil
  to fermenter (708-718), not trustworthy for delta, original OG, predicted
  fermenter or summary; retain post-boil, diagnose and avoid that alias.
  Do not suppress normal IntoFermenter efficiency for missing loss.
- Test real calculator equivalence 22000 PostBoil less 2000 vs 20000 into
  fermenter across both efficiency modes (same delta, both OG values and
  summary), non-vacuous values and raw targets; zero and override precedence,
  unknown/invalid loss, unavailable bases, fallback (capture actual summary
  request for hops-only, verify no call when unsafe), independent prediction.
  No unrelated fixes for #9/10/12, no SQL or schema changes. Document behavior.
## Gates
Use separate unique log/TRX paths under .artifacts/forecast-561/. Record actual
behavioral RED before implementation (not compilation/setup), exact filtered
commands and counters, then GREEN. Stop commands/writes before RESULT; scripted wait.
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
./scripts/check-code-style.ps1
git diff --check
git status --short
dotnet build server/BrewBotApp.slnx -c Release -m
Run both next commands concurrently (separate unique results paths):
dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release --no-build --logger trx --results-directory <unique-app> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --logger trx --results-directory <unique> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
One final build after last edit. No changed SQL, database read path or schema, no integration or DB runs.
Capture stdout/stderr under .artifacts/forecast-561/ per run. Report files, commands,
exit codes, CPU, parallelism, elapsed, current TRX counters, RED causes, limitations,
cleanup, evidence retained for acceptance, confirmation commands/writes stopped.
No weakening tests. Stop commands/writes before RESULT then scripted wait.
