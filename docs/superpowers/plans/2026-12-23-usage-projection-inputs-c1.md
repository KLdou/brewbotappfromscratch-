# Phase 2 | Projection inputs correction C1
Same four .cs paths and boundaries as docs/superpowers/plans/2026-12-23-usage-projection-inputs.md.
Only new report docs/superpowers/reports/2026-12-23-usage-projection-inputs-c1-antigravity.md.
Preserve initial report. Behavioral RED before fix, GREEN and full gates.

1. Original plan "Do not drop live demand ... fail closed on contradictory evidence."
Projection.cs around 501 silently drops relevant Active positive other-plan demand
when plan is absent/archived/current revision differs. Own query filters revision
before detecting this too. Contradictory active commitments MUST reject with
InvalidData rather than make capacity available or cut a substituted plan/revision.
Historical inactive/released/void, unrelated pools and foreign data still ignored.
Correct test lines 91+: wrong revision Active 999g is NOT inert. Keep released
historical 999g ignored plus separate RED for active mismatch (own and other),
missing/archived plan and missing exact owned revision. Reject unknown session status.
Simplify fixed point: pinned rows consume ONLY their exact package and its CURRENT
canonical, NOT historical reservation canonical. Seed touched unpinned canonicals
and touched exact pins plus physical packages, then load pool packages once and
all matching reservations once, no iterative expansion along historical IDs or
8-round truncation. Reject missing required pin; don't include unrelated pools.
2. Require physical evidence for Record (one -amount), Associate (one zero)
and PackageSwap (old exact +0..old amount and distinct new -proposed amount).
Correct/Void same package only incl zero physical delta for association; ensure
old package always in evidence, even if PackageDeltas empty on unchanged stock.
No negative return on void or return > old amount. Caller owns actual ledger
validation. Reject duplicate deltas, wrong identity and missing required evidence.
3. Original test labelled cross_pool_swap and pinned_shared_capacity never changes
canonical or sets a pin. Add actual numeric cases for both, pinned historical
canonical changed unrelated pool ignored, different-pool future loss, candidate
clarification plus ordered choice, terminal, full association reversal zero return,
stale tracked row vs clean projection, unrelated/void/null-line usage, invalid
current revision and same op multiple usages. Ensure Valid in success cases
including no-ops (Invalid also yields empty lists). Do not infer links from package.
No changes to public routes or other files.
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
Capture stdout/stderr under .artifacts/usage-525/ per run. Report files, commands,
exit codes, CPU, parallelism, elapsed, current TRX counters, RED causes, limitations,
cleanup, evidence retained for acceptance, confirmation commands/writes stopped.
No weakening tests. Stop commands/writes before RESULT then scripted wait.
