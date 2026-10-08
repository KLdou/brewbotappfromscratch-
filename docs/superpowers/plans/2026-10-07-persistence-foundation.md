# Persistence Foundation Implementation Plan

> **Superseded scope:** пользователь расширил этап до всех 74 таблиц и persistence-only
> проверки без registration/API. Этот узкий план больше не исполняется; см.
> [новый дизайн](../specs/2026-10-07-full-persistence-design.md). Его технические решения
> runner/UoW и reviews остаются reference, а не приёмкой нового объёма.
> Исполнителя теперь определяет [дневной выбор Antigravity/Luna](../../agent-collaboration.md),
> а не прежние Luna-only формулировки ниже. Это не разрешает выполнение superseded-плана.

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Один сервер с разделёнными слоями, DTO/POCO EF-моделями, Unit of Work и проверенной первой миграцией пользователей/Telegram-привязок.

**Architecture:** API, тулы и фоновые адаптеры вызывают Application. Application использует Domain и порты хранения/Unit of Work; Infrastructure содержит EF-модели, отображение и PostgreSQL. Первый этап не публикует регистрацию и не реализует Telegram/LLM.

**Tech Stack:** .NET SDK 10.0.401 / net10.0, EF Core 10.0.12, Npgsql provider/driver 10.0.3, PostgreSQL 18, VSTest/xUnit v2.

**Spec:** [monolith-persistence-design](../specs/2026-10-07-monolith-persistence-design.md), [AGENTS.md](../../../AGENTS.md), [точные таблицы](../../architecture/schema/modules/01-identity.md).

Статус: план проверен двумя независимыми gpt-6.1-sol; замечания исправлены, повторный
обзор обоих рецензентов — ready. [Сводка проверки](../reviews/2026-10-07-persistence-foundation.md).
Это приёмка плана рецензентами, не разрешение на реализацию. Код и миграции ещё не создавались.

## Global Constraints

- Один deployable host: BrewBotApp.Api; Domain и Application не ссылаются на EF, ASP.NET или Telegram SDK.
- Доверенные UserId, Telegram ID, chat ID, email и другие идентификаторы пользователя не берутся из аргументов агента; бизнес-ID не доказывают права.
- EF-модели — простые DTO/POCO с FK и навигациями. Логика — в Domain/Application; сериализация EF-графов наружу запрещена.
- Один Unit of Work = один scoped DbContext + одна явная транзакция. Репозитории только читают/ставят изменения в tracking, не SaveChanges/Commit.
- Нет lazy-loading proxies, DbContext pooling, универсальных CRUD-тулов и автоматического retry предметной записи в этом этапе.
- Развёрнутый domain subset: только brew.app_user и brew.user_identity. EF history — техническая таблица public.__EFMigrationsHistory, отдельно от domain subset.
- Четыре пробела C#, file-scoped namespaces, nullable enable, deterministic build. UUID генерирует сервер, timestamptz получает UTC.
- Только отдельные owned test databases; никакого доступа к старой application DB, переноса данных, ClearAllPools, push или публикации.
- Luna реализует по одной задаче и не коммитит. Codex проверяет после остановки всех её записей/команд и делает focused Conventional Commit.
- Все task reports и transient evidence — ignored .artifacts/persistence-foundation/, без секретов.

## Review Focus

1. Подмена actor identity: запрос/тул не задаёт UserId, Telegram ID, chat ID или email; команда берёт verified context (Task 2, ForgedIdentityArgumentsAreNotAccepted / MissingVerifiedIdentityIsRejected).
2. FK без загруженной навигации: parent/child доступны через Include, отсутствие загрузки не трактуется как отсутствие связи (Task 2, NavigationRoundTrip).
3. Ошибка/отмена между связанными записями: Unit of Work откатывает всё, не оставляет сироту, старый scope не используется повторно (Task 2, RollbackAndCancellation).
4. Процесс runner убит: повторный запуск убирает только точно доказанные remnants и пытается очистить остальные ресурсы при одной ошибке (Task 1, InterruptedRunRecovery / CleanupAttemptsEveryResource).
5. EF conventions создают лишнюю колонку, index или cascade: точная трёхсторонняя сверка обнаруживает расхождение (Task 2, CatalogDriftIsDetected).

## Зафиксированные версии и проверка среды

Проверено read-only 2026-10-07: установлен SDK 10.0.401, runtime 10.0.12, global.json отсутствует.
NuGet flat-container подтвердил стабильные пакеты и nuspec Npgsql provider: EF/Relational [10.0.4,11.0.0), Npgsql 10.0.3.

| Dependency/tool | Version | Где применяется |
| --- | --- | --- |
| SDK | 10.0.401; global.json rollForward=disable, allowPrerelease=false | solution |
| Microsoft.EntityFrameworkCore / Relational / Design | 10.0.12 | Infrastructure; Design private assets |
| Npgsql.EntityFrameworkCore.PostgreSQL / Npgsql | 10.0.3 | Infrastructure / test support |
| dotnet-ef | 10.0.12 | local tool manifest |
| Microsoft.NET.Test.Sdk | 18.10.1 | tests |
| xunit | 2.9.3 | tests |
| xunit.runner.visualstudio | 4.0.0 | tests; private assets |

Directory.Packages.props задаёт точные версии; lock files коммитятся и CI restore --locked-mode.
Не добавлять MediatR, AutoMapper, FluentValidation или второй UoW-framework для этого этапа.
PostgreSQL не запущен/не проверен в ходе планирования. Runner требует внешний PostgreSQL 18
и проверяет server_version_num >=180000 AND <190000; точную minor/version записывает в evidence.
Секрет подключения получает из BREWBOT_TEST_ADMIN_CONNECTION; права CREATEDB и CREATEROLE
нужны только test runner. Если конфигурация отсутствует/невалидна или сервер недоступен, gate FAIL.
Основное приложение использует ConnectionStrings:BrewBot через env/user-secrets, не test admin.

## Task 1: Каркас сервера и безопасный PostgreSQL test runner

**Files — create:**

- `global.json`, `Directory.Build.props`, `Directory.Packages.props`, `.config/dotnet-tools.json`.
- `server/BrewBotApp.slnx`.
- `server/src/BrewBotApp.Domain/BrewBotApp.Domain.csproj`.
- `server/src/BrewBotApp.Application/BrewBotApp.Application.csproj`.
- `server/src/BrewBotApp.Infrastructure/BrewBotApp.Infrastructure.csproj`.
- `server/src/BrewBotApp.Api/BrewBotApp.Api.csproj`, `server/src/BrewBotApp.Api/Program.cs`.
- `server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj`.
- `server/tests/BrewBotApp.IntegrationTests/BrewBotApp.IntegrationTests.csproj`.
- `server/tests/BrewBotApp.TestSupport/BrewBotApp.TestSupport.csproj`.
- `server/tests/BrewBotApp.TestSupport/Postgres/TestDatabaseSettings.cs`.
- `server/tests/BrewBotApp.TestSupport/Postgres/OwnedDatabaseLease.cs`.
- `server/tests/BrewBotApp.TestSupport/Postgres/OwnedDatabaseRegistry.cs`.
- `server/tests/BrewBotApp.TestSupport/Postgres/OwnedDatabaseCleanup.cs`.
- `server/tests/BrewBotApp.IntegrationTests/Postgres/OwnedDatabaseTests.cs`.
- `server/tests/BrewBotApp.Application.Tests/Architecture/DependencyBoundaryTests.cs`.
- `scripts/verify-persistence.ps1`, `scripts/cleanup-owned-test-databases.ps1`.
- lock files for the seven projects after successful restore.

**Modify:** `README.md` (точные команды запуска/проверки, конфигурация без секретов).

**Interfaces:**

- Projects: Application -> Domain; Infrastructure -> Application/Domain; Api -> Application/Infrastructure.
  TestSupport не является production dependency. Api получает ASP.NET через SDK, остальные — Microsoft.NET.Sdk.
- `TestDatabaseSettings.LoadRequired(): TestDatabaseSettings` — валидирует NpgsqlConnectionStringBuilder,
  требует явное Database для admin connection, не выводит исходную строку даже при ошибке.
- `OwnedDatabaseLease.CreateAsync(TestDatabaseSettings settings, string runnerRunId, CancellationToken ct): Task<OwnedDatabaseLease>`;
  lease implements IAsyncDisposable; exposes `CreateRuntimeDataSource(): NpgsqlDataSource` и
  `CreateMigrationDataSource(): NpgsqlDataSource`, `string LeaseId`; строки/пароли не выводит.
- `OwnedDatabaseCleanup.CleanupAsync(string runnerRunId, CancellationToken ct): Task<CleanupReport>`;
  report содержит безопасные resource identities, success/fail, не credentials.
- Runner: `./scripts/verify-persistence.ps1 -Configuration Release`; optional `-CleanupOnly`.

- [ ] **1. Определить runner ownership protocol.** runnerRunId — server-generated UUID N format;
  каждый CreateAsync создаёт новый независимый leaseId UUID N, даже внутри одного runner.
  DB `bbtest_<leaseId>` (39 ASCII bytes), runtime login role `bbrun_<leaseId>` (38 bytes).
  Registry создаётся до CREATE с resource intent и после каждого шага дополняется OID/server
  identity/marker. Каталог `.artifacts/persistence-foundation/<runnerRunId>/<leaseId>/` наследует local ACL;
  пароль runtime-role живёт только в памяти. Marker — random nonce в DB/role COMMENT,
  связанный с runnerRunId/leaseId; DB owner — migration admin, runtime role получает только CONNECT,
  schema USAGE и необходимые DML на тестовые domain tables после миграции. Нет DDL прав.
  Registry не содержит passwords/connection strings. Сбой между CREATE и marker отмечается
  как unverified remnant и требует отдельного безопасного разбора, не удаления по prefix.
- [ ] **2. Написать failing tests.** `MissingOrMalformedConfigurationFailsWithoutSecrets`
  проверяет exit nonzero и отсутствие password/строки; `OwnerMismatchIsNeverDropped`
  подсовывает неверный marker/OID и ожидает отказ; `CleanupAttemptsEveryResource`
  моделирует сбой DB cleanup и подтверждает попытку role cleanup + итоговый nonzero.
  `InterruptedRunRecovery` запускает child process, дожидается подтверждённого allocation,
  завершает процесс, запускает cleanup по его registry и проверяет исчезновение только
  owned DB/role. `ParallelLeasesAreIndependent` создаёт два одновременных lease одного runner,
  проверяет разные DB/roles и действующее соединение второго после dispose первого.
  Не создавать чужую application DB для negative test.
- [ ] **3. Запустить выбранные tests и увидеть RED.**
  `dotnet test server/tests/BrewBotApp.IntegrationTests -c Release --filter FullyQualifiedName~OwnedDatabaseTests`
  с действительной внешней test-конфигурацией. Отсутствие сервера — blocked gate, не доказательство RED поведения.
- [ ] **4. Реализовать каркас и runner.** Api содержит только GET /health/live без БД/identity
  операций. Domain пока пустой assembly. Никаких внутренних registration endpoints.
  Runner использует отдельные DataSource для каждой owned DB; Dispose/clear только owned
  pools, никогда global clearing. При cleanup сверяет server identity, exact name, OID,
  runnerRunId/leaseId/marker и registry; active sessions завершает только внутри этой owned DB.
  Обе cleanup-попытки выполняются независимо; ошибки агрегируются и сохраняются.
  Для kill recovery registry каждого lease хранит owner PID + process start time процесса,
  который реально использует lease (child worker), отдельно от runner PID/start time.
  Живой worker запрещает recovery своего lease даже после падения runner; живой parent
  не мешает recovery убитого child. Cleanup проверяет каждый lease отдельно под exclusive
  per-lease lock; обычный dispose владельцем разрешён после остановки его операций.
  Group cleanup пытается убрать все inactive leases runner, не трогая active siblings.
  Он не удаляет по prefix.
  CREATE/COMMENT и password SQL строятся из validated identifiers и корректно quoted literals;
  команды с секретами не логируются. Отменённый основной token не блокирует отдельный bounded cleanup token.
- [ ] **5. Проверить архитектуру и инфраструктуру.** `DependencyBoundaryTests` читает references
  сборок: Domain/Application не содержат EF/Infrastructure/ASP.NET references. Реальный
  integration test открывает owned DB под runtime role и проверяет current_database/current_user,
  server major, rolcreatedb/rolcreaterole/rolsuper=false и отсутствие privileged memberships.
  Runner явно REVOKE CREATE ON SCHEMA public FROM PUBLIC/runtime role внутри owned DB;
  отрицательные CREATE SCHEMA и CREATE TABLE public.probe должны отклоняться независимо
  от template1 grants. Отсутствие domain tables здесь ожидаемо.
- [ ] **6. Проверка после final edit.** Runner делает ровно один `dotnet build server/BrewBotApp.slnx -c Release -m`,
  затем независимые Application.Tests и IntegrationTests одновременно с `--no-build -c Release --framework net10.0`
  и `-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`. Сохраняет collection locks,
  logical CPU (Environment.ProcessorCount), concurrency и elapsed. Проверка обоих exit codes обязательна.
  Cleanup выполняется также при build/test failure. Дополнительный probe без нужной конфигурации
  обязан дать nonzero, не skipped/pass. Evidence/report: `.artifacts/persistence-foundation/task-1-report.md`.
- [ ] **7. Codex acceptance/commit.** Luna прекращает записи/команды, отдаёт report;
  Codex читает полный diff, результаты и cleanup, затем делает `build: add monolith and owned PostgreSQL test harness`.

## Task 2: DTO-модели, навигации, Unit of Work и первая проверенная миграция

**Files — create:**

- `server/src/BrewBotApp.Domain/Identity/TelegramIdentity.cs`.
- `server/src/BrewBotApp.Application/Identity/IVerifiedTelegramIdentityContext.cs`.
- `server/src/BrewBotApp.Application/Identity/IUserIdentityStore.cs`.
- `server/src/BrewBotApp.Application/Identity/RegisterVerifiedTelegramUser.cs`.
- `server/src/BrewBotApp.Application/Identity/RegisteredUser.cs`.
- `server/src/BrewBotApp.Application/Identity/MissingVerifiedIdentityException.cs`.
- `server/src/BrewBotApp.Application/Identity/IdentityConflictException.cs`.
- `server/src/BrewBotApp.Application/Identity/IdentityUnavailableException.cs`.
- `server/src/BrewBotApp.Application/Persistence/IUnitOfWork.cs`.
- `server/src/BrewBotApp.Application/Persistence/CommitOutcomeUnknownException.cs`.
- `server/src/BrewBotApp.Infrastructure/Persistence/Models/AppUserRow.cs`.
- `server/src/BrewBotApp.Infrastructure/Persistence/Models/UserIdentityRow.cs`.
- `server/src/BrewBotApp.Infrastructure/Persistence/Configurations/AppUserConfiguration.cs`.
- `server/src/BrewBotApp.Infrastructure/Persistence/Configurations/UserIdentityConfiguration.cs`.
- `server/src/BrewBotApp.Infrastructure/Persistence/BrewBotDbContext.cs`.
- `server/src/BrewBotApp.Infrastructure/Persistence/BrewBotDbContextFactory.cs`.
- `server/src/BrewBotApp.Infrastructure/Persistence/EfUnitOfWork.cs`.
- `server/src/BrewBotApp.Infrastructure/Persistence/IUnitOfWorkSession.cs`.
- `server/src/BrewBotApp.Infrastructure/Persistence/EfUnitOfWorkSession.cs`.
- `server/src/BrewBotApp.Api/Identity/UnavailableVerifiedTelegramIdentityContext.cs`.
- `server/src/BrewBotApp.Api/ApplicationHost.cs`.
- `server/src/BrewBotApp.Infrastructure/Identity/EfUserIdentityStore.cs`.
- `server/src/BrewBotApp.Infrastructure/DependencyInjection.cs`.
- `server/src/BrewBotApp.Infrastructure/Persistence/Migrations/<generated-id>_InitialIdentity.cs`, its Designer and `BrewBotDbContextModelSnapshot.cs`.
- `server/tests/BrewBotApp.Application.Tests/Identity/RegistrationTests.cs`.
- `server/tests/BrewBotApp.IntegrationTests/Composition/HostCompositionTests.cs`.
- `server/tests/BrewBotApp.IntegrationTests/Identity/IdentityPersistenceTests.cs`.
- `server/tests/BrewBotApp.IntegrationTests/Identity/UnitOfWorkTests.cs`.
- `server/tests/BrewBotApp.IntegrationTests/Identity/UnitOfWorkPhaseTests.cs`.
- `server/tests/BrewBotApp.TestSupport/Schema/SchemaCatalogVerifier.cs`.
- `server/tests/BrewBotApp.TestSupport/Schema/EfSchemaExporter.cs`.
- `server/tests/BrewBotApp.TestSupport/Schema/PostgresCatalogExporter.cs`.
- `server/tests/BrewBotApp.IntegrationTests/Schema/IdentitySchemaTests.cs`.

**Modify:** Api `Program.cs` (DI only), runner, IntegrationTests project references,
`docs/architecture/schema/README.md`, `docs/architecture/schema/catalog.py`, `docs/architecture/database-map.md`,
`docs/architecture/schema/verification-2026-10-07.md`, `docs/architecture/schema/export-catalog.sql`,
`docs/architecture/schema/render.py`; regenerate documentation exports.

**Interfaces:**

- `TelegramIdentity(long TelegramUserId, long? TelegramChatId)` — Domain value type;
  validates TelegramUserId > 0; TelegramChatId may be negative (Telegram group IDs).
  No external input supplies an internal UUID. Store encodes TelegramUserId as invariant decimal
  digits without sign/leading zeroes in external_user_id. Archived user or identity yields
  IdentityUnavailableException, never an active result or a new pair; restoration is deferred.
- `IVerifiedTelegramIdentityContext.GetRequired(): TelegramIdentity`; Telegram-verifying
  implementation is absent in this slice. Api registers scoped UnavailableVerifiedTelegramIdentityContext
  whose GetRequired always throws MissingVerifiedIdentityException. Tests override this registration
  with an explicit trusted fake; missing context fails before UoW/any write.
  No agent-tool/request DTO has fields for identity, email or permissions. Api registers scoped
  handler/store/UoW/session/context; unavailable context permits ValidateOnBuild/ValidateScopes
  without granting any identity. There is no public registration endpoint.
- `RegisterVerifiedTelegramUser.ExecuteAsync(CancellationToken ct): Task<RegisteredUser>` —
  no identity arguments. Handler obtains verified context, looks up identity, returns existing
  account if found, otherwise generates user/identity Guid on server and stages both in UoW.
- `RegisteredUser(Guid UserId, Guid IdentityId)` — Application result, never EF model.
- `ApplicationHost.Build(string[] args, Action<WebApplicationBuilder>? configure = null): WebApplication`
  extracts existing Program composition. Tests supply in-memory configuration/replace scoped verified
  context through callback, without shared env changes or secrets in process command lines.
  IntegrationTests references Api and FrameworkReference Microsoft.AspNetCore.App for composition
  tests; production project dependency direction is unchanged.
- `IUserIdentityStore.FindByTelegramIdAsync(long verifiedTelegramUserId, CancellationToken ct): Task<RegisteredUser?>`;
  `StageNew(Guid userId, Guid identityId, TelegramIdentity verifiedIdentity): void`.
  Store arguments come from handler, not an agent-callable interface.
- `IUnitOfWork.ExecuteAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken ct): Task<T>`.
  Scoped EfUnitOfWork + store share the same DbContext. It BeginTransaction -> action ->
  SaveChangesAsync -> Commit. Before commit, exception/cancellation causes bounded best-effort
  rollback; primary exception preserved, cleanup errors logged safely as secondary diagnostics.
  Check caller token immediately before entering commit; CommitAsync uses independent 20-second
  bounded token. Any failure after commit begins yields CommitOutcomeUnknownException, even if
  rollback later succeeds. No automatic retry or compensating delete. Confirmed commit returns
  result despite later caller cancellation; post-commit disposal failure is secondary diagnostics.
  Nested call throws before inner callback; completed or failed UoW cannot be reused.
- Internal `IUnitOfWorkSession` exposes `BeginAsync`, `SaveChangesAsync`, `CommitAsync`,
  `RollbackAsync` (all Task with CancellationToken), `Invalidate(): void`, and IAsyncDisposable.
  EfUnitOfWorkSession wraps the exact shared BrewBotDbContext and transaction; no second context.
  Unit tests use a fake session for phase/cleanup faults; PostgreSQL tests use real adapter.
  Expose internals only to IntegrationTests via InternalsVisibleTo in Infrastructure project.
  No calls to SaveChanges in store, no compensating delete after commit.
- `SchemaCatalogVerifier.VerifyAsync(BrewBotDbContext context, NpgsqlConnection migrationConnection,
  string catalogPath, IReadOnlySet<string> deployedTables, string evidenceDirectory, CancellationToken ct): Task<SchemaVerificationReport>`.
  Supported subset is exactly app_user/user_identity; unsupported catalog construct fails explicitly.

- [ ] **1. Write RED Application tests.** `RegistrationUsesVerifiedIdentityOnly`: context ID 123,
  TelegramChatId -100123, assert staged identity uses exactly them, generated UUIDs nonempty and IsAdmin
  remains false. `MissingVerifiedIdentityIsRejected`: no staged writes/UoW commit. Existing identity
  returns same UUIDs with no insert. `ForgedIdentityArgumentsAreNotAccepted`: public command
  has only CancellationToken, no request dictionary/body fields to override identity.
  Domain tests in same project pin rejection TelegramUserId <=0 and acceptance negative TelegramChatId.
- [ ] **2. Implement Domain type, ports and handler.** Unique-violation race is not swallowed:
  UoW rolls back, conflict propagates as typed Application IdentityConflictException;
  retry with a new scope resolves the existing identity. Before-commit cancellation propagates.
  EfUnitOfWork maps only SaveChanges SQLSTATE 23505 for uq_user_identity_provider_external or
  uq_user_identity_one_per_user to this conflict; other constraint/database errors remain failures.
  Handler stays independent of EF/transport. Store lookup includes archived rows and rejects
  archived user/identity with IdentityUnavailableException, without creating a replacement pair.
- [ ] **3. Implement POCO rows and explicit mappings.** Copy exact columns/types/defaults,
  PK/UQ/CHECK/FK/index names from catalog.json for two tables. AppUserRow.TelegramIdentity
  is nullable one-to-one, UserIdentityRow.UserId and required User navigation target AppUserRow.
  Use all FK navigation pairs, no shadow FK. Both rows expose scalar getters/setters, no methods
  for domain operations. User navigation uses null! until loaded; query loading state is separate
  from DB nullability. Do not add EF annotations to Domain types.
  Match composite UNIQUE(user_id,id) and UNIQUE(user_id); configure ON DELETE RESTRICT explicitly.
  concurrency_version maps to IsConcurrencyToken, initialized 1; Infrastructure SaveChanges prepares
  modified entries by incrementing original version once and setting updated_at UTC. It does not
  change created_at; generated default timestamps are read back from PostgreSQL on insert.
- [ ] **4. Implement UoW and store.** Postgres command errors and cancellation rollback using
  independent 20-second cleanup token. Failed UoW marks itself unusable, clears tracking and requires new
  DI scope; nested/reused-failed UoW tests assert rejection. Separate operations have separate scopes.
  Do not register context singleton or share it across parallel tests/workers.
  `UnitOfWorkPhaseTests` uses fake IUnitOfWorkSession to fail action/save/commit/rollback/dispose;
  assert original pre-commit exception/type survives cleanup failures, commit failure becomes
  CommitOutcomeUnknownException with original cause, no automatic second commit/action runs,
  success is returned only after CommitAsync finishes, late cancellation does not replace success.
  Composition test builds ApplicationHost with ValidateOnBuild/ValidateScopes enabled, resolves
  handler in scope, calls without verified context, expects MissingVerifiedIdentityException and
  no transaction/write. Starts Kestrel on loopback ephemeral port, GET /health/live returns 200;
  no Telegram identity is needed for liveness. Credentials are passed in-memory only.
- [ ] **5. Generate/review migration.**
  `dotnet tool restore`; `dotnet ef migrations add InitialIdentity --project server/src/BrewBotApp.Infrastructure --startup-project server/src/BrewBotApp.Api --output-dir Persistence/Migrations`.
  Design-time factory requires configuration without connecting to any DB; valid modelling-only
  connection may be supplied without credentials, but application/integration configuration never
  falls back to it. Review SQL: exactly two domain tables + history, no Cascade, unexpected schemas
  or defaults. Runtime role cannot migrate. Runner applies migration through migration data source,
  grants runtime-role USAGE/DML, then opens separate runtime connections for behavior tests.
- [ ] **6. RED/GREEN PostgreSQL behavior.** `NavigationRoundTrip` inserts a pair, clears context,
  loads identity.Include(User) and user.Include(TelegramIdentity), asserts IDs match and no query
  occurs merely by accessing a navigation. `RollbackAndCancellation` runs an action which stages
  both rows then throws/cancels, asserting neither persisted; separate test causes unique violation
  during SaveChanges and verifies absence of new user. Additionally, inside action execute immediate
  parameterized INSERT app_user through the same DbContext/connection, then fail/cancel before
  commit; a fresh connection must see no row. This proves explicit BEGIN/ROLLBACK beyond EF staging
  and EF's single-SaveChanges transaction. Test cancellation both before action and after this SQL.
  Infrastructure test seam also wraps a real session: CommitAsync delegates to real commit, then
  throws a simulated lost-response error; assert row exists, caller receives unknown-outcome error,
  no retry/delete occurs and failed scope cannot be reused. No production SQL port is added.
  `NestedUnitOfWorkIsRejected` (inner callback never executed) and
  `FailedScopeCannotBeReused` assert policy. `ConcurrentRegistration` uses two scopes for same
  trusted Telegram ID: test-only store decorator uses asynchronous barrier after both lookup misses,
  before either StageNew/save. Release both; assert one pair, one typed conflict and new-scope retry
  returns winner. Ordinary existing-identity test remains separate. Production handler has no barrier.
  DB negative tests reject second identity for a user, shared Telegram ID, orphan user_id, invalid
  provider, blank external ID/name, concurrency_version 0 and referenced-parent deletion.
  `OptimisticConcurrency` updates same user in two contexts; second stale save throws concurrency
  error, does not overwrite. Fresh read observes incremented version and unchanged created_at.
  Direct negative DB tests use runtime role; current_user is checked on actual connection.
  Explicit attempts CREATE TABLE brew.probe, ALTER TABLE brew.app_user and INSERT/UPDATE history
  must fail under runtime role. migration/admin bypass is not counted as role proof.
  `ArchivedUserOrIdentityIsRejected` проверяет обе архивные ситуации на реальных строках без
  новой пары; `TelegramIdEncodingIsCultureInvariant` меняет только CurrentCulture текущего
  async test context, ожидает сохранённый external_user_id="123" без локализованных цифр/
  разделителей и восстанавливает culture в finally (DefaultThreadCurrentCulture не меняется).
- [ ] **7. Implement three-way schema verifier.** Read exact subset from catalog.json; export EF
  relational model via IRelationalModel including provider type/defaults/checks/keys/FKs/indexes.
  Export actual PostgreSQL metadata using existing export-catalog.sql adapted to parameterized
  Npgsql execution (schema fixed brew; no arbitrary SQL from external input). Verify exact table
  and column sets; history excluded by schema, not by swallowing unknown domain tables.
  Canonicalize expected CHECK/default/index expressions by generating reference DDL solely from
  selected catalog into a scratch schema inside the same verified owned DB, then ask PostgreSQL
  for canonical definitions. Use a controlled search_path per export so reference and deployed FK
  definitions resolve consistently; compare structured FK columns/target/actions/deferral, not
  arbitrary regex SQL removal. Schema-qualified identifiers normalize only the two known schemas.
  If export needs structured fields absent from existing SQL, extend export-catalog.sql explicitly
  in this task and keep it read-only. Reference schema is admin-only and removed before final
  actual metadata export. Compare type precision/scale, NULL/default, generated/identity flags,
  PK/UQ/CHECK (validated), FK ordering/actions/match/deferral and index method/order/unique/predicate.
  Treat implicit PK/UQ backing indexes separately. EF constraints absent from metadata are verified
  against migration SQL plus real DB, never silently ignored. Unsupported normalization fails.
  Persist schema-contract hash from deterministic structural subset only (schema/table names,
  columns/keys/checks/FKs/indexes; exclude status/migration/evidence metadata). Also record hash
  of final full catalog after documentation regeneration. Persist subset, EF JSON, PG JSON,
  canonical expected JSON, diff, migration ID,
  actual server/SDK/package versions and commit. No domain rows or credentials in evidence.
- [ ] **8. Prove comparator sensitivity.** `CatalogDriftIsDetected` starts from matching schema,
  in separate owned fixtures changes nullable/default, FK delete action, CHECK and adds an unexpected
  index/column; each case gives specific nonempty diff and gate failure. Reference cleanup failures
  also fail gate. Verify an EF mapping mismatch is detected separately from a DB mismatch.
- [ ] **9. Final verification and docs.** After final source edit runner builds once with bare -m,
  runs independent projects concurrently --no-build with exact Task 1 settings, performs catalog
  gate and cleanup. Update only app_user/user_identity catalog rows to implemented with migration
  ID/catalog_verified=true and evidence reference; module-wide status remains proposed for remaining
  Identity tables. Generator must represent mixed table statuses without marking all module tables
  implemented; update render.py if necessary and cover via generated --check, not hand-edited outputs.
  Export SVG and update dictionary/register in same change. Record logical CPU/concurrency/time,
  rerun render.py --check against final metadata and record final catalog hash as in Step 7,
  owned resource cleanup, real PG evidence and limitations. Report: `.artifacts/persistence-foundation/task-2-report.md`.
- [ ] **10. Codex acceptance/commit.** Wait until Luna stopped all writes/commands, review exact diff
  and artifacts, verify no old data accessed and no public registration endpoint. Commit
  `feat: add identity persistence through unit of work` only after real gates pass.

## Проверка этого плана

Два независимых reviewers gpt-6.1-sol работают read-only над одним завершённым draft:
первый проверяет слои, доверенную идентификацию, EF DTO/навигации и UoW;
второй — PostgreSQL/schema comparison, cleanup, версии/команды и исполнимость задач.
Отчёты и замечания возвращают Codex; рецензенты не реализуют код и не коммитят.
Codex проверяет замечания, правит план и сохраняет итог reviews в docs.

Реализация не начинается в рамках этой проверки. После обзора плана пользователь получает
письменный результат; выбранная ранее роль Luna для реализации сохраняется.
