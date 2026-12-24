# P2-USAGE-ASSOCIATION-IMPACT / BRE-06
Base: dd01b5d503dc972f480fda0eed461d3891596108 (feat/application). One assignment for Antigravity.
Source: 2026-12-23-phase2-usage-and-reminders; slice 7B design; usage-accounting-audit,
usage-projection*, usage-plan-lines, usage-record-impact and usage-correction-impact reports;
agent-tools/sessions/usage-and-analysis.md and ed4d309aa452 #2/3/6.
Allowlist (including new AssociationImpactTests.cs):
server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository{.Corrections,.Helpers,.AssociationImpact}.cs
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsage{AssociationImpact,PlanLine,WriteReplay,AutoRecalculation}Tests.cs
docs/agent-tools/sessions/usage-and-analysis.md
docs/superpowers/reports/2026-12-24-usage-association-impact-antigravity.md
No other public contracts, schema, GET, calculation, adapters or migrations; no commit/push.

Replace FulfillOwnPlanReservationOnAssociationAsync (old synthetic stock deduction with
empty pools) in Associate only. Same owner/stock+plan lock and validated current session.
Use projection operation Associate: exact resolved line, existing usage null, positive
amount, exactly one package delta ZERO. No physical stock check for second consumption,
no fresh transaction, package version or balance change, no restoration even after
later void. Preserve source tx restrictions, signed allocation capacity under lock;
overallocated or negative net cannot justify extra allocation. Do not silently turn
association consent into reservation cut consent. Existing deficits cannot
justify new cuts under zero delta. Apply accepted staging once
only after choice and all gates; keep terminal history closed. No opportunistic cleanup
of shared calculator before proving consumer inventory. Preserve preview, replay bytes,
warnings, events, one recalculation and rollback. No backfill.

RED/GREEN: 20g transaction with 0g remaining physical, associate 15 then 5, reject
extra 1. Reverse 5 via BRE-05 then re-associate 5 with no physical return. Own cap
across existing usages; siblings and futures untouched. Ambiguous, explicit line and
outside, historical, wrong owner, stale, terminal, each, malformed ledger, replay
after other allocations. Compare all nine preview fields, stored usage, allocation,
operation, signed events and audit. Assert zero mutation on all gates.
## Concrete sequence at this base

1. Review AGENTS/GEMINI and docs/agent-{collaboration,file-protocol}.md.
Check docs/decisions/2026-12-23-phase2-usage-and-reminders.md, schema modules
01/04/05/06, 7B spec, reports above. No changes outside allowlist, no process
launch for other agents. RED: corrupt reference or net negative currently passes
SumAsync in .Corrections.cs:1550ff and can allow more than the outgoing amount.
Validate bounded source allocations with one scoped query, not one query per row:
owner/item/source, nonzero correct signs, kinds, association reversal points to
same UsageId and original positive allocation, repeated partial reversals up to
that amount, reject overflow and inconsistent ledger as InvalidData; valid excess
request remains Conflict. Never associate an already stock-effect-backed write.
Keep existing source-kind eligibility rules and preview-before-confirmation order.
2. After line/association/terminal gates and before Add, call BuildUsageProjectionAsync
with active=!isTerminal, package.InitialUnit, Associate, ExistingUsageId null,
resolved line (including null), proposed amount, [(package.Id,0m)], no choices.
No before/after stock difference, own usage can only increase; old shortage is
subtracted before cuts, restorations capped. Fail without writes for invalid evidence,
clarification, sibling or other plan changes/required consent; never borrow consent.
ApplyProjectedReservationEffectsAsync once with the same operationId and now as
the committed operation; propagate errors via rollback. Use actual tracked history,
not prior reservation.FulfilledAmount plus amount. Test discrepancy against
non-void current facts and no updating unrelated/closed reservations.
3. Remove the former .Corrections.cs:1732 call and obsolete private helper chain
in .Helpers.cs:422-603 after checking consumers. Keep shared CreateGateResult
and public calculator. Preserve transaction ordering, operation/usage/revision/audit,
owner scoping, replay-first, concurrency and guarded two-phase save. Preserve
BRE-04 and BRE-05 and test expectations. Verify signed event identities and
no physical deltas. No change to public hash, commands or proof protocol.
## Gates
Use separate unique log/TRX paths under .artifacts/usage-association-next/. Record actual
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
One final build after last edit. No affected GET or schema, no integration or DB runs.
Capture stdout/stderr under .artifacts/usage-association-next/ per run. Report files, commands,
exit codes, CPU, parallelism, elapsed, current TRX counters, RED causes, limitations,
cleanup, evidence retained for acceptance, confirmation commands/writes stopped.
No weakening tests. Stop commands/writes before RESULT then scripted wait.
