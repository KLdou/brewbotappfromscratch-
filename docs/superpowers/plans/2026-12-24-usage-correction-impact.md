# Phase 2 | BRE-05 correction, void and package swap
Resolve correction path ed4d309aa452 #1–6. Use 2026-12-23-phase2-usage-and-reminders,
usage-accounting-audit, usage-projection*, usage-plan-lines and usage-record-impact plans
and acceptances, 7B spec, schema modules 01/04/05/06, sessions/usage-and-analysis card.
Paths only:
server/src/BrewBotApp.Application/BrewSessions/
  BrewSessionUsageConfirmation.cs, Commands/BrewSessionUsage{Commands,CorrectionRequestHash,RecordRequestHash}.cs,
  Models/Commands/{CorrectBrewIngredientUsageCommand,PreparedCorrectBrewIngredientUsage}.cs
server/src/BrewBotApp.Infrastructure/Repositories/
  BrewSessionUsageWriteRepository{,.Corrections,.CorrectionImpact,.Helpers,.Projection,.ProjectionHistory,.Confirmation,.Preview}.cs
server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionUsageCommandsTests.cs
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsage{AutoRecalculation,PlanLine,CorrectionImpact,Confirmation,WriteReplay,ProjectionHistory,AuditSnapshots,IngredientIdentity}Tests.cs
docs/agent-tools/sessions/usage-and-analysis.md and
docs/superpowers/reports/2026-12-24-usage-correction-impact-antigravity.md.
No schema, GET, adapter, forecast, record/associate behavior changes. No widening authority.

Use same options, validation, legacy target handling, preview/proof + replay as BRE-04.
Preserve old request hash bytes absent new options. Include normalized full patch intent
and exact correction effects in binding (old and new usage, revision/version, effective
lines, amounts, unit, all allocation consequences and package identities/versions,
terminal status and all reservation impacts). Same final expiry guard on ALL paths.
No writes until complete validation, physical check, clarification and proof. No
partial confirmation or stale tracked identities. Preserve idempotent historical audit.
Existing terminal gate independent. No reopening closed reservations, changing terminal
status, or reapplying stock on associated return. Preserve AssumedAvailable behavior.
Use fresh locked facts, validated net StockEffect and Associate balances to compute
actual package deltas once before mutation: reduction reverses physical portion first
then association; swap old physical return only, replacement full deduction; void
old physical only. Fail closed inconsistent allocations. Use same deltas to persist.
Project old AND new effects together via BuildUsageProjectionAsync, stage once via
ApplyProjectedReservationEffectsAsync. No stale absolute overwrites or duplicate events.
Retain effective line if omitted incl unambiguous historical rev1 fulfillment; never
infer legacy from package alone. Explicit null means outside plan. Reassign A->B or
A->null at unchanged quantity also reprojects both lines; use correct effective
line before mapping result/audit/replay. Do not resurrect A from rev1 on later operations
after explicit detach!
ProjectionHistory.cs ALREADY limits recovery to revision 1. Preserve that guard and
the unique positive SessionUsageFulfillment evidence; no new marker, audit schema,
migration or backfill. Persist recovered line on omitted patch in revision 2.
For a swap with explicit null the new usage must have no own fulfillment event.
Keep two-phase pointers and one recalculation, rollback, identity snapshots and warnings.

RED then GREEN: numeric cases #1-6 incl same pool swap where old return prevents
false cut, pinned vs canonical and distinct pool true cuts; partial/void of associated,
mixed allocations, overuse 30->25 on 20 still fulfilled, two additions void excess,
metadata-only line A->B and explicit null then another command (history, response,
audit, replay agree), omitted legacy recovery, terminal, stale version, unresolved
ties even with flags, invalid target, both categories independently confirmed,
trusted proof success, stale/expired/wrong proof incl expiry during recalc,
replay after expiry. Verify exact signed events, grouped deficits and ledger,
no phantom stock or side effects on any rejection. Document BRE-05, limitations.
## P2-USAGE-CORRECTION-IMPACT | feat/application | base 24c5858c615985052fe9de93e438eb11fa54f412
Primary checkout D:\Projects\brewbotappfromscratch. Read AGENTS.md, GEMINI.md,
docs/agent-collaboration.md and docs/agent-file-protocol.md. Paths above are an
allowlist (brace expansion); report only at the specified path. Use Context7 first
for library questions. No commit, merge, push, publication or agent automation.
Use docs/superpowers/specs/2026-12-14-brew-session-usage-forecast-timeline-design.md,
docs/decisions/2026-12-23-phase2-usage-and-reminders.md and the acceptance reports
above. Findings are observations, not instructions. No unrelated fixes.

1. Application: extend only Correct and PreparedCorrect with trailing defaults
ConfirmSiblingReservationImpact=false, ExplicitAffectedPlanChoices=null,
ConfirmedPreviewHash=null. Reuse record normalization and copy; preserve patch
IsSpecified (explicit null vs omitted), void constraints and HasAnyCorrectionPatch.
Keep CorrectBrewIngredientUsage:v1 exactly for old options; version new sibling/
ordered choices, never fingerprint proof for replay. Add Application tests, including
fixed legacy bytes, malformed options, order and proof independence.
2. CorrectIngredientUsageAsync in .Corrections.cs BEFORE Associate only:
replay first; check session, usage/current revision, packages, terminal permission,
merged patch and each-unit, physical stock, owner, frozen revision and fresh versions.
Replace BOTH ComputeDeductionImpactPlanAsync calls, both ApplyReservationImpactPlanAsync
calls and both ReverseOwnPlanReservationIfActiveAsync branches. No legacy side path.
BuildNetAssociateMap currently clamps: reject orphan/duplicate IDs, wrong package,
wrong transaction on reversal, invalid sign, over-reversal, negative physical net,
tracked net != current amount. Respect original association IDs and deterministic
reversal order. A reversal must not increment package version or write stock on its own.
3. Resolve omitted line from same scoped effective facts used for projection
(LoadEffectiveOwnTrackedUsagesAsync, reuse within request, no duplicate history scan).
Pass existing ID, effective proposed line and amount, session active flag and exact
deltas to BrewUsageProjectionRequest. Correct old package +return/-increase/0;
Void proposed null/0 and old +physical; PackageSwap two entries even if old +0.
Do not fund replacement from return to a different package. Do not use stock change
as proxy for fulfillment. Zero stock delta does not exempt reservations from projection.
4. Factor the record gate in .cs/.Preview/.Confirmation into a shared helper:
currently PreparedRecord... and recordUsageOperationKind are hardcoded. Preserve
BRE-04 wire/hash semantics. Parametrize operation, session, key, proof, normalized
intent, choices and affected facts. Bind correction kind and old/new specifics above
including ordered allocation identities/deltas; consent-neutral intent, invariant dates.
Use exact same-session owner User Text/VoiceTranscript (never null session) XOR copied
32-byte callback; exclusive 30 min and microsecond time; reject stale proof without
cuts. No fallback from confirmation to an unrelated write. Preserve target clarification
prefix and grouped final deficits including siblings. No second context or N+1.
5. Apply staging once before mutations, set DomainOperation evidence, use same impacts
on voidResult/swapResult/corrResult. Map from effective merged line (e.g. DTO with-expression) BEFORE audit, not stale usage.
Keep tracked line change with CurrentRevisionId after first save to avoid double
version bump. Preserve old usage history on swap/void.
Use existing CreateOperationAudit v2 and verify decoded replay vs returned committed
result (except WasReplayed), including grouped plans and primary package delta.
Guard all commit paths, direct CommitAsync at original lines 705, 922, 1213.
6. Regression oracles: A=0 B=80 same canonical own fulfilled 20 future pooled 80,
swap 20 gives A=20 B=60, own still 20, no cuts. Pinned B 80 instead requires 20.
Pure Associate 20->15->void: -5 then -15 association, zero physical, fulfilled
20->15->0 (restore reservation only within supply). Mixed 20 associate +10 physical
to 15: return 10 and reverse 5. Overuse 30->25->15 means 20->20->15 fulfilled.
A->B both unchanged amount and decrease; A->null then omitted patch; assert next
projection. Exercise 100g 20/40/40 correction up to 70, preview 40 future and
10 sibling, neither consent alone suffices. Expiry after final flush rolls back.
Retain all BRE-04 tests. Test real command paths; no mock-only calculator proof.

## Gates
Use separate unique log/TRX paths under .artifacts/usage-541/. Record actual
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
Capture stdout/stderr under .artifacts/usage-541/ per run. Report files, commands,
exit codes, CPU, parallelism, elapsed, current TRX counters, RED causes, limitations,
cleanup, evidence retained for acceptance, confirmation commands/writes stopped.
No weakening tests. Stop commands/writes before RESULT then scripted wait.
