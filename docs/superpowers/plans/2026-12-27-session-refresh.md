# P2-SESSION-REFRESH — d306c3c6a929 P2-2
Authority: 2026-12-25 external-reviews-followup-for-codex §1.3,
Slice 7A, existing BrewMeasurementWriteRepository.Transaction.cs
DetachUnchangedSession and BrewSessionTransactionGuard.
Follow AGENTS/GEMINI, handoff, test-first, architecture, database, verification,
C#, review rules. Context7 first if needed. No commits. Exact allowlist:
server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionWriteRepository.Queries.cs
server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionStepsAutoRecalculationTests.cs
docs/superpowers/reports/2026-12-27-session-refresh-antigravity.md

- A clean rollback can leave unchanged snapshots tracked. After another
  scope updates the session/steps, a new write using the same DbContext can
  read stale versions/status/estimates via EF identity resolution.
  Immediately BEFORE respective tracked loads in LoadOwnedSessionForUpdateAsync
  and LoadStepsForUpdateAsync detach ONLY Unchanged matching rows: session
  by owner + id; steps by owner + session + plan + revision. Snapshot entries
  before detach. Preserve all filters, locks, cancellation, replay, tracking of
  fresh writes, versions/error fields/order, existing dirty context guard.
  Never clear tracker or touch unrelated entries. No extra roundtrips.
- Behavioral RED: model identity resolution in the offline test session
  (opt-in return tracked instances on matching key if still tracked, otherwise
  fresh rows; model actual tracking incl. attaching fresh requested rows).
  Exercise clean conflict, backing data advancing in another scope, stale
  expected session/step versions rejected with correct fields before any
  save, then success with fresh versions in same UoW, fresh cascade;
  metadata also uses fresh session. Assert unrelated tracker preserved,
  unchanged steps not detached on metadata-only load, dirty guard remains.
  Preserve previous tracking/overflow tests and their strength: if needed
  make fixture emulate tracking on query, never weaken assertions.
- No other writers, public contracts, GET, DB changes or integrations.
Behavioral RED then GREEN; no compilation-only RED. Final gates:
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
For RED build Release -m first, then same test commands with
--filter "FullyQualifiedName~BrewSessionStepsAutoRecalculationTests|FullyQualifiedName~BrewSessionStepCommandsTests" and unique directories.
Capture stdout/stderr under .artifacts/session-refresh-629/ per run.
Report files, commands, CPU, parallelism, elapsed, exit codes, TRX counters,
RED evidence, gaps, cleanup and evidence retained. Stop all writes/commands
before RESULT then scripted wait. Codex owns only ignored
.artifacts/phase2-629-prep/ for planning from committed HEAD while running.

## Codex review 632 — P2-SESSION-REFRESH-C1
Test fixture correction only. No production edits. Keep original scope,
plan, report and gates; append C1 evidence in same report. Use fresh
.artifacts/session-refresh-633/ and Codex prep .artifacts/phase2-633-prep/.
- Preflight test StepCommands_preflight_max_version... explicitly attaches
  session + both steps. New detach logic now removes all three and the
  default list query returns detached references (EmulateIdentityResolution
  disabled there). HasChanges()==false is therefore vacuous for those rows.
  RED: in AssertUntouchedAndClean assert EntityState.Unchanged on actual
  session, target and dependent instances after rollback (all scenarios).
  GREEN: opt in to realistic query tracking for this fixture, e.g. attach
  list instances upon query after detachment in these four cases. Retain
  existing values, rollback and retry assertions. No attaching during
  rollback/assertions. No change to other tests' behavior.
- Opt-in stale fixture commit currently increments only backing store,
  not tracked version, creating artificial staleness. Mirror the committed
  version on tracked instance before AcceptAllChanges (EF SaveChanges
  advances it, not a DB trigger), verify after successful metadata and step
  writes. Fix misleading metadata comment ExpectedConcurrencyVersion,
  correct report wording. Keep changes concise. No new dependencies.
