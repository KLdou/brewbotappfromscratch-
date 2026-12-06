# Отчёт реализации: `ACC-02`–`ACC-08` (Account Profile & User Settings)

- **Дата:** 2026-12-06
- **Ветка:** `feat/application` (основной checkout `D:\Projects\brewbotappfromscratch`)
- **Исполнитель:** Hydrogen (`execution` mode под планированием и приёмкой Neon)
- **Спецификация и план:**
  - `docs/superpowers/specs/2026-12-06-account-profile-settings-design.md`
  - `docs/superpowers/plans/2026-12-06-account-profile-settings.md`

## 1. Реализованный объём

1. **Application (`ACC-02`–`ACC-08`):**
   - Контракты и модели: `IAccountReadRepository`, `IAccountWriteRepository`, `AccountFieldPatch<T>`, `UpdateAccountProfileCommand`, `PreparedAccountProfileUpdate`, `UpdateAccountSettingsCommand`, `PreparedAccountSettingsUpdate`, `AccountProfileDetails`, `AccountSettingsDetails`, `AccountDensityDeviceSummary`, `UpdateAccountProfileResult`, `UpdateAccountSettingsResult`.
   - Запрос (`IAccountQueries` / `AccountQueries`): `GetProfileAsync` с `IQueryAccessService.CheckAccess`, строгим `ownerId` из доверенного контекста и возвратом `NotFound` для отсутствующего/архивированного пользователя.
   - Команды (`IAccountCommands` / `AccountCommands`): `UpdateProfileAsync` и `UpdateSettingsAsync` с детерминированным порядком валидации, `AccountCommandValidation` (ключ идемпотентности `<= 256` байт UTF-8, `DisplayName`, IANA `TimeZone` с отклонением Windows-only ID, BCP-47 `Language` `<= 16` с нормализацией регистра, `UnitSystem`, `DensityUnit`, `DensityMethod`, `DefaultDensityDeviceId`, `RemindersEnabled`, `RepeatSeconds` `1..86400`), и SHA-256 хэшированием нормализованных параметров (`AccountRequestHashWriter`, `AccountProfileUpdateRequestHash`, `AccountSettingsUpdateRequestHash`).
2. **Infrastructure & DI:**
   - `AccountReadRepository`: единый `AsNoTracking()` запрос с left join к `UserSettingsRow`, `MeasurementDeviceRow` и `EquipmentRow` (без ленивой загрузки навигаций и с учётом архивации прибора или оборудования).
   - `AccountWriteRepository`: транзакционные записи через `IUnitOfWork` с последовательными advisory-блокировками (`InventoryWriteLocks.AcquireIdempotencyLockAsync` -> `AccountWriteLocks.AcquireOwnerAccountLockAsync`), журналом `DomainOperationRow` / `DomainAuditRow` (`AccountProfileAuditSnapshot` и `AccountSettingsAuditSnapshot`, `schemaVersion: 1`) для неизменяемого повтора, авто-выравниванием `DensityMethod` при выборе `DefaultDensityDeviceId`, авто-очисткой несовместимого прибора при смене/очистке `DensityMethod`, продвижением `UpdatedAt` + `ConcurrencyVersion` и обработкой конфликтов (`DbUpdateConcurrencyException`, `uq_domain_operation_idempotency`, `uq_user_settings_one_per_user`).
   - Регистрация сервисов и репозиториев в `server/src/BrewBotApp.Infrastructure/DependencyInjection.cs`, `PersistentGetFixture.cs` и 5 ручных `ServiceCollection` в `BrewBotApp.Postgres.IntegrationTests`.
3. **Документация Agent Tools:**
   - Добавлен файл `docs/agent-tools/account/profile-settings.md` (`account_get_profile`, `account_update_profile`, `account_update_settings`).
   - Обновлён каталог `docs/agent-tools/README.md`.
4. **Тесты:**
   - Модульные тесты Application: `server/tests/BrewBotApp.Application.Tests/Account/AccountQueriesTests.cs`, `AccountCommandsTests.cs`.
   - Тесты DI/репозиториев/replay Infrastructure: `server/tests/BrewBotApp.Infrastructure.Tests/AccountRegistrationTests.cs`, `Repositories/AccountReadRepositoryTests.cs`, `Repositories/AccountWriteReplayTests.cs`.
   - Скомпилированный интеграционный тест PostgreSQL (не запускался): `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/AccountDatabaseTests.cs`.

## 2. Доказательства проверок (TDD RED -> GREEN)

### 2.1. Зафиксированное состояние RED (до реализации)

- Сборка: `dotnet build server/BrewBotApp.slnx -c Release -m` — `Build succeeded. 0 Warning(s), 0 Error(s)` (`00:00:10.65`).
- Параллельный фильтрованный запуск `--no-build --no-restore -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`:
  - `BrewBotApp.Application.Tests` (`FullyQualifiedName~AccountQueriesTests|FullyQualifiedName~AccountCommandsTests`): `Failed: 43, Passed: 2, Skipped: 0, Total: 45` (`131 ms`, ожидаемые `System.NotImplementedException`).
  - `BrewBotApp.Infrastructure.Tests` (`FullyQualifiedName~AccountRegistrationTests|FullyQualifiedName~AccountReadRepositoryTests|FullyQualifiedName~AccountWriteReplayTests`): `Failed: 14, Passed: 1, Skipped: 0, Total: 15` (`6 s`, ожидаемые `System.NotImplementedException`).

### 2.2. Финальные проверки после последней правки (GREEN)

- **Аппаратная среда:** `LogicalProcessors=16`.
- **Форматирование и стиль кода:**
  - `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --verify-no-changes --no-restore` — успешно (код `0`).
  - `dotnet csharpier check server` — `Checked 899 files in 3384ms`, код `0`. (`scripts/check-code-style.ps1` не пройден целиком только из-за несвязанных неотслеживаемых файлов в `Calculators/`, которые запрещено изменять.)
  - `git diff --check` — успешно (код `0`).
- **Сборка:**
  - `dotnet build server/BrewBotApp.slnx -c Release -m` — `Build succeeded. 0 Warning(s), 0 Error(s)`, время `00:00:12.10` (включает `BrewBotApp.Postgres.IntegrationTests` и `BrewBotApp.Get.IntegrationTests`).
- **Параллельный запуск полных наборов тестов (`Start-Job`, `--no-build --no-restore -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`, настенное время `113.96 s`):**
  - `BrewBotApp.Application.Tests`: `Passed! - Failed: 0, Passed: 655, Skipped: 0, Total: 655, Duration: 358 ms` (`APP_ELAPSED_SEC=2.93`).
  - `BrewBotApp.Infrastructure.Tests`: `Passed! - Failed: 0, Passed: 2187, Skipped: 0, Total: 2187, Duration: 1 m 47 s` (`INFRA_ELAPSED_SEC=111.68`).

## 3. Отложенные проверки и ограничения

- По [политике целевых интеграционных проверок](../../decisions/2026-10-11-targeted-integration-tests.md):
  - Мутирующий тест `AccountDatabaseTests` в `BrewBotApp.Postgres.IntegrationTests` только скомпилирован и **не запускался** (отложен до отдельного явного запуска на owned PostgreSQL).
  - Целевая GET-проверка в `BrewBotApp.Get.IntegrationTests` для `ACC-02` **не запускалась / отложена** (на текущем этапе отсутствует GET fixture/сценарий для `Account`).
- В `BrewBotApp.Infrastructure.Tests` проверки `AccountReadRepository` и `AccountWriteReplayTests` опираются на `RepositoryTestUnitOfWork` и заглушку `SuppressOpenDbConnection`/`SuppressDbCommand`; реальные PostgreSQL SQL-запросы, транзакционные advisory locks и уникальные индексы (`uq_user_settings_one_per_user`) проверены только компиляцией `AccountDatabaseTests`.

## 4. Очистка и подтверждение остановки

- Временные файлы и артефакты вне целевых файлов не создавались; все сборки и запуски завершены, фоновые задачи отсутствуют.
- Запись файлов и выполнение команд по задаче полностью остановлены перед передачей на независимую приёмку Neon.
