# Phase 2 | Projection inputs C2 — test-only coverage
Only APPEND independent [Fact] methods inside partial class in
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageProjectionInputTests.cs
and/or BrewSessionUsageProjectionHistoryTests.cs there and write new report
docs/superpowers/reports/2026-12-23-usage-projection-inputs-c2-antigravity.md.
Do not rewrite or remove C1 assertions or edit production. Correct misleading test names
by removing claims of missing scenarios. Follow initial plan and C1.
C1 replaced the initial tests losing real scenarios. Restore explicitly:
- tracked required 20 fulfilled 20: 30->25 (no change), 25->15 (fulfillment 15 reserved
5 with free supply). Two additions 20+15: void excess 15 => still 20 fulfilled no changes.
Assert AffectedLines effective totals before/after and Valid in every success case.
- Partial association 20->10 zero return restores 10 with free stock; unchanged-stock
unlink with 20 free restores 20. Foreign owner session rejected. Keep C1 cases too.
- Check unrelated owner/session, stale previous and void revisions and unlinked non-event
extras don't change totals. Attach a conflicting stale entity to dummy EF ChangeTracker
while unitOfWork fake lists represent committed rows; prove clean facts used. Explicitly
document fake limitation. No unsupported assertions about EF query translation.
No production change, regression coverage may already pass. Do not manufacture RED.
Run selected cases then all normal gates. If defect found report for review.
Base 78e747457055b35db97842f4c9f86a574f15d5ae. Follow AGENTS.md and GEMINI.md. Final gates:
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
./scripts/check-code-style.ps1
git diff --check
git status --short
dotnet build server/BrewBotApp.slnx -c Release -m
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --logger trx --results-directory <unique> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
One final build after last edit. No affected GET or schema, no integration or DB runs.
Capture stdout/stderr under .artifacts/usage-529/ per run. Report files, commands,
exit codes, CPU, parallelism, elapsed, current TRX counters, RED causes, limitations,
cleanup, evidence retained for acceptance, confirmation commands/writes stopped.
No weakening tests. Stop commands/writes before RESULT then scripted wait.
