# Подбор пригодных упаковок и замен под потребность (`inventory_match_packages`)

Описание проектного (будущего) tool-контракта для ранжирования упаковок склада под потребность рецепта или варки с учётом вскрытия, срока годности, активных резервов, пересчёта замен (альфа-кислота/экстрактивность) и альтернативных канонических ингредиентов (`INV-15`).

> [!NOTE]
> Реализован Application- и Infrastructure-слой (`IInventoryMatchingQueries.MatchPackagesAsync`). Модульные тесты и целевые PostgreSQL `GET`-проверки (`inventory.matching` для одного `Canonical` без загрузки тегов) пройдены. Проверка `canonical_ingredient_tag` / `ingredient_tag` и `user_settings` на живой PostgreSQL-БД ожидает обновления профиля фикстур `GET`-тестов (покрыта модульными и репозиторными тестами). Runtime AI/API-адаптер ещё не реализован; сценарий описан как будущий tool.

## inventory_match_packages

- **Область:** Склад (`Inventory`)
- **Application-метод:** [`IInventoryMatchingQueries.MatchPackagesAsync`](../../../server/src/BrewBotApp.Application/Inventory/Matching/IInventoryMatchingQueries.cs)
- **Вход:** [`InventoryPackageMatchQuery`](../../../server/src/BrewBotApp.Application/Inventory/Models/Queries/InventoryPackageMatchQuery.cs)
- **Результат:** `Task<QueryResult<`[`InventoryPackageMatchResult`](../../../server/src/BrewBotApp.Application/Inventory/Models/Results/InventoryPackageMatchResult.cs)`>>`
- **Состояние адаптера:** Tool описан как будущий; адаптер не реализован.

### Аутентификация и права доступа

- Идентификатор владельца (`ownerId`) берётся только из доверенного серверного контекста `IQueryAccessService.CheckAccess`; tool никогда не принимает и не переопределяет `UserId`.
- При `UserId == Guid.Empty` возвращается `QueryFailureKind.AuthenticationRequired`.
- Запрос строго read-only (`AsNoTracking`), не резервирует и не списывает склад.

### Когда вызывать

Вызывать для подбора конкретных упаковок (или кандидатов замены) под требуемое количество канонического ингредиента в рецепте, плане или варке:
- Сначала всегда оцениваются неархивные непустые упаковки **того же `CanonicalIngredientId`** в той же единице (`g`, `ml`, `each`). Активные канонические резервы в той же единице запрашиваются и учитываются в `SameCanonicalReservedAmount`, даже если подходящих упаковок нет (`SameCanonicalPackages` пуст). По единому правилу пула (решение 2026-12-23) свободный непросроченный пул равен `max(0, сумма физического годного остатка − сумма активных закреплённых резервов по годным (непросроченным на AsOfDate) неархивным упаковкам, включая нулевой остаток − сумма активных незакреплённых резервов)` без двойного счёта; на конкретной годной упаковке доступность без влияния на резервы равна `min(max(0, CurrentAmount − PinnedOnPackage), FreeUsableAmount)`. Неархивные непросроченные упаковки с нулевым остатком не выдаются кандидатами, но их активные закреплённые резервы уменьшают общий пул; просроченные упаковки (`BestBefore < AsOfDate`, в том числе с нулевым остатком) не уменьшают годный пул, а закреплённые резервы относятся строго к фактическому `CanonicalIngredientId` своей упаковки. Аналогичное правило пула применяется к группам альтернативных `Canonical`.
- Просроченные упаковки (`BestBefore < AsOfDate`) **никогда не выбираются автоматически**; они возвращаются отдельно в `ExpiredSameCanonicalPackages` с предупреждением.
- Альтернативные активные канонические ингредиенты того же `Kind` (по иерархии `ParentId` и общим тегам `CanonicalIngredientTag`) подбираются автоматически при нехватке свободного непросроченного запаса того же `Canonical` (когда `IncludeSubstitutes == null`) или всегда при `IncludeSubstitutes == true`, и отключаются при `IncludeSubstitutes == false`.

### Входные параметры (`InventoryPackageMatchQuery`)

| Поле | Тип | По умолчанию | Правила валидации |
| --- | --- | --- | --- |
| `CanonicalIngredientId` | `Guid` | обязательный | `!= Guid.Empty`. Неизвестный ID -> `QueryFailureKind.NotFound`. |
| `RequiredAmount` | `decimal` | обязательный | В `(0, 999999999999.999999]` (округление до 6 знаков `MidpointRounding.AwayFromZero`). Для `each` допускаются только целые числа. |
| `Unit` | `string` | обязательный | Без учёта регистра: `"g"`, `"ml"`, `"each"`. |
| `AsOfDate` | `DateOnly?` | `null` | При `null` берётся локальная дата владельца по `UserSettings.TimeZone` (fallback UTC). |
| `IncludeSubstitutes` | `bool?` | `null` | `null` — автоматически при нехватке свободного запаса; `true` — всегда включать; `false` — никогда не искать альтернативные `Canonical`. |
| `MaxSubstitutes` | `int` | `10` | В `[0, 50]`. |
| `ReferenceProperties` | `InventoryMatchReferenceProperties?` | `null` | Необязательные свойства рецепта (`AlphaAcidPercent`, `Form`, `ExtractPercent`/`ExtractBasis`, `MoisturePercent`, `ColorEbc`, `ConcentrationPercent`/`ConcentrationBasis`, `DensityGPerMl`, `GrainState`, `BoilTime`, `BatchVolumeMl`, `BoilGravitySg`). |

### Правила ранжирования, пересчёта и выбора (`SelectionOutcome`)

1. **Ранжирование того же `Canonical`:** открытые непросроченные (`PackageState == "Open"`) -> ближайший известный `BestBefore ASC` -> более ранняя `OpenedOn ASC` -> `CreatedAt ASC` -> `Id ASC`.
2. **Пересчёт замен (`IBrewRecipeAndBatchCalculator`):**
   - Для `Hop` в `g`: при наличии `AlphaAcidPercent` у рецепта и упаковки (и при необходимости `Form` / `BoilTime` / `BatchVolumeMl` / `BoilGravitySg`) вызывает `SubstituteHop` (`hop_substitution_ibu_preserving`). Если `AlphaAcidPercent` отсутствует в рецепте -> `UnavailableMissingReference`; если отсутствует у упаковки -> `UnavailableMissingCandidateProperty` (без подмены догадкой).
   - Для `Malt`/`Adjunct` в `g`: при наличии `ExtractPercent` и известного `ExtractBasis` (`AsIs` или `DryBasis`) вызывает `SubstituteFermentable` (`fermentable_substitution_extract_preserving`).
3. **Итог `SelectionOutcome`:**
   - `AutoSelected` — свойства совпадают (или упаковка одна без пересчёта количества), одна непросроченная упаковка физически покрывает потребность; если затрагивается чужой резерв, `RequiresReservationConfirmation == true`.
   - `SplitConfirmationRequired` — свойства совпадают, суммарного непросроченного запаса хватает, но одной верхней упаковки недостаточно.
   - `ChoiceRequired` — у упаковок отличаются свойства, пересчёт изменил требуемую массу (`EffectiveRequiredAmount != RequiredAmount`) или пересчёт невозможен из-за неизвестного свойства упаковки.
   - `InsufficientPhysicalStock` — есть годные упаковки, но физического запаса недостаточно для всех вариантов.
   - `NoUsableStock` — нет ни одной непросроченной упаковки с ненулевым остатком.
   - **Форма хмеля (`Hop.Form`):** распознанные алиасы (через общий парсер `Pellet`/`Plug`/`WholeLeaf`) считаются эквивалентными в `Differences` и при сравнении упаковок одного `Canonical` (`HasDifferingSameCanonicalProperties` / `AutoSelected`); исходные строки `Form` сохраняются. Различные формы (включая `Plug` vs `Pellet`), неизвестные/пустые значения и не-хмель сравниваются как раньше.
4. **Альтернативные `Canonical` (`Substitutes`):** ранжируются по уровню родства `HierarchyDescendant` (0) -> `HierarchySibling` (1) -> `HierarchyParent` (2) -> `SharedTags` (3), далее по числу общих тегов, полному свободному покрытию, свободному остатку, имени и ID.

### Ошибки (`QueryError`)

| `QueryFailureKind` | `Field` | Когда возникает |
| --- | --- | --- |
| `AuthenticationRequired` | `null` | `UserId == Guid.Empty`. |
| `InvalidRequest` | `"query"`, `"CanonicalIngredientId"`, `"RequiredAmount"`, `"Unit"`, `"MaxSubstitutes"`, `"ReferenceProperties.<Field>"` | Некорректные параметры, дробное количество для `each`, неверный диапазон или отсутствующий базис при заданном проценте. |
| `NotFound` | `"CanonicalIngredientId"` | Канонический ингредиент с таким ID не найден. |

### Пример вызова и результата

Запрос (`InventoryPackageMatchQuery` — пример B, Magnum 20 г @ 12% AA при наличии 14.5% AA на складе):

```json
{
  "canonicalIngredientId": "a3f8a466-d783-3e31-a227-821451c569c5",
  "requiredAmount": 20,
  "unit": "g",
  "asOfDate": "2026-12-01",
  "referenceProperties": {
    "alphaAcidPercent": 12.0
  }
}
```

Результат (`InventoryPackageMatchResult`, сокращённо):

```json
{
  "targetCanonicalIngredientId": "a3f8a466-d783-3e31-a227-821451c569c5",
  "targetCanonicalName": "Magnum",
  "targetIngredientKind": "Hop",
  "requiredAmount": 20,
  "unit": "g",
  "asOfDate": "2026-12-01",
  "selectionOutcome": "ChoiceRequired",
  "recommendedPackageId": "00000003-0000-0000-0000-000000000004",
  "requiresReservationConfirmation": false,
  "sameCanonicalUsablePhysicalAmount": 100,
  "sameCanonicalReservedAmount": 0,
  "sameCanonicalFreeUsableAmount": 100,
  "sameCanonicalPackages": [
    {
      "effectiveRequiredAmount": 16.55,
      "coversRequiredPhysically": true,
      "wouldAffectOtherReservations": false,
      "adjustment": {
        "status": "Calculated",
        "adjustedAmount": 16.55,
        "unit": "g",
        "massRatio": 0.8276,
        "formulaKey": "hop_substitution_ibu_preserving",
        "formulaVersion": "1.0.0"
      }
    }
  ],
  "substitutesEvaluated": false,
  "substitutes": []
}
```

### Связанные сценарии

- [canonical_search_ingredients](../canonical/ingredient-search.md#canonical_search_ingredients) — поиск `CanonicalIngredientId` перед подбором.
- [inventory_list_freshness_alerts](freshness-alerts.md#inventory_list_freshness_alerts) — обзор открытых, просроченных и смолотых упаковок.
- [inventory_list_active_reservations](packages-reservations.md#inventory_list_active_reservations) — просмотр действующих резервов планов.
