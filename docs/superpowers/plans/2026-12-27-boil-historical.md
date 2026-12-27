# P2-BOIL-HISTORICAL — 05c20eabea10 P2 #2
Authority: 2026-12-25 external-reviews-followup-for-codex §1.3;
BrewSessionBoilStepValidation.BuildConsequenceCodes and
BrewSessionBoilStepWriteRepository.Replay historical compatibility.
Follow AGENTS/GEMINI, handoff, test-first, C#, verification, review rules.
Test-only coverage of existing behavior. No commits. Exact allowlist:
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionBoilStepHistoricalPreviewTests.cs
docs/superpowers/reports/2026-12-27-boil-historical-antigravity.md

- Extend existing theory and fixtures concisely, retaining all Completed
  Set and Clear cases. Set replacing Completed by Active (actual start only)
  or Pending (neither actual time), each with/without current calculation.
  Keep live step row and snapshot consistent. Assert independently specified
  ordered legacy/current codes including the required last
  IbuUnavailableWithoutCompletedPositiveBoilInterval (not missing-step).
  No deriving expectations from production code builders.
- Check live preview matches current codes/hash, rejects unexpired legacy
  hash but accepts current confirmation. Replay a previously committed
  legacy operation using matching snapshot + exact legacy codes; require
  original operation, session version and selected snapshot/status/times,
  zero new writes, clean rollback, even when live step has since completed.
- Negative: omit that specific required code from legacy list while keeping
  valid audit and request/preview hashes consistent with the shortened list.
  Require InvalidData/IdempotencyKey and no save/commit; keep existing
  forged-code assertion. Fresh documents per replay, dispose owned fixtures.
  Do not change production or weaken tests. If real failure report evidence.
- No production change expected: do not manufacture a failing baseline.
  Verify focused cases first then full offline gates; no integrations or DB.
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
--filter "FullyQualifiedName~BrewSessionBoilStepHistoricalPreviewTests|FullyQualifiedName~BrewSessionBoilStepPreviewTests" and unique directories.
Capture stdout/stderr under .artifacts/boil-historical-637/ per run.
Report files, commands, CPU, parallelism, elapsed, exit codes, TRX counters,
focused evidence, gaps, cleanup and evidence retained. Stop all writes/commands
before RESULT then scripted wait. Codex owns only ignored
.artifacts/phase2-637-prep/ for planning from committed HEAD while running.
