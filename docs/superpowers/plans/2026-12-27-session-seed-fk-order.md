# P2-SESSION-SEED-FK-ORDER — bd820f3b6665 P3 #1
Authority: session-analysis-v1 extension Npgsql batch and immediate FK
constraints, actual legacy base profile. AGENTS/GEMINI handoff, test-first,
architecture, C#, database, verification and cleanup rules. Test-only.
Exact allowlist:
server/tests/BrewBotApp.Infrastructure.Tests/Postgres/SessionAnalysisGetSeedTests.cs
docs/superpowers/reports/2026-12-27-session-seed-fk-order-antigravity.md

- Existing first-command comparisons miss invalid order of later FKs.
  Strengthen offline batch assertions via actual command parameters.
  Each extension usage revision must follow its specific usage and
  matching operation. Current pointer restore follows its target revision
  for that usage. V1 event follows both matching usage and operation.
  Verify legacy event references exactly ExistingCorrectedUsage and
  ExistingCorrectUsageOperation from base, not an arbitrary missing ID.
  No arbitrary order among unrelated commands. Preserve counts, types,
  two-phase restore checks and JSON content. No weakening earlier tests.
- Verify sensitivity with local reordered lists of the actual batch
  commands, no mutations to seed or live DB: V1 before its usage (still
  after operations), second revision after restore, dependent row before
  its own operation. Check offending relation, not just any exception.
  Test gap only; no artificial production RED. Document offline limits.
  Do not touch seed code/data, fingerprints, profiles, config, provisioning
  or any DB. No integration or commits.
Final gates:
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
./scripts/check-code-style.ps1
git diff --check
git status --short
dotnet build server/BrewBotApp.slnx -c Release -m
Run both next commands concurrently after final build:
dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release --no-build --logger trx --results-directory <unique-app> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --no-build --logger trx --results-directory <unique-infra> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
Focused: build Release -m first, then Infrastructure.Tests only with
--filter "FullyQualifiedName~SessionAnalysisGetSeedTests" and unique directories.
Capture stdout/stderr under .artifacts/session-seed-fk-order-741/ per run.
Report files, commands, CPU, parallelism, elapsed, exit codes, TRX counters,
focused evidence, gaps, cleanup and evidence retained. Stop all writes/commands
before RESULT then scripted wait. Codex owns only ignored
.artifacts/phase2-741-prep/ for planning from committed HEAD while running.

File protocol: RESULT is a state, not DONE. Use result.outcome="completed"
on success ("incomplete" or "blocked" otherwise), result.message (not
summary), result.commands_stopped=true and exact result.report_path.
Wait using scripted monitor.

## Codex review 744 — P2-SESSION-SEED-FK-ORDER-C1
Test-only. Append C1 evidence to same report. Original gates, fresh
.artifacts/session-seed-fk-order-745/ and Codex .artifacts/phase2-745-prep/.
- The sensitivity test itself asserts usageInsertIdx > lastOpIdx.
  A legal order op1, usage, op2, rev1, rev2, restore, events violates
  this even though every FK is satisfied. The original test only needs
  the FIRST operation before usage. Avoid hardwiring last-op-before-usage.
  Add a positive control moving usage between operations in a copy of
  real batch, run the same sensitivity checks on that and original.
  Demonstrate failure first. Construct invalid local permutations explicitly
  (e.g. move V1 and usage together after last op, before revisions, event
  first), not by requiring unrelated production commands in that order.
  Likewise avoid assuming V1 always follows rev2 when isolating its op.
  Preserve baseline and exact failure checks. Reuse one parameter lookup
  instead of duplicating local ParamValue and GetParamValue.
- Stop all writes/commands before RESULT outcome completed, then wait.

## Codex review 748 — P2-SESSION-SEED-FK-ORDER-C2
Same test-only scope and gates, append to report; fresh evidence
.artifacts/session-seed-fk-order-749/, Codex .artifacts/phase2-749-prep/.
- Legal op1, usage, rev1, op2, rev2, restore, V1 (opN identified via
  corresponding revision.operation_id) fails AssertSensitivityChecks:
  swapping ops in place now moves op1 after rev1. Likewise inserting
  V1 before rev1 in this baseline puts it before required op2.
  RED exercise that interleaving from real commands. No seed edits.
- Simplify substantially instead of adding more conditional moves.
  Extract actual op1/op2, usage, rev1/rev2, restore, V1 by IDs once.
  Keep unrelated commands incl legacy in original order as prefix.
  Validate original unchanged; construct explicit permutations as short
  lists of these same commands after prefix, NOT relative swaps on
  arbitrary valid input. E.g. [..prefix, op1, usage, rev1, op2, rev2,
  restore, v1] and [..prefix, op2, op1, usage, v1, rev1, rev2, restore].
  For negatives similarly supply actual objects in explicit order so
  only intended relation fails first. Keep all controls, missing base
  IDs, existing assertions, no weakening. Do not require op1 to appear
  before op2 in original. Avoid duplicate machinery. Rerun gates.
- RESULT outcome completed, commands_stopped true, then wait.
