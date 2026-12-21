# APP-MES-08C-AUDIT-C1 — Отчёт исполнителя (Antigravity/Gemini)

- **Task ID:** `APP-MES-08C-AUDIT-C1` (correction round `1` для `APP-MES-08C-AUDIT`)
- **Session ID:** `e35cb20e-39a0-4349-bf66-e61fa7bcdd41`
- **Branch / HEAD:** `feat/application` / `a8c535b529425fa46150146fc8fd5aaeee6e7dba` (HEAD, индекс и коммиты не изменялись)
- **План:** [`docs/superpowers/plans/2026-12-21-brew-measurement-selection-audit-c1.md`](../plans/2026-12-21-brew-measurement-selection-audit-c1.md) (основной план: [`2026-12-21-brew-measurement-selection-audit.md`](../plans/2026-12-21-brew-measurement-selection-audit.md))
- **Предыдущий отчёт и evidence:** [`2026-12-21-brew-measurement-selection-audit-antigravity.md`](2026-12-21-brew-measurement-selection-audit-antigravity.md) и `.artifacts/APP-MES-08C-AUDIT/` сохранены без изменений.
- **Evidence C1:** `.artifacts/APP-MES-08C-AUDIT-C1/`
- **CPU / Concurrency:** `16` логических процессоров; `RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`

---

## Выполненные исправления (п.1–4 плана C1)

1. **Точная проверка десятичных строк и UTC-меток времени в `BrewMeasurementSelectionAuditSnapshots.cs`:**
   - Добавлен общий `TryParseExactDecimal` (применяется и в `TryReadRequiredDecimal`, и в `TryReadOptionalDecimal` — покрывает `rawValue`, `correctedValue` и nullable `originalExtractBrix`):
     - строгий синтаксис `^-?\d+(?:\.\d+)?$` (отклоняет разделители групп вроде `"2,1.45"`, пробелы, экспоненту, ведущий `+`);
     - `decimal.TryParse(..., NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value)`;
     - lossless round-trip сверка `CanonicalizeDecimalDigits(raw)` с `CanonicalizeDecimalDigits(value.ToString(CultureInfo.InvariantCulture))`: отклоняет тихое округление сверх точности `decimal` (например `"21.450000000000000000000000000001"` и `"21450.00000000000000000000000001"`), без искусственного ограничения длины; сохраняет эквивалентные масштабы (`"21.4500"`, `"21450"` vs `"21450.00"`), ноль (`"0"`, `"-0.0"`), допустимые отрицательные числа и `null`.
   - Добавлен `TryParseExactUtcDateTimeOffset` (применяется в `TryReadRequiredDateTimeOffset`):
     - строгий ISO-8601 с **обязательным** явным смещением (`Z` или `[+-]HH:MM`); отклоняет строки без таймзоны и зависимость от локальной культуры;
     - отклоняет значащие доли секунды сверх 7 знаков (`> 100 нс`), которые тихо округлились бы `DateTimeOffset`;
     - парсится через `DateTimeOffset.TryParseExact(..., CultureInfo.InvariantCulture, DateTimeStyles.None, out dto)` и приводится к UTC (штатный `O` и эквивалентный `+03:00` сохраняются).
   - Форматы `v1`/`v2`, числовые типы, JSON, хеши и 8A не изменялись.

2. **Закрыты пробелы §3 (без дублирования тестового UoW — переиспользованы `SelectionAuditTestUnitOfWork` и `TransactionalEfSession`):**
   - `Replay_rejects_lossy_decimals_group_separators_subtick_or_zoneless_timestamps_and_accepts_equivalent_valid_formats`: проверены `rawValue`, `correctedValue` (`"21450.00"` → lossy), `originalExtractBrix`, `"2,1.45"`, `createdAt` без зоны и с суб-тиковой точностью для `ChangeSelection` и `Correct`, плюс успешный replay с эквивалентным масштабом (`"21.4500"`, `"21450"`) и явным `+03:00`.
   - `Replay_closes_remaining_section3_gaps_and_proves_no_N_plus_1_and_clean_EfUnitOfWork_replay`:
     - подтверждённая замена `OG` + зависимая `FG`: повтор после истечения срока и удаления live-состояния возвращает исходные ID, версию `8`, время и порядок 2 поправок с ограниченным числом запросов (**O(1), без N+1**: `OperationTableQueries == 2`, `AuditTableQueries == 1`, `RevisionTableQueries == 1`, `CorrectionTableQueries == 1`, `Session/Selection/Settings/DeviceTableQueries == 0`);
     - потерянный `correctionId`, неизвестная `schemaVersion = 3`, порча `previousSelection` (`revisionNumber`, `method`, `rawUnit`), отсутствующая ревизия `og1R1`, чужой `UserId` / чужой `BrewSessionId` на исторической ревизии и поправке с тем же ID, мутации `FormulaVersion`, `CreatedAt`, `OriginalExtractBrix`, `OriginalExtractRevisionId`;
     - `Clear OG` с зависимой FG: успешный replay `Unavailable` и отказ при подмене зависимой ревизии на `Hydrometer` (даже при совпадающих JSON и строке);
     - `Correct` с непустым `ConfirmedPreviewHash` → `InvalidData(IdempotencyKey)`.

3. **Усилены SQL-предикаты и `EfUnitOfWork` replay:**
   - В `BrewMeasurementWriteSqlTranslationTests.cs` проверены точные `WHERE` (`ownerId`, `sessionId`, `ANY(@revisionIds)`/`ANY(@correctionIds)`, `ownerId` + `operationId`, `ownerId` + `id`) и `LEFT JOIN` с динамическими алиасами и схемой `brew.` для `BuildOperationAuditsQueryable`, `BuildOperationConfirmationEvidenceQueryable`, `BuildHistoricalRevisionsBatchQueryable`, `BuildHistoricalCorrectionsBatchQueryable`.
   - В `TransactionalEfSession` (`GetTable` теперь видит `Committed*` + `work*`, `Details` клонируется на чтение): проверены и **успешный**, и **отклонённый** replay через реальный `EfUnitOfWork` → `FlushCount == 0`, `CommitCount == 0`, `RollbackCount == 1`.

---

## Изменённые файлы в рамках C1

Строго в рамках allowlist:
- `server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementSelectionAuditSnapshots.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteSelectionHistoryTests.cs`
- `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/BrewMeasurementWriteSqlTranslationTests.cs`
- `docs/superpowers/reports/2026-12-21-brew-measurement-selection-audit-c1-antigravity.md`

Предыдущие отчёт, evidence и черновик Codex под `.artifacts/codex-8c-roles/` не затрагивались.

---

## Команды и результаты проверок

- `git rev-parse HEAD` → `a8c535b529425fa46150146fc8fd5aaeee6e7dba` (`feat/application`)
- `[Environment]::ProcessorCount` → `16`
- `dotnet restore server/BrewBotApp.slnx --locked-mode` → `exit=0` (`restore.log`)
- **RED (до правки `BrewMeasurementSelectionAuditSnapshots.cs`):**
  - `RED_INFRA status=FAIL passed=69/70 failed=1 skipped=0 elapsed=23.57s exit=1` (`.artifacts/APP-MES-08C-AUDIT-C1/red.trx`)
  - Ожидаемый поведенческий отказ: `Replay_rejects_lossy_decimals_group_separators_subtick_or_zoneless_timestamps_and_accepts_equivalent_valid_formats: Expected InvalidData for ChangeSelection rawValue_lossy_round`.
  - Остальные `69/70` тестов (включая новые проверки пробелов §3, SQL-предикаты, счётчики N+1 и `EfUnitOfWork` replay) уже проходили (искусственный RED не создавался).
- **GREEN (после исправления парсера):**
  - В тесте `Replay_rejects_lossy_decimals...` на двух промежуточных прогонах уточнены тестовые ожидания сериализации: `correctedValue` для `21.45 L` равен `"21450.00"` (масштаб до сотых `ml`), а `Utf8JsonWriter` экранирует `+` как `\u002B` (мутации переведены на `JsonNode.Parse`).
  - `GREEN_INFRA status=PASS passed=70/70 failed=0 skipped=0 elapsed=24.25s exit=0` (`.artifacts/APP-MES-08C-AUDIT-C1/green.trx`)
- **Форматирование, стиль и diff:**
  - `dotnet tool restore` → `exit=0` (`tool-restore.log`)
  - `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` → `exit=0` (`format-style.log`)
  - `dotnet csharpier format .` → `exit=0` (`csharpier.log`)
  - `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` → `exit=0` (`check-style.log`)
  - `git diff --check` → `exit=0` (`diff-check.log`)
- **Сборка Release:**
  - `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` → `exit=0`, `elapsed=2s` (`build.log`)
- **Параллельные полные unit-прогоны (`--no-build`, `MaxCpuCount=0 xUnit.MaxParallelThreads=0`, `System.Diagnostics.Process` с явным перехватом exit code и stdout/stderr):**
  - `UNIT_INFRA status=PASS passed=2806/2806 failed=0 skipped=0 elapsed=155.1s exit=0` (`.artifacts/APP-MES-08C-AUDIT-C1/infra.trx`)
  - `UNIT_APP status=PASS passed=1103/1103 failed=0 skipped=0 elapsed=2.04s exit=0` (`.artifacts/APP-MES-08C-AUDIT-C1/app.trx`)
  - Общее wall-clock время параллельного прогона: `156.92s`.

---

## Ограничения и границы совместимости

- Интеграционные тесты и живая PostgreSQL не запускались (клиентские GET read-paths не изменялись).
- SQL-проверки используют Npgsql `ToQueryString()` без подключения к серверу; `TransactionalEfSession` моделирует границы `EfUnitOfWork` в памяти.
- Сохраняется прежнее ограничение совместимости `v1` из основного отчёта (без связей `MeasurementCorrection` нельзя доказать отсутствие потери необязательной второй поправки или подмены на идентичную строку с той же датой).
- Внешние запросы к Context7/документации библиотек не требовались.

---

## Очистка и остановка

- Удалены промежуточные `green-prev.trx` и `green-prev.log`.
- Сохранены все финальные логи и TRX под `.artifacts/APP-MES-08C-AUDIT-C1/`, а также без изменений `.artifacts/APP-MES-08C-AUDIT/` и первый отчёт.
- Ошибок очистки нет.
- **Подтверждаю:** все команды и записи по задаче `APP-MES-08C-AUDIT-C1` полностью остановлены перед публикацией `RESULT`.
