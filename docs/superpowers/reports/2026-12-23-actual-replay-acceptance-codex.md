# ER-ACTUAL-REPLAY / C1 · independent acceptance · 2026-12-23

Reviewed stopped #450 and #454 against af42972, original b8a9d74d7ede and exposed command.
1. Persisted IDs now matched by role/revision, normalized ordered lists and known derived Brix
   are preserved. Compared creation, reuse, mixed outcomes and multiple usage rows.
2. Reuse no longer assumes monotonic process clocks. Exact creation timestamps and links
   still checked for new corrections. Two-key rollback and bidirectional tampering covered.
3. v2 binds row-backed outcomes and usage values; v1 retains key/shape checks, no invented
   Brix. Audit-only SG-derived values have no second source. C1 enforces service bounds,
   precision and compatible units without recalculating. Compared writer assignments, EF
   precision, parser, projections, tests and tool contract. No new queries or schema change.
4. Reject proposed reuse following StageAsync failure. Dec 21 acceptance supersedes the
   draft clean-rollback method: phase 1 has flushed. Scoped UoW design 2026-10-08 lines
   32–35, EfUnitOfWork lines 517/655 and UnitOfWorkPhaseTests lines 40–52 require a fresh
   scope after this rollback to prevent saving rolled-back tracked state. No requirement
   to run a second command on this failed scope. No change to generic transaction semantics.
5. No concrete divergence of parsing behavior. Reject refactor as defect remediation.
See paired audit report/plan and both implementation reports for commands and scope.

Inspected runner TRX including expected behavioral failures. Codex gates on 16 logical CPUs:
dotnet tool restore (0.39s), dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore (34.34s),
dotnet csharpier format . (1.15s), powershell -NoProfile -File scripts/check-code-style.ps1 (41.25s),
dotnet build server/BrewBotApp.slnx -c Release -m (2.98s), all exit 0.
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --logger trx --results-directory .artifacts/codex-actual-455 -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
Infrastructure Release PASS 2974/0/0 passed/failed/skipped 152.51s exit 0.
No GET or schema affected; PostgreSQL mutation checks deferred under targeted policy.
Removed verified step-owned er-actual-replay, er-actual-replay-c1, codex-actual-451 and
codex-actual-455 logs/TRX and consumed boil draft. No unresolved failure evidence.
