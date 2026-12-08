# Оборудование: занятость и подбор под план

Статус на 2026-12-08: Application (`IEquipmentOccupancyQueries`, `IEquipmentMatchingQueries`) и Infrastructure (`EquipmentOccupancyRepository`, `EquipmentMatchingRepository`) реализованы и покрыты модульными, репозиторными и `ToQueryString()` EF Core/Npgsql тестами; целевые PostgreSQL GET-проверки отложены (таблицы `brew_equipment_use` / `brew_session` для сценариев занятости не включены в активный GET-профиль). Карточки описывают будущие AI-инструменты; runtime-адаптеры ещё не реализованы.

Основание:
- [Дизайн-спецификация](../../superpowers/specs/2026-12-08-equipment-commands-occupancy-matching-design.md)
- [План реализации](../../superpowers/plans/2026-12-08-equipment-commands-occupancy-matching.md)
- Контракты: `server/src/BrewBotApp.Application/Equipment/`

## Общие границы и доверенный контекст

- Оба инструмента требуют аутентифицированного доверенного актора (`IApplicationActorContext.UserId != Guid.Empty`). Аргумент `userId` никогда не передаётся; доступ строго ограничен записями текущего владельца (`IQueryAccessService.CheckAccess`).
- Отдельные read grants не требуются; инструменты доступны только для чтения без побочных эффектов (`AsNoTracking()`, 0 изменений в БД).
- `CancellationToken` проверяется первым (`OperationCanceledException` до обращения к актору и БД), затем аутентификация (`AuthenticationRequired`), затем `query == null` -> `InvalidRequest("query")` и валидация параметров.

---

## equipment_list_occupancy

**Область:** equipment. **Когда вызывать:** пользователь спрашивает, в каком ферментере сейчас пиво или какое оборудование занято активными варками.

**Application:** [IEquipmentOccupancyQueries.ListOccupancyAsync](../../../server/src/BrewBotApp.Application/Equipment/Queries/IEquipmentOccupancyQueries.cs) принимает [EquipmentOccupancyQuery](../../../server/src/BrewBotApp.Application/Equipment/Models/Queries/EquipmentOccupancyQuery.cs) и `CancellationToken`; возвращает `QueryResult<EquipmentOccupancyPage>`.

**Проектное описание для модели:**
«Получить постраничный список открытых интервалов занятости оборудования текущего пользователя (`EndedAt == null`), включая связанные сессии варки и роли».

**Аргументы:**

| Аргумент | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `equipmentId` | string (Guid)? | Необязательный. Если задан, не может быть `Guid.Empty`. |
| `kind` | string? | Необязательный. Закрытый словарь: `Kettle`, `Fermenter`, `Mill`, `Chiller`, `TemperatureController`, `MeasuringDevice`, `Other`. |
| `includeArchivedEquipment` | bool | Необязательный, по умолчанию `true`, чтобы не скрывать архивное оборудование с незакрытой варкой. |
| `offset` | int | Необязательный, по умолчанию `0` (`>= 0`). |
| `limit` | int | Необязательный, по умолчанию `50` (`1..200`). |

**Ошибки:** `AuthenticationRequired`, `InvalidRequest` (`query`, `Offset`, `Limit`, `EquipmentId`, `Kind`).

**Бюджет и сортировка:** `<= 2 SELECT` (подсчёт `TotalRows` и страница). Сортировка `StartedAt ASC, EquipmentUseId ASC`.

**Успешный ответ ([EquipmentOccupancyPage](../../../server/src/BrewBotApp.Application/Equipment/Models/Results/EquipmentOccupancyPage.cs)):**
- `Query`: нормализованный `EquipmentOccupancyQuery`.
- `Items`: список [EquipmentOccupancyItem](../../../server/src/BrewBotApp.Application/Equipment/Models/Results/EquipmentOccupancyItem.cs): `EquipmentUseId`, `EquipmentId`, `EquipmentName`, `EquipmentKind`, `OperationalStatus`, `EquipmentArchivedAt`, `BrewSessionId`, `BrewPlanId`, `BrewSessionName`, `BrewSessionStatus`, `Role`, `StartedAt`.
- `TotalRows`: общее количество совпадений до пагинации; `HasMore`: `(long)Offset + Items.Count < TotalRows`.

**Пример:**
```json
{
  "kind": "Fermenter",
  "includeArchivedEquipment": true,
  "offset": 0,
  "limit": 20
}
```

---

## equipment_match_for_plan

**Область:** equipment. **Когда вызывать:** нужно подобрать и ранжировать активное оборудование пользователя под целевые объёмы или минимальную мощность нагрева будущего плана варки.

**Application:** [IEquipmentMatchingQueries.MatchEquipmentAsync](../../../server/src/BrewBotApp.Application/Equipment/Queries/IEquipmentMatchingQueries.cs) принимает [EquipmentMatchQuery](../../../server/src/BrewBotApp.Application/Equipment/Models/Queries/EquipmentMatchQuery.cs) и `CancellationToken`; возвращает `QueryResult<EquipmentMatchResult>`.

**Проектное описание для модели:**
«Оценить пригодность активного оборудования пользователя под требуемые объёмы затора/кипячения/брожения и/или минимальную мощность нагрева, вернув отсортированный список с предупреждениями о занятости, неизвестных ограничениях и статусе».

**Аргументы:**

| Аргумент | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `kind` | string? | Необязательный. Закрытый словарь `Kind`. |
| `mashTotalVolumeWithGrainMl` | decimal? | Необязательный. Объём затора с солодом в мл (`>= 0`, до 6 знаков). |
| `preBoilMl` | decimal? | Необязательный. Объём до кипячения в мл (`>= 0`, до 6 знаков). |
| `postBoilHotMl` | decimal? | Необязательный. Горячий объём после кипячения в мл (`>= 0`, до 6 знаков). |
| `postBoilMl` | decimal? | Необязательный. Охлаждённый объём после кипячения в мл (`>= 0`, до 6 знаков). |
| `intoFermenterMl` | decimal? | Необязательный. Объём в ферментер в мл (`>= 0`, до 6 знаков). |
| `minimumPowerWatts` | int? | Необязательный. Минимальная мощность в Ваттах (`>= 1`). |
| `includeUnserviceable` | bool | Необязательный, по умолчанию `true`. При `false` исключает `Faulty` и `Maintenance` в SQL. |

Хотя бы одна объёмная контрольная точка или `minimumPowerWatts` обязательны (`query` -> `InvalidRequest`).

**Ошибки:** `AuthenticationRequired`, `InvalidRequest` (`query`, `Kind`, `MashTotalVolumeWithGrainMl`, `PreBoilMl`, `PostBoilHotMl`, `PostBoilMl`, `IntoFermenterMl`, `MinimumPowerWatts`).

**Бюджет:** `<= 2 SELECT` (активное оборудование + активные мощности, затем открытые интервалы занятости для выбранных ID).

**Правила оценки, пригодность и ответы ([EquipmentMatchResult](../../../server/src/BrewBotApp.Application/Equipment/Models/Results/EquipmentMatchResult.cs)):**
- `Query`: нормализованный `EquipmentMatchQuery`.
- `Candidates`: ранжированный список [EquipmentMatchCandidate](../../../server/src/BrewBotApp.Application/Equipment/Models/Results/EquipmentMatchCandidate.cs):
  - `Equipment` (`EquipmentSummary`), `BoilOffMlPerHour`, `Powers` (`EquipmentPower[]`), `ActiveOccupancies` (`EquipmentOccupancySummary[]`).
  - `Suitability` (`EquipmentMatchSuitability`): `Suitable`, `SuitableWithWarnings`, `ExceedsLimits`, `Unserviceable`.
  - `HasUnknownLimits` (`bool`), `HasUnknownPower` (`bool`).
  - `Violations` (`EquipmentMatchViolation[]`: `Code`, `Checkpoint`, `ActualValue`, `LimitValue`, `DeltaValue`, `Unit`, `Message`).
  - `Warnings` (`string[]`).
- **Разделение по типам:** для `Fermenter` оценивается только `IntoFermenterMl` (`FermentationMaxMl ?? WorkingMaxMl ?? CapacityMl`), а запросы без `IntoFermenterMl` дают `UnknownEquipmentLimits`. Для прочего оборудования оцениваются заторные/варочные точки (`WorkingMaxMl ?? CapacityMl`), а `IntoFermenterMl` применяется при наличии `FermentationMaxMl` или при отсутствии варочных/заторных точек в запросе.
- Неизвестные лимиты и мощности (`HasUnknownLimits`, `HasUnknownPower`) не блокируют подбор (§34 спецификации) и переводят кандидата в `SuitableWithWarnings`.
- `OperationalStatus == "Unknown"` не считается `Serviceable` (`SuitableWithWarnings`). Занятое оборудование (`ActiveOccupancies.Count > 0`) также не блокируется (`SuitableWithWarnings`).
- Превышение `WorkingRecommendedMl` (при допустимом `WorkingMaxMl`) даёт мягкое предупреждение `KettleRecommendedVolumeExceeded`, не жёсткое нарушение.
- Префиксы кодов в `Warnings`: `EquipmentFaulty:`, `EquipmentInMaintenance:`, `OperationalStatusUnknown:`, `EquipmentOccupied:`, `UnknownEquipmentLimits:`, `InconsistentEquipmentLimits:`, `UnknownPowerLevels:`, `KettleRecommendedVolumeExceeded:`.
- Коды жёстких нарушений в `Violations`: `KettleCapacityExceeded`, `KettleBelowMinimumWorkingVolume`, `MashTunCapacityExceeded`, `FermenterCapacityExceeded` (`"ml"`), `InsufficientHeatingPower` (`"W"`).

**Порядок ранжирования:**
1. `Suitability` (`Suitable` -> `SuitableWithWarnings` -> `ExceedsLimits` -> `Unserviceable`)
2. Свободно ли оборудование (`ActiveOccupancies.Count == 0` раньше занятых)
3. Подтверждена ли исправность (`OperationalStatus == "Serviceable"`)
4. Полнота известных лимитов (`!HasUnknownLimits && !HasUnknownPower`)
5. `Name` (`OrdinalIgnoreCase`), затем `EquipmentId ASC`.

**Пример:**
```json
{
  "kind": "Kettle",
  "preBoilMl": 28000,
  "minimumPowerWatts": 2000,
  "includeUnserviceable": true
}
```
