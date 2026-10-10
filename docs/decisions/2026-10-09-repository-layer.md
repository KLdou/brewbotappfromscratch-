# Repository layer after Database and Unit of Work — 2026-10-09

Status: user-approved architectural direction and delivery order. On 2026-10-10
the user approved `Repository<T>` plus inventory as the first implementation scope,
with Gemini as implementer under the linked bounded plan.

Authority: [fresh-start decisions](2026-10-07-fresh-start.md),
[system design](../architecture/2026-10-07-system-design.md),
[full persistence design](../superpowers/specs/2026-10-07-full-persistence-design.md).

## Decision

Schedule the repository layer as the next development step after completion and acceptance
of the Database/EF persistence and Unit of Work work, before Application business workflows.
This decision does not declare the current persistence work complete or accepted and does
not authorize repository implementation now.

Use a shared base repository implementation for genuinely repeated data-access operations,
including adding/removing entities and registering changes. Specialized repositories extend
or reuse that implementation for entity/module-specific queries, projections and persistence
operations. Whether they use inheritance or composition is settled in the bounded design.
There is no requirement to create one repository for each of the 74 tables in advance.

## Boundaries

- Application owns repository interfaces and the input/result contracts it needs.
- Infrastructure owns repository implementations, the shared base implementation, EF models,
  query construction and mapping. Application must not reference Infrastructure or EF row types.
- More complex repository operations mean database-access complexity. Brewing rules,
  workflow decisions and service-level authorization remain in Application/Domain;
  repositories also enforce actor ownership at the persistence boundary.
- All repositories participating in one operation share the Unit of Work's scoped DbContext
  and transaction. Repositories neither call SaveChanges independently nor commit;
  persistence flushing and commit remain coordinated by Unit of Work.
- Known read requirements use explicit projections before materialization and appropriate
  eager loading when needed, following AGENTS.md. Reads do not trigger business mutations.

## Next-step preparation and acceptance

After persistence acceptance, review the actual accepted Unit of Work contract and prepare
one bounded repository design/implementation plan with exact paths, contracts and gates.
Choose the first concrete repositories and shared operations from real consumers; define
the type/mapping boundary without moving EF models into Application merely to expose generic CRUD.

## Testing

Repository unit tests must mock IUnitOfWork and substitute any data-access/session dependency
used through it. They must run without a database connection, PostgreSQL configuration,
migrations or real database queries. The bounded design must make this dependency boundary
substitutable rather than letting the repository bypass it through a concrete DbContext.
Verify repository behavior at that boundary, including prepared changes, returned data and
propagated failures, without duplicating the implementation in assertions.

For simple delegation, reuse the existing verified Unit of Work/persistence coverage. If
Repository.Add only delegates to a Unit of Work insert operation already proven against
PostgreSQL, do not add another integration test of the same chain for each repository/entity.
Do not require a mock test for every trivial forwarding method either; unit tests should
cover meaningful repository behavior. The bounded plan identifies the existing tests relied on,
rather than assuming that the lower layer is covered.

Mocks and collection-backed query stubs do not prove EF query translation, SQL constraints
or transaction behavior; see [Microsoft's EF Core testing guidance](https://learn.microsoft.com/en-us/ef/core/testing/choosing-a-testing-strategy).
Reuse the lower layer's real PostgreSQL proof of constraints and commit/rollback. Add focused
persistence integration tests only when repository changes introduce database-dependent
behavior not covered there, such as a new EF query/projection, owner predicate or bulk operation.
There is no blanket gate to retest commit/rollback across repositories when they merely delegate
through the already verified shared Unit of Work. Additional integration tests remain separate
from the isolated repository unit-test suite. Application unit tests mock repository interfaces.

Acceptance verifies the isolated unit-test boundary and Application's independence from
EF/Infrastructure, identifies the reused lower-layer evidence, and requires additional real
PostgreSQL proof only for new database-dependent behavior. Mock coverage is not SQL proof.

The earlier monolith design's rejection of a universal CRUD repository is refined by this
decision: a reusable internal base implementation is planned, without requiring table-by-table
public CRUD contracts. Existing persistence assignments are not expanded by this decision.

## First bounded implementation — 2026-10-10

The Unit of Work was accepted and integrated into `main` at `209f335` before this
assignment. The user selected the name `Repository<T>` without a `Base` prefix and
approved shared infrastructure plus inventory as the first slice.

Implementation uses `D:\Projects\brewbotappfromscratch\.worktrees\repositories`,
branch `feat/repositories`, following the
[concrete design](../superpowers/specs/2026-10-10-repository-design.md) and
[three-step plan](../superpowers/plans/2026-10-10-repository-layer.md).
The earlier restriction on beginning implementation has therefore been satisfied.
Only one step is assigned at a time, with independent acceptance and a focused commit
before the next handoff. Repository feature integration still requires the user's
final acceptance.

Inventory initially exposes owner-filtered package and reservation reads. Stock
mutation workflows and audit decisions remain future Application work; generic
change registration shares the accepted Unit of Work and does not save independently.
