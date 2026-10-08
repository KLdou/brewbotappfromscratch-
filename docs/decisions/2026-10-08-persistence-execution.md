# Full persistence execution decisions

Scope: the approved [design](../superpowers/specs/2026-10-07-full-persistence-design.md)
and [implementation plan](../superpowers/plans/2026-10-07-full-persistence.md).
The original requirements and physical schema were preserved. This record retains the
execution rulings after temporary agent workspaces are removed. Superseded budgets below
are historical; the final policy is listed explicitly.

1. **Isolation.** Work proceeded in the ignored local `full-persistence` worktree on
   `feat/full-persistence`. The implementation request authorized this reversible setup;
   its cost is local disk and a branch. Integration and publishing require a separate decision.
2. **Missing configuration.** Source and unit work continued while the user supplied the
   PostgreSQL setting. No Docker switch, skip or in-memory proof substituted for PostgreSQL;
   integration acceptance waited for the external `.env`.
3. **Project scope.** Application and Infrastructure projects provide the persistence slice.
   API/Domain hosts, identity services and product commands remain future work; this avoids
   claiming feature completion from table creation and costs later host integration.
4. **Nullable principal keys.** Six runtime navigation mappings use stable owner/id keys,
   including one plan-navigation alias. Every full physical FK remains unchanged. EF cannot
   track the nullable/mutable alternate principal keys; the cost is explicit mapping policy,
   migration maintenance and independent source/EF/live comparison. See the
   [physical mapping decision](2026-10-07-ef-physical-schema-mapping.md).
5. **Nonprincipal unique constraints.** They remain physical UNIQUE constraints and use
   unique-index EF metadata where they are not navigation principal keys. This preserves
   SQL integrity without forcing unsupported EF key semantics; comparison must distinguish
   runtime representation from the physical contract.
6. **Allocation crash windows.** Durable staged identity, a transactionally marked NOLOGIN
   role, and initial database ownership by that role establish exact recovery ownership.
   Ownership is transferred before runtime exposure. The extra staged registry/recovery code
   is preferable to prefix-based deletion and is tested at allocation failure/kill milestones.
7. **Registry location.** Ownership records belong to this worktree's ignored
   `.artifacts/owned-test-databases`, rather than shared LocalAppData. Explicit runner/helper
   path propagation costs some wiring and prevents scanning another project's resources.
8. **Expression indexes.** Exactly two lower/name expression/opclass indexes are physical-only
   EF representations; no synthetic columns were added. Runtime counts were corrected to
   243 indexes (82 nonprincipal UNIQUE representations plus 161 ordinary indexes), 50 alternate
   keys and 74 primary keys; PostgreSQL has 369 total indexes. The manifest and exact live
   comparison cover these exceptions and distinct named indexes sharing property tuples.
9. **Initial migration.** A normal EF migration, designer and snapshot retain the frozen full
   physical Up/Down SQL. This avoids altering accepted physical semantics to fit scaffolding.
   Future migrations require explicit physical-manifest review; runtime catalog loading and
   rewriting past migrations are excluded.
10. **Initial administrative budget correction (superseded).** Measured PostgreSQL DDL waits
    exceeded ten seconds. DROP first received 45 seconds and total resource cleanup 150 seconds;
    verification/role/open bounds, concurrency and UoW policy were unchanged. Longer failure
    latency was the explicit cost; final gates remained mandatory.
11. **CREATE budget.** Allocation failures at DatabaseCreatePending justified a 60-second
    owned CREATE DATABASE command bound. General commands and ownership checks were not
    broadened. The cost is longer bounded allocation failure, not a test concurrency cap.
12. **DROP-only coordination (superseded).** Safe observer evidence showed concurrent
    administrative waits. A per-server OS file gate initially serialized only exact-owned DROP,
    with 120-second queue and 270-second outer cleanup; ownership was revalidated after queuing.
    That policy still failed the combined gate and was not treated as accepted completion.
13. **Final maintenance coordination.** Measured DROP work exceeded the original queue.
    The same per-verified-server gate now covers narrow owned CREATE, initial migration/grants,
    source-reference DDL and DROP batches. Queue is 300 seconds; no nested acquisition or gate
    across domain DML, UoWs, row locks, test callbacks or kill milestones. Classes/projects
    stay parallel. Longer bounded administrative queues are the cost.
14. **Helper readiness.** Real helpers may wait up to 400 seconds after administrative queuing
    (300 queue + 60 CREATE + setup margin). Pre-gate/isolated primitive readiness remains
    30 seconds and kill/exit ten seconds. The former bound was incompatible with the queue;
    the cost is longer detection of a failed real helper startup.
15. **Diagnosis before more policy changes.** Repeated cleanup failures required independent
    review and correlated backend evidence. Runner recovery or earlier passing modules did
    not replace a passing combined gate. Some earlier samples were ProcSignalBarrier, not
    exclusively CheckpointDone; empty blocker lists do not exclude internal PostgreSQL waits.
16. **Meaningful coverage.** Each table's named passing manifest test must actually fresh-read
    persisted values. Five operation tables were reassigned to the Inventory proof, and missing
    operation/power/draft-NULL reads were corrected. Module membership remains unchanged;
    reflection and passing test names alone are insufficient coverage.
17. **Safe diagnostic observation.** Required subsequent runs added redacted backend/checkpointer
    and DROP correlation, including checkpointer rows with null database names, without changing
    timeouts or retry policy. The cost is ignored evidence and test instrumentation, not server mutation.
18. **Task4 fixture reuse.** Independent test classes may reuse one exact-owned migrated database
    with unique fixture keys and fresh contexts. Drift has a separate lease. Normal xUnit class
    locks and parallel projects/classes remain. This reduces repeated 74-table DDL while making
    explicit data isolation necessary; no blanket worker cap was added.
19. **Diagnostics must not control cleanup.** A mandatory diagnostic backend_start query was
    removed from DROP's critical path. PID/time-window plus external observer correlation suffice;
    typed cleanup reason/SQLSTATE survive JSONL projection. This sacrifices inline diagnostic
    metadata rather than allowing an optional observer query to prevent cleanup.
20. **Manifest location.** The coverage manifest lives at
    `server/tests/BrewBotApp.RoundTrip.IntegrationTests/persistence-coverage.json`, matching
    the runner and copied test output. The plan's ambiguous root path was corrected.
21. **Final DROP budget.** A correlated 57014 cancellation cut a CheckpointDone wait at 45 seconds;
    the backend then ceased, excluding a lingering client operation. DROP alone increased to
    90 seconds, outer cleanup to 500 seconds (verification45 + queue300 + postverification15 +
    DROP90 + role15 fits within it). Successful measured DROP later took about 56 seconds.
    This adds 45/50 seconds of worst-case failure latency. CREATE60, queue300 and Application
    commit20/rollback5/dispose5 remain unchanged; no retries or global settings were introduced.
22. **Task4 review fixes.** Green success paths did not waive deterministic cleanup or specified
    negative SQL gates. Concurrent test workers must finish before their contexts are disposed;
    representative duplicate-PK and required-FK NULL negatives must reach PostgreSQL. The cost
    is a bounded test correction and new verification, not a change to production semantics.
23. **Verification follows changed scope (user instruction, October 8).** Each commit, ticket
    or step runs tests for changed code and affected dependencies. API/agent-only work does
    not trigger unrelated PostgreSQL tests. Shared schema/contracts/configuration or concrete
    regression risks justify broader gates; the reason is recorded. This supersedes blanket
    all-suite reruns after narrow review fixes. The Task4 test-only correction reruns its
    affected PostgreSQL classes/helper coverage with owned-resource cleanup, retaining the
    earlier full schema/74-table evidence. The tradeoff is explicit scope analysis instead of
    using a full run as an automatic ceremony.
24. **Use available processors (user instruction, October 8).** Tests and other tasks use
    each tool's automatic/all-logical-processors mode when parallelism is supported. No
    inherited serial settings or arbitrary worker caps; dependency ordering and required
    locks still apply. Actual CPU/concurrency settings remain evidence. A lower limit needs
    diagnosed conflict and justification; inherently sequential tools do not duplicate work.
25. **Worker cleanup scope.** The test helper's 20-second join threshold records a cleanup
    failure, then drains the concrete registered workers before disposing their contexts.
    It is a diagnostic threshold, not a hard total deadline. These callbacks have cancellation-aware
    SQL/signal waits and the existing bounded UoW commit/cleanup; no arbitrary callbacks are
    supported or exposed. Review accepted this explicit limitation rather than adding a general
    worker framework. If those callbacks change, their termination bounds must be reviewed again.
26. **Deferred diagnostic improvement.** Final review found one Minor in the test-only
    `SchemaCatalogVerifier`: if source-reference creation/export and its DROP both fail,
    the finally-block DROP exception replaces the initial error. The gate still fails and
    exact-owned lease cleanup/recovery remains responsible for resources; production UoW
    primary-error handling is unaffected. Defer preserving both reference-batch exceptions
    to the next test-harness change. The cost is poorer diagnosis of this double-failure path,
    not a false passing gate or weakened data integrity.
27. **Branch handoff.** Keep the committed `feat/full-persistence` branch and linked worktree.
    The user authorized implementation and commits; merging or publishing was not requested.
    This completes the authorized work without a new integration approval flow. The cost is
    that the main checkout receives these changes only when integration is chosen later.

All decisions are local to this persistence implementation. Database privileges in the test
harness and SQL owner/context constraints do not implement actor authorization. No arbitrary
SQL tool is exposed to an AI adapter, and no old application rows or credentials are transferred.
