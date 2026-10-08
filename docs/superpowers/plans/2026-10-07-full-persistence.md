# Full Persistence Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Все 74 DTO/POCO EF-модели, PostgreSQL migration, навигации, Unit of Work и настоящие интеграционные проверки записи/чтения.

**Architecture:** Application содержит persistence ports, Infrastructure — модели/конфигурации/DbContext/migrations/UoW. HTTP host, регистрация, LLM и предметные команды не создаются. Тесты прямо используют Infrastructure; это не открывает CRUD пользователю/агенту.

**Tech Stack:** SDK 10.0.401/net10.0; EF/Design/Relational/dotnet-ef 10.0.12; Npgsql/provider 10.0.3; Test.Sdk 18.10.1; xunit 2.9.3; VS runner 4.0.0; PostgreSQL 18.

**Spec:** [full-persistence-design](../specs/2026-10-07-full-persistence-design.md).

Статус: дизайн утверждён, пользователь поручил исполнение через gpt-6-luna.

## Global Constraints

- User clarification2026-10-08: verification follows changed code and affected dependencies,
  as recorded in AGENTS.md. The initial full-persistence change requires the full schema and
  three-project gates; narrow later review fixes rerun affected tests/helpers and owned cleanup,
  preserving prior unchanged-suite evidence. Use all available processors where supported.
- Worktree `.worktrees/full-persistence`, branch feat/full-persistence. Luna не коммитит; Codex принимает остановленный результат.
- AGENTS.md, исходные требования/fresh-start и catalog.json обязательны; исходные требования не менять.
- Точный schema contract: 74 таблицы/1096 колонок/234 FK/132 extra UQ/163 extra indexes.
- FK навигации в обе стороны, explicit loading, без lazy proxies/AutoInclude. Physical owner/context FK сохраняются.
- No auth/API/Telegram/business workflows, no old data/database access, no EnsureCreated/in-memory proof.
- External admin connection via BREWBOT_TEST_ADMIN_CONNECTION (Process then User) or explicit runner -EnvFile;
  user-authorized local .env at D:/Projects/brewbotappfromscratch/.env. Never print connection/password.
  Missing/malformed/placeholder configuration fails integration gates. Env file is not committed.
- Owned per-lease DB/role only, exact OID/nonce/server identity, cleanup/recovery after kill; never global pool clearing.
- SDK/packages/tools pinned, restore lock files; nullable, UTC, decimal, 4-space/file-scoped C#.
- После final source edit одна build с bare -m; independent test projects параллельно --no-build для Release/net10.0 с `-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`; record CPU/concurrency/elapsed.
- Reports/ledger/transient evidence только в ignored .superpowers/.artifacts; код сохраняется как обычные исходники.

## Review Focus

1. Required cyclic plan/revision graph: two EF flushes in one UoW, deferred FK preserved, missing revision rejected at commit (Task 3/4).
2. Commit unknown vs definite rollback, cleanup must preserve primary failure; cancellation after flush (Task 1/4).
3. Model conventions silently add indexes/shadow columns or alter nullability/default: exact full catalog comparison (Task 2/4).
4. All-table coverage and fresh DbContext reads: hand-authored graphs, not tracking/fixup or generated checks (Task 3).
5. Parallel fixture cleanup: unique leaseId and real worker PID; one failed cleanup doesn't skip siblings/roles (Task 1/4).

## Shared file layout and contracts

Six projects: `server/src/BrewBotApp.Application`, `server/src/BrewBotApp.Infrastructure`,
`server/tests/BrewBotApp.Infrastructure.Tests`, `BrewBotApp.Postgres.IntegrationTests`,
`BrewBotApp.RoundTrip.IntegrationTests`, `BrewBotApp.TestSupport` (all .csproj); `server/BrewBotApp.slnx`.
Infrastructure -> Application; tests -> required src/TestSupport. No production dependency on TestSupport.

`IUnitOfWork.ExecuteAsync<T>(Func<IUnitOfWorkScope,CancellationToken,Task<T>> action,CancellationToken ct=default): Task<T>`;
`IUnitOfWorkScope.FlushAsync(CancellationToken ct=default): Task`.
One scoped context/session per UoW; final Flush and Commit implicit. Scope valid only during callback,
nested/reused/completed/failed operations rejected. Flush writes SQL without commit.
Application exceptions: CommitOutcomeUnknownException. Pre-commit failures preserve primary exception;
rollback has independent bounded token; failures after commit begins are unknown, no retries/deletes.
Commit uses bounded 20-second independent token; confirmed success survives late cancellation/cleanup faults.

Infrastructure `BrewBotDbContext(DbContextOptions<BrewBotDbContext>)`; runtime EF graph access is only
Infrastructure/tests. Internal transaction adapter provides phase-fault test seam, never a fake persistence fallback.
`DependencyInjection.AddBrewBotPersistence(IServiceCollection,string connectionString)` registers one scoped
DbContext/UoW/session. TimeProvider.System for modified timestamps; tests can inject deterministic clock.

OwnedDatabaseLease.CreateAsync(settings,runnerRunId,ct) creates fresh leaseId; exposes independent migration
and runtime data sources. Database `bbtest_<leaseId>` / role `bbrun_<leaseId>` <=63 ASCII bytes.
Registry per runner/lease records DB/role OID, nonce COMMENT, server identity, owner PID/start time,
runner PID/start time. No secrets. Clear/dispose only owned pools. No automatic delete of unmarked resources.

## Task 1 — Persistence ports/UoW and owned PostgreSQL test harness

**Create paths:** global.json, Directory.Build.props, Directory.Packages.props, .config/dotnet-tools.json;
six csproj/solution above; Application/Persistence/{IUnitOfWork,IUnitOfWorkScope,CommitOutcomeUnknownException}.cs;
Infrastructure/Persistence/{BrewBotDbContext,EfUnitOfWork,IUnitOfWorkSession,EfUnitOfWorkSession}.cs;
Infrastructure/DependencyInjection.cs; Infrastructure.Tests/Persistence/UnitOfWorkPhaseTests.cs;
TestSupport/Postgres/{TestDatabaseSettings,OwnedDatabaseLease,OwnedDatabaseRegistry,OwnedDatabaseCleanup}.cs;
Postgres.IntegrationTests/Harness/OwnedDatabaseTests.cs; scripts/{verify-persistence,cleanup-owned-test-databases}.ps1;
generated package lock files. DbContext is initially empty and no domain migration is applied in Task 1.

- [x] Write failing phase tests: callback/flush/commit ordering, nested/reuse rejection, late cancellation,
  commit lost response, rollback/dispose failures not masking original exception. Run RED, implement GREEN.
- [x] Scaffold pinned projects. TestSupport no production dependencies back from src. Avoid generic CRUD repositories.
- [x] Implement UoW/session and explicit state transitions; no automatic retry/transaction suppression.
- [x] Implement settings fail-closed loader; config from Process or User env, not a hardcoded application DB.
- [x] Harness creates own DB/login role through admin connection, runtime role lacks superuser/createdb/createrole,
  no privileged memberships or schema CREATE. Revoke inherited public CREATE explicitly; grants are scoped.
- [x] Ownership verification precedes cleanup; per-lease exclusive lock, independently attempt DB/role cleanup,
  active sibling leases untouched. Recovery checks actual worker PID/start time, not only parent runner.
  Add config-redaction, mismatch refusal, parallel leases and child-kill recovery tests; no foreign DB deletion.
- [x] Runner loads env itself, builds once, runs independent projects concurrently, aggregates exits/TRX/evidence
  and cleanup. Without DB configuration report failure, never skip/pass integration proof. Cleanup-only uses same registry logic.
- [x] Verify unit tests/build; actual harness gates run when external connection becomes available. Missing DB
  cannot be called acceptance of PostgreSQL. Report exact checks/pending gates and all commands stopped.
- [x] Codex review/commit after Luna stops: `build: add persistence unit of work and owned database harness`.

## Task 2 — Typed model generation, 74-table migration and schema export

**Create:** tools/persistence/generate_models.py; Infrastructure/Persistence/Models/<Module>/<PascalTable>Row.cs
and Configurations/<Module>/<PascalTable>Configuration.cs for exactly 74 tables; generated model registration
and navigation-manifest.json; Infrastructure/Persistence/BrewBotDbContextFactory.cs;
Infrastructure/Persistence/Migrations/<timestamp>_InitialFullSchema.cs + Designer/ModelSnapshot;
Infrastructure.Tests/Mapping/ModelContractTests.cs; TestSupport/Schema/{EfSchemaExporter,PostgresCatalogExporter,
ReferenceSchemaBuilder,SchemaCatalogVerifier}.cs; Postgres.IntegrationTests/Schema/FullSchemaTests.cs.
**Modify:** BrewBotDbContext, scripts/verify-persistence.ps1, schema/export-catalog.sql (read-only metadata only).

- [x] Model-contract RED: exactly catalog entity/property/physical FK/PK/UQ/index sets with the explicit EF representation manifest, no shadow columns, nav per FK
  and inverse cardinality; unsupported types/constructs fail. Then implement generator and generated C#.
- [x] Stable property/nav names in manifest; Guid/int/long/DateOnly/UTC DateTimeOffset/decimal/string/string[]/
  byte[]/JsonDocument/NpgsqlTsVector, nullable matching catalog. Separate ordinary typed files, not dynamic entities.
- [x] Explicit mappings include all columns/defaults/generated expressions/checks/keys/FK actions/index predicates.
  Remove unrequested convention indexes. Boolean default=true must permit explicit false. No lazy loading.
- [x] Implement concurrency token increments for mutable entities without changing created_at or revision_number.
  Immutable business behavior is not invented; this phase is persistence/schema, not all Application guards.
- [x] Generate migration from EF model; history in public, domain schema brew. Handle create-table cycles by
  adding FKs after referenced tables exist. Preserve the catalog's single DEFERRABLE INITIALLY DEFERRED FK
  with explicit SQL/provider annotation and corresponding model metadata; do not make it nullable.
- [x] Design-time factory models without connecting to any old/application DB. Migration applies only to
  verified owned test DB; runtime login receives DML/USAGE after admin migration, no history writes/DDL.
- [x] Implement exporters + exact 3-way comparer. Full live pg catalogs compared with EF/migration and source
  catalog, including expression/index method/direction/predicate/FK match/actions/deferral. Reference DDL from
  catalog in own scratch schema supplies PostgreSQL canonical definitions; normalize only known schema aliases.
  Unsupported expressions/metadata must fail, never be silently ignored. Remove reference schema before final export.
- [x] Generator --check, restore/migration/build/model-contract tests; run real full-schema gate once connection
  exists. Record structural hash excluding status/evidence, final catalog hash separately, migration/provider/server versions.
- [x] Report then Codex review/commit: `feat: map full PostgreSQL schema with typed EF models`.

## Task 3 — Hand-authored graphs: EF write/read coverage for all 74 models

**Create:** TestSupport/Fixtures/{IdentityGraph,DictionaryGraph,EquipmentWaterGraph,RecipePlanGraph,
InventoryGraph,BrewingGraph,CommunicationGraph,StoreShoppingGraph,KnowledgeSharingGraph}.cs;
RoundTrip.IntegrationTests/Modules/<Module>RoundTripTests.cs (nine modules), CoverageTests.cs;
server/tests/BrewBotApp.RoundTrip.IntegrationTests/persistence-coverage.json. **Modify:** TestSupport/Postgres fixture helper as needed, runner.

- [x] Each module test first fails its missing seed/behavior, then implement an explicitly authored valid graph.
  Shared prerequisite factories may reuse real typed rows, but no generic default-value generator from CHECK rules.
- [x] Every catalog model inserted via EF inside UoW; new context AsNoTracking reads it back. Assertions check
  persisted IDs and meaningful typed values, unknown/null, numeric scales, UTC/date, arrays/bytea/JSON/generated fields.
- [x] Mandatory plan/revision loop uses known IDs and two Flush stages, not Raw SQL INSERT or disabled constraints.
  Optional current pointers filled only in allowed stages of same transaction. Snapshot/revision/context references correct.
- [x] Test loaded parent and inverse child collections/references across modules, self-parent links, multiple FKs
  between same table pair. A scalar FK alone must not be mistaken for a loaded navigation.
- [x] Coverage manifest maps exactly 74 table names to real passing test names; no missing/extra table and no count-only pass.
- [x] Round-trip false for default=true, decimal precision edge, null Canonical commercial name, and generated tsvector.
- [x] Build once after final edit and run independent suites --no-build concurrently with configured PostgreSQL.
  Report fresh-context proof/coverage and actual cleanup. Codex review/commit: `test: round trip every persistence model in PostgreSQL`.

## Task 4 — Transaction/constraints/drift gates and documentation acceptance

**Create:** Postgres.IntegrationTests/Persistence/{UnitOfWorkDatabaseTests,ConstraintTests,SchemaDriftTests}.cs;
docs/architecture/schema/verification-full-persistence-2026-10-07.md.
**Modify:** catalog.py/render.py/README.md/database-map.md generated schema artifacts, root README.md,
runner/cleanup and test support only if named acceptance failures require it.

- [x] Prove Flush remains invisible to separate connection before COMMIT; later exception/cancellation rolls
  back previously flushed multi-module data. Tests verify real SQL was executed before error, not just tracking.
- [x] User-added transaction gate: two independent runtime DbContexts/UoWs contend on the same inventory row.
  Acquire SELECT FOR UPDATE inside the first UoW; verify PostgreSQL identifies the second transaction as
  blocked until the first commits or rolls back, with bounded waits and independent connections.
  Prove multi-row stock/ledger changes commit atomically and a later failure leaves every affected row unchanged.
  Use existing valid typed fixtures; no new business workflow or arbitrary SQL tool/API is exposed.
- [x] Prove deferred missing revision fails at COMMIT; simulate commit-success/lost-response against real session,
  expect unknown outcome with persisted row and no compensating delete/retry. Verify nested and failed/completed scope rejection.
- [x] Unique conflicts, dangling FK, cross-owner/context, invalid enum/unit/bounds, restrict delete and stale
  concurrency checks under actual runtime current_user. No claim of actor authorization/business rules implementation.
- [x] Drift tests deliberately change nullable/default/generated/check/FK/index contracts in owned fixtures;
  comparator must report each exact difference. Unit/model tests alone are not real DB proof.
- [x] Runner kill/cleanup tests, missing/malformed settings nonzero probes, no leaked owned verified resources.
- [x] Final source edit -> single bare -m build -> independent suites concurrently --no-build, schema full gate,
  complete coverage and cleanup evidence. Capture processor count/concurrency/elapsed/versions/hashes/results.
- [x] Only after actual gates mark persistence rows implemented/catalog_verified with migration ID; feature
  phase stays separate. Update exact types/diagrams/SVG and documentation evidence. render.py --check final.
- [x] Codex reads stopped final diff, broad independent code review, fixes/rechecks concrete findings only;
  focused commit `test: verify full persistence contract and record PostgreSQL evidence`.

Accepted at `b62c93e`; final whole-branch review approved the persistence scope with no
Critical/Important findings. One nonblocking test-diagnostic Minor is explicitly deferred;
see [final review](../../architecture/schema/review-full-persistence-2026-10-08.md) and
[execution decisions](../../decisions/2026-10-08-persistence-execution.md).

## Execution rulings

- User explicitly selected Luna implementation and approved the expanded written design. Execute continuously
  through bounded tasks, preserving prior reviewer fixes. No repeated confirmation between tasks.
- User filled the authorized local .env; PostgreSQL18 foundation gates now actually run. Never print secrets,
  substitute Docker/old DB, or accept missing configuration as PostgreSQL proof.
- Code reviewer sees only stopped snapshots. Codex may edit plan/docs/ledger while Luna edits task source;
  never inspect partial source implementation.

- Ruling: preserve physical constraints and use the explicit EF nullable-key/unique-constraint mapping decision;
  EF cannot track nullable principal keys. Exact allowlist and live catalog gates prevent silent weakening.

- Task1 review ruling: staged durable ownership intent must precede resource creation. Transactional marked
  NOLOGIN role allocation records OID before COMMIT; pending database creation uses that exact marked role
  as initial owner until DB nonce/OID is recorded. Transfer ownership before runtime exposure. Recovery
  requires exact server/role OID/nonce/datdba, otherwise refuses and reports; no prefix cleanup.
