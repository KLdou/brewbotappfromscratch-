# Cleanup operation ownership: paused investigation

- Task: `20261009-infra-06-7e1f367c56` (INF-06), 2026-10-09.
- Status: **Incomplete; stopped by user. No production design accepted.**
- Baseline: `d7a07b4d8f73e0d844941420d8785057566b6759`.
- Runtime: .NET 10, EF Core 10.0.12, Npgsql/provider 10.0.3, PostgreSQL 18.6.

The user directed us to retain existing working UoW code, add no further complexity,
verify existing behavior and finish for the day. INF-07 is not authorized by this note.
The remaining hardening queue must not run automatically.

## Current behavior and limitation

One scope shares one UoW and DbContext. Accepted tests prove querying, tracked changes,
repeated saves, transaction visibility, commit/rollback, stock/ledger atomicity and
actual PostgreSQL row locks. See the [checkpoint](2026-10-08-unit-of-work-verification.md).

Cleanup has a separate five-second cancellation source and `Task.WaitAsync(token)`.
This bounds the caller's wait; it does not by itself establish completion of the
underlying operation. `EfUnitOfWorkSession.DisposeTransactionAsync` clears its transaction
field before awaiting disposal. The session borrows its DbContext; DI owns the context.
If an operation ignores cancellation, subsequent cleanup/context disposal could overlap
the pending operation. This remains an exceptional-path limitation, not a demonstrated
failure of ordinary save/commit/rollback. No runtime change was made.

## Independent review of partial evidence

Raw evidence: `.artifacts/infrastructure-hardening/cleanup-ownership/`.

| Probe | Accepted conclusion |
| --- | --- |
| Gated rollback using actual EF assemblies | **Unproven** production cleanup-timeout/DI-overlap reproduction |
| Npgsql query cancellation | One responsive-server run records query cancellation/completion in 49 ms, rollback and zero advisory locks; not a general bounded abort guarantee |
| DI disposal ordering | Demonstration with three disposable `Tracked*` stand-ins; not real production persistence disposal |
| Concurrent connection close | Earlier failed run records `NpgsqlOperationInProgressException`; negative observation for that run |

Probe1 overrides `GetUtcNow`, but not `CreateTimer`. Advancing that clock does not
advance the timer used by `CancellationTokenSource(TimeSpan, TimeProvider)`. Its
two-second `disposeTask.WaitAsync(TimeSpan.FromSeconds(2))` times out independently,
and the probe does not require `disposeTask.IsCompleted`. Checking the release gate
cannot prove that production disposal returned. It also lacks unconditional gate
release and joining in `finally`. Prototype exit0 is insufficient acceptance.

Probe2 tests cooperative query cancellation on a responsive server, followed by normal
rollback. It does not test cleanup that ignores cancellation, late faults, a physical
socket stall or actual DI disposal during timeout. Probe3 registers stand-ins instead
of `AddBrewBotPersistence`.

## Candidate status

| Candidate | Status |
| --- | --- |
| Continuation-only observation | Insufficient by itself to establish lifetime or prevent overlap |
| Removing bounds/increasing timeout | Not implemented or accepted |
| Cancellation plus an extra bounded wait | **Unproven**; a second timeout still permits a pending operation |
| Deferred context ownership | **Unproven**; separate ownership/DI design, not authorized |

Catching a second `WaitAsync` timeout does not join the original task or observe a
fault occurring later. Adding 500 ms after a five-second deadline also extends that
deadline. The executor's original “PROVEN & PROPOSED” verdict and INF-07 proposal
are not accepted. No next implementation step is selected.

## Stop and resource verification

Gemini published sequence52 PAUSED, outcome=incomplete, commands_stopped=true.
STOP and PAUSED remain; no new READY or runtime assignment is published.

Final probe run57f3c8fe8d6944e3a846bb249db8dda7 records PID51248/startticks639271657191474362,
16 logical CPUs and13.79s runner time. Its success flag is not ownership-contract proof.

Codex independently queried matching-server catalogs after stopping:15 exact database/role
pairs absent, comprising11 INF05 captured leases,2 final-probe captured leases and2
read-only targets from the earlier failed prototype trace. The last two are explicitly
not captured ownership records and confer no cleanup authority. Read-only verification
exited0 in0.855s on server7679853752789913772. No database mutation was needed.

Closing evidence and unedited executor drafts are retained under ignored
`.artifacts/unit-of-work-close/a3e86ceaef414ed1bfde309325e4478d/`.
