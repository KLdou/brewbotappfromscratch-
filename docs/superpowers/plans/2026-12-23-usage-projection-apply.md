# Phase 2 | Stage atomic projected reservation effects for BRE-04/05/06
7B ed4d309aa452 #1-6, following usage-projection-inputs. Read 2026-12-23 decision
phase2-usage-and-reminders, usage-accounting-audit, projection and projection-inputs
plans/acceptances, schema modules 01/04/05/06, BrewSessionUsageProjection.Project,
existing Helpers.cs and accepted repository projection builder.
Only new server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.ApplyProjection.cs,
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageProjectionApplyTests.cs
and docs/superpowers/reports/2026-12-23-usage-projection-apply-antigravity.md.
Internal helper using current scoped dependencies, no live route/contract changes yet.
Called only after successful locks + projected preview gates + proof for all cuts, before
other tracked writes; no locks, saves, commit, detach unrelated entries or version bypass.
Separate caller will own transaction, proof and discard on rejection.

Consume exact successful BrewUsageProjectionEvidence from BuildUsageProjectionAsync, owner, operation ID, UTC time; reject
invalid/clarification results and unresolved rows. Single scoped batch for all touched
reservations (none if no changes), no N+1 or per-row reloads. Validate entire batch
BEFORE any mutation or staging. Compare owner, id, plan, frozen revision, line,
canonical/pin, unit, required, original balances/status and concurrency version against
fresh snapshots. Never overwrite unexpected dirty state or rely on stale EF identity map.
Return structured conflict/invalid data for stale/missing/foreign/inconsistent input.
Respect normal concurrency advance once per affected reservation (incl net zero if
two actual transitions); UpdatedAt via existing pattern. Do not mutate untouched rows.
Apply AllChanges as a sequence per reservation: own fulfillment/reversal then any
pool cuts (a reservation may appear in multiple changes). Verify transition continuity,
exact deltas, bounds, final state. Emit matching ReservationEventRow for each actual
change (exact signed amounts + reason, owner/operation/time, unique IDs). For each
reservation cut for sibling/other create ONE OperationPlanImpactRow aggregating
positive reduction and FINAL deficit (unique owner-operation-reservation).
No impact row for pure own fulfillment/restoration. No phantom rows on no-op.
Do not change stock/allocations/plans/session/usage/history or recompute decisions.

Behavioral RED -> GREEN repository fixtures, include real projector output, accepted
100g examples 30 and 70, overuse reversal restoring only available capacity, combined
own+sibling effects, repeated cuts if reachable, no-op, invalid and clarification,
stale tracked/foreign/missing LAST row with zero staged effects across whole batch,
exact events/impact identity and final deficit with prior shortage, bounded query count.
No live GET/schema changes, no live database tests or provider claims.
Base f808d526ac18bee229b16d76deced0f93f4e81c2. Follow AGENTS.md and GEMINI.md. Final gates:
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
./scripts/check-code-style.ps1
git diff --check
git status --short
dotnet build server/BrewBotApp.slnx -c Release -m
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --logger trx --results-directory <unique> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
One final build after last edit. No affected GET or schema, no integration or DB runs.
Capture stdout/stderr under .artifacts/usage-533/ per run. Report files, commands,
exit codes, CPU, parallelism, elapsed, current TRX counters, RED causes, limitations,
cleanup, evidence retained for acceptance, confirmation commands/writes stopped.
No weakening tests. Stop commands/writes before RESULT then scripted wait.
