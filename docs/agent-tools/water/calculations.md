# Вода: расчёты объёмов, сравнения со стилем, солей и прогноза pH (`WAT-06`–`WAT-09`)

Статус на 2026-12-08: Application (`IWaterCalculationQueries`) и Infrastructure (`WaterCalculationReadRepository`) реализованы и покрыты модульными, SQL-трансляционными и целевыми persistent GET тестами (`water_calculation.volumes`, `water_calculation.style_compare`, `water_calculation.salts`, `water_calculation.mash_ph`). Все сценарии являются расчётами/превью без записи изменений в БД. Карточки описывают будущие AI-инструменты; runtime-адаптеры ещё не реализованы.

Основание:
- [Дизайн-спецификация](../../superpowers/specs/2026-12-08-water-profiles-and-calculations-design.md)
- [План реализации](../../superpowers/plans/2026-12-08-water-profiles-and-calculations.md)
- Контракты: `server/src/BrewBotApp.Application/WaterChemistry/` и `server/src/BrewBotApp.BrewingCalculations/`

## Выбор инструмента

| Запрос | Tool | Назначение |
| --- | --- | --- |
| «Сколько нужно заторной и промывочной воды на 20 л?» | [water_calculate_volumes](#water_calculate_volumes) | Рассчитать объёмы заторной и промывочной воды под план/оборудование (без требования знать ионы) |
| «Сравни мою воду (или воду с солями) со стилем IPA» | [water_compare_with_style](#water_compare_with_style) | Сравнить состав воды с диапазонами `BeerStyle` или явными целевыми диапазонами |
| «Подбери солевые добавки с учётом моих остатков на складе» | [water_calculate_salt_additions](#water_calculate_salt_additions) | Подобрать дозы солей под целевой диапазон с опциональным учётом свободного склада |
| «Какой pH затора получится?» | [water_predict_mash_ph](#water_predict_mash_ph) | Спрогнозировать комнатный pH затора (~20 °C) по воде, объёму и засыпи |

## Общие границы и доверенный контекст

- Все сценарии требуют аутентифицированного доверенного актора (`IApplicationActorContext.UserId != Guid.Empty`). Аргумент `userId` никогда не передаётся инструменту.
- Все 4 метода не выполняют записей в БД (чистые расчёты/превью; разрешены в viewer). При чтении `BrewPlan`, `Equipment` и `WaterProfile` строго проверяется владение `UserId == ownerId`.
- Объёмы передаются в `ml`, массы в `g`, время кипячения — `TimeSpan`, концентрации ионов в `ppm`, `pH` — `[0, 14]`.
- `null` означает неизвестное или неприменимое значение и никогда не подменяется синтетическим профилем воды или характеристиками солода.
- Если входные данные недостаточны (например, неизвестна химия воды или отсутствует DI pH солода), возвращается `QueryResult.IsSuccess == true` с `Calculation.Status = Unavailable` (или `Partial`) и структурированными `MissingInputs` / `Errors` из `CalculationResult<T>`.

---

## water_calculate_volumes

**Область:** water / calculations. **Когда вызывать:** пользователь просит рассчитать объёмы заторной и промывочной воды под параметры или сохранённый план/оборудование. Не требует известной химии воды.

**Application:** [IWaterCalculationQueries.CalculateWaterVolumesAsync](../../../server/src/BrewBotApp.Application/WaterChemistry/Queries/IWaterCalculationQueries.cs) принимает [WaterVolumeCalculationQuery](../../../server/src/BrewBotApp.Application/WaterChemistry/Models/Queries/WaterVolumeCalculationQuery.cs) и `CancellationToken`; возвращает `QueryResult<WaterVolumeCalculationResult>`.

**Аргументы:**

| Аргумент | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `brewPlanId` | uuid? | Необязательный (`!= Guid.Empty`). Подгружает `TargetVolumeMl`, `TargetVolumeBasis`, снимки оборудования/выкипания, длительность кипячения (из корневых шагов `BrewPlanStep` с упоминанием кипячения/`boil`/`кип` в названии или описании, либо `Timed`-шагов на этапе `Boil`) и массу зерна (`Malt` + `Adjunct` на этапе `Mash` в `g`; не-граммовые позиции попадают в `SkippedNonMassGrainNames`). |
| `equipmentId` | uuid? | Необязательный (`!= Guid.Empty`). Подгружает рабочие лимиты и `BoilOffMlPerHour` активного оборудования (для `Kind == "Fermenter"` не подменяет лимиты котла/затора и `BoilOffMlPerHour`, используя только лимит брожения; аналогично план с единственным снимком `Fermenter` не имитирует котёл). |
| `targetCheckpoint` | VolumeCheckpoint? | `PreBoil`, `PostBoil`, `IntoFermenter`, `Packaged`. По умолчанию берётся из плана или `IntoFermenter`. |
| `targetVolumeMl` | decimal? | Целевой объём (`ml`), переопределяет план. |
| `grainMassG` | decimal? | Масса засыпи (`g`), переопределяет план. |
| `waterToGrainRatioMlPerG`, `explicitMashWaterMl`, `maltAbsorptionMlPerG`, `boilDuration`, `boilOffMlPerHour`, `mashTunDeadspaceMl`, `hopAbsorptionMl`, `kettleTrubLossMl`, `fermenterTrubLossMl`, `thermalShrinkagePercent`, `heatingPowerWatts`, `heatingStartTempC`, `heatingTargetTempC`, `thermalEfficiencyPercent` | — | Необязательные параметры обратного водного баланса `ReverseWaterRequest`. |

**Ответ (`WaterVolumeCalculationResult`):**
`BrewPlanId`, `PlanRevisionId`, `EquipmentId`, `ResolvedTargetCheckpoint`, `ResolvedTargetVolumeMl`, `ResolvedGrainMassG`, `SkippedNonMassGrainNames`, `Calculation` (`CalculationResult<BrewVolumeData>` с `TotalWaterMl`, `MashWaterMl`, `SpargeWaterMl`, `MashTotalVolumeWithGrainMl`, `GrainAbsorptionMl`, `BoilOffMl`, `EquipmentViolations`, `HeatingEstimate`).

**Ошибки:** `AuthenticationRequired`, `InvalidRequest` (`query`, `BrewPlanId`, `EquipmentId`, `TargetCheckpoint`), `NotFound` (`"BrewPlan"`, `"Equipment"`). Недостающие входы возвращаются внутри `Calculation.Status = Unavailable`.

**Пример:** `{ "brewPlanId": "<uuid>", "waterToGrainRatioMlPerG": 3.0 }` -> возвращает `MashWaterMl` и `SpargeWaterMl` в `ml`.

**Связанные сценарии:** [water_predict_mash_ph](#water_predict_mash_ph), [equipment_match_for_plan](../equipment/occupancy-matching.md#equipment_match_for_plan).

---

## water_compare_with_style

**Область:** water / calculations. **Когда вызывать:** нужно сравнить исходную (или предварительно обработанную солями/кислотами) воду с целевыми диапазонами стиля пива или пользовательскими диапазонами.

**Application:** [IWaterCalculationQueries.CompareWaterWithStyleAsync](../../../server/src/BrewBotApp.Application/WaterChemistry/Queries/IWaterCalculationQueries.cs) принимает [WaterStyleComparisonQuery](../../../server/src/BrewBotApp.Application/WaterChemistry/Models/Queries/WaterStyleComparisonQuery.cs) и `CancellationToken`; возвращает `QueryResult<WaterStyleComparisonResult>`.

**Аргументы:**

| Аргумент | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `waterProfileId` / `sourceProfile` | uuid? / WaterProfile? | Взаимоисключающие; при обоих заданных -> `InvalidRequest("SourceProfile")`. |
| `includeArchivedProfile` | bool | По умолчанию `false`. |
| `beerStyleId` / `targetRanges` | uuid? / TargetWaterProfileRanges? | Должен быть задан ровно один источник цели (при обоих -> `InvalidRequest("TargetRanges")`, при отсутствии обоих -> `InvalidRequest("BeerStyleId")`). |
| `includeInactiveStyle` | bool | По умолчанию `false`. |
| `waterVolumeMl` | decimal? | Объём воды (`ml`); обязателен при передаче `saltAdditions` или `acidAdditions`. |
| `saltAdditions`, `acidAdditions` | array? | Необязательные добавки для превью обработки перед сравнением со стилем. |

**Ответ (`WaterStyleComparisonResult`):**
`WaterProfileId`, `WaterProfileName`, `BeerStyleId`, `BeerStyleCode`, `BeerStyleName`, `EvaluatedSourceProfile`, `ResolvedTargetRanges`, `TreatmentPreview` (`CalculationResult<WaterAdjustmentData>?`), `Evaluation` (`CalculationResult<WaterStyleEvaluationData>` с оценкой каждого иона, `SulfateToChlorideRatio`, `BalanceStatus`, `AllTargetedIonsInRange`).

**Ошибки:** `AuthenticationRequired`, `InvalidRequest`, `NotFound` (`"WaterProfile"`, `"BeerStyle"`).

**Пример:** `{ "waterProfileId": "<uuid>", "beerStyleId": "<uuid>" }` -> возвращает `Evaluation` с отклонениями ионов и статусом `SO4:Cl`.

**Связанные сценарии:** [water_calculate_salt_additions](#water_calculate_salt_additions), [beer_style_get](../canonical/catalog-and-styles.md#beer_style_get).

---

## water_calculate_salt_additions

**Область:** water / calculations. **Когда вызывать:** пользователь просит рассчитать навески солей (CaSO4, CaCl2, MgSO4, NaHCO3, NaCl и др.) под стиль или диапазоны, при необходимости учитывая свободные остатки на складе.

**Application:** [IWaterCalculationQueries.CalculateSaltAdditionsAsync](../../../server/src/BrewBotApp.Application/WaterChemistry/Queries/IWaterCalculationQueries.cs) принимает [WaterSaltCalculationQuery](../../../server/src/BrewBotApp.Application/WaterChemistry/Models/Queries/WaterSaltCalculationQuery.cs) и `CancellationToken`; возвращает `QueryResult<WaterSaltCalculationResult>`.

**Аргументы:**

| Аргумент | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `waterVolumeMl` | decimal | Обязательный (`> 0` для расчёта; невалидный объём возвращает `Calculation.Status = InvalidInput`). |
| `stage` | WaterStage | `Mash` (по умолчанию) или `Sparge`. |
| `waterProfileId` / `sourceProfile` | uuid? / WaterProfile? | Взаимоисключающие. |
| `includeArchivedProfile` | bool | По умолчанию `false`. Разрешает выбор архивного `waterProfileId`. |
| `beerStyleId` / `targetRanges` | uuid? / TargetWaterProfileRanges? | Ровно один источник цели. |
| `includeInactiveStyle` | bool | По умолчанию `false`. Разрешает выбор неактивного `beerStyleId`. |
| `allowedSalts` | SaltType[]? | При `null` и `useInventoryStock = false` используются стандартные соли (`Gypsum`, `CalciumChlorideDihydrate`, `EpsomSalt`, `BakingSoda`, `TableSalt`); при `useInventoryStock = true` и `null` выбираются доступные на складе классифицированные соли. |
| `explicitMaxSaltMassesG` | map? | Явные верхние ограничения массы (`g`); при `useInventoryStock = true` комбинируются с остатком через `min(freeStock, explicitMax)`. |
| `useInventoryStock` | bool | По умолчанию `false`. При `true` учитываются только упаковки в `g`, вычитаются активные резервы (`InventoryItemId` и `CanonicalIngredientId`; канонические резервы при разделении одного `CanonicalIngredientId` между несколькими `SaltType` пропорционально распределяются по свободному остатку без двойного вычитания). |
| `includeExpiredStock` | bool | По умолчанию `false`. |
| `excludeBrewPlanId` | uuid? | План, чьи резервы не вычитаются из свободного остатка (например, при расчёте под этот же план). |
| `inventorySaltBindings` | binding[]? | Явные привязки `{ saltType, canonicalIngredientId | inventoryItemId }` (ровно один из ID, без дублей). Неоднозначный `CaCl2` без подтверждённой формы (`Dihydrate`/`Anhydrous` или `% w/w`) никогда не угадывается и попадает в `InventoryIssues` (`AmbiguousSaltForm`). |

**Ответ (`WaterSaltCalculationResult`):**
`WaterProfileId`, `WaterProfileName`, `BeerStyleId`, `BeerStyleCode`, `BeerStyleName`, `Stage`, `WaterVolumeMl`, `InventoryStockApplied`, `InventoryAvailability` (`TotalOnHandG`, `ReservedG`, `FreeAvailableG`, `PackageIds`), `InventoryIssues` (`AmbiguousSaltForm`, `NonGramUnit`, `ExpiredPackage`), `Calculation` (`CalculationResult<SaltDosageSolverData>`).

**Ошибки:** `AuthenticationRequired`, `InvalidRequest`, `NotFound` (`"WaterProfile"`, `"BeerStyle"`).

**Пример:** `{ "waterVolumeMl": 20000, "waterProfileId": "<uuid>", "beerStyleId": "<uuid>", "useInventoryStock": true }` -> возвращает дозы, ограниченные `FreeAvailableG`, и список `InventoryIssues`.

**Связанные сценарии:** [water_compare_with_style](#water_compare_with_style), [water_predict_mash_ph](#water_predict_mash_ph).

---

## water_predict_mash_ph

**Область:** water / calculations. **Когда вызывать:** пользователь хочет спрогнозировать pH затора (~20 °C) по составу воды, объёму, засыпи и планируемым солям/кислотам.

**Application:** [IWaterCalculationQueries.PredictMashPhAsync](../../../server/src/BrewBotApp.Application/WaterChemistry/Queries/IWaterCalculationQueries.cs) принимает [MashPhPredictionQuery](../../../server/src/BrewBotApp.Application/WaterChemistry/Models/Queries/MashPhPredictionQuery.cs) и `CancellationToken`; возвращает `QueryResult<MashPhPredictionResult>`.

**Аргументы:**

| Аргумент | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `brewPlanId` | uuid? | Необязательный (`!= Guid.Empty`). Подгружает `Mash` `BrewPlanWater` (объём и снимок ионов) и граммовые `Malt` строки плана (с `DistilledWaterPh = null` — пользователь/агент может передать явные `grains` со значениями DI pH). |
| `waterProfileId` / `sourceProfile` | uuid? / WaterProfile? | Взаимоисключающие; при задании переопределяют снимок воды плана. |
| `includeArchivedProfile` | bool | По умолчанию `false`. |
| `mashVolumeMl` | decimal? | Объём заторной воды (`ml`), переопределяет план. |
| `grains` | MashGrainPhInput[]? | Солода (`id`, `name`, `massG`, `distilledWaterPh`, `bufferingCapacityMeqPerKgPerPh`). |
| `mashSalts`, `mashAcids` | array? | Планируемые соли и кислоты в затор. |
| `defaultBufferingCapacityMeqPerKgPerPh` | decimal? | Явная политика буферизации `(0, 200]` `mEq/(kg*pH)`. |

**Ответ (`MashPhPredictionResult`):**
`BrewPlanId`, `PlanRevisionId`, `WaterProfileId`, `WaterProfileName`, `ResolvedMashVolumeMl`, `Calculation` (`CalculationResult<MashPhPredictionData>` с `PredictedMashPhRoomTemp`, `DistilledWaterMashPh`, `WaterAlkalinityShiftPh`, `TotalGrainBufferingMeqPerPh`, `ExcludedGrainIds`). При неизвестной воде или нехватке DI pH / объёма возвращается `Calculation.Status = Unavailable` (или `Partial`) с явными `MissingInputs`.

**Ошибки:** `AuthenticationRequired`, `InvalidRequest` (`query`, `BrewPlanId`, `WaterProfileId`, `SourceProfile`), `NotFound` (`"BrewPlan"`, `"WaterProfile"`).

**Пример:** `{ "waterProfileId": "<uuid>", "mashVolumeMl": 15000, "grains": [{ "id": "g1", "name": "Pilsner", "massG": 4500, "distilledWaterPh": 5.75 }], "defaultBufferingCapacityMeqPerKgPerPh": 45 }`.

**Связанные сценарии:** [water_calculate_salt_additions](#water_calculate_salt_additions), [water_calculate_mash_ph_correction](mash-ph-correction.md).
