# Phase 2 | Project active brew usage and shared stock as one operation

First pure Application part of ed4d309aa452 #1–6; no persistence or live route changes yet.
Read docs/decisions/2026-12-23-phase2-usage-and-reminders.md (supersedes 7B exclusion
of all own reservations), 2026-10-07-product-clarifications.md in same directory,
docs/architecture/schema/modules/05-inventory.md and docs/superpowers/reports/2026-12-23-usage-accounting-audit-antigravity.md.
Compare InventoryReservationShortfallCalculator, BrewSessionReservationImpactCalculator and bc7ae0a pool semantics.
Allow only server/src/BrewBotApp.Application/BrewSessions/BrewSessionUsageProjection.cs
(and BrewSessionUsageProjectionOrdering.cs if needed), server/tests/BrewBotApp.Application.Tests/BrewSessions/BrewSessionUsageProjectionTests.cs
and docs/superpowers/reports/2026-12-23-usage-projection-antigravity.md.
No old writer edits, command/tool/DTO changes, GET, schema, forecast or migration. Report
integration guidance. Public (like BrewSessionReservationImpactCalculator) pure deterministic static utility with nested records; reuse existing
types where suitable. No fake success or branching by fixture. Tests first, record behavioral RED.

Inputs: session plan and active/terminal, package facts (id, canonical?, unit, before and final physical
balance for ALL packages of relevant pools; include returned stock and new deduction together),
own/other reservations (id, plan, plan line, scheduled instant/local date, required, fulfilled,
reserved, status, canonical?, pinned package?, unit), affected own lines with aggregate currently
effective usage before/after (including associations and second additions; not returned delta alone),
optional ordered explicit affected plan choices. Caller handles ownership, line resolution, ledger,
negative physical shortage and locks. Do not infer a unit conversion or same-name match.
Output: typed invalid/clarification/valid distinction, deterministic actual changes by reservation
(old/new amounts, deltas, final status, resulting deficit), distinguish own fulfillment vs future-plan
cuts vs sibling cuts. Include candidate plan IDs for unresolved choices. No executable cuts on
ambiguous/invalid result. Later caller handles consent to complete exact preview, never authorize here.

1. For active own touched Active/Fulfilled lines recompute fulfilled=min(required, effective after).
Refuse inconsistent prior fulfilled vs capped before; don't repair ambiguous history. Preserve existing
deficit: on increase release up to fulfillment increase from reserved; on reversal restore at most
lost fulfillment AND capacity remaining after existing valid reservations. Never fund a restoration
by cutting another line. No terminal own changes; Released/Cancelled untouched. No zero event. Apply provisional restorations only after mandatory capacity accounting.
2. Project shared physical supply after all movements. Package-pinned demand belongs only
to that package; canonical pool capacity=sum(max(0, package amount - pinned demand)) in that
canonical+unit (deduplicate packages, never count pinned twice). Preserve pre-existing shortages;
cut only new uncovered reserved amount versus before, pinned first then shared capacity.
Only active positive eligible reservations, no unrelated pool or unit. Keep accounting invariant
0<=reserved+fulfilled<=required and no negative or fractional each. Return invalid for contradictory
inputs/duplicate identities rather than silently double counting. Avoid per-unit loops.
3. Consume other plans' eligible reserves before siblings. Group by distinct plan before sorting;
latest scheduled first; compare instants where both known, otherwise scheduled local day where
comparable; tied or missing dates among competing plans require explicit choice at each unresolved
rank. No unrelated/unused/duplicate explicit choice. Deterministic within-plan order by line then
reservation ID. Sibling reductions ALWAYS separately flagged and itemized. Keep partial deficits Active.
4. Tests: all numeric A/B examples in audit (1-6) applicable to projection including same canonical swap
A 0->25 B 60->35 P2=60 unchanged, same-line full/partial swap no drift; changed pool B
short with A restored, overuse 30->25->15 on required 20, second excess void, association
25->15 with 3 free restores 3 only, reassignment and unlink at unchanged physical balance;
100g example in decision at both 30 and 70g. Include no-session-line usage, terminal correction
affecting another plan, date ties with two rows from P1 before P2, explicit alternate choice, missing date,
multiple cuts and stale targets, distinct units, pinned supply not fungible, existing deficit,
exact decimals, input permutation, zero and invalid cases. Document contract and limitations.
Base 01b8c0bf807dddcac65bec481f20237ea27fef48. Follow AGENTS.md and GEMINI.md. Final gates:
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
./scripts/check-code-style.ps1
git diff --check
git status --short
dotnet build server/BrewBotApp.slnx -c Release -m
dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release --no-build --logger trx --results-directory <unique> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
One final build after last edit. No affected GET or schema, no integration or DB runs.
Capture stdout/stderr under .artifacts/usage-505/ per run. Report files, commands,
exit codes, CPU, parallelism, elapsed, current TRX counters, RED causes, limitations,
cleanup, evidence retained for acceptance, confirmation commands/writes stopped.
No weakening tests. Stop commands/writes before RESULT then scripted wait.
