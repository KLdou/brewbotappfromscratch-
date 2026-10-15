# PREP-PLAN-GET-01E-C1 — real recovery lifecycle correction

Original task/constraints remain [the E plan](2026-10-14-brew-plan-fixture-maintenance.md).
Implement all verified findings in [round0 review](../reports/2026-10-15-brew-plan-fixture-maintenance-review-r0-codex.md).
This is correction1 of at most3, still code preparation: no database access/execution.

Use the original E allowlist plus these new TestSupport/Postgres/Reads contracts:
`IBrewPlanFixtureReaderGateSession.cs`, `IBrewPlanFixtureReaderGateSessionFactory.cs`,
`BrewPlanFixtureReaderGate.cs`. Root owns/freeze additional tests
`BrewPlanFixtureReaderGateTests.cs` and `BrewPlanFixtureMaintenanceCorrectionTests.cs`,
`BrewPlanFixtureJunctionTests.cs`, plus the amended original RecoveryStoreTests.
No old assertions removed/weakened. Post-format actual RED:45tests,17behavioral failures,
28controls passed,0skips;12.19s host,4s test duration,CPU16,Release/net10.0,CPU/xUnit0.
All three real Windows junction cases passed (ancestor,target,descendant), with actual
reparse creation verified and owned resources removed by test disposers.
Report at `docs/superpowers/reports/2026-10-15-brew-plan-fixture-maintenance-c1-luna.md`.

The static ReaderGate helper has a real I/O boundary for meaningful pure failure tests:
session ReadOwnershipAsync, SetCanLoginAsync, IAsyncDisposable; factory OpenFreshAsync.
RunAsync(settings,baseline,primary,factory,body,ct) validates ownership BEFORE NOLOGIN,
marks mutation ATTEMPTED before awaiting it, runs body under disabled LOGIN and always
restores original LOGIN after independent proof. Primary remains caller-owned; fallback
fresh connection is disposed. Cleanup uses disposed bounded independent CTS, not the
cancelled caller token; primary failure gets one independently proven fresh nonpooled
fallback. Never enable a role when proof mismatches. Preserve the body/disable exception
after successful restoration; unresolved cleanup throws and retains marker/evidence.
Already-disabled recovery must work, rather than reject the original interruption state.

Stopped C1 contract reconciliation: Codex originally asserted exact OperationCanceledException
for Task.FromCanceled, although TaskCanceledException is a valid derived cancellation. That
assertion contradicted preserving the original body error. The amended test accepts cancellation
subtypes AND requires the exact original exception instance. Foreign-proof failure permits
InvalidOperationException or AggregateException; all no-LOGIN/fallback-disposal assertions remain.
Actual amended RED:8gate tests,1failure(original cancellation replaced),7controls passed,0skips.
Remove the TaskCanceledException normalization branch and preserve via ExceptionDispatchInfo.
The cleanup wrapper with aggregate inner failures remains valid; no specific outer exception
type was required by the original task. This is a Codex expectation correction within C1,
not another implementer correction round. No other frozen expectations change.

Integrate this helper into BOTH modes with private real Npgsql session/factory adapters
inside the updater or another originally allowed file; no global pools/provider and no
mock/fixture answers in production. Normal and recovery bodies use explicit transaction,
finite timeouts, no competing sessions, all18 table locks and full-state classification.
Recovery does not insert; normal applies the bound accepted NpgsqlBatch once and checks
each48RecordsAffected. Fix documented ownership SQL. Reuse full ReadTestDatabase.ValidateAsync
for reader identity/schema/ACL/provenance proof with chosen explicit profile and nonpooled
connection; retain full Baseline18 admin proof and absence of extra grants on rollback side.
Do not change existing shared reader/profile/source/manifests; build explicit settings tuple.

Move path and marker checks to the testable guard:
ValidateSettingsPath(path,repoRoot) must use existing ReadSettingsPublisher.ValidateTargetFilePath
semantics, require existing dedicated ignored `.env.get-tests.local`, reject reparse paths;
actual root file is the normal command target. ValidateRecoveryMarkers(registry,recover)
requires only matching own marker in recovery, no unresolved applicable maintenance marker
otherwise (including equipment). Invoke both BEFORE config/database access.

Remove fixed recovery scratch copy; parse saved settings.before.env directly. Tighten store
settings-to-baseline agreement (including IDs, OIDs, server, nonce) during preparation AND
validated recovery. Rehashed matching before/after settings cannot change baseline identity.
Use unique same-directory backup on publication, clean only owned temps/backups safely;
images/marker remain recoverable on failure. Root real junction tests must actually create
links or fail setup; do not silently count unverified setup as passed.

Correct runbook to `.env.get-tests.local`, admin `.env` (paths only, never contents), explicit
`dotnet exec .../bin/Release/net10.0/BrewBotApp.TestSupport.dll`, matching recovery invocation.
Do NOT execute either normal or recover command during implementation/gates.

Required formatting then final Release bare-m build and selected pure Infrastructure tests
as original plan plus new ReaderGate/Correction tests (BrewPlanFixture filter includes them).
CLI fail-fast only missing/unknown/duplicate arguments; no valid maintenance invocation.
Record exact timing/CPU/results/limits/stopped state. Retain original rejected Luna TRX files
and all previous rejected resources; do not retry cleanup by another tool/API. No commits.
