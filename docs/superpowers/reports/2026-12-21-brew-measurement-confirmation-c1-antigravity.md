# APP-MES-08C-CONFIRM-C1 — Отчёт исполнителя (Antigravity/Gemini)

- **Task ID:** `APP-MES-08C-CONFIRM-C1` (correction round `1` для `APP-MES-08C-CONFIRM`)
- **Session ID:** `e35cb20e-39a0-4349-bf66-e61fa7bcdd41`
- **Branch / HEAD:** `feat/application` / `2ea129b38c04e8a25fe830ad34e78b3c3ff98fb9` (HEAD, индекс и коммиты не изменялись)
- **План:** [`docs/superpowers/plans/2026-12-21-brew-measurement-confirmation-c1.md`](../plans/2026-12-21-brew-measurement-confirmation-c1.md) (основной план: [`2026-12-21-brew-measurement-confirmation.md`](../plans/2026-12-21-brew-measurement-confirmation.md))
- **Предыдущий отчёт и evidence:** [`2026-12-21-brew-measurement-confirmation-antigravity.md`](2026-12-21-brew-measurement-confirmation-antigravity.md) и `.artifacts/APP-MES-08C-CONFIRM/` сохранены без изменений.
- **Evidence C1:** `.artifacts/APP-MES-08C-CONFIRM-C1/`
- **CPU / Concurrency:** `16` логических процессоров; `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`

---

## Выполненные исправления (п.1–4 плана C1)

1. **Привязка положительного номера ревизии цели (`currentRevisionNumber`) в `BrewMeasurementRevisePreview:v3`:**
   - В `BrewMeasurementRequestHash.ComputeRevisePreviewHash` добавлен параметр `int currentRevisionNumber` сразу после `Guid currentRevisionId` с записью `writer.WriteInt32(currentRevisionNumber)`.
   - `ValidateTrustedConfirmationAsync` в `BrewMeasurementWriteRepository.Confirmation.cs` и обе ветки в `BrewMeasurementWriteRepository.Revisions.cs` (генерация preview и проверка подтверждения) передают `currentRevision.RevisionNumber`.
   - Форматы `BrewMeasurementRecord:v1`, `BrewMeasurementRevise:v1`, `BrewMeasurementSelectionPreview:v2`, replay, DTO и аудит не изменялись.
   - Обновлена карточка [`docs/agent-tools/measurements/record-and-revise.md`](../../agent-tools/measurements/record-and-revise.md) (явно указана привязка `currentRevisionId` и положительного `RevisionNumber` цели в `BrewMeasurementRevisePreview:v3`).
   - В `BrewMeasurementRequestHashTests.cs` добавлена проверка отличия v3-хеша при изменении только `currentRevisionNumber` (`1` vs `2`).
   - Поведенческий RED (до правки кода) подтвердил, что при смене только `ogR1.RevisionNumber` (`1 → 2`) без смены ID, содержимого и версий старый preview принимался (`Assert.False() Failure: Expected False Actual: True`). После правки возвращает `Conflict(ConfirmedPreviewHash)` без записей и без сброса `CurrentCalculationId`.

2. **Дополнительные поведенческие проверки через реальные методы репозитория (`ReviseAsync`, `ChangeSelectionAsync`):**
   - `ReviseAsync_OG_preview_hash_invalidates_on_FG_mirror_revision_and_dependency_add_remove_replace_without_session_version_bump`:
     - зеркальная смена ревизии FG (те же метод, значение, стадия и контекст, другой `Id`, неизменная версия назначения и сессии);
     - снятие зависимости FG при неизменной версии сессии;
     - появление зависимости FG после preview (в preview без FG нет ложного обещания пересчёта `refractometer FG`) при неизменной версии сессии;
     - замена `MeasurementId` на той же строке назначения FG без роста версии.
     - Для каждой устаревшей попытки проверены `Conflict(ConfirmedPreviewHash)`, отсутствие новых `Operations`/`Audits`/`Events`/`Corrections`, неизменные `Revisions.Count`, `Session.ConcurrencyVersion` и `Session.CurrentCalculationId`.
   - `ReviseAsync_rejects_void_and_incompatible_dependency_at_preview`: проверены `void` FG, несовместимая FG (`PostBoil`) при preview OG и `void` OG, несовместимая OG (`Fermentation`) при preview зависимой FG → `InvalidData(Selections)` без записей.
   - `ReviseAsync_FG_method_transitions_report_truthful_consequences_and_corrections`:
     - переход зависимой рефрактометрической FG на независимый `Hydrometer` (с активным устройством `CalibrationTemperatureC = 20m`): последствия явно сообщают об отказе от зависимости от OG (без обещания `using the selected OG`), сохранённая поправка имеет `State = "Calculated"`, `CorrectedValue = 1.012m`, `CorrectedUnit = "SG"`, `OriginalExtractRevisionId = null`;
     - обратный переход независимого `Hydrometer` FG на зависимый `Refractometer` без выбранной OG: последствия честно сообщают `No OG is currently selected` и `Unavailable`, сохранённая поправка имеет `State = "Unavailable"`, `UnavailableReason = "MissingSelectedOriginalGravity"`, `OriginalExtractRevisionId = null`.
   - `ReviseAsync_independent_FG_does_not_query_unnecessary_OG`: при сломанной (чужой сессии) OG независимый FG-preview успешен, обращений к `BrewMeasurementSelectionRow` ровно `1`, последствия содержат `independently without OG`.
   - `ChangeSelectionAsync_OG_consequences_distinguish_dependent_and_independent_FG`: проверены последствия снятия OG при зависимой FG (`Unavailable` + `cleared`, без `IBU`/`efficiency`), а также снятия и замены OG при независимой FG (`independent method` + `will not be recalculated`).

3. **Границы часов и точность `ConfirmedAt`:**
   - Сохранены обе отрицательные границы `30:00` (сдвиг часов с `29:59.999999` до `30:00.000000` во время чтения `ConversationMessageRow`) для `ReviseAsync` и `ChangeSelectionAsync` → `Conflict(ConfirmedPreviewHash)` без записей.
   - Добавлен положительный прогон за `1 мкс` до дедлайна (`29:59.999999 + 5 ticks` → усекается до `29:59.999999`) при `ConfirmedAt` строго раньше `now` (`baseNow + 10 мин`) для **обеих** команд (`ReviseAsync` с зависимой FG и `ChangeSelectionAsync`): сверены `result.CommittedAt`, `operation.CommittedAt`, `operation.ConfirmedAt` (не заменён серверным `now`), `audit.CreatedAt`, `event.CreatedAt`, `CreatedAt` всех созданных `Corrections` и созданной `Revision`.
   - Для **обеих** команд проверено отклонение переданного `ConfirmedAt` с остатком `100 нс` (`earlierConfirmedAt.AddTicks(1)`) при валидных серверных часах с дробной микросекундой (`AddTicks(5)`) → `Conflict(ConfirmedPreviewHash)` без записей.
   - Примечание: дополнительные сценарии п.2 и п.3 не изображаются как RED (часть из них проверяет уже действующее поведение).

4. **Удаление неиспользуемой проекции и устранение дублирования в `ReviseAsync`:**
   - Удалён больше не вызываемый `BuildSelectedRolesQueryable` из `BrewMeasurementWriteRepository.Projections.cs`.
   - В `BrewMeasurementWriteSqlTranslationTests.cs` проверки перенесены на реально используемую проекцию `BuildTargetSelectionStatesQueryable` (включая `brew_measurement_selection`, `concurrency_version`, `user_id`, `brew_session_id`, `measurement_id`, `role`, `ORDER BY`).
   - В `BrewMeasurementWriteRepository.Revisions.cs` зеркальная загрузка и сборка `OG`/`FG` binding объединена в единый приватный метод `LoadDependencyBindingAsync(ownerId, sessionId, targetMeasurementId, relatedRole, cancellationToken)` для выбранной связанной роли; другие команды не затрагивались.

---

## Изменённые файлы в рамках C1

Все изменения строго внутри allowlist (предыдущий diff `APP-MES-08C-CONFIRM` сохранён):
- `server/src/BrewBotApp.Application/BrewMeasurements/Commands/BrewMeasurementRequestHash.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.Confirmation.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.Projections.cs`
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.Revisions.cs`
- `server/tests/BrewBotApp.Application.Tests/BrewMeasurements/BrewMeasurementRequestHashTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteDependencyTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteSqlTranslationTests.cs`
- `docs/agent-tools/measurements/record-and-revise.md`
- `docs/superpowers/reports/2026-12-21-brew-measurement-confirmation-c1-antigravity.md`

Несвязанные файлы и черновик Codex под `.artifacts/codex-8c-replay/` не затрагивались.

---

## Команды и результаты проверок

- `git rev-parse HEAD` → `2ea129b38c04e8a25fe830ad34e78b3c3ff98fb9` (`feat/application`)
- `[Environment]::ProcessorCount` → `16`
- `dotnet restore server/BrewBotApp.slnx --locked-mode` → `exit=0` (`.artifacts/APP-MES-08C-CONFIRM-C1/restore.log`)
- **RED (до правки кода, только новый тест п.1):**
  - `RED_INFRA status=FAIL passed=49/50 failed=1 skipped=0 elapsed=21.85s exit=1`
  - `FIRST_FAIL test=BrewBotApp.Infrastructure.Tests.Repositories.BrewMeasurementWriteDependencyTests.ReviseAsync_preview_hash_invalidates_when_target_revision_number_changes_without_id_or_version_change msg=Assert.False() Failure Expected: False Actual:   True`
  - Лог/TRX: `.artifacts/APP-MES-08C-CONFIRM-C1/red.log`, `.artifacts/APP-MES-08C-CONFIRM-C1/red.trx`
- **GREEN (после исправлений п.1–4):**
  - При первой попытке `GREEN_INFRA` (`54/55`) новый тест перехода FG на `Hydrometer` получил `State = "Unavailable"`, так как не было передано активное устройство с `CalibrationTemperatureC`. После добавления `SeedHydrometerDevice` с `CalibrationTemperatureC = 20m` (ожидание не ослаблялось, добавлена проверка `CorrectedValue = 1.012m` и `CorrectedUnit = "SG"`):
  - `GREEN_INFRA status=PASS passed=55/55 failed=0 skipped=0 elapsed=22.3s exit=0` (`.artifacts/APP-MES-08C-CONFIRM-C1/green.trx`)
  - `GREEN_APP status=PASS passed=4/4 failed=0 skipped=0 elapsed=6.74s exit=0` (`.artifacts/APP-MES-08C-CONFIRM-C1/green-app.trx`)
- **Форматирование, стиль и diff:**
  - `dotnet tool restore` → `exit=0` (`tool-restore.log`)
  - `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` → `exit=0` (`format-style.log`)
  - `dotnet csharpier format .` → `exit=0` (`csharpier.log`)
  - `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` → `exit=0` (`check-style.log`)
  - `git diff --check` → `exit=0` (`diff-check.log`)
- **Сборка Release:**
  - `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` → `exit=0`, `elapsed=18.45s` (`build.log`)
- **Параллельные полные unit-прогоны (`--no-build`, `MaxCpuCount=0 xUnit.MaxParallelThreads=0`):**
  - Примечание: первый параллельный запуск через PowerShell 5.1 `Start-Process -NoNewWindow -PassThru` прошёл по TRX (`Infra 2791/2791`, `App 1103/1103`, `failed=0`, `skipped=0`, `stderr=0`), но вернул пустой `ExitCode`. Прогон был повторён через `System.Diagnostics.Process` с явным перехватом exit code и stdout/stderr:
  - `UNIT_INFRA status=PASS passed=2791/2791 failed=0 skipped=0 elapsed=149.49s exit=0` (`.artifacts/APP-MES-08C-CONFIRM-C1/infra.trx`)
  - `UNIT_APP status=PASS passed=1103/1103 failed=0 skipped=0 elapsed=1.88s exit=0` (`.artifacts/APP-MES-08C-CONFIRM-C1/app.trx`)
  - Общее wall-clock время параллельного прогона: `151.28s`.

---

## Ограничения и доказательная база

- Интеграционные тесты и живая PostgreSQL не запускались согласно плану и targeted integration policy; клиентские GET read-paths не изменялись.
- Проверки SQL (`BrewMeasurementWriteSqlTranslationTests`) доказывают трансляцию LINQ-проекций в PostgreSQL SQL через Npgsql `ToQueryString` без подключения к БД и без исполнения SQL на сервере.
- Внешние запросы к Context7/документации библиотек не требовались (использовались только существующие контракты репозитория и .NET/EF Core API, уже закреплённые в проекте).

---

## Очистка и остановка

- Удалены заменённые файлы промежуточной первой попытки GREEN: `.artifacts/APP-MES-08C-CONFIRM-C1/green-attempt1.log` и `.artifacts/APP-MES-08C-CONFIRM-C1/green-attempt1.trx`.
- Сохранены для приёмки Codex: все финальные логи и TRX под `.artifacts/APP-MES-08C-CONFIRM-C1/`, а также без изменений `.artifacts/APP-MES-08C-CONFIRM/` и отчёт первой передачи.
- Ошибок очистки нет.
- **Подтверждаю:** все команды и записи по задаче `APP-MES-08C-CONFIRM-C1` полностью остановлены перед публикацией `RESULT`.
