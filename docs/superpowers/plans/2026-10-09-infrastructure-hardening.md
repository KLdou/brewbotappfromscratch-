# Infrastructure Hardening Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Repository executor selection and handoff rules take precedence; workers do not commit.

**Goal:** Устранить подтверждённые пробелы Infrastructure, сохранив простой scoped Unit of Work и принятую физическую схему.

**Architecture:** Один DI scope продолжает использовать один DbContext и один UoW. Ошибки выполнения запросов должны попадать в общее состояние отказа этого контекста; диагностика и очистка сохраняют исходный результат операции. Кардинальность навигаций выводится из существующих ограничений, без изменения данных PostgreSQL.

**Tech Stack:** .NET SDK 10.0.401, net10.0, EF Core 10.0.12, Npgsql/provider 10.0.3, PostgreSQL 18, xUnit/VSTest, Python generator.

**Spec:** [Scoped UoW contract](../specs/2026-10-08-scoped-unit-of-work-design.md), [GetTable contract](2026-10-08-unit-of-work-get-table.md), [full persistence design](../specs/2026-10-07-full-persistence-design.md), [EF/physical mapping decision](../../decisions/2026-10-07-ef-physical-schema-mapping.md). Основания исправлений и ограничения доказательств: [итоги двух независимых проверок](../reports/2026-10-09-infrastructure-review-verification.md).

Дополнение после внешнего ревью: [проверка замечаний Antigravity](../reports/2026-10-09-antigravity-review-assessment.md). Добавлены Task 6 и Application-boundary checkpoint; замечания про linked commit token и HasChanges fast path не приняты.

Статус: **пользователь поручил выполнение через Antigravity/file; исправления ещё не реализованы и не проверены**. Для handoff использовать [очередь из 13 небольших заданий](2026-10-09-infrastructure-hardening-execution.md), а этот документ — как контракт семей задач. База аудита: `07487dbcd5a27f0cf49549a71d273a90bdd6c397`, ветка `feat/full-persistence`, worktree `D:/Projects/brewbotappfromscratch/.worktrees/full-persistence`. Разрешение на выполнение не означает окончательную приёмку предыдущих фич или разрешение merge.

## Global Constraints

### User closing direction, 2026-10-09

Retain existing working UoW code, add no further complexity, verify the current base
cycle and stop for today. INF01-05 are accepted; INF06 is paused/incomplete and its
production design is not accepted. The remaining tasks in this document are deferred,
not automatic next assignments. No simplification, new cleanup framework or dependency.
See the [closing verification](../../architecture/2026-10-08-unit-of-work-verification.md)
and [corrected research note](../../architecture/2026-10-09-cleanup-operation-ownership.md).
On 2026-10-10 the user selected the repository layer as the next step and authorized
closing/integrating accepted UoW work. Repository design remains a separate scope.

- Сохранить `GetTable<T>() -> IQueryable<T> where T : class`, `SaveChangesAsync(CancellationToken)`, `BeginTransactionAsync(CancellationToken) -> Task<IUnitOfWorkTransaction>` и `CommitAsync(CancellationToken)`. Обязательный `ExecuteAsync` не возвращается.
- LINQ остаётся отложенным и provider-backed. Известные поля выбирать через `Select`, связи загружать явно; lazy loading не включать. Запрос заимствует lifetime scope; конкурентное использование DbContext запрещено.
- Preserve commit20s, rollback5s and transaction-dispose5s independent bounds. Deadline ожидания не является доказательством остановки provider task.
- До начала COMMIT ошибка запрещает успешный commit; после начала COMMIT сохраняется `CommitOutcomeUnknownException`. Не добавлять retries или компенсацию. Подтверждённый commit остаётся успешным при последующей ошибке очистки; UoW при этом становится непригодным для повторного использования.
- Не маскировать исходное исключение ошибкой очистки или диагностического sink. Не делать SQL/асинхронную очистку из синхронного callback наблюдения ошибок.
- Не менять зависимости, API/authentication/agent tools, бизнес-сервисы, данные старого приложения, каталог физических колонок/ограничений или frozen initial migration `20261007192548_InitialFullSchema`.
- SHA256 initial migration: `3fa60c15e8f940292292f448a292afdb5b54e4cf8b3d4cf08e1a3db860b44a2f`. Шесть принятых reduced runtime FK и physical alias остаются по прежнему allowlist.
- Исполнять одну ограниченную задачу за раз. Перед реализацией выбрать исполнителя по актуальному `AGENTS.md` основного checkout; выбор Luna прошлой сессии не переносить автоматически. После STOP исполнителя Codex проверяет diff/evidence, коммитит только принятые файлы и записывает hash перед следующим handoff. Не более трёх correction rounds на семью задачи.
- Полный отчёт исполнителя: `docs/superpowers/reports/<execution-date>-infra-<task>-<antigravity|luna>.md`. Логи/TRX/прототипы только в ignored `.artifacts/infrastructure-hardening/<task>/<run-id>/`.
- Проверять изменённую область и её потребителей по матрице ниже. После последней правки исходников один Release build с bare `-m`; независимые выбранные test projects параллельно, `--no-build --no-restore --framework net10.0 -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`. Сохранить collection locks; записать фактические CPU/concurrency/elapsed.
- PostgreSQL gates используют существующий owned-database harness и внешний `.env` через `BREWBOT_TEST_ENV_FILE`; missing/malformed configuration означает ошибку. Cleanup всех проверенно owned ресурсов обязателен независимо от результата, включая runner cleanup после прерывания. Только owned pools; секреты не выводить.

## Review Focus

1. Ошибка при чтении следующей строки после успешного ExecuteReader также запрещает commit; один `CommandFailed` interceptor недостаточен без проверки позднего чтения (Task 1).
2. Ошибка клиентской трансляции/неверное число результатов не доказывает abort PostgreSQL; исправление должно явно различать источник отказа и не ломать обычный LINQ (Task 1).
3. Бросающий TraceListener после успешного COMMIT сохраняет успех, а при ошибке тела `await using` сохраняет именно ошибку тела и не останавливает остальные cleanup attempts (Task 2).
4. Rollback/dispose, игнорирующий cancellation до deadline, не пересекается со следующей операцией над тем же ресурсом; позднее исключение наблюдается (Task 3).
5. Unique subset, nullable FK, reduced runtime FK и physical alias не создают ложные one-to-one отношения или новые физические UNIQUE/index (Task 4).

## Порядок и границы задач

Работать в порядке 1 → 2 → 3 → 4 → 5 → 6. Task 3 включает отдельный архитектурный checkpoint: ограничение ожидания и гарантированная остановка операции требуют доказанного решения, а не замены `WaitAsync` на безусловное ожидание. Задачи 4–6 независимы и могут быть выбраны следующими, если решение по Task 3 требует пользовательского выбора контракта. Отдельный Application-boundary checkpoint обязателен до первых прикладных команд; он не блокирует исправления текущего persistence slice.

### Task 1 — запрет ложного успешного commit после ошибки запроса (P1)

**Files:**

- Modify: `server/src/BrewBotApp.Infrastructure/Persistence/EfUnitOfWork.cs`, `EfUnitOfWorkSession.cs`, `BrewBotDbContext.cs`.
- Conditional, after the observation checkpoint: `server/src/BrewBotApp.Infrastructure/DependencyInjection.cs`, `server/src/BrewBotApp.Infrastructure/Persistence/IUnitOfWorkSession.cs` and matching test doubles.
- Test: `server/tests/BrewBotApp.Postgres.IntegrationTests/Persistence/UnitOfWorkDatabaseTests.cs`, `server/tests/BrewBotApp.Infrastructure.Tests/Persistence/UnitOfWorkQueryTests.cs`, `UnitOfWorkPhaseTests.cs`, `UnitOfWorkDependencyInjectionTests.cs`.
- Document: `docs/architecture/2026-10-08-unit-of-work.md`; create `docs/architecture/2026-10-09-query-fault-observation.md` for the verified observation choice and runtime evidence.
- A new small Infrastructure observer/state file is allowed only after Codex records its exact path and signatures at the checkpoint; do not delegate an undefined cross-cutting framework.

**Interfaces:** Consumes the existing UoW/session API and the exact shared `BrewBotDbContext`. Produces unchanged public APIs with context-local fault observation: first relevant database execution failure is retained, subsequent save/begin/commit/query acquisition is rejected. Observer callbacks record state without throwing or starting concurrent database work; rollback/disposal remains in the UoW lifecycle. Both DI-created and directly constructed contexts/UoWs used by fixtures must participate.

- [x] **RED:** Add `Caught_server_query_failure_after_flush_cannot_report_successful_commit`. Seed a valid inventory graph in an owned PostgreSQL database. Begin, mutate and successfully flush one row, await a same-context LINQ SQL division by a captured decimal zero over an existing row, catch `PostgresException` with SQLSTATE `22012`, make no further changes, attempt commit. Assert rejection before provider COMMIT and original row value from a fresh context after disposal. Confirm SQL executed on the server and final-save no-op is exercised; a client division exception is not evidence.
- [x] Run this single test against the unmodified runtime; retain RED TRX and observed false-success result. If it does not reproduce, diagnose the actual EF/Npgsql/server path and revise the finding before fixing it.
- [x] **Observation checkpoint:** In ignored prototypes, verify pinned EF hooks for synchronous/asynchronous command failure, cancellation, and failure during later reader enumeration. Prove hooks can identify the owning context, cannot leak a disposed scope, and work without overwriting caller logging configuration. A command interceptor alone is accepted only if late-reader coverage is independently supplied. Record chosen public EF extension points, exact new file/signatures and registration/lifetime in the architecture note; Codex reviews before the production implementation handoff. Do not wrap all `IQueryable` or replace EF internals speculatively.
- [x] **RED:** Add `Late_reader_database_failure_faults_the_same_unit_of_work`, `Database_command_cancellation_faults_the_same_unit_of_work`, `Synchronous_database_query_failure_faults_the_same_unit_of_work`, `Query_fault_is_isolated_between_scopes`, and `Client_query_error_does_not_claim_server_transaction_abort`. Gate late failure deterministically after successful reader creation; if injected, label that proof and retain the separate real-server `22012` proof. For server cancellation, first prove that the owned backend started the command, then cancel it; cancellation before execution is a separate negative control and cannot prove server abort. Preserve original query exception. Verify a newly created scope remains usable, while an observer-faulted UoW cannot commit its previously flushed work. A caught client translation/result-count exception with no database execution failure must not be reported as a PostgreSQL abort or an unknown commit outcome.
- [x] Implement the checkpoint-approved minimal observation and lifecycle checks. Keep established final-save and unknown-commit phase semantics. Include direct-context queries in the same context's fault observation; checking only when `GetTable` is called is insufficient.
- [x] Add `Disposing_active_handle_after_observed_query_fault_rolls_back_without_masking_failure`. Query observation introduces a poisoned UoW outside SaveCore while its handle may still be active: reject new work, but permit this handle's cleanup without the strict write-acquisition guard masking the original exception. Verify one rollback/dispose, idempotent repeated handle disposal and fresh-context rollback proof. This new state must not inherit an unsafe EnterOperation path.
- [x] Run gate **U** below, including existing tracked-query, transaction reuse, caught-save, cancellation, unknown-outcome and callback-consumer proofs. Update the usage guide with the affected scope/error recovery behavior; no new promise of concurrent query safety.
- [x] After executor STOP, Codex reviews actual diff/evidence and commits `fix: reject commits after database query failures`.

Codex acceptance: INF-03 commit5eef6dc plus [INF-04 evidence](../reports/2026-10-09-infra-04-antigravity.md#6-codex-acceptance) complete this bounded task. Gate U110/110 and independent25/25 verified; injected late failures remain distinct from real server22012/57014/25P02 proof.

### Task 2 — nonthrowing cleanup diagnostics (P2, conditional)

**Files:** Modify `server/src/BrewBotApp.Infrastructure/Persistence/EfUnitOfWork.cs`; create `server/src/BrewBotApp.Infrastructure/Persistence/PersistenceDiagnostics.cs`; test `server/tests/BrewBotApp.Infrastructure.Tests/Persistence/UnitOfWorkPhaseTests.cs`; create `server/tests/BrewBotApp.Infrastructure.Tests/Persistence/TraceListenerCollection.cs`; update `docs/architecture/2026-10-08-unit-of-work.md`.

**Interfaces:** Internal `PersistenceDiagnostics.ReportCleanupFailure(string operation, Exception failure) -> void` reports sanitized exception type/phase and must not propagate sink exceptions. It consumes no context or transaction and does no persistence. Existing primary/secondary cleanup exception attachment remains intact.

- [x] **RED:** Add `Throwing_diagnostic_sink_cannot_replace_confirmed_commit_success`, `Throwing_diagnostic_sink_cannot_replace_escaping_body_failure`, and `Throwing_diagnostic_sink_cannot_skip_remaining_cleanup`. Use an enabled throwing TraceListener plus a deterministic cleanup fault; assert the committed return/body exception identity and cleanup call sequence. Restore global listeners in `finally`. Existing phase tests already modify global listeners without an explicit collection: add `[CollectionDefinition("Trace listeners", DisableParallelization = true)]` in `TraceListenerCollection.cs` and put `UnitOfWorkPhaseTests` in that collection. This local isolation is required by the diagnosed shared Trace state; keep all other test collections and independent projects parallel.
- [x] Run the three tests before the fix and retain evidence of their specific failures. Confirm TRACE is enabled for the tested configuration; otherwise the test does not exercise the sink.
- [x] Route all existing cleanup Trace calls through the small nonthrowing helper. Sink failure must not prevent independent subsequent cleanup attempts or UoW faulting. An ILogger replacement is unnecessary.
- [x] Run gate **U**. Preserve confirmed/unknown-commit and implicit-disposal contracts; document diagnostic delivery as best effort when the sink itself is broken.
- [x] After STOP and Codex acceptance, commit `fix: preserve unit of work results when diagnostics fail`.

Codex acceptance: [INF-05 evidence](../reports/2026-10-09-infra-05-antigravity.md#8-codex-acceptance), Gate U113/113 and independent28/28 phase tests with active throwing sinks. Cleanup ownership after a deadline remains Task3.

### Task 3 — cleanup operation ownership after a deadline (P2, conditional)

**First handoff is a bounded proof/design task, not permission to rewrite runtime cleanup.**

**Proof files:** Create `docs/architecture/2026-10-09-cleanup-operation-ownership.md`; prototypes/logs only in `.artifacts/infrastructure-hardening/cleanup-ownership/`. Read `EfUnitOfWork.cs`, `EfUnitOfWorkSession.cs`, `IUnitOfWorkSession.cs`, current DI disposal behavior and pinned Npgsql cancellation/disposal implementation. No production source changes during the proof handoff.

**Required proof contract:** Distinguish caller wait deadline, actual task completion, transaction ownership and borrowed DbContext/connection ownership. Demonstrate an owned provider stop/abort-and-join sequence or an explicitly owned deferred cleanup lifetime that prevents DI from disposing the same context concurrently. Record API availability, who owns each live task/resource, the bound seen by callers and how late faults are observed. Retain the accepted 5-second independent bounds. Merely clearing `_transaction`, attaching a continuation, closing a connection without joining, increasing timeouts, or an unbounded join is not a solution.

The two current WaitAsync wrappers (UoW and session) are confirmed duplication. The reviewed correction must assign one deadline owner, while retaining ownership/observation of the actual provider task. Removing only one wrapper is not acceptance evidence for the lifetime fix.

- [ ] Build a deterministic delayed cleanup prototype whose task remains incomplete after cancellation and later faults. Show the existing overlap path and the candidate ordering, including DI scope disposal. No claimed universal provider leak.
- [ ] Validate the candidate with pinned real Npgsql in an owned database; use controlled gates/cancellation, not arbitrary sleeps. Prove completion/lock release, absence of concurrent operations over one owned resource and observation of late faults; run owned cleanup even if the prototype fails.
- [ ] Codex reviews the evidence and records exact production file allowlist, internal signatures, context ownership/disposal ordering and acceptance tests in this plan before assigning the runtime fix. If maintaining both bounds and safe ownership is not demonstrated, report the conflict and request the user's contract decision; do not silently weaken either invariant. A failed probe is not task completion.

**Runtime correction after the checkpoint:** Expected existing files are `EfUnitOfWork.cs`, `EfUnitOfWorkSession.cs`, `IUnitOfWorkSession.cs`, relevant DI/context disposal wiring and test doubles; any new owner/coordinator file requires the checkpoint's explicit contract. Public UoW signatures remain unchanged.

- [ ] **RED:** Add `Expired_rollback_wait_does_not_overlap_transaction_disposal`, `Expired_dispose_wait_does_not_overlap_context_disposal`, `Late_cleanup_failure_is_observed_without_replacing_primary_failure`, and `Confirmed_commit_survives_expired_cleanup_with_faulted_scope` to `server/tests/BrewBotApp.Infrastructure.Tests/Persistence/UnitOfWorkPhaseTests.cs` / `UnitOfWorkDependencyInjectionTests.cs`. Use an injected clock and gated tasks; prove ordering before and after deadline, not only a returned cancellation exception.
- [ ] Implement only the reviewed ownership sequence. Add the reviewed real-provider scenario to `server/tests/BrewBotApp.Postgres.IntegrationTests/Persistence/UnitOfWorkDatabaseTests.cs`; prove no leaked owned transaction lock after cleanup.
- [ ] Run gate **U**, update usage/ownership documentation, obtain executor STOP, then Codex accepts and commits `fix: retain ownership of pending persistence cleanup`.

### Task 4 — nine inverse navigations become optional references (P2)

**Files:**

- Modify: `tools/persistence/generate_models.py`, `server/src/BrewBotApp.Infrastructure/Persistence/navigation-manifest.json`, `server/src/BrewBotApp.Infrastructure/Persistence/Migrations/BrewBotDbContextModelSnapshot.cs`.
- Generated model changes under `server/src/BrewBotApp.Infrastructure/Persistence/Models/`: `EquipmentWater/MeasurementDeviceRow.cs`; `RecipesPlans/RecipeVersionRow.cs`, `BrewPlanRevisionRow.cs`, `BrewPlanIngredientRow.cs`; `Brewing/BrewCalculationRow.cs`, `BrewUsageRevisionRow.cs`, `MeasurementRevisionRow.cs`; `Inventory/InventoryValuationRow.cs`; `KnowledgeSharing/KnowledgeDocumentVersionRow.cs`.
- Generated config changes under `server/src/BrewBotApp.Infrastructure/Persistence/Configurations/`: `Identity/UserSettingsConfiguration.cs`; `RecipesPlans/RecipeConfiguration.cs`, `BrewPlanConfiguration.cs`; `Inventory/InventoryItemConfiguration.cs`, `InventoryReservationConfiguration.cs`; `Brewing/BrewIngredientUsageConfiguration.cs`, `BrewMeasurementConfiguration.cs`; `KnowledgeSharing/KnowledgeDocumentConfiguration.cs`.
- Test: `server/tests/BrewBotApp.Infrastructure.Tests/Mapping/ModelContractTests.cs`; create `server/tests/BrewBotApp.RoundTrip.IntegrationTests/Modules/InverseCardinalityRoundTripTests.cs`.
- Adjust only direct consumers of the renamed nine navigation properties in `server/tests/BrewBotApp.TestSupport/Fixtures/` and existing module round trips if compilation requires it; enumerate actual files before handoff.
- Document: `docs/architecture/database-map.md`, `docs/decisions/2026-10-07-ef-physical-schema-mapping.md` and new acceptance evidence. Physical schema diagrams/column dictionary remain unchanged if their facts have not changed.

**Interfaces:** Existing scalar/FK properties unchanged. For the nine rows in the verification report, inverse `ICollection<DependentRow>` becomes nullable `DependentRow?`; generator naming follows its existing singular `Item` rule. Other inverses, six reduced FK exceptions and physical alias remain unchanged. Expected cardinality derives independently from catalog non-null PK/UQ subsets of actual runtime FK columns, not from the same generated manifest being tested.

- [ ] **RED:** Add `Inverse_cardinality_matches_independent_catalog_unique_subsets`. Assert all nine current mismatches by constraint identity. Include unique subset in a different column order, optional FK, self-reference, reduced BrewSession current-calculation FK and alias deduplication; do not infer uniqueness from a filtered/expression index without a separate proof.
- [ ] Run the independent assertion against the current model and retain RED showing nine mismatches. A manifest-versus-model self-consistency assertion alone is insufficient.
- [ ] Change generator inference from exact tuple equality to eligible uniqueness-subset containment; regenerate normally with `python tools/persistence/generate_models.py`. Never run `--freeze-initial-migration`. Review the full generated diff; only the intended relationships may change. Regenerate the model snapshot through the normal EF tooling, review/remove any temporary migration only after proving it contains no physical operations; never edit the frozen migration.
- [ ] **GREEN:** Add fresh-context PostgreSQL reads for zero/one inverse on each of the nine relationships, using explicit projection/eager loading. Include a uniqueness rejection where constraints permit a meaningful duplicate attempt. Adapt existing navigation assertions; avoid tracking fixup being mistaken for a database read.
- [ ] Run gate **M** below. Prove no pending model migration, no new unique indexes, exact unchanged physical catalog/FK delete rules/types/defaults and unchanged initial migration hash. Generator and diagram export checks must remain deterministic.
- [ ] Update database-map status to distinguish unchanged physical schema from corrected runtime navigation cardinality. Record migration version and owned catalog-comparison evidence. After STOP and Codex acceptance, commit `fix: infer inverse navigation cardinality from unique subsets`.

### Task 5 — injectable clock fallback (small composition fix)

**Files:** Modify `server/src/BrewBotApp.Infrastructure/DependencyInjection.cs`; test `server/tests/BrewBotApp.Infrastructure.Tests/Persistence/UnitOfWorkDependencyInjectionTests.cs` and `Mapping/BrewBotDbContextUpdateTests.cs` only if the existing injected-clock proof needs extension.

**Interfaces:** `AddBrewBotPersistence(IServiceCollection services, string connectionString) -> IServiceCollection` unchanged. Register `TimeProvider.System` through `TryAddSingleton<TimeProvider>` as a fallback; a caller's earlier typed `TimeProvider` registration must survive. DbContext and UoW consume the same resolved clock.

- [ ] **RED:** Add `Clock_registered_before_persistence_is_preserved`, `Clock_registered_after_persistence_is_used`, `System_clock_is_used_when_no_clock_is_registered`, and `Context_and_unit_of_work_use_the_same_injected_clock`. Assert reference identity, context update timestamp and deterministic UoW deadline behavior without connecting to PostgreSQL.
- [ ] Run the new tests before changing registration; retain failure of the earlier custom clock case.
- [ ] Apply the fallback registration, run gate **C** below, then STOP/review and commit `fix: preserve caller supplied persistence clock`.

### Task 6 — explicit public migrations history in DI (conditional configuration risk)

**Files:** Modify `server/src/BrewBotApp.Infrastructure/DependencyInjection.cs`; test `server/tests/BrewBotApp.Infrastructure.Tests/Persistence/UnitOfWorkDependencyInjectionTests.cs`; create `server/tests/BrewBotApp.Postgres.IntegrationTests/Schema/DependencyInjectionMigrationTests.cs`; update `docs/architecture/schema/README.md` with the unified DI/design-time history configuration.

**Interfaces:** `AddBrewBotPersistence` remains unchanged. Its UseNpgsql options explicitly use `MigrationsHistoryTable("__EFMigrationsHistory", "public")`, matching the existing design factory and fixtures. The application model's `HasDefaultSchema("brew")` remains unchanged. Do not claim it currently controls history schema: unqualified history SQL depends on search_path.

- [ ] **RED:** Add `Dependency_injection_history_sql_explicitly_targets_public` and `Design_factory_and_dependency_injection_history_configuration_agree`. Resolve pinned EF history services from the DI context without connecting; assert schema-qualified public in create/insert history SQL, then compare the design factory. Current DI SQL is unqualified, not automatically brew; retain that precise RED evidence.
- [ ] Add `Dependency_injection_migrates_owned_database_with_brew_first_search_path`. In an owned migration-role test database, precreate brew under the maintenance gate and set a test-only search_path with brew first. Migrate through a DI-resolved context, assert only public.__EFMigrationsHistory exists, and verify the expected migration ID. Use test-only `Pooling=false` for the string-configured DI connection so no additional unowned cached pool remains open; never clear global pools. Reuse the existing lease/runner identity and cleanup protocol.
- [ ] Implement the explicit option. Run gate **H** below; FullSchemaTests must still match actual owned PostgreSQL catalogs. Frozen migration hash and physical schema remain unchanged; no automatic production migration startup is added.
- [ ] After executor STOP and Codex acceptance, commit `fix: pin dependency injection migration history schema`.

### Architecture checkpoint — entity access and staging before Application commands

This is a separate design deliverable before the first production Application handler; no bulk model relocation or Add/Remove API is authorized by this review alone.

**Read:** `server/src/BrewBotApp.Application/Persistence/IUnitOfWork.cs`, both existing project files, `server/src/BrewBotApp.Infrastructure/Persistence/Models/`, the model generator and accepted architecture contracts. **Create:** `docs/superpowers/specs/<execution-date>-application-persistence-boundary.md`; then a bounded implementation plan only after user design review.

- [ ] Show the current compile-time gap with one minimal Application-consumer example: Row types live in Infrastructure, Application cannot reference them, and IQueryable supplies no Add/Remove staging.
- [ ] Specify either minimal Application-visible plain persistence entity contracts with Infrastructure mappings, or typed Application data ports with Infrastructure implementations. Compare against the user's generic GetTable/LINQ preference; do not reverse the Application → Infrastructure dependency. Account explicitly for provider-specific `KnowledgeChunkRow.SearchText: NpgsqlTsVector` before moving types to a neutral layer.
- [ ] Define exact query/projection and add/remove staging signatures and their lifetime, including where asynchronous query materialization occurs without EF references in Application. Stage changes on the same scoped context; only SaveChanges/Commit sends or commits them under the accepted lifecycle. Generic internal persistence methods must not become agent arbitrary CRUD tools.
- [ ] Define acceptance: an actual Application consumer compiles without Infrastructure/EF/Npgsql references, performs the selected projected query and add/remove workflow through the accepted port, two consumers share one scope, no implicit save occurs, and an owned PostgreSQL regression proves commit/rollback. Test selection follows the eventual affected files rather than a blanket full suite.
- [ ] Codex presents the small design and exact implementation allowlist for user review; executor selection follows repository session rules. Until then the existing persistence-only contracts remain operational within their accepted scope.

## Verification gates and commands

Commands run from the feature worktree; this plan has not run them. RED runs occur before implementation; the final GREEN build happens once after the last source edit. Each project selection is one process, and independent projects run concurrently. Capture TRX, build exit, actual selected test count and all failure/error/abort/timeout counters; a zero-test selection fails acceptance.

| Gate | Infrastructure project filter | PostgreSQL project filter | RoundTrip project filter |
| --- | --- | --- | --- |
| U: query/state/diagnostics/cleanup | `FullyQualifiedName~UnitOfWork` | `FullyQualifiedName~UnitOfWorkDatabaseTests\|FullyQualifiedName~ConstraintTests` | all: callback fixtures consume the changed lifecycle/context |
| M: generator/model relationships | `FullyQualifiedName~ModelContractTests\|FullyQualifiedName~EfSourceSchemaContractTests` | `FullyQualifiedName~FullSchemaTests\|FullyQualifiedName~ConstraintTests` | `FullyQualifiedName~InverseCardinalityRoundTripTests\|FullyQualifiedName~IdentityRoundTripTests\|FullyQualifiedName~EquipmentWaterRoundTripTests\|FullyQualifiedName~RecipePlanRoundTripTests\|FullyQualifiedName~InventoryRoundTripTests\|FullyQualifiedName~BrewingRoundTripTests\|FullyQualifiedName~KnowledgeSharingRoundTripTests` |
| C: clock fallback | `FullyQualifiedName~UnitOfWorkDependencyInjectionTests\|FullyQualifiedName~BrewBotDbContextUpdateTests` | excluded: no provider behavior changed | excluded: direct fixture clocks unchanged |
| H: explicit migrations history | `FullyQualifiedName~UnitOfWorkDependencyInjectionTests` | `FullyQualifiedName~DependencyInjectionMigrationTests\|FullyQualifiedName~FullSchemaTests` | excluded: model/write lifecycle unchanged |

The backslashes before `|` above escape Markdown only; actual VSTest filter uses plain `|`. Do not rerun unchanged configuration/ownership/kill/schema-drift suites for U/C/H. For M/H, FullSchemaTests must compare actual owned PostgreSQL catalogs, not only EF metadata. Shared generator changes justify every model-contract assertion, with PostgreSQL navigation reads limited to affected modules.

```powershell
# Prepare the same ownership identity fields as scripts/verify-persistence.ps1.
$runId = [Guid]::NewGuid().ToString('N')
$root = (Get-Location).Path
$evidence = Join-Path $root ".artifacts/infrastructure-hardening/<task>/$runId"
New-Item -ItemType Directory -Path $evidence -Force | Out-Null
$env:BREWBOT_TEST_RUN_ID = $runId
$env:BREWBOT_TEST_OWNERSHIP_DIR = Join-Path $root '.artifacts/owned-test-databases'
$env:BREWBOT_TEST_RUNNER_PID = [string]$PID
$env:BREWBOT_TEST_RUNNER_START_UTC_TICKS = [string][Diagnostics.Process]::GetCurrentProcess().StartTime.ToUniversalTime().Ticks
$env:BREWBOT_TEST_SCHEMA_EVIDENCE_DIR = Join-Path $evidence 'schema-exports'
$env:BREWBOT_TEST_ENV_FILE = 'D:/Projects/brewbotappfromscratch/.env'
[Environment]::ProcessorCount
dotnet build server/BrewBotApp.slnx -c Release -m

# Instantiate one command per selected project with its matrix filter;
# execute independent projects concurrently after successful build.
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --framework net10.0 --no-build --no-restore --filter '<matrix filter>' --logger 'trx;LogFileName=infrastructure.trx' --results-directory $evidence -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test server/tests/BrewBotApp.Postgres.IntegrationTests/BrewBotApp.Postgres.IntegrationTests.csproj -c Release --framework net10.0 --no-build --no-restore --filter '<matrix filter>' --logger 'trx;LogFileName=postgres.trx' --results-directory $evidence -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test server/tests/BrewBotApp.RoundTrip.IntegrationTests/BrewBotApp.RoundTrip.IntegrationTests.csproj -c Release --framework net10.0 --no-build --no-restore --logger 'trx;LogFileName=roundtrip.trx' --results-directory $evidence -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0

# In finally after U/M/H and every real-provider probe, even when tests fail.
./scripts/cleanup-owned-test-databases.ps1 -EnvFile D:/Projects/brewbotappfromscratch/.env

# Additional M-only deterministic checks.
python tools/persistence/generate_models.py --check
python -B docs/architecture/schema/render.py --check
Get-FileHash server/src/BrewBotApp.Infrastructure/Persistence/Migrations/20261007192548_InitialFullSchema.cs -Algorithm SHA256
git diff --check
```

This is a command template, not a sequential full-suite runner: replace `<task>`/filters, omit excluded projects, and apply M's RoundTrip filter. Use the existing runner's parent ownership identity, parallel-job launching and finally-cleanup pattern in an ignored task-specific script; do not broaden or change the tracked runner for this plan. Retain the script with evidence and exact commands. Build/test failure still attempts cleanup; do not count an unavailable support executable or cleanup failure as success. Clock-only C needs no PostgreSQL configuration or cleanup.

## Deferred work

- `DetectChanges`/metadata caching/one timestamp per save: first measure representative tracked batches; no performance fix is accepted from static call counts.
- Replacing broad `IX_` removal with fail-fast validation: future explicit-index protection, separate proposal; no current missing index was established. Preserve the physical index set.
- Navigation role renaming beyond the nine required singular inverses, callback retirement and further UoW file extraction: separate maintenance work when a consumer needs it.
- DbContext pooling/shared DataSource registration require a measured workload and a proven context-state reset/lifetime contract; not an automatic DI improvement. Read-only queries already support AsNoTracking; no duplicate GetReadOnlyTable API or tracking-default change is planned.
- No new repository layer, generic query wrapper, authentication or production API scaffolding follows from this audit.

## Plan self-review and resume point

- [x] Each verified finding has an owner, exact current paths, test behavior and affected-area gate; optional findings are explicitly deferred.
- [x] Existing public signatures, deadlines, unknown-commit policy, query-loading rules and physical-schema exceptions are preserved.
- [x] Query observation and cleanup ownership have bounded evidence checkpoints before choosing new internal interfaces; the runtime cleanup task cannot be handed off with an unproven stop/join strategy.
- [x] Antigravity additions are separated into one conditional DI configuration task and one pre-Application architecture checkpoint; disputed recommendations do not silently change accepted semantics.
- [x] Review Focus cases map to named regression tests; static reasoning is distinguished from pending real PostgreSQL proof.
- [x] User authorized plan execution through Antigravity/file and requested small independently reviewable steps.
- [ ] First assignment: only INF-01 real reproduction from the small-step execution plan; no production correction or other tasks until Codex acceptance and the next READY.

Прежняя граница «только план» снята явным поручением пользователя выполнить его через файловый обмен. При подготовке handoff ни одна implementation checkbox не выполнена; новые build/test/DB gates не заявляются.
