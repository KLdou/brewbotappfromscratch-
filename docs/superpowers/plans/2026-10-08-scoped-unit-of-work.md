# Scoped Unit of Work Implementation Plan

> **For agentic workers:** Use superpowers:subagent-driven-development with one bounded Luna implementation and independent review. User already authorized execution; no additional approval checkpoint.

**Goal:** Share one UoW/context per scope, with direct saves and explicit transactions.
**Architecture:** Application ports; Infrastructure provider lifecycle and DI. Optional callback compatibility uses the same lifecycle.
**Tech Stack:** Existing pinned net10.0/EF10/Npgsql10/PostgreSQL18; no dependencies added.
**Spec:** [scoped-unit-of-work-design](../specs/2026-10-08-scoped-unit-of-work-design.md).

## Global constraints

AGENTS applies. Luna implements, Codex owns design/review/commit. No schema/migration/auth/API/AI
changes, old-data access, credential output, connection-harness policy changes or unrelated Minor fixes.
Preserve bounded commit/rollback/disposal and known-worker cleanup. Explicit workdir each command.

## Review focus

Caught save failure must poison commit; uncommitted disposal cannot later save rolled-back tracking;
cleanup must not mask an escaping caller exception; shared DI state must not cross request scopes;
unknown commit must never retry/compensate. Each is a required unit/real-PG proof in this task.

## Task 1: Direct scoped lifecycle and verification

Modify Application/Persistence/IUnitOfWork.cs, add IUnitOfWorkTransaction.cs; retain optional scope
compatibility as needed. Modify Infrastructure/Persistence/EfUnitOfWork.cs and its session adapter
only as needed, DependencyInjection.cs; split transaction responsibility into its own file if useful.
Adapt/add Infrastructure.Tests/Persistence UoW/DI tests and Postgres.IntegrationTests/Persistence
UnitOfWorkDatabaseTests.cs. Existing Constraint/RoundTrip/fixtures change only for direct contract
compatibility when necessary. Add a concise usage guide under docs/architecture and link README.
Keep the schema and physical migration unchanged. New interfaces/semantics are exact in the spec.

- [x] Add failing direct-API unit/DI and real-provider tests proving the spec's lifecycle/consumer behavior.
- [x] Implement the minimal shared lifecycle, preserving optional ExecuteAsync fixture compatibility.
- [x] Verify new behavior and existing UoW failure/atomicity/lock/unknown-outcome assertions.
- [x] Final source freeze: one bare-m Release solution build; three affected test-project selections
  concurrently with --no-build --no-restore/net10.0 and max0. No unchanged schema/harness suite.
- [x] Capture actual TRX, selected scope, CPU/concurrency/time and independent owned cleanup; usage docs.
- [x] Stop all writes/commands; root actual diff/evidence review, independent review, bounded fixes if needed.
- [x] Focused Conventional Commit after acceptance; preserve branch/worktree, no merge/push.

Accepted 2026-10-08 after independent re-review and root inspection of source and actual evidence.
Final affected selections: 26 unit/DI + 40 PostgreSQL + 10 round-trip tests passed; owned cleanup
reported no findings. See the [acceptance record](../../architecture/2026-10-08-unit-of-work-verification.md).
