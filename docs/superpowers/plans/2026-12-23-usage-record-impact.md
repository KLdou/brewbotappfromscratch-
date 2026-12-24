# Phase 2 | BRE-04 projected usage + shared impact confirmation
Resolve ed4d309aa452 #2,3,6 RECORD path. Use 2026-12-23-phase2-usage-and-reminders decision,
usage-accounting-audit, usage-projection*, usage-plan-lines acceptances, 7B spec,
docs/architecture/schema/modules/01*, docs/agent-tools/sessions/usage-and-analysis.md.
Vertical slice: record + shared gate reusable for correction; no changes to correction or
association behavior, GET, schema, adapters, measurement or calculation. No CLI/remote.
Paths only:
server/src/BrewBotApp.Application/BrewSessions/
  {I,Unavailable}BrewSessionUsageConfirmationContext.cs, BrewSessionUsageConfirmation.cs,
  Commands/BrewSessionUsage{Commands,RecordRequestHash}.cs,
  Models/Commands/{,Prepared}RecordBrewIngredientUsage{Command,}.cs (existing pair only),
  Models/Results/{BrewIngredientUsageOperationResult,BrewUsageReservationPreview}.cs.
server/src/BrewBotApp.Infrastructure/
  DependencyInjection.cs, Repositories/BrewSessionUsageWriteRepository{,.Helpers,.Confirmation,.Preview}.cs
server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionUsageCommandsTests.cs
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsage{AutoRecalculation,PlanLine,RecordImpact,Confirmation,WriteReplay}Tests.cs
docs/agent-tools/sessions/usage-and-analysis.md and
docs/superpowers/reports/2026-12-23-usage-record-impact-antigravity.md.

Replace Record's old impact calculation/application with BuildUsageProjectionAsync
and accepted staging helper using locked fresh facts; use exactly resolved line and
one signed physical delta. Never double fulfill. Keep existing idempotency, stock
and terminal controls, ambiguous line first, physical availability even outsidePlan,
AssumedAvailable/no stock unchanged. No tracked mutations before gates.
Preserve active/terminal separation. A terminal fixture with Active positive OWN
demand contradicts lifecycle: use released history in terminal success fixtures
and retain an explicit contradictory active case proving no write. No weakening.
Handle stale tracked roots before applying. No per-row queries or new context.

Command adds optional ordered ScopedPlanChoice list, ConfirmSiblingReservationImpact
and ConfirmedPreviewHash. Validate invalid enum, UUID, null entries, units, duplicate
and legacy+new mixed targets, hash as existing boil proof, copy list defensively.
Reuse projection types. Legacy TargetAffectedPlanId at most a single exact target:
resolve one ambiguous scope when eligible, or validate single deterministic affected
plan. Never silently ignore it or transfer consent. Clarification even with true flags
returns ConfirmationRequired, exact candidates and prefix, no applicable changes/hash.
Unused/invalid choices fail closed. Never advance if confirmed impacts disappeared.
On valid cuts return ConfirmationRequired with itemized preview sorted deterministically,
categories, flags, schedule, reservation/plan/line and unit, before/after, resulting deficit,
affected package balances, issued/expires/hash. Both categories need separate flags
when affected. Without proof even true flags only preview. No proof for no cuts unless
stale confirmation submitted (reject). No partial execution. Only preview/clarification
gets new optional result fields. On commit keep original replay schema v2 and
AffectedPlans grouped by plan incl own sibling reductions with correct final deficits.
Preserve old v1/v2 intent hashes when no new options. Bind new choices + sibling
consent in versioned idempotency hash. Proof is not identity: replay of committed
intent works after expiry without another trusted context.

Operation evidence per module 01. Pattern BrewSessionBoilStepWriteRepository.Confirmation.cs, IBrewSessionBoilStepConfirmationContext, DependencyInjection (both registrations), scoped default unavailable, validated actor and owner user message (Text/VoiceTranscript, session bound) xor defensive 32 bytes, issued +30min exclusive microseconds, read clock after all awaits, recheck before commit after last save like MES. DomainOperation audit with immutable replay. Include actor, command normalized intent (exclude consent flags/hash; preserve default v1/v2 idempotency for old commands), key, operation type, session status/version/frozen plan & revision, line and effective facts, relevant versions, old/new packages and amounts including units, plan schedules, reservations and resulting cuts, ordered choices, categories, issued/expires. Never rely on hidden state in untrusted client.
For impact preview use separate normalized intent hash with consent flags neutralized
and applicable target choices retained. Include exact package/reservation evidence.
Use trusted scoped context (no client actor/proof source), immutable evidence copy.
Reject missing/untrusted source with PermissionDenied, expired/mismatched binding
Conflict, changed impacts return refreshed preview without mutation or Conflict
if no longer applicable. Check expiry again immediately before commit after async
recalculation and roll back all writes on failure. Record accepted evidence in
DomainOperation. No hash or client Boolean alone can authorize a reduction.

RED then GREEN for real record path and Application validation/hashes: 100g examples
30/70 incl outside, no/one/both flags, trusted success and replay, ordered choice
with ties, unknown dates, two lines same plan vs another, stale target/amount,
removed demand, changed version/schedule, wrong actor, source, key, expiry after
flush, malformed options. Assert rejected gates produce no ledger/reservations/
history/audit/calculation/version changes. Assert exact effects on success.
Document input/output/errors, units, examples, proof and replay for RECORD only;
no runtime adapter claim. Report limitations and remaining correction/association.
Use ApplyProjectedReservationEffectsAsync. Standard no-tracking snapshots; real EF metadata and provider translation must not use fake-only assumptions.
Base 4f05b70e47c87a887b17dece018d1609e7893dcd. Follow AGENTS.md and GEMINI.md. Final gates:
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
Capture stdout/stderr under .artifacts/usage-537/ per run. Report files, commands,
exit codes, CPU, parallelism, elapsed, current TRX counters, RED causes, limitations,
cleanup, evidence retained for acceptance, confirmation commands/writes stopped.
No weakening tests. Stop commands/writes before RESULT then scripted wait.
