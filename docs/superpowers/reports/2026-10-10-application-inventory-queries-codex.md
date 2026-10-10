# APP-INV-01 independent acceptance — Codex

2026-10-10, branch `feat/application-inventory`, worktree
`D:/Projects/brewbotappfromscratch/.worktrees/application-inventory`.
Assignment baseline `c75785d6bc573fa73b24cc1f8a45c59b3d3a49cb`.
Reviewed implementation commit: `591a180103b42dbf51d44e27010b7a7252f07e43`
(`feat: add authorized inventory summary queries`).
User approved design/implementation and scenario folders. Continuous session executor:
Luna/native gpt-6-luna medium, session `8de39634-c182-4c3c-9a46-e1d5dfe3d8ff`.

## Review and resulting behavior

Codex reviewed the full stopped implementation and reports personally, without additional agents.
Application remains BCL-only and organized as Inventory/Queries, Common/Identity,
Common/Queries and Canonical. Existing Persistence and package/reservation contracts retain
their behavior. All new public behavioral dependencies use interfaces and constructor DI.

- Common accepts only full-inventory queries, groups by top canonical root inside kind,
  distinguishes unmapped balances and keeps g/ml/each separate.
- Detailed supports kind/canonical AND filters or all inventory; mapped canonical+unit aggregates
  and separate unmapped package identities preserve actual CurrentAmount semantics.
- Actor UserId is readonly, read once per operation, never a query parameter; authorization precedes
  reads and Infrastructure repeats the owner predicate. No default actor implementation is registered.
- Scalar EF projections aggregate full stock before pagination. Stable ordinal sorting, TotalRows,
  HasMore and maximum offset are handled without integer overflow.
- Common validates only used parent chains and fails without partial data on corruption. Detailed
  needs one SELECT; mapped common two; empty/unmapped-only common one. No tracking or domain writes.

First review identified missing PostgreSQL AND-filter/empty-unmapped query-count evidence and
incomplete validation/token/scope tests. Luna completed one correction round, preserving the
original requirements and reporting actual results. Codex then made a trivial DI test topology fix:
two coexisting scopes now come from one provider with scoped immutable actors, rather than separate
hosts. Codex also restored plan text directly from UTF-8 Git content to preserve original punctuation.
Production query algorithms required no correction.

Changed files are enumerated in the [executor report](2026-10-10-application-inventory-queries-luna.md).
Additional Codex changes: the small DI test fix, design status, checklist and this acceptance report.
No schema/migrations, new package versions, endpoints, auth adapters, AI tools, calculators or
inventory mutations were introduced. Root workspace unrelated changes remain untouched.

## Independent verification

After the final source edit, Codex ran:

```text
powershell -NoProfile -File artifacts/reusable/verify-inventory-queries.ps1 -EnvFile D:/Projects/brewbotappfromscratch/.env
```

Exit 0, elapsed 34.173s. One solution build `dotnet build server/BrewBotApp.slnx -c Release -m`
completed in 2.20s with zero warnings/errors. Independent projects ran concurrently against
Release/net10.0 with `--no-build --no-restore -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`:

| Project | Passed | Failed/skipped | Exit |
| --- | ---: | ---: | ---: |
| Application.Tests | 34 | 0/0 | 0 |
| Infrastructure.Tests | 139 | 0/0 | 0 |
| Postgres.IntegrationTests, inventory filter | 5 | 0/0 | 0 |

PostgreSQL filter: `FullyQualifiedName~InventoryRepositoryDatabaseTests|FullyQualifiedName~InventoryBalanceDatabaseTests`.
178 tests total. Actual available logical processors and test-worker Environment.ProcessorCount
were both 16. Existing collection locks preserved; no serial test exception introduced.
TRX nonzero test counts and every process exit were inspected. `git diff --check` passed.

The new real Npgsql fixture proves aggregation of 61 additional packages (610g, combined with
existing seeded stock), ownership, canonical-derived kind, AND filters/mismatch/foreign canonical,
unmapped identity, all units, archive/zero behavior, deep hierarchy with inactive ancestor, and
GROUP BY/SUM/COUNT SQL. Interceptors assert 1/2/1/1 SELECTs for detailed/mapped common/empty common/
unmapped common, no writes and no tracked entities. Application tests cover invalid inputs,
authorization, cancellation/token/fault propagation, used/unrelated hierarchy corruption, paging
and immutable actor boundary; same-provider scopes verify repeated filtered calls retain owners.

## Cleanup and retained deliverables

Owned-resource cleanup exit 0; independent run cleanup report had no findings or failures.
All ten task run cleanup reports were inspected: no findings/failures. No ownership resource
records remained. The zero-byte `resource-gates/*.lock` maintenance semaphore is retained as
reusable harness coordination, rather than removing a shared synchronization path.
Test databases/roles were managed only by the existing ownership-aware harness.
No application, system or old-project data was changed; no global pool clearing.

Raw logs/TRX for independent run `6eb11697ca8a44dabf094f2a357a0734`, executor runs and resolved
intermediate failures were removed after preserving this durable evidence: 84 files across ten
verified task-owned run directories. The earlier recursive
shell cleanup rejection was resolved with contained native PowerShell leaf-file deletion and
empty-directory removal. No unresolved failure evidence needed retention. The task's ignored
execution ledger is removed after recording the implementation commit in coordination metadata.
Build outputs remain ordinary ignored bin/obj caches. Reusable runner/README, source, tests,
plans/specs and durable reports are retained in Git.

## Limits and integration

Two SELECTs do not promise an atomic snapshot of stock and a concurrently edited canonical
hierarchy. Responses report actual stock, without deducting reservations or converting units.
API/AI adapters must supply the trusted scoped actor and enforce their transport boundaries when
introduced; no unimplemented transport security is claimed here. Future modules receive their
own scenario folders when their use cases are implemented.

Codex accepts the authorized slice. Final user feature acceptance remains pending; no merge,
push or remote publication performed. Context7 lookup during design is recorded in the spec;
Luna reported no documentation questions during correction and did not claim a lookup.
