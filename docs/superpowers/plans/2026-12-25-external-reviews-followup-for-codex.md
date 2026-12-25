# План доработки и разбора находок ExternalReview для Codex

- **Дата:** 2026-12-25
- **База:** `feat/application` @ `2cdc3d4` (плюс незакоммиченная задача `P2-FORECAST-VOLUME` `#11` в `BrewSessionActualForecastCalculator.cs` и пакет безопасных правок от `2026-12-25`).
- **Назначение:** Зафиксировать все валидные, спорные, рисковые, контрактные, архитектурные, БД/миграционные, Linux/tooling и политические находки из всех **31 незакрытых** файлов `ExternalReview/` (7 ранее незарегистрированных, 10 `NEW`, 14 `PARTIAL`), чтобы безопасно разобрать их с Codex, когда восстановятся лимиты.
- **Правило:** Внешние ревью — это наблюдения, а не инструкции. Каждый пункт перед реализацией требует проверки актуального кода и решения Codex/пользователя.

---

## 0. Немедленный шаг при возобновлении с Codex

1. **Завершить `P2-FORECAST-VOLUME` (`BRE-12`, `ed4d309aa452` `#11`):**
   - Файлы (не закоммичены поверх `2cdc3d4`): `BrewSessionActualForecastCalculator.cs`, `BrewSessionForecastVolumeTests.cs`, `docs/agent-tools/sessions/usage-and-analysis.md`.
   - Повторно прогнать `BrewBotApp.Infrastructure.Tests` (предыдущий запуск в `.artifacts/forecast-564` был остановлен пользователем), провести приёмку и закоммитить.
2. **Проверить и закоммитить пакет безопасных правок от `2026-12-25`** (список в конце этого документа и в обновлённом [external-reviews.csv](../../development/external-reviews.csv)).

---

## 1. Приоритет P1/P2 — Фаза 2 (`BRE-12`, `BRE-21`, измерения, сессии)

### 1.1 Прогноз и таймлайн (`brewbot-review-ed4d309aa452.md`)
- **`#9` (P1) — Источники доварного сусла и аттенюации для прогноза:**
  - Решение пользователя уже зафиксировано в `.agent-exchange/mailbox.json`: использовать текущие pre-boil замеры сессии; явные входные параметры приоритетнее; фактическую FG никогда не использовать для прогноза.
  - Нужно утвердить точный контракт входов/диагностик и реализовать (`BrewSessionAnalysisReadRepository.cs`, `BrewSessionActualForecastCalculator.cs`).
- **`#10` (P2) — Разрешение whirlpool-длительности/температуры и словарь стадий хмеля:**
  - `BrewSessionAnalysisReadRepository.cs:161-172` использует `Name.Contains("Boil")` и `g.First()` без `ParentStepId`.
  - `BrewSessionActualForecastCalculator.cs:213` подставляет `85m` по умолчанию для whirlpool (пересекается с незакоммиченным WIP `#11`).
  - Нужно согласовать общий helper с `BrewPlanAdaptationQueries` и словарь стадий (константа `MissingWhirlpoolTemperature`).
- **`#12` (P2) — Приоритет характеристик ингредиента и late-mapping без переписывания истории:**
  - `BrewSessionAnalysisReadRepository.cs:115,174-215,242-249` читает только `CanonicalAtUseId` и берёт `IngredientReferenceRow` без упорядочивания ревизий.
  - Нужен отдельный срез приоритета/provenance и проверка политики `calc A -> remap B -> recalc` (также из `brewbot-review-0257bd5181e3.md` P2).
- **`#15` read-side (P2) — Типизированная история исправлений и фильтр старых записей расхода:**
  - Writer уже принят (`1b9858c`).
  - Открыты `BrewSessionAnalysisReadRepository.cs:342-346,438-454` (фильтр `e.UsageId == usageId`, DTO `BrewSessionUsageRevisionSummary` без diff свойств/причины/ссылки swap) и выдача `GRANT SELECT` на `brew_event` и `usage_ledger_allocation` в read-only профиле БД.
- **`§4.2` — Маппинг `DbUpdateException` / `DbUpdateConcurrencyException` в `BrewSessionUsageWriteRepository`:**
  - `Corrections.cs:947,951,1175,1179,1184,1464,1469` и `Helpers.cs:451,457,461` вызывают `SaveChangesAsync` без маппинга конфликтов. Нужен общий helper с чистым rollback.
- **`§4.4` — Фильтрация void/allocation в памяти на странице таймлайна:**
  - `BrewSessionAnalysisReadRepository.cs:354-487` грузит все ревизии и аллокации; оценить перенос фильтра в SQL.
- **`#16` coverage — `package_swap` в `BrewSessionSlice7BDatabaseTests.cs:23`:**
  - Название теста обещает `package_swap`, но нет двух упаковок и ассерта `InventoryReservation` (требует разрешённого мутирующего PG-прогона).

### 1.2 Slice 7C — Завершение/отмена/розлив (`brewbot-review-997868254e11.md`)
- **`#2` (P1) — Подтверждение отмены сессии (`CancelBrewSessionCommand`):**
  - Сейчас только `bool ConfirmCancellation = false`; `BrewSessionCancelRequestHash.cs:5-18` хеширует только флаг; preview возвращает `OperationId: null`. Требуется решение по токену/хэшу превью и сверке набора освобождаемых резервов.
- **`#4` (P2) — `MissingPackagedVolume` при наличии `packaging_entry`:**
  - `BrewSessionPostBrewWriteRepository.Terminal.cs:233-236,262-270` подавляет предупреждение. Продуктовое решение по границе `BRE-16` vs `MES-04`.
- **`#6` (P2) — Конкуренция `EquipmentWriteRepository.Archive` и заполнения ёмкости:**
  - `BrewSessionWriteLocks.cs` и `EquipmentWriteLocks.cs` не сериализуют архивацию и налив. Нужно согласовать межмодульный порядок блокировок и обновить спецификацию.
- **`#7` (расширение) — Проверка `EntityId` и кросс-полей в `BrewSessionPostBrewAuditSnapshots.cs`:**
  - Прямой `NULL`-баг в `audits[0]` уже исправлен; остаётся проверить `EntityId` и кросс-проверки `sessionId`/`operationId`/status/version (убедившись сначала, что writer всегда заполняет `EntityId`).
- **`#8` (P2) — Согласованный snapshot в `BrewSessionPostBrewReadRepository.cs:35-55,89-108`:**
  - Два отдельных запроса (header + rows). Объединить в один запрос или перепроверку версии и прогнать GET-тесты.
- **`#9` (P3) — Переполнение `int TotalFilledContainers`:**
  - Расширение до `long` или ограничение суммы меняет публичный контракт (`BrewSessionPackagingSummary.cs:9`, `RecordBrewPackagingResult.cs:12`).
- **`#10` (P3) — `completeStep` и `EstimatedStartAt` + поздняя проверка `long.MaxValue`:**
  - `BrewSessionPostBrewWriteRepository.cs:315-365,1253-1307` vs `BrewSessionWriteRepository.Steps.cs:215-228,785-810`.

### 1.3 Slice 7A и автопересчёт (`d306c3c6a929`, `9b865c6daab3`, `9c6e117ab6d2`)
- **`d306c3c6a929` P2-2 — Устаревшая tracked `BrewSessionRow` после clean rollback в повторном scope:**
  - `BrewSessionWriteRepository.Queries.cs:45-88` не делает detach/refresh (в отличие от `BrewMeasurementWriteRepository.cs:657`).
- **`d306c3c6a929` P2-3 — Валидация `ActualStartAt > OccurredAt` для `Active` шага:**
  - `BrewSessionStepCommands.cs:177-188` отклоняет до загрузки статуса шага. Меняет контракт Application.
- **`d306c3c6a929` P3-4 — Проверка переполнения версии зависимых шагов после мутации:**
  - `BrewSessionWriteRepository.Steps.cs:382-408,837-849` (в т.ч. clean rollback при `overflowingStep`).
- **`d306c3c6a929` Note — Точечные шаги (`Wait`/`Heating` с `duration = null` и offset) и отмена вокруг `RollbackCleanCoreAsync`.**
- **`d306c3c6a929` Test critique 4 — Default interface implementations:**
  - `IUnitOfWorkTransaction.RollbackCleanAsync` (`:13`) и `IUnitOfWorkSession.HasPendingChanges` (`:6`) — удаление default ломает test doubles.
- **`9b865c6daab3` P2 #1 — Поведение при `AutoDetectChangesEnabled = false`:**
  - `BrewSessionTransactionGuard.cs:14-22`, `BrewActualResultAutoRecalculator.cs:35,58`, `BrewBotDbContext.cs:78-91`. Решить: отклонять выключенный `AutoDetectChanges` или вызывать `DetectChanges()` перед flush.
- **`9c6e117ab6d2` P2 #2 — Отравление scoped `EfUnitOfWork` при доменных ошибках после flush:**
  - `BrewMeasurementWriteRepository.Corrections.cs:538-544`, `BrewMeasurementWriteRepository.cs:1023-1029`, `BrewSessionBoilStepWriteRepository.cs:592-600`.
- **Тестовые усиления (не баги):**
  - `9b865c6daab3` P2 #2 и `9c6e117ab6d2` P2 #3: разделить flushed vs committed состояние в фейках транзакций автопересчёта.
  - `9b865c6daab3` P3 #1: проверять точные `RevisionId`/`UsageId` вместо `Assert.NotEqual`.
  - `9b865c6daab3` P3 #2 / `05c20eabea10` P3 #2 / `9c6e117ab6d2` P3 #1: дедупликация `AdvanceSessionRowVersion`, finalize-блока, текстов `(code, message)` для `ActualResult` и 8-польного сравнения поправок.
  - `05c20eabea10` P2 #2: добавить historical replay тест для `IbuUnavailableWithoutCompletedPositiveBoilInterval` на `Active`/`Pending` шаге.

### 1.4 Измерения и `ActualResult` (`17df85455de1`, `88c44e1ecabd`, `2d4a1095feff`, `69e27540cb8b`, `9ce6e3405665`)
- **`17df85455de1` P2 #1 — Согласованный snapshot в `BrewActualResultReadRepository.cs:175-256`:**
  - 3 отдельных запроса (указатель, `CountAsync`, страница) без `RepeatableRead` транзакции / единого SQL.
- **`17df85455de1` P2 #2 — Валидация `OriginalExtractRevisionId` в `BrewActualResultReadRepository.Inputs.cs:122-152`:**
  - Согласовать с совместимостью legacy null-role записей.
- **`17df85455de1` P3 #1 — Дедуп 34-польной проекции `CalculationDetailProjection` (`BrewActualResultReadRepository.cs:70-106,300-336`).**
- **`88c44e1ecabd` P2 #2 — Проверка `OriginalExtractBrix` на `Unavailable` FG:**
  - `BrewMeasurementWriteRepository.SelectionHistory.cs:764-794` проверяет только при `dep.State == "Calculated"`.
- **`88c44e1ecabd` P2 #1 / P3 #1 / P3 #2 — Замороженные literal-фикстуры в `BrewMeasurementWriteHistoricalPreviewTests.cs`, удаление неиспользуемого `GetCurrentAsync`, дедуп проверки confirmation evidence и v1-констант.**
- **`69e27540cb8b` P1-1 — Audit correction ID links для `Revise`:**
  - `BrewMeasurementWriteRepository.Revisions.cs:492-505,552-570` не пишет `BrewMeasurementCorrectionAuditLinks` (в отличие от `Selections`/`Corrections`).
- **`69e27540cb8b` P2-1 — Предупреждения формул (Terrill warnings) в DTO поправок и аудите.**
- **`69e27540cb8b` P2-2 — Разрешать ли `Clear` для исторически несовместимой привязки (`Selections.cs:147-160`).**
- **`2d4a1095feff` P3-1 — Округление display Brix (`13.004` vs `13.003`):**
  - `BrewActualResultCalculator.Measurements.cs:125-131,264-290` vs `BrewMeasurementCorrectionService.cs:153-183,289-301`.
- **`9ce6e3405665` P2-2 / P2-3 / P2-4:**
  - Замороженные SHA-256 векторы (`Record` + 3 вектора), `JsonConverter` для 7-значных timestamp (до HTTP/JSON-адаптера), раздельные PG concurrency-тесты в `BrewMeasurementSlice8ADatabaseTests.cs`.

---

## 2. База данных, миграции, GET-фикстуры, восстановление и Linux

### 2.1 Миграции и профиль GET (`0257bd5181e3`, `f9e07a4de539`, `c9124b526153`, `e8eb984ebbcf`)
- **`Down` миграция `20261215090725_ActualResultInputs.cs:173-283` (P1/P2):**
  - Молча удаляет 7 колонок без проверки наличия исторических данных. Нужно принять политику downgrade и проверить на одноразовой PG БД.
- **Устаревший `prepare-get-database` / `refresh` (`Program.cs:404-445`, `ReadTestDatabaseProvisioner.cs:334`):**
  - Всё ещё ссылается на 1-миграционный manifest и вызывает unscoped `MigrateAsync`.
- **Фикстуры `ActualResultFixtureData.cs` (`e8eb984ebbcf` P2/P3):**
  - Гидрометры задают `CalibrationTemperatureC = 20m` без `DeviceId` (у OwnerC нет прибора).
  - Невозможный таймлайн `MeasPreBoilGravity.CreatedAt = 10:00Z` при `RevPreBoil1.CreatedAt = 09:55Z`.
  - Исправление изменит manifest SHA и поколение B persistent GET БД.
- **Портируемость на Linux (`c9124b526153` P2):**
  - Прогнать `actual-results-v1` на реальном Linux checkout; перевести старые профили (`InventoryHistoryReadFixtureProfileTests.cs:242`, `BrewMeasurementReadFixtureProfileTests.cs:243`, `Program.cs:202`) на `.ToCrlfJson()`.
- **PG integration/round-trip тесты (`f9e07a4de539` P3, `MAJOR-17`, `PLAN-03`):**
  - `BrewingRoundTripTests.cs:325-528` (несовместимые `PreBoilGravity` входы, повтор `version=1`, проверка `MeasurementId`).
  - `BrewSessionSlice7BDatabaseTests.cs:315` и `7C:425` (`>= 1L` -> `2L`).
  - Дедуп `GrantRuntimeDmlAsync` и чтения истории миграций в `ActualResultInputSchemaTests.cs` / `FullSchemaTests.cs`.
  - Покрытие PG write-тестами для `Recipes`, `WaterProfile`, `BrewPlans`.

### 2.2 `TestSupport` provisioning & recovery (`d24591338d53`, `5e3dd14c6e36`, `722b93c25f43`, `347f6dbd0bd5`, `5f38bb559f7e`, `6dc9e7b5c2e5`)
- **`d24591338d53` P2 #1 (подтверждённый баг):** `ReadTestDatabaseProvisioner.cs:487-492` мутирует `record = record with { Stage = "Ready" }` ДО `onReadyBeforePublish` и `SaveEntry`, из-за чего при ошибке колбэка `catch` пропускает cleanup и запись `Failed`.
- **`d24591338d53` P2 #2 (подтверждённый баг):** Идемпотентный `RollbackAsync` (`ActualResultGetSelection.cs:362-395`) очищает маркер без повторной проверки `TargetSettingsPathB`.
- **`d24591338d53` P2 #3 (подтверждённый баг):** Окно после `File.Replace` (`ActualResultGetSelection.cs:250-288,542-580`, `ReadSettingsPublisher.cs:312-315`) выполняет `Save(...VerifyingA)` вне `try/catch` и удаляет `.bak` в `finally`.
- **`722b93c25f43` P2:** При падении компенсационного `PublishGuardedAsync` (`ActualResultGetSelection.cs:662-685`) теряется `auxiliaryConflict`.
- **`5e3dd14c6e36` P2 #1:** Прерванная компенсация (`VerifyingA` с восстановленным `A`) сейчас fail-closed с `UnresolvedRecoveryState` (`ActualResultGetRecovery.cs:283-322`). Решить: оставить ручное восстановление или ввести фазу.
- **`347f6dbd0bd5` P2/P3:** Добавить read-seam в `TryComputeFileSha256` (`ActualResultGetSelection.cs:762-781`) для детерминированных тестов transient read failure и `UnauthorizedAccessException`.
- **`5f38bb559f7e` P2:** CAS против некоординируемых внешних писателей в `settings.local` (сейчас только `lifecycle.lock` + честная документация).
- **`6dc9e7b5c2e5` P2:** Сохранение reader credentials между `Ready` и публикацией `B` (решение по безопасности) + разрешение на живой прогон `rollback -> GET -> activate -> GET`.

---

## 3. Архитектура, безопасность, формулы и tooling (`brewbotapp.md`, `brewbotapp_code_review.md`, `brewbotapp_feat_application.md`, `5e6cd7eac907`, `e695e3fae856`)

- **Подтверждение сохранения рецепта (`5e6cd7eac907` P2):** `ck_domain_operation_confirmation_evidence` и `RecipeWriteRepository` не поддерживают `AwaitingConfirmation` -> нужно проектирование prepare/confirm шага до реализации inline-кнопок Telegram (Фаза 3).
- **Единый `WriteLocks` и `CurrentTransaction` guard (`SEC-02`, `SEC-03`, `PLAN-06`, `MIN-19`):** `InventoryWriteLocks.cs` (41 вызов) не проверяет `Guid.Empty`/пустой ключ/`CurrentTransaction` и использует `brewbot:inv-receipt:v1:`. Миграция ключей требует атомарной смены всех писателей и PG-проверки.
- **Tooling (`MAJOR-16`, `MAJOR-18`, `MIN-49`, `MIN-50`, `ER-06`):**
  - `artifacts/reusable/verify-get-queries.ps1:31` regex не допускает `_`; в `get-test-scenarios.json` не хватает 15 из 42 `GetScenario` traits.
  - `scripts/verify-persistence.ps1` (`Get-CimInstance`, hardcoded `-eq 74`, неполный redactor секретов) и `artifacts/reusable/verify-inventory-queries.ps1` (redactor).
  - `EquipmentFixtureUpdateGuardTests.cs:343-363` — жёстко заданные Windows-пути.
  - `get-external-review-status.ps1:21` — политика скрытых файлов и symlinks/reparse points (`ER-06`).
- **UoW / Interceptor / Архитектурные предложения (`MAJOR-05`, `PLAN-01/02/04`, `PERF-01/02/03/05`, `MIN-1..6,8..9`):**
  - Крупный рефакторинг монолитных репозиториев (2–3.5k строк), вынос `SaveChangesAsync`/`SuppressConcurrencyVersionAdvance()` из репозиториев, `QueryFaultCommandInterceptor` вне `OnConfiguring`, устранение N+1 `await` в циклах, `pg_trgm` GIN-индексы, `volatile`/lock-scope в `EfUnitOfWork.cs`, `callbackUsed` в `GetRepository<T>()`, `CommitAsync`/`RollbackCleanAsync` async-wrapper.
- **Доменные формулы и контракты (`MIN-12,20,23..25,27,30..32,34..36,39..45,47,48`):**
  - `TimeZoneInfo.TryConvertIanaIdToWindowsId` (`AccountCommandValidation.cs:130`).
  - `"-0"` при округлении в `EquipmentRequestHashWriter.cs` / `WaterProfileRequestHashWriter.cs`.
  - LME баланс воды (`MashAndBoilAdjustmentCalculator.cs:866-890`), overflow в `SecondsToTimeSpan` и `UnitConversionCalculator`, верхняя граница `LiquidYeastAgeDays` (`YeastPitchingCalculator.cs:215-234`).
  - `BrewPlanAdaptationQueries`: Brix-to-SG полином, `Adjunct` в подборе замен; `RecipePreviewQueries.TryResolveMassG` при `<= 0m`.
  - Включение `AnalysisLevel=latest-Recommended` (может сломать `TreatWarningsAsErrors`).

---

## 4. Документация и процессы (не менялись автоматически — для решения Codex)

- `05c20eabea10` P2 #1 / P3 #1 — уточнить формулировки `UnsupportedInstrumentOffsetUnit` и `ActualResult` в `docs/agent-tools/measurements/*.md`.
- `09c645130812` P2 #1 / P3 #1 / P3 #2 — уточнить ссылки на `d24591338d53`, disposition по helper фикстур и разделение профилей A/B в `2026-12-23-external-review-get-codex.md` и CSV.
- `0f9594c1afe6` P2 #1/#2, P3 #1/#2 — согласовать `docs/agent-file-protocol.md` и `AGENTS.md` (ожидание `RESULT`, запрет polling-субагента, разница `/compact` и нового чата).
- `d81809263bba` P3 #1/#2 — уточнить `AGENTS.md` (`git diff <base> <head>` и сужение исключения `artifacts/` до `.artifacts/`).
- `5e6cd7eac907` P2/P3 — граница self-fix в `RUNNING` vs correction round в `docs/agent-collaboration.md`, правило выбора unit-тестов в `AGENTS.md`.
- `MAJOR-20`, `MIN-51`, `MIN-52` — обновить устаревшие формулировки в корневом `README.md`, хвосте `2026-10-07-roadmap.md` и статусе Account в `docs/agent-tools/README.md`.
- `6dc9e7b5c2e5` P2 — уточнить заголовок `"Tables"` -> `"Profile Tables"` в `ActualResultGetMaintenance.md:17`.

---

## 5. Пакет 100%-безопасных правок, выполненных `2026-12-25`

- `BrewSessionPostBrewValidation.cs:207` — проверка scale-6 для `NominalVolumeMl` (`997868254e11` `#5`).
- `BrewSessionPostBrewWriteRepository.cs:1024` — отказ при `audits[0] is null` на replay (`997868254e11` `#7`).
- `BrewSessionValidation.cs:100-108,201` — `MaxTimestampExclusiveUtc = 3000-01-01T00:00:00Z` для последней секунды 2999 (`d306c3c6a929` `P3-5`).
- `BrewSessionWriteRepository.Steps.cs:597-658,708` и `BrewSessionWriteRepository.cs:163` — сверка `StepId` и `BrewPlanId` при replay (`d306c3c6a929` `P3-6`).
- `BrewSessionHopForm.cs:10-18` — синонимы `"plugs"`, `"whole leaf"`, `"cones"` (`0257bd5181e3` `P3 #7`).
- `BrewPlanAdaptationQueries.cs:2161-2177` — синонимы `"Pellets"`, `"WholeCone"`, `"Cone"` (`brewbotapp_code_review.md` `MIN-33`).
- `DependencyInjection.cs:149` — `ArgumentNullException.ThrowIfNull(services)` (`MIN-7`).
- `AccountSettingsAuditSnapshot.cs:130` — верхняя граница `repeatSeconds > 86400` (`MIN-13`).
- `AccountWriteRepository.cs:729` — `ex.GetBaseException() is PostgresException pg` (`MIN-14`).
- `InventoryPackageUpdateAuditSnapshot.cs:167` — **откачено** (`MIN-21`): тест `Update_unrelated_fields_succeeds_on_legacy_row_with_milled_on_and_null_grain_state` подтверждает намеренную совместимость с legacy-строками (`milledOn != null` при `grainState == null`). Записать как `INVALID` / compatibility-by-design при разборе с Codex.
- `WaterCalculationQueries.cs:1159,1171` — `Enum.IsDefined(parsed)` (`MIN-28`).
- `WaterSaltInventoryClassifier.cs:93-101` — удаление мёртвой ветки `if (hasExplicitBinding) { continue; }` (`MIN-29`).
- `BrewSessionDetailProjection.cs:38` — `string.IsNullOrWhiteSpace` (`MIN-38`).
- `BrewPlanLifecycleWriteRepository.cs:1587` — `StringComparer.Ordinal` (`MIN-37`).
- `CanonicalHierarchyRepository.cs:22-30` — `ThrowIfCancellationRequested()` и `.AsNoTracking()` (`MIN-15/16`).
- `YeastPitchingCalculator.cs:628-645` — предупреждение `HighInoculationZeroGrowthWarning` при обрезке к `0m` (`MIN-46`).
- `ReadSettingsPublisher.cs:130-156,356-380` — дедуп проверки 7 допустимых ключей (`d24591338d53` `P3`).
- `BrewBotApp.TestSupport.csproj:4` — `<IsPackable>false</IsPackable>` (`INFO`).
- `BrewMeasurementWriteRegistrationTests.cs:36-46` — проверка `Assert.NotSame` между двумя DI-скоупами (`5f38bb559f7e` `P3 #5`).
- `ActualResultGetSeedTests.cs:381-485` — независимые `NULL`-кейсы `(18m, null)` и `(null, 20m)` (`b28cd63e2261` `P3`).
- `BrewActualResultHistoryReadTests.cs:57,90` — `recorder.AssertZeroMutations()` перед каждым `Reset()` (`17df85455de1` `P3 #2`).
- `.gitignore` — добавлен `/ExternalReview/` (`e695e3fae856` `ER-01`).
- `artifacts/reusable/get-external-review-status.ps1` — точный заголовок, `Ordinal` сравнение, запрет `\`, нормализация SHA, проверка `yyyy-MM-dd`, null-safety (`e695e3fae856` `ER-03/04/05`).
- `artifacts/reusable/README.md` — команда просмотра всей открытой очереди (`e695e3fae856` `ER-02`).

---

## 6. Раунд 2 — 32 новых ревью, добавленных `2026-12-25`

### 6.1 Однозначно безопасные правки, выполненные в раунде 2

- `BrewSessionUsageWriteRepository.ApplyProjection.cs:143-148` — явная пометка `FulfilledAmount`, `ReservedAmount`, `Status`, `UpdatedAt` как `IsModified = true` при `EntityState != Detached`, чтобы при `AutoDetectChangesEnabled = false` не терялись обновления резервов на 3 живых командах (`4f05b70e47c8` `P2`).
- `BrewSessionUsageWriteRepository.AssociationImpact.cs:98-120,213-220` — `StockEffect.ConsumedDelta <= 0m`, запрет `Associate > totalOutgoing` и перенос возврата `Conflict` после проверок реверсов/суммы/`each` (`a8e5118fc202` `P2 #2, #3`).
- `InventoryPackageMatchEvaluator.cs:206-225,273` — замена `O(G×R)` сканирования `reservations` на однопроходный `pinnedByCanonical` (`bc7ae0a8cce7` `P2 #2`).
- `InventoryMatchingRepository.cs:215` — `&& item.InitialUnit == unit` в ветке `hasPackages` (`bc7ae0a8cce7` `P3 #4`).
- `BrewSessionUsageProjection.cs:875,997-1004` — запрет дубликатов `(BrewPlanId, PlanIngredientId)` с разными `ReservationId` (`c813b8c043a0` `P2 #2`).
- `BrewSessionUsageWriteRepository.ProjectionHistory.cs:256-260` — детерминированная сортировка `.OrderBy(r => r.UsageId)` при сборке `LegacyNotes` (`cb5b724527de` `P3`).
- `BrewSessionUsageWriteRepository.Preview.cs:83-87` — сохранение `clar.ResolvedChoicePrefix` при legacy `TargetAffectedPlanId` (`dd01b5d503dc` `P2-1`).
- `BrewSessionUsageAuditSnapshots.cs:311-330` — для v2 `associationPreview`: проверка `pkgName == usage.OriginalName`, `occurredAt == usage.OccurredAt` и запрет недопустимых `txKind` (`BrewUsage`, `Receipt`, `Purchase`, `Return`) (`01b8c0bf807d` `P2-3`).
- `scripts/verify-persistence.ps1:143-157` — сохранение `missingPassingProofTables` при читаемом, но упавшем round-trip TRX (`796805aee532` `P2`).
- `BrewMeasurementNumericTests.cs:199` — точная проверка `UnavailableReason == "CorrectedValueOutOfNumericRange"` (`32b2e8fd15b9` `P3 #2`).
- `BrewActualResultWriterMissingCodesTests.cs:84` — передача `expectedCodes.ToArray()` вместо исходного массива (`502beb8dc8df` `P3`).
- `BrewActualResultBoilInputTests.cs:184-203` — точная сверка `(UsageId, UsageRevisionId)` вместо только `.Count` (`65feff4501ad` inherited).
- `BrewSessionForecastOptionsTests.cs:210` — `"FineDry"` → `"DryBasis"` (соответствие DB CHECK) (`210c536cfd54` `P2`).
- `BrewSessionUsageIngredientIdentityTests.cs:356,436` — `"Weight"` → `"MassFraction"` (соответствие DB CHECK) (`2a30be59c878` `P2`).

### 6.2 Спорные, рисковые, контрактные и тестовые пункты из 32 новых ревью для Codex

**Прогноз / планы / хмель (пересекаются с WIP `P2-FORECAST-VOLUME` `#11` или `BrewPlanAdaptationQueries.cs`):**
- `2cdc3d440fbe` `P2 #1` — контроль `TargetVolumeNotPositiveAfterLoss` (уже в незакоммиченном WIP `#11`).
- `2cdc3d440fbe` `P2 #2` — `AbvBasis` называет расчётный OG `"measured"` и поведение при только измеренной FG (`BrewRecipeAndBatchCalculator.cs:1967,3975-3985`).
- `2cdc3d440fbe` `P2 #3` — `MoisturePercent` и сортировка ревизий словаря для `DryBasis` (к `#12`).
- `2cdc3d440fbe` `P3 #1` — разделение плановых и фактических времени/температуры хмеля (к `#10`).
- `1b936fc63840` `P2-1` — не округлять дробную дозировку при `hasScalingError == true` (`BrewPlanAdaptationQueries.cs:352-363,409,535-538,1603-1613`).
- `1b936fc63840` `P2-2` — неизвестное whirlpool-время не должно молча давать `0 IBU` (`BrewPlanAdaptationQueries.cs`, `RecipePreviewQueries.cs`).
- `1b936fc63840` `P2-3` — явный target efficiency обнуляется до `ScaleRecipe` при `source efficiency == null` (`BrewPlanAdaptationQueries.cs:309-318`).
- `1b936fc63840` `P3-1` — `TargetId` диагностики (`ing-{i}` vs GUID).

**Учёт расхода и резервов (`BRE-04` / `BRE-05` / `BRE-06`):**
- `01b8c0bf807d` `P2-2` / `P3-2` — привязка `inventoryTransactionId`/`usage.amount` в `TryReadAssociationPreview` и замена `NumberStyles.Number` на строгий invariant decimal.
- `1b9858c009cd` `P2-1` / `P3-1` / `P3-2` — `explicitPlanLineDetach` при `Void` с `planIngredientId: null`; жизненный цикл `JsonDocument` у tracked `BrewEventRow.Metadata`; дедуп JSON writers.
- `24c5858c6159` `P2` / `dd01b5d503dc` `P2-2` — проверка истечения confirmation **после** скрытого `SaveCoreAsync` внутри `EfUnitOfWork.CommitAsync` (требуется pre-commit hook на `IUnitOfWorkTransaction`).
- `4f05b70e47c8` `P2` / `c813b8c043a0` `P3 #3` — внутренняя валидация `numeric(18,6)` / scale-6 в `BrewSessionUsageProjection` и `ApplyProjection`.
- `a8e5118fc202` `P2 #1` — архивная пустая упаковка проходит preview для `Associate`, но падает на confirmation.
- `c813b8c043a0` `P2 #1` — снижение пула своей выбранной строки может классифицироваться как `SiblingReduction` (`ApplyScopeCuts`).
- `c813b8c043a0` `P3 #4` / `bc7ae0a8cce7` out-of-allowlist — расхождение формулы пула (`max(0, pkg - pinned)` vs `max(0, totalPhysical - pinned - unbound)`) между matching, waste и usage projection.
- `bc7ae0a8cce7` `P2 #1` — архивированный pinned-резерв снижает `PhysicalBackingShortfallAmount` соседней канонической строки (`BrewPlanReservationReadRepository.cs:236-294,405-425`).
- `cb5b724527de` `P2 #1/#2` — архивный исторический pin блокирует терминальный расход по другой упаковке; проверка `FulfilledDelta` и идентичности события при восстановлении legacy-привязки.
- `dd01b5d503dc` `P2-3` — сверка `StockEffect`-аллокаций с `InventoryTransactionRow` (знак, сумма, упаковка, single-use).
- `78e747457055` `P3` — порядок ошибок для явного `PlanIngredientId` vs `Unit`/`Amount` (и мелкий рефактор `CreatePlanLineChoiceResult`).
- `7b608e110f0b` `P2 #2` — проверка `pi.Unit == package.InitialUnit` в `PlanIngredientExistsAsync`.
- `7b608e110f0b` `P2 #1` / `P3 #6` — `package_swap` покрытие в `BrewSessionSlice7BDatabaseTests.cs` и регистрация `sessions.forecast`/`sessions.timeline` в `get-test-scenarios.json`.
- `c09bf88ca250` `P2 #2` / `P2 #3` / `P3 #6` — выбор donor-строки среди 2+ соседних строк; перепроверка закрытия `563514cdb410`/`a6ef7a050364`; общий helper усечения UTC до микросекунд.
- Рефакторинг (не баги): `2a30be59c878` `P3`, `a8e5118fc202` `P3 #4`, `cb5b724527de` `P3`, `dd01b5d503dc` `P3-1`, `4f05b70e47c8` `P3`, `bc7ae0a8cce7` `P3 #3`.

**`ActualResult`, измерения, UoW и `CommitCleanup`:**
- `406cd18d34bf` `P2` — кросс-проверка OG `DerivedExtractBrix` vs FG `OriginalExtractRevisionId`/`OriginalExtractBrix` (конфликтует с текущим тестом `BrewActualResultCommandReplayIntegrityTests.cs:572-669`).
- `406cd18d34bf` `P3` — неразличимость пустого `schemaVersion: 2 -> 1` (и дедуп списка полей сравнения поправок).
- `502beb8dc8df` inherited — защитная копия `snapshot.MissingInputCodes` на возврате из `StageAsync`.
- `32b2e8fd15b9` `P3 #1` — два прохода по спискам решений в preview.
- `7cb835dc141e` `P2 #1/#2/#3`, `P3 #4` — гонка `commitTask.IsCompleted` при timeout, поздний `Dispose`/`DisposeAsync` после `CommitCleanup`, замена `16 Task.Yield()` на детерминированный сигнал, неопределённый `[Collection("PersistenceDiagnostics")]`.
- `b8bf5871f224` `P2 #1` / `dccdffa401bd` `P2` — поведение `HasPendingChanges` и записи `CurrentRevisionId` при `AutoDetectChangesEnabled = false`.
- `dccdffa401bd` `P3` — унификация pending-change guard между 4 репозиториями.

**Runner-скрипты и политика (`796805aee532`, `1f6334614242`):**
- `796805aee532` `P2` — сверка счётчиков TRX и строк `UnitTestResult` в `scripts/TestRunEvidence.ps1`.
- `1f6334614242` `P2-1/#2` — уточнение `AGENTS.md:45-46` (RED vs PASS) и `docs/agent-file-protocol.md:142-147` vs `:209-212` (автономное vs внешнее ожидание).

**Тестовые усиления (не production-баги, для отдельного прохода с Codex):**
- `01b8c0bf807d` `P3-1` (независимая frozen v1 JSON фикстура), `1b9858c009cd` `P2-2/#3` (сброс `BrewEventRow` при rollback и доп. ассерты `PackageSwap`), `210c536cfd54` `P2`/`P3` (раздельные override и сброс `SpyRecipeCalculator`), `2a30be59c878` `P2` (seeded foreign line и isolated AA-null swap), `2ae179007e86` `P2`/`P3` (мутация `outcome.MeasurementRevisionId` и раздельная проверка `\nFROM\n`), `3749e19b73d0` `P3 #1/#2` (active vs void event observer и ключи `MaterializationCounts`), `406cd18d34bf` `P3` (literal v1 JSON), `4f05b70e47c8` `P3` (счётчик enumerations + mixed tracker), `502beb8dc8df` `P2` (тест `MissingInputCodes` с выбранной OG), `78e747457055` `P2`/`P3` (порядок confirmation prompts и seeded foreign line), `796805aee532` `P3` (изоляция синтетических ошибок TRX и дедуп helper), `a8e5118fc202` `P3 #5` (stale version для `VerifySessionNotStaleAsync`), `b8bf5871f224` `P2 #2/#3`, `P3 #4` (tracking waste fixture, `SaveChangesAsync == 0`, dedup `SuppressOpenDbConnection`), `c26831f558b0` `P2 #1/#2`, `P3 #3` (честный rollback snapshot, non-empty auto-recalc inputs, seeded foreign step на `Clear`), `cb5b724527de` `P2` (тест положительного pinned other-plan), `dccdffa401bd` `P3` (свежая мутация на каждую команду), `dd01b5d503dc` `P2-4` (restore snapshot в фейке при expiry rollback).

**Документация (`DOC_ONLY`):**
- `2cdc3d440fbe` `P3 #2`, `30e8a1fcb38f` `P2`/`P3`, `375fbcfa829d` (note), `502beb8dc8df` `P3` (`actual-results.md:63`), `65feff4501ad` `P3`, `7b608e110f0b` `P2 #3`, `af42972ecbc2` `P2 #2`, `c09bf88ca250` `P2 #1`/`P3 #5`, `f808d526ac18` `P2`/`P3 #1`/`P3 #2`.
