# Final whole-branch persistence review

Verdict: **approved for Codex integration within the accepted persistence scope**, with one nonblocking Minor diagnostic finding. No Critical or Important findings remain. This is persistence acceptance, not authentication, actor authorization, API/AI-tool, or business-workflow acceptance.

Reviewed baseline `cfb02a2` through stopped HEAD `b62c93e594a101fb6e25ac6f3bff89866017532e`, supplied review tree `cc0833d2a410626044b2ca4f1ff2240e502e9130`. The working tree was clean. Review followed final-review-request.md, AGENTS.md, approved design/plan, physical-mapping and execution decisions, scoped task reviews, and retained evidence. Authored source and cross-layer contracts were the primary review surface; generated metadata/migration declarations were expanded for mapping and lifecycle risks. No broad suite was repeated.

## Findings

### Critical

None.

### Important

None.

### Minor

1. **Reference-schema cleanup can mask the original verification failure.** `server/tests/BrewBotApp.TestSupport/Schema/SchemaCatalogVerifier.cs:78` and `:83`. If reference creation or export throws, the original exception is saved in `batchFailure`; if the subsequent reference DROP also throws, the unconditional throw from the finally block replaces that original exception. The diagnostic path records the cleanup exception, and never reaches the later record containing `batchFailure`. A connection failure affecting both operations therefore loses the first failure that would explain the verification problem. Preserve/rethrow the primary failure and attach or separately record the cleanup failure; retain the existing throw when cleanup is the only failure. This is nonblocking because the gate still fails closed and enclosing exact-owned database cleanup remains available. A future correction needs only a focused two-failure regression and affected helper verification, not another full PostgreSQL/schema run solely for ceremony.

## Assessed cross-layer behavior

- **Unit of Work:** one-shot execution rejects nested/reused/completed scopes. A swallowed intermediate Flush failure poisons the scope; the first pre-commit failure survives rollback/disposal faults. Final flush precedes commit. Commit has its independent 20-second token; commit-response failures become unknown outcomes without retry or compensating writes. Confirmed success survives late cancellation and disposal failure. Retained real-provider tests exercise visibility, deferred cyclic plan/revision writes, unknown outcome after actual commit, stock/ledger atomicity, and actual row contention.
- **Worker lifetime:** retained Task 4 fix review and final helper were consistent: registered workers are cancelled/released and drained before contexts leave scope. The 20-second join value is a diagnostic failure threshold followed by a drain, not a hard total return bound. The accepted ruling applies to these concrete cancellation-aware workers and existing provider/UoW bounds; no new unbounded arbitrary callback path was identified.
- **Owned PostgreSQL resources:** durable staged records precede allocation; NOLOGIN role marker/OID and initial database owner close the recorded crash windows. Cleanup verifies exact server, OID and nonce, revalidates after the maintenance queue, and attempts verified database and role cleanup independently. Actual worker PID/start identity plus lease locks protect active resources. Kill recovery and mismatch refusal have retained passing evidence. Pool disposal stays local to owned data sources. Configuration is required; invalid/placeholder settings fail safely; CLI and structured diagnostics avoid raw credential/exception emission.
- **Physical schema and EF:** accepted six reduced runtime relationships, the shared plan alias, nonprincipal UNIQUE representations and two expression indexes remain explicit exceptions rather than relaxed physical constraints. Source expectations and actual EF export are compared under a separate fixed policy; a separately rendered PostgreSQL reference is compared with the frozen migration's live catalog. Exact named definitions include generated/default/nullability metadata, ordered keys, CHECK/FK actions and deferral, and indexes. Schema drift tests exercise those comparison paths. Initial migration retains normal EF lifecycle and explicit FK-first removal on Down. Source schema changes across this branch are acceptance metadata, not a redesign of its physical facts.
- **Coverage and privilege:** inspected all nine authored module read/write proofs. Fresh runtime contexts substantiate the 74-table manifest through stored values and relationships, including corrected operation fields, equipment Watts and draft NULLs. Typed decimal, UTC/date, nullable facts, JSON/arrays/bytea, generated search text, true-default/explicit-false values and exceptional navigation paths have concrete assertions. Runtime-role tests check identity, usable domain DML and absence of DDL/history/privileged-role capabilities. Storage owner/context constraints are correctly not described as end-user actor authorization.
- **Maintenance and documentation:** SDK/package locks, project dependency direction, local artifacts, reproducible generation/comparison procedure, migration evidence and browser SVG/database map are consistent with the approved slice. No source from the old application or application-data transfer is introduced.

## Retained verification independently inspected

Baseline run `.artifacts/persistence-verification/3f8796d27eca484a9c7ecf9e258b964a`:

- Parsed actual TRX counters: 31 unit + 47 PostgreSQL + 10 round-trip = **88 passed**, no failed or unexecuted tests.
- Read actual build log: successful Release build, 0 warnings/errors, 3.71 seconds. Runner and acceptance evidence record bare `-m`, three parallel `--no-build --no-restore` net10.0 projects, VSTest/xUnit max0, 16 available logical processors and 289.173 seconds total.
- Actual coverage report: 74 expected tables, no missing passing proof, passed=true.
- Actual schema report: PostgreSQL18.6, Npgsql10.0.3.0, migration `20261007192548_InitialFullSchema`; 74 tables,1096 columns,234 FKs,132 extra UNIQUE,369 total indexes,655 CHECKs. Both physical and EF difference lists are empty. Source/live hashes match at `599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b`; expected/actual EF hashes match at `5b494ed072bcc65d5f9b9807e4011fbb76b794315e7a68367e4281f51be4570a`.
- Actual cleanup report: Findings=[], HasFailures=false.

Scoped fix run `.artifacts/persistence-verification/008b01ec9d0f4f6ba7fa2cc764c42954`:

- Parsed actual TRX: **34 passed**, no failures or unexecuted tests (18 UoW,16 constraint cases as identified by the retained scoped review).
- Actual final cleanup report: Findings=[], HasFailures=false.
- Retained fix evidence records one final bare-m Release build with 0 warnings/errors, CPU16, net10.0/no-build/max0, and33.111seconds test-command elapsed. Changes were test/helper negatives and worker lifetime; production/schema/migration were unchanged. The affected-class scope is sufficient under the user's changed-area-only instruction; the unchanged schema/74-table baseline remains valid.

## Prior Minor triage

- Task1 cleanup reason/SQLSTATE transport: **closed**. Later typed CleanupFindingException handling and diagnostic projection preserve resource/action/reason/SQLSTATE; scoped regressions and retained actual failing diagnostics support closure.
- Task2 behavioral DML using the administrative connection: **satisfied by subsequent runtime proof**. Those two early tests remain administrative checks, but Task3 runtime Identity graph covers unset true/explicit false plus deterministic timestamp/concurrency updates and fresh stored reads; Task4 adds runtime privilege and negative gates. It no longer leaves an acceptance gap or requires retesting unchanged production code.
- Earlier named drift-path and expression-index allowlist observations: **closed** by the named comparer and fixed exact mapping policy already accepted in Task2's fix review.

## Stopped confirmation

All review commands and this report write are complete; no background work remains. No source, index, branch or commit changes, test/build/generator reruns, PostgreSQL reconnects, subagents or pushes were performed. The only reviewer write is this ignored report. Codex retains the integration decision; the residual Minor does not block it.
