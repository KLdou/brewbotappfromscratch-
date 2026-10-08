# Scoped Unit of Work acceptance — 2026-10-08

Accepted against the [approved contract](../superpowers/specs/2026-10-08-scoped-unit-of-work-design.md).
See the [usage guide](2026-10-08-unit-of-work.md) for direct saves and explicit transactions.

## Final verification

After the final source edit, one Release solution build with bare `-m` succeeded with zero
warnings and errors (2.02 seconds). The three affected test selections ran concurrently with
`--no-build --no-restore --framework net10.0` and
`-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.

| Selection | Passed | Failed |
| --- | ---: | ---: |
| Infrastructure UoW lifecycle and DI | 26 | 0 |
| PostgreSQL UnitOfWorkDatabaseTests and ConstraintTests | 40 | 0 |
| All-model round trips using the compatibility lifecycle | 10 | 0 |
| Total | 76 | 0 |

All three test processes exited 0. Actual TRX counters also show zero errors, timeouts,
aborts and unexecuted tests. Available logical processors: 16; three independent project jobs,
automatic maximum runner/thread settings, existing collection locks retained. Total verification
time: 179.078 seconds. TRX does not provide a separate worker processor-count counter.

Independent exact-owned resource cleanup exited 0; its report has `Findings: []` and
`HasFailures: false`. Retained local evidence is under ignored
`.artifacts/unit-of-work-final/41553c56d6624e84b9b07310f8b95446/`: build and runner logs,
three TRX files, test summary, cleanup log and report. Credentials are excluded.

| TRX | SHA256 |
| --- | --- |
| infrastructure-results/infrastructure.trx | `48a56427fe045d46a9beb39b4f0b3e556bbf7ee6e7ce2c909f0cadbae13b6de8` |
| postgres-results/postgres.trx | `ff41c68d5c89fa9f76704a2292faa05c50403042bbe9ed497a401b41365d034c` |
| roundtrip-results/roundtrip.trx | `4e61709715d9b02cd5038898a3095c3d04dd47d43800054ce5c3235d1529d76c` |

## Coverage and review

The selected tests cover shared scoped context identity, direct and repeated saves, explicit
transaction visibility/commit/rollback, forgotten-handle cleanup, invalid lifecycle use,
concurrency rejection, caught-save poisoning, cancellation, unknown commit outcome, confirmed
commit with cleanup failure and primary/secondary exception preservation. The real PostgreSQL
two-consumer test proves neither staged row is externally visible before one final save and
both rows persist afterward. Existing stock/ledger atomicity and row-lock proofs remain green.

One independent feature review identified duplicate callback final saves, missing literal
two-consumer PostgreSQL coverage and repeated cleanup after final-save failure. A single bounded
correction addressed all three. The two lifecycle regressions reproduced their failures before
the fix; final source and retained evidence were independently re-reviewed with no remaining
findings. Codex inspected the actual diff and verification artifacts before acceptance.

The changed UoW lifecycle affects the selected suites, including round-trip fixtures using
`ExecuteAsync`. Unchanged schema/catalog/configuration/ownership/interruption suites were not
rerun. No API/authentication scaffold, dependencies, schema, migrations or harness policies
changed. PostgreSQL 18.6 and the existing pinned .NET/EF/Npgsql toolchain were retained.
Migration `20261007192548_InitialFullSchema` remains unchanged, SHA256
`3fa60c15e8f940292292f448a292afdb5b54e4cf8b3d4cf08e1a3db860b44a2f`.
Prior physical-schema acceptance remains applicable.

Execution decisions and their tradeoffs are recorded in the approved contract. The work stays
on `feat/full-persistence` in the existing isolated worktree; no merge or push is part of acceptance.
