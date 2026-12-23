# ER-ACTUAL-REPLAY · 2026-12-23 · feat/application af42972

Implement only findings 1–3 of ER-ACTUAL-REPLAY-AUDIT in primary checkout.
Read AGENTS.md GEMINI.md docs/agent-collaboration.md docs/agent-file-protocol.md,
docs/requirements/ai_first_homebrewing_architecture_spec.md §§39,80,
docs/decisions/2026-10-07-fresh-start.md, docs/superpowers/plans/2026-12-21-brew-actual-results-recalculate.md,
docs/superpowers/plans/2026-12-23-actual-replay-audit.md including Codex decisions,
docs/agent-tools/measurements/actual-results.md. Context7 first for external doc questions.

## Only writable paths
- server/src/BrewBotApp.Infrastructure/Repositories/: BrewActualResultWriteRepository.cs,
  BrewActualResultWriteRepository.Replay.cs, BrewActualResultAuditSnapshots.cs,
  optional BrewActualResultAuditSnapshots.Inputs.cs (internal partial helper).
- server/tests/BrewBotApp.Infrastructure.Tests/Repositories/: BrewActualResultCommandReplayTests.cs,
  BrewActualResultCommandWriteTests.cs, BrewActualResultCommandTestData.cs,
  optional BrewActualResultCommandReplayIntegrityTests.cs.
- docs/agent-tools/measurements/actual-results.md and
  docs/superpowers/reports/2026-12-23-actual-replay-antigravity.md.
- Protocol controls and ignored evidence only otherwise. No changes to shared writer, auto,
  GET, migrations, transaction lifecycle, parser refactors, plan, register or application DTO.
  Do not stage, commit, publish or touch unrelated work.

## Contracts and behavioral tests (tests first)
1. Explicit initial snapshot must use real persisted correction IDs matched by role and revision,
   retain known DerivedExtractBrix and nulls, not change formula behavior. Deep equality on
   replay of every field and ordered collection except WasReplayed. Assert IDs independently
   from rows, known derived value and unknown case, new/reused/mixed corrections and usage.
   Stable deterministic ordering incl multiple usages. No live data lookups or recomputation.
2. Two keys, versions v and v+1, fake time T then T minus 5 ms. Reused corrections need no
   clock ordering. Replay second succeeds unchanged. Created by this operation still requires
   exact UTC equality, complete audit links and set; timestamp tamper in either direction fails.
3. New main recalculation audit JSON schemaVersion=2: retain existing keys and checks,
   capture all public correction outcome fields (including derived Brix) and usage values,
   sources and reference IDs, keyed unambiguously. Use existing strict exact decimal strings,
   explicit nulls, reject missing/duplicate/malformed entries, wrong types, unknown versions.
   Compare every row-backed field to independent captured values on replay, reconstruct
   derived-only Brix from audit. Preserve precision and EF storage semantics. Test valid
   alternate values at same keys independently (correction value/unit/formula, dependency,
   usage alpha/extract/color/source/IDs), null vs zero, missing fields and duplicate keys.
   Corruption => InvalidData(IdempotencyKey), no writes. No weakening ownership, status,
   cancellation, disposal, conflict, proof of links, immutable graph or no-live-read checks.
4. Keep strict v1 compatibility only for old shape (no v2 downgrade by just editing version).
   Test historical v1 JSON independently, including old keys, meaningful values and corruption;
   unavailable derived Brix remains null, no invented data or historical backfill. Existing
   new-write test must now require v2 instead of v1 for this documented change only.
   Document replay guarantees and v1 limits in card. No schema/DB change.

## Gates
Capture both streams before summarizing; unique logs/TRX under .artifacts/er-actual-replay/.
Record actual behavioral RED before production, then focused GREEN:
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --filter "FullyQualifiedName~BrewActualResultCommand" --logger trx --results-directory <unique> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
./scripts/check-code-style.ps1
git diff --check
git status --short
dotnet build server/BrewBotApp.slnx -c Release -m
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --logger trx --results-directory <unique> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
One final build after last edit. No affected GET or schema; no integration or DB runs.
Record exact commands, changed paths, exit codes, CPU, concurrency, elapsed, fresh counters,
RED causes, limitations, cleanup, retained evidence and stop confirmation. Remove unneeded
scratch only; keep RED and final evidence for review. Stop all commands/writes, RESULT and scripted wait.

## C1 · Codex review #451 · ER-ACTUAL-REPLAY-C1

Continue on intact working diff at af42972. Finding: v2 IsValidAuditCorrectionOutcomeState
accepts any decimal when Calculated; replay copies it as DerivedExtractBrix, which has no
row-backed comparison. E.g. "101" for OG or "10" for a volume silently becomes public.
BrewMeasurementCorrectionService.cs:160–183, 370–387, 441, 535, 641 defines the bounds.

Only change BrewActualResultAuditSnapshots.Inputs.cs, BrewActualResultCommandReplayIntegrityTests.cs
(under original roots), docs/agent-tools/measurements/actual-results.md and write full
docs/superpowers/reports/2026-12-23-actual-replay-c1-antigravity.md. No other edits.
Validate v2 derived values without recomputation: if present require [0,100], at most
six fractional digits ignoring trailing zeroes, and only a compatible outcome (not ml,
unavailable or alcohol-corrected SG with original extract dependency). For Brix output
require the matching value when eligible, otherwise null per service. Preserve nullable SG,
v1 and existing historical behavior; never infer derived SG values by fresh calculation.
Test independent behavioral RED for tampered audit-only fields incl negative, >100, seventh
nonzero decimal, volume, inconsistent Brix, ensure InvalidData(IdempotencyKey), zero writes;
retain valid boundaries, trailing zeroes, unknown, compatible Brix and historical positive cases.
Document the limits accurately: v1 only checks keys + structural state, v2 compares row-backed
values, derived Brix comes from audit, not a second independent source. Scope equivalence
to new operations. Record the precise focused commands for both initial and C1 runs.
Repeat original gates with unique .artifacts/er-actual-replay-c1/ paths. No reset, commit or DB.
