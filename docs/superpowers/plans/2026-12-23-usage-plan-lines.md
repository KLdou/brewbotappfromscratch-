# Phase 2 | Resolve BRE-04/06 plan line before mutation, including explicit outside-plan choice

Read docs/decisions/2026-12-23-phase2-usage-and-reminders.md and 2026-10-07-product-clarifications.md,
docs/superpowers/specs/2026-12-14-brew-session-usage-forecast-timeline-design.md,
docs/architecture/schema/modules/{04-recipes-plans,05-inventory,06-brewing}.md and usage tool card.
First integration slice for ed4d309aa452 #3/#6. Do not claim full accounting fix yet.
Allowlist under server/src/BrewBotApp.Application/BrewSessions/:
Commands/BrewSessionUsage{Commands,RecordRequestHash,AssociateRequestHash}.cs,
Models/Commands/{RecordBrewIngredientUsageCommand,PreparedRecordBrewIngredientUsage,AssociateBrewUsageTransactionCommand,PreparedAssociateBrewUsageTransaction}.cs,
Models/Results/{BrewIngredientUsageOperationResult,BrewIngredientUsageOperationStatus,BrewUsagePlanLineChoice}.cs,
BrewUsagePlanLineResolver.cs if needed.
Under server/src/BrewBotApp.Infrastructure/Repositories/:
BrewSessionUsageWriteRepository{,.Helpers,.Corrections,.PlanLines}.cs.
Tests: server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionUsageCommandsTests.cs,
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsage{WriteReplayTests,AutoRecalculationTests,PlanLineTests}.cs.
Docs: docs/agent-tools/sessions/usage-and-analysis.md and docs/superpowers/reports/2026-12-23-usage-plan-lines-antigravity.md.

TDD RED then GREEN. Append optional bool OutsidePlan=false to record and associate public and prepared
commands. Reject true + PlanIngredientId as InvalidRequest OutsidePlan. Include true intent in distinct
versioned hash; preserve v1 bytes for false/default. Keep actor, lock, idempotency, rollback and validation gates.
For tracked record and standalone association lacking explicit ID and OutsidePlan=false:
resolve from owner/session plan + frozen revision Tracked lines with exact unit and matching
UnmappedPackageId or (when unpinned) matching non-null canonical ID. Not from reservation status,
text or first row. Project just needed fields, no N+1. No automatic AssumedAvailable authorization.
0 matches: outside, no fulfillment. Exactly 1: persist line and use in response, audit/replay and
reservation logic. Multiple: return new structured PlanIngredientChoiceRequired result with ordered
choices (position then ID; include ID, name, position, stage, amount and unit), allow explicit outside;
return BEFORE mutation or confirmation, even with flags. No writes/operation/versions/stock/fulfillment,
no recalculation, clean rollback. Gate-only choices nullable default null on committed/replay; do not
change audit. Explicit OutsidePlan always null line and no fulfillment. Explicit owned line remains
authoritative incl intentional substitution, unknown/foreign NotFound. Preserve assumed policy (#7): OutsidePlan does not grant AssumedAvailable permission; require owner policy when no explicit line. Add regression.
Own fulfillment lookup must use ONLY resolved/exact line ID, exact owner/plan/revision/unit and
active reservation; no fallback from explicit nonmatching line, explicit clear in BRE-05, null or
unreserved line to some other line. Terminal sessions never fulfill. Do not rewrite historical usages.
No changes to pooled projection, same-plan shortage, reversal formulas, reassignment, timeline, GET,
schema or authorization. These are separate tasks.

Test real command normalization/hash differences/default compatibility, both repository paths for
ambiguous + explicit selection + outside + unique, repeated key, no writes on clarification, no
cross-owner/revision/unit/pinned leakage, explicit unreserved line with other matching reserved,
terminal and non-active reservations. Update card with new input/error/status and examples.
Report exact limitations. No integrations. Preserve tests; upgrade incomplete fixtures to real frozen lines.
Base c813b8c043a0dc79c7a55fe64703ef29957ad922. Follow AGENTS.md and GEMINI.md. Final gates:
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
Capture stdout/stderr under .artifacts/usage-513/ per run. Report files, commands,
exit codes, CPU, parallelism, elapsed, current TRX counters, RED causes, limitations,
cleanup, evidence retained for acceptance, confirmation commands/writes stopped.
No weakening tests. Stop commands/writes before RESULT then scripted wait.
