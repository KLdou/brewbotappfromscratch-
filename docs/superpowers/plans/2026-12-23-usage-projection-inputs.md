# Phase 2 | Materialize BRE-04/05/06 reservation projection under existing locks

Infrastructure internal preparation for ed4d309aa452 #1,3,4,5,6. Read docs/decisions/2026-12-23-phase2-usage-and-reminders.md,
docs/superpowers/reports/2026-12-23-usage-accounting-audit-antigravity.md, 2026-12-23-usage-projection-acceptance-codex.md,
usage-plan-lines plan and actual accepted code, schema modules 04/05/06, BrewSessionUsageProjection and UsageWriteRepository.
Allow ONLY server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionUsageWriteRepository.Projection{,History}.cs (new partials),
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionUsageProjection{Input,History}Tests.cs and
docs/superpowers/reports/2026-12-23-usage-projection-inputs-antigravity.md.
No changes yet to live routes, commands, contracts, DI, schema, tools, GET or existing tests.
Use internal method(s) on partial repository (existing InternalsVisibleTo), DTOs scoped to utility;
existing scoped unitOfWork only. Called after owner/session/plan/stock locks and physical validation
and BEFORE tracked mutation. Return deterministic evidence for future preview incl relevant versions,
package inputs before/after, reservation ids/revisions/schedules, precise resolved before/after line
and projected result including clarification. No writes, locks, saves, transactions or tracking here.

Input: owned validated session identity, frozen plan/revision and active/terminal state; optional
existing usage ID for correction (require its current nonvoid tracked revision); proposed tracked
line? + package and amount or void; one stock unit; record/associate/correction intent and scoped
choices. Accept exact signed physical package deltas from caller's validated ledger; combine
before projection: record deduct, association unchanged, same-package correction net,
swap return net StockEffect then deduct replacement, void return only net StockEffect.
ReverseAssociation does NOT restore stock. Test partial and full association reversal
with zero physical return even when fulfillment decreases. No guessing from names.
Reject invalid state/foreign identity and inconsistent or missing required evidence cleanly.
Read only relevant data, AsNoTracking explicit projections, bounded batch queries not per line/package.
Include active nonarchived packages in relevant canonical+unit pools and exact pins incl unmapped.
Include touched own line funding even if different pool from package (explicit substitution), old and
new pools and all eligible competing reservations incl siblings; match plans on owner+plan+revision.
Do not drop live demand by joining to wrong plan revision; fail closed on contradictory evidence.
Archived/unrelated supply cannot help. Pass dates precisely. No implicit tracking or stale cached input.

Effective usage: sum all current nonvoid Tracked exact owned session/plan/revision/line/unit facts,
including association and second/excess additions. Never use historical amount or stale tracked root.
Replace just current usage for projected totals; handle unlink, reassign, same-line and outside.
Ignore null-line extras without linkage; never infer fulfillment from package. For pre-upgrade
null-line historical usage recover ONLY unambiguous positive own fulfillment event evidence tied
to exact original revision operation + owner, usage, session and frozen plan reservation. Reject
ambiguous/inconsistent evidence; avoid resurrecting cleared associations after later revisions.
No backfill. Protect terminal own state and pre-existing shortages. Surface calculator invalid/
clarification rather than applying partial changes. Report any unresolvable legacy limitations.

Behavioral RED then GREEN with repository fixtures (reuse partial BrewSessionUsageAutoRecalculationTests where suitable) and independently derived numeric assertions:
A 0->25 B 60->35 same canonical future 60 unchanged and different pool shortage; overuse
30->25->15 required 20 and void second excess; association vs correction; exact event-backed
implicit line vs unrelated/null/ambiguous; unchanged physical reassignment and unlink; mapped pin
shared capacity; 100g decision examples with separate categories; terminal; ignored foreign
owner/session/old revisions/void/archived supply; stale tracked data; invalid current links;
choices and deterministic versions. No production provider claims; no live GET or schema change.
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
Capture stdout/stderr under .artifacts/usage-521/ per run. Report files, commands,
exit codes, CPU, parallelism, elapsed, current TRX counters, RED causes, limitations,
cleanup, evidence retained for acceptance, confirmation commands/writes stopped.
No weakening tests. Stop commands/writes before RESULT then scripted wait.
