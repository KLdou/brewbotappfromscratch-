# Targeted integration checks and a persistent GET database — 2026-10-11

Status: user-approved development policy. Persistent database tooling is planned; this
decision does not claim that the database, read credentials or new runner already exist.

## User decision

Use a persistent PostgreSQL database with fixed fixtures for GET integration checks.
During small implementation steps, run only the GET checks whose behavior or SQL may
have changed. If no database read path is affected, do not run integration tests.
INSERT, UPDATE, DELETE, migrations, round-trip and other mutating integration suites run
only on an explicit user request or when the database schema changes. Reaching the end
of a task, making a commit or running CI does not itself request those suites.

This supersedes broader automatic integration gates in older plans and runner guidance.
It does not remove behavioral unit tests, formatting, builds or independent review.

## Selection policy

| Change | Required integration selection |
| --- | --- |
| Documentation, tool descriptions, formatting, pure calculations or validation without a changed database read path | None |
| GET handler, repository projection, predicate, filtering, ordering, paging or relevant DI changes | Only affected GET scenarios on the persistent read database |
| Shared code used by several GET scenarios | All affected readers, identified in the assignment/report |
| Write behavior without a schema change | No automatic mutating integration run; use relevant unit tests and disclose deferred database verification |
| Schema/model mapping, migration, column type/nullability, constraints, indexes or FK rules change | Relevant schema and persistence integration gates at the end of the step, on owned disposable databases |
| Explicit request for write/persistence/full integration verification | The requested suite and scope, on owned disposable databases |

An explicit verification command from the user counts as a request for its documented
scope. An older agent plan or a runner's broad default is not a new user request.
Unknown impact requires inspection and a recorded selection rationale; it must not
silently select all integration tests or silently omit a possibly affected reader.
Compilation of integration test projects is not execution of integration tests.

## Persistent GET store

- Provision it explicitly and separately from verification. Initial provisioning and an
  explicitly requested refresh may create the owned test database, apply existing
  migrations and load fixed fixtures; these are not hidden steps of a GET test run.
- Normal GET verification opens an existing database using a dedicated read role. It
  cannot create/drop a database, migrate, seed, reset fixtures or write domain data.
- The reader has SELECT/USAGE permissions, no ownership or elevated/membership privileges,
  no DML/DDL/TEMP privileges and no application routine path that can write on its behalf.
  A read-only transaction default is additional protection, not the permission boundary.
- Validate the exact server/database identity, schema version/fingerprint and fixture
  version/hash with SELECT-only preflight. Missing, stale or malformed configuration
  fails selected GET verification clearly. Never fall back to in-memory execution,
  an administrator connection, a temporary seeded database or the old application.
- Fixed fixtures include multiple synthetic owners, canonical aliases, hierarchy,
  unknown values, paging boundaries and package/reservation cases. Tests do not seed
  inside their methods; expectations use stable IDs and dates rather than today's clock.
- Concurrent readers share immutable fixtures. Refresh creates and validates a new
  generation and publishes its local configuration atomically; it never resets a
  database underneath active readers. Retiring an old generation is separate maintenance.
- The persistent store is intentionally retained after a step. It has a different
  ownership registry/lifecycle from disposable leases; stale-lease cleanup must never
  delete it. Cleanup closes the current run's connections and removes only run artifacts.
- Never use or modify the old `brewbotapp` database for these checks. Unified dictionary
  transfer remains a separate, provenance-preserving task; fixed imported fixtures may
  be added after their deterministic mapping is reviewed.

## Execution and evidence

Assignments name the affected GET scenario IDs, the selection reason and whether a
schema change or explicit user request authorizes mutating checks. The same selection
policy applies to implementer checks and Codex acceptance. Do not repeat a passing
integration run unless another relevant edit, failure or unresolved concern justifies it.

Keep the existing build/CPU policy: one final solution build with bare `-m`, independent
selected test projects in parallel with `--no-build` and the existing xUnit/VSTest settings.
Record stage timings for build, test-host startup, preflight, tests, provisioning and
cleanup where applicable. Report requested scenarios, actual discovered/executed tests,
skipped scopes and reasons. An empty result for a requested scenario is a failure.

This policy intentionally permits a step without PostgreSQL execution. Its report must
say that no integration suite was selected and why; it must not describe an unrun suite
as passing. Deferred write checks remain visible as a verification limitation.

## Transition

Until the persistent runner is implemented, do not use the old mutating fixture runner
as an automatic substitute for a GET check. Preserve existing evidence, run the relevant
non-database checks and report any selected GET verification still pending. Do not alter
the active implementer's assignment or inspect partial source to retrofit this decision.
Reconcile its stopped result against this user decision before further verification.

Design: [persistent GET verification](../superpowers/specs/2026-10-11-persistent-get-tests-design.md).
