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

## GetTable extension — subsequent verification

The [GetTable plan](../superpowers/plans/2026-10-08-unit-of-work-get-table.md) adds provider-backed
generic query access through the same context. Its [Luna report](../superpowers/reports/2026-10-08-unit-of-work-get-table-luna.md)
records RED/GREEN, exact commands, scope and limitations. Root inspected the actual source diff
and evidence; one independent changed-feature review approved without findings.

After the final source edit, the Release solution build with bare `-m` passed with zero warnings
and errors (2.52 seconds). Infrastructure UoW query/phase/DI tests passed 29/29, and real runtime-role
PostgreSQL UoW tests passed 27/27. The two selected projects ran concurrently with `--no-build
--no-restore --framework net10.0`, `RunConfiguration.MaxCpuCount=0` and `xUnit.MaxParallelThreads=0`.
Available logical processors: 16; total build/test/cleanup time: 24.105 seconds. All exit codes
and failure counters were zero. Independent owned cleanup exited 0 with no findings.

Evidence: `.artifacts/unit-of-work-get-table/700f86ecf66c4d1199175eeafbaa1818/`.
TRX SHA256: Infrastructure `41090f34df989f4eaba225fe96cbf86186369356faf7a0b9e492fa01449af172`;
PostgreSQL `6f2473567a774599cea0b59d2bbd8ba32b23a38588a9b288aa03004983ce9417`.
Proofs include LINQ filtering/ordering/projection, async execution, explicit navigation loading,
tracked edits saved by the same UoW and rollback of flushed queried changes. The migration hash
above remains unchanged. Unchanged schema/harness/round-trip suites were excluded for this
query-only extension; earlier accepted write lifecycle evidence remains applicable.

At staging, root removed one surplus blank line at EOF in the new query test and reran the
Release solution build with bare `-m`: zero warnings/errors, 2.35 seconds. The staged whitespace
check then passed. Test behavior was unchanged, so the PostgreSQL/unit runs were not repeated.

## 2026-10-09 closing checkpoint

User direction: retain existing working code, add no further complexity, verify current
UoW behavior and stop for the day. No simplification, new dependency, cleanup ownership
framework or next-layer implementation was made.

Baseline: d7a07b4d8f73e0d844941420d8785057566b6759. Codex confirmed that production
source, tests and configuration remain unchanged against this accepted commit; no
untracked server source exists. The initial migration SHA256 above remains unchanged.

Freshly re-parsed retained INF05 run020a8bb5511741d3a322860d0cb42544 TRX proves:

| Project | Passed | Failed |
| --- | ---: | ---: |
| Infrastructure | 47 | 0 |
| Real PostgreSQL integration | 56 | 0 |
| All-model round trips | 10 | 0 |
| Total | 113 | 0 |

Actual result elements, total/executed/passed counters and Completed summaries agree;
failure/abort/timeout counters and RunInfo errors are zero. Final-assertion phase run
ad2016454dd9429eb4ecc939b7a95e2d also remains28/28. These are existing accepted test
executions, not a new suite run for today's documentation closure. The final source
build and actual command/cleanup exits are recorded in the
[INF05 acceptance report, section8](../superpowers/reports/2026-10-09-infra-05-antigravity.md).
Logical CPUs:16; original runner177.53s; maximum automatic parallel settings and
collection locks retained. Closing evidence re-parse took0.126s.

The coverage includes same-scope context/UoW sharing, GetTable LINQ projections and
tracked changes, repeated saves, final commit visibility, uncommitted rollback,
forgotten-handle rollback, stock/ledger atomicity, actual row locks, query fault guards
and diagnostic failures that preserve original results. This is sufficient evidence
for the existing base persistence cycle.

One exceptional-path limitation remains: a caller cleanup timeout does not prove that
an operation ignoring cancellation has finished. The paused research does not establish
a safe bounded solution. Its corrected [architecture note](2026-10-09-cleanup-operation-ownership.md)
records limitations; no further implementation is selected.

Gemini confirmed all task commands/writes stopped, mailbox sequence52 PAUSED/incomplete.
STOP remains. Fresh read-only catalog verification exited0 in0.855s:15 exact test
database/role pairs absent on the matching server (13 captured records plus2 explicitly
trace-derived read-only targets; the latter are not ownership records or cleanup authority).
Evidence: .artifacts/unit-of-work-close/a3e86ceaef414ed1bfde309325e4478d/.

At that checkpoint no new assignment, main merge or push was made. On 2026-10-10
the user selected Antigravity again, identified the repository layer as the next
step and explicitly authorized closing UoW and integrating its accepted work.
The remaining hardening queue stays deferred; INF06 is not accepted as completed.
