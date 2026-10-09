# Repository layer after Database and Unit of Work — 2026-10-09

Status: user-approved architectural direction and delivery order; implementation is not assigned.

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

Mocks and collection-backed query stubs do not prove EF query translation, SQL constraints
or transaction behavior; see [Microsoft's EF Core testing guidance](https://learn.microsoft.com/en-us/ef/core/testing/choosing-a-testing-strategy).
Keep that proof in separate persistence integration tests against real PostgreSQL, including
owner-scoped query behavior and commit/rollback across multiple repositories through Unit of Work.
Those integration gates do not belong to the isolated repository unit-test suite and are not
replaced by its mocked Unit of Work. Application unit tests mock repository interfaces.

Acceptance must prove both the isolated unit-test boundary and Application's independence
from EF/Infrastructure, alongside the separate persistence integration gates above.

The earlier monolith design's rejection of a universal CRUD repository is refined by this
decision: a reusable internal base implementation is planned, without requiring table-by-table
public CRUD contracts. Existing persistence assignments are not expanded by this decision.
