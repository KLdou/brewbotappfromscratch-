# Отчёт по задаче APP-MES-08C-BOIL (Antigravity)

- **Task ID:** `APP-MES-08C-BOIL`
- **План:** [`docs/superpowers/plans/2026-12-21-brew-actual-results-boil.md`](../plans/2026-12-21-brew-actual-results-boil.md)
- **Рабочая копия:** `D:\Projects\brewbotappfromscratch` (первичная рабочая копия, без linked worktrees)
- **Ветка / базовый HEAD:** `feat/application` / `50fb8b27a199336a05c7f75eb414310687abfa4a` (без `git commit`, `git push` и `git merge`)
- **Исполнитель:** Antigravity (`antigravity`)
- **Статус:** Завершено; все проверки пройдены, все команды и записи остановлены.

---

## 1. Реализованный контракт и архитектура

1. **Application (`BrewBotApp.Application/BrewSessions`):**
   - Контракт команды [`IBrewSessionBoilStepCommands.ChangeBoilStepAsync`](../../../server/src/BrewBotApp.Application/BrewSessions/Commands/IBrewSessionBoilStepCommands.cs) и реализация [`BrewSessionBoilStepCommands`](../../../server/src/BrewBotApp.Application/BrewSessions/Commands/BrewSessionBoilStepCommands.cs): отмена (`CancellationToken`) и проверка прав (`ICommandAccessService.CheckMutationAccess`, включая запрет viewer) выполняются **до** валидации и replay; `UserId` берётся строго из доверенного серверного контекста.
   - Валидация [`BrewSessionBoilStepValidation`](../../../server/src/BrewBotApp.Application/BrewSessions/BrewSessionBoilStepValidation.cs): переиспользует `BrewSessionValidation.TryValidateIdempotencyKey` (trim, `1..256` байт UTF-8, без `\0`), проверяет непустые `BrewSessionId`/`StepId`, положительные `ExpectedSessionConcurrencyVersion`/`ExpectedStepConcurrencyVersion` (`long`), нормализует `Action` (`Set`/`Clear`), проверяет `ConfirmedPreviewHash` (trim, ровно 64 символа `[0-9a-f]`) и формирует стабильные коды и тексты последствий предпросмотра (смена фактического интервала, влияние на порции хмеля и Tinseth IBU, отсутствие IBU при снятии либо без завершённого положительного интервала, очистка `CurrentCalculationId` с сохранением истории, без обещания автопересчёта).
   - Хеширование [`BrewSessionBoilStepHash`](../../../server/src/BrewBotApp.Application/BrewSessions/Commands/BrewSessionBoilStepHash.cs) на базе `BrewSessionRequestHashWriter`:
     - Request hash с префиксом `brew-session-boil-step-change:v1` (без `IdempotencyKey`): независимо подтверждён контрольный вектор `140` байт, SHA-256 `21f93d4b011c29512d940dd9428de4a3b4430285d26a5b17ffc70a1c193e281a`.
     - Preview hash с префиксом `brew-session-boil-step-preview:v1`: однозначно связывает владельца, `IdempotencyKey`, все поля намерения кроме `ConfirmedPreviewHash`, версию сессии, `BrewPlanId`, `PlanRevisionId`, оба полных снимка с явным признаком `null`, `CurrentCalculationId`, коды последствий с количеством и порядком, `IssuedAtUtc` и `ExpiresAtUtc`.
   - Изолированный контекст доверенного подтверждения [`IBrewSessionBoilStepConfirmationContext`](../../../server/src/BrewBotApp.Application/BrewSessions/IBrewSessionBoilStepConfirmationContext.cs), модель [`BrewSessionBoilStepConfirmation`](../../../server/src/BrewBotApp.Application/BrewSessions/BrewSessionBoilStepConfirmation.cs) и fail-closed реализация по умолчанию [`UnavailableBrewSessionBoilStepConfirmationContext`](../../../server/src/BrewBotApp.Application/BrewSessions/UnavailableBrewSessionBoilStepConfirmationContext.cs).
2. **Infrastructure (`BrewBotApp.Infrastructure`):**
   - [`BrewSessionBoilStepWriteRepository`](../../../server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionBoilStepWriteRepository.cs) (с partial-файлами `.Confirmation.cs`, `.Projections.cs`, `.Replay.cs`) и [`BrewSessionBoilStepAuditSnapshots`](../../../server/src/BrewBotApp.Infrastructure/Repositories/BrewSessionBoilStepAuditSnapshots.cs):
     - Проверка dirty `ChangeTracker`, блокировки `InventoryWriteLocks.AcquireIdempotencyLockAsync` → lookup `(ownerId, idempotencyKey)` → только для новой записи/preview `BrewSessionWriteLocks.AcquireOwnerSessionLockAsync`.
     - Отцепление только устаревшего `Unchanged` экземпляра `BrewSessionRow` перед свежей загрузкой (без `ChangeTracker.Clear()`), допуск `Brewing`/`Fermenting`/`Packaging`/`Completed`, запрет `Cancelled`/архива (`Conflict("BrewSessionId")`) и `long.MaxValue` на сессии (`Conflict("ExpectedSessionConcurrencyVersion")`).
     - Пакетная `AsNoTracking` проекция шагов по `(UserId, BrewSessionId, stepIds)` без `Notes`, плана, расписания и дерева. Проверка `UserId`, `BrewSessionId`, `BrewPlanId`, замороженной `PlanRevisionId`, `Kind == "Timed"`, версий `>= 1`, статуса, имени и дат точностью 1 мкс (`ActualEndAt >= ActualStartAt`).
     - Первый `Set` (при `BoilStepId == null`) выполняется сразу (с присланным хешем — `Conflict("ConfirmedPreviewHash")`); замена и `Clear` возвращают preview и требуют 30-минутного доверенного подтверждения (`SourceMessageId` владельца `User` `Text`/`VoiceTranscript` по текущей или пустой сессии либо копия 32-байтового `CallbackDigest`), причём серверное время `TimeProvider` UTC (усечённое до 1 мкс) читается **после** асинхронной проверки фактов и сообщения, а `PreviewHash` пересчитывается по свежим данным.
     - Запись меняет только `BrewSessionRow.BoilStepId`, `CurrentCalculationId = null`, `UpdatedAt = now` и гарантирует ровно одно продвижение `ConcurrencyVersion` даже при `UpdatedAt == now` (не изменяя сам шаг, его версию, статус варки, план, замеры, расходы и склад). Создаёт committed `DomainOperationRow` (`TargetSessionId`, поля подтверждения только при наличии подтверждения), `BrewEventRow` (`BoilStepSelectionChanged`, `StepId` действия, `OccurredAt = CreatedAt = now`) и `DomainAuditRow` (`BrewSession`, ID сессии, `BrewSessionBoilStepChange`, `schemaVersion = 1`).
     - Replay читает исключительно `DomainOperationRow` (без выборки байтов `ConfirmationCallbackDigest`) и `DomainAuditRow` (`schemaVersion = 1`), проверяет неизменность фактов и криптографическую связь `PreviewHash` со снимками и кодами последствий, освобождает все материализованные `JsonDocument` (в том числе на ошибках) и возвращает исходный результат с `WasReplayed = true` через `RollbackCleanAsync`.
   - Регистрация в [`DependencyInjection.cs`](../../../server/src/BrewBotApp.Infrastructure/DependencyInjection.cs): `IBrewSessionBoilStepCommands`, `IBrewSessionBoilStepWriteRepository` и `TryAddScoped<IBrewSessionBoilStepConfirmationContext, UnavailableBrewSessionBoilStepConfirmationContext>`.
3. **Документация tools:**
   - Создана карточка [`docs/agent-tools/sessions/boil-step.md`](../../agent-tools/sessions/boil-step.md) (`brew_session_change_boil_step`) и добавлена строка в [`docs/agent-tools/README.md`](../../agent-tools/README.md).

---

## 2. Изменённые и созданные файлы

**Application (`server/src/BrewBotApp.Application/BrewSessions/`):**
- `Commands/IBrewSessionBoilStepCommands.cs`
- `Commands/BrewSessionBoilStepCommands.cs`
- `Commands/BrewSessionBoilStepHash.cs`
- `BrewSessionBoilStepValidation.cs`
- `IBrewSessionBoilStepWriteRepository.cs`
- `IBrewSessionBoilStepConfirmationContext.cs`
- `UnavailableBrewSessionBoilStepConfirmationContext.cs`
- `BrewSessionBoilStepConfirmation.cs`
- `Models/Commands/ChangeBrewSessionBoilStepCommand.cs`
- `Models/Commands/PreparedChangeBrewSessionBoilStep.cs`
- `Models/Results/BrewSessionBoilStepSnapshot.cs`
- `Models/Results/BrewSessionBoilStepPreview.cs`
- `Models/Results/BrewSessionBoilStepResult.cs`

**Infrastructure (`server/src/BrewBotApp.Infrastructure/`):**
- `DependencyInjection.cs` (изменён)
- `Repositories/BrewSessionBoilStepWriteRepository.cs`
- `Repositories/BrewSessionBoilStepWriteRepository.Confirmation.cs`
- `Repositories/BrewSessionBoilStepWriteRepository.Projections.cs`
- `Repositories/BrewSessionBoilStepWriteRepository.Replay.cs`
- `Repositories/BrewSessionBoilStepAuditSnapshots.cs`

**Тесты (`server/tests/`):**
- `BrewBotApp.Application.Tests/BrewSessions/BrewSessionBoilStepCommandsTests.cs`
- `BrewBotApp.Application.Tests/BrewSessions/BrewSessionBoilStepHashTests.cs`
- `BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionBoilStepWriteTests.cs`
- `BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionBoilStepConfirmationTests.cs`
- `BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionBoilStepReplayTests.cs`
- `BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionBoilStepSqlTests.cs`
- `BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionBoilStepTransactionTests.cs`
- `BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionBoilStepRegistrationTests.cs`
- `BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionBoilStepTestData.cs`
- `BrewBotApp.Infrastructure.Tests/Repositories/BrewSessionBoilStepTestSession.cs`

**Документация и отчёт:**
- `docs/agent-tools/README.md` (изменён)
- `docs/agent-tools/sessions/boil-step.md`
- `docs/superpowers/reports/2026-12-21-brew-actual-results-boil-antigravity.md`

---

## 3. Команды, параметры и результаты проверок

- **Доступные логические CPU (`[Environment]::ProcessorCount`):** `16`
- **Параметры параллелизма:** сборка `-m`; тесты `--no-build -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`, финальные `Infrastructure.Tests` и `Application.Tests` запущены параллельно через `System.Diagnostics.Process` на одной Release-сборке.

| Этап | Точная команда / фильтр | Код | Результат и время | Артефакты |
| --- | --- | --- | --- | --- |
| Restore | `dotnet restore server/BrewBotApp.slnx --locked-mode` | `0` | Успешно | — |
| RED (Infra) | `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~BrewSessionBoilStep" --logger "trx;LogFileName=red.trx" --results-directory .artifacts/APP-MES-08C-BOIL -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | `1` | Поведенческий RED: `2` passed (DI), `20` failed, `0` skipped, `22` total; TRX `7.873 s` | `.artifacts/APP-MES-08C-BOIL/red.trx`, `red-infra.log` |
| RED (App) | `dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~BrewSessionBoilStep" --logger "trx;LogFileName=red-app.trx" --results-directory .artifacts/APP-MES-08C-BOIL -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | `1` | Поведенческий RED (после правки `codes[..2]` в `BrewSessionBoilStepHashTests.cs`): `0` passed, `11` failed, `0` skipped, `11` total; TRX `1.516 s` | `.artifacts/APP-MES-08C-BOIL/red-app.trx`, `red-app.log` |
| GREEN (Infra) | Тот же фильтр, `--logger "trx;LogFileName=green.trx"` | `0` | `22` passed, `0` failed, `0` skipped, `22` total; TRX `7.22 s` | `.artifacts/APP-MES-08C-BOIL/green.trx`, `green-infra.log` |
| GREEN (App) | Тот же фильтр, `--logger "trx;LogFileName=green-app.trx"` | `0` | `11` passed, `0` failed, `0` skipped, `11` total; TRX `1.164 s` | `.artifacts/APP-MES-08C-BOIL/green-app.trx`, `green-app.log` |
| Tools & Style | `dotnet tool restore` -> `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` -> `dotnet csharpier format .` -> `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` -> `git diff --check` | `0` | Все 5 команд завершились с кодом `0` | `.artifacts/APP-MES-08C-BOIL/style-checks.log` |
| Build (Single) | `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` | `0` | Успешно, `27.629 s` | `.artifacts/APP-MES-08C-BOIL/build.log` |
| Full Infra (параллельно) | `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --logger "trx;LogFileName=infra.trx" --results-directory D:\Projects\brewbotappfromscratch\.artifacts\APP-MES-08C-BOIL -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | `0` | `2832` passed, `0` failed, `0` skipped, `2832` total; VSTest `2 m 21 s`, TRX `144.669 s`, wall-clock `146.702 s` | `.artifacts/APP-MES-08C-BOIL/infra.trx`, `infra.stdout.log`, `infra.stderr.log` |
| Full App (параллельно) | `dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release -f net10.0 --no-build --logger "trx;LogFileName=app.trx" --results-directory D:\Projects\brewbotappfromscratch\.artifacts\APP-MES-08C-BOIL -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` | `0` | `1137` passed, `0` failed, `0` skipped, `1137` total; VSTest `589 ms`, TRX `2.031 s` (ожидал завершения в общем параллельном блоке `146.676 s`) | `.artifacts/APP-MES-08C-BOIL/app.trx`, `app.stdout.log`, `app.stderr.log` |

---

## 4. Ограничения, границы совместимости и отложенные проверки

- **Context7 MCP:** недоступен в текущей среде; проверка опиралась на зафиксированные контракты репозитория и существующие реализации Slice 8B.
- **PostgreSQL / целевые интеграционные проверки:** в соответствии с [политикой целевых интеграций](../../decisions/2026-10-11-targeted-integration-tests.md) клиентские GET-пути не затрагиваются и схема БД не изменяется, поэтому интеграционные тесты к живому серверу PostgreSQL не запускались. Проверка SQL ограничивается доказательством Npgsql-трансляции через `.ToQueryString()` (`BrewSessionBoilStepSqlTests`), а проверка записи и replay — модульными и транзакционными тестами поверх `EfUnitOfWork` и `BrewBotDbContext` без сервера БД; реальное мутирующее исполнение в PostgreSQL отложено.
- **Историческая совместимость:** формат аудита для новой операции `BrewSessionBoilStepChange` начинается со `schemaVersion = 1` (включая метаданные `brewPlanId`, `planRevisionId`, `previousCurrentCalculationId`, `consequenceCodes`, `previewIssuedAtUtc`, `previewExpiresAtUtc` для верификации `PreviewHash` без выборки `ConfirmationCallbackDigest`). Существующие сессии с `BoilStepId = null` поддерживаются в режиме пустой ссылки.
- **Нереализованные смежные части:** HTTP API, runtime AI-адаптер `brew_session_change_boil_step`, выдача `BoilStepId` в GET-моделях чтения и автоматический пересчёт `StageAsync` / Tinseth IBU здесь не подключались и не заявляются готовыми.

---

## 5. Очистка и подтверждение остановки

- Лишние временные файлы вне каталога свидетельств не создавались; логи и TRX сохранены строго в `.artifacts/APP-MES-08C-BOIL/` до независимой приёмки (`red.trx`, `red-app.trx`, `green.trx`, `green-app.trx`, `infra.trx`, `app.trx`, `build.log`, `style-checks.log`, `red-*.log`, `green-*.log`, `infra.*.log`, `app.*.log`).
- Изменений в `.agent-exchange/mailbox.json`, `ExternalReview/`, а также `git commit`, `git push` или `git merge` не выполнялось.
- **Подтверждаю:** все команды и записи по задаче `APP-MES-08C-BOIL` полностью остановлены.
