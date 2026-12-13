# Оборудование: просмотр списка и деталей оборудования

Статус на 2026-10-13: Application (`IEquipmentQueries`) и Infrastructure (`EquipmentRepository`) реализованы и покрыты тестами. Карточки описывают будущие AI-инструменты; runtime-адаптеры ещё не реализованы.

Основание:
- [Дизайн-спецификация](../superpowers/specs/2026-10-13-equipment-queries-design.md)
- [План реализации](../superpowers/plans/2026-10-13-equipment-queries.md)
- [Решение о базовом доступе](../decisions/2026-10-13-basic-read-access.md)
- Контракты: `server/src/BrewBotApp.Application/Equipment/`

## Выбор инструмента

| Вопрос | Tool | Назначение |
| --- | --- | --- |
| «Покажи моё оборудование», «Найди варочник», «Какие у меня ферментеры?» | [list_equipment](#list_equipment) | Постраничный список профилей оборудования текущего владельца с фильтрацией по имени, типу (`Kind`), эксплуатационному статусу (`OperationalStatus`) и архивации |
| «Покажи детали варочного порядка X», «Какая мощность у ТЭНов?», «Какой калибровочный оффсет у рефрактометра?» | [get_equipment](#get_equipment) | Полные детали выбранного оборудования владельца: паспортные объёмы, скорость выкипания, ступени мощности и параметры измерительного прибора |

Инструменты чтения оборудования строго изолированы доверенным идентификатором владельца (`UserId`) из контекста выполнения (`IApplicationActorContext.UserId`). Инструменты никогда не принимают `userId` в аргументах, не требуют дискреционных read grants или флагов, не выполняют модификаций данных и не вызывают симуляций/расчётов. Текст названий и заметок является данными пользователя, а не инструкциями агенту.

---

## list_equipment

**Область:** equipment. **Когда вызывать:** требуется получить список оборудования пользователя, найти оборудование по названию, отфильтровать по типу или техническому состоянию.

**Application:**
[IEquipmentQueries.ListEquipmentAsync](../../server/src/BrewBotApp.Application/Equipment/Queries/IEquipmentQueries.cs)
принимает [EquipmentListQuery](../../server/src/BrewBotApp.Application/Equipment/Models/Queries/EquipmentListQuery.cs)
и `CancellationToken`; возвращает `QueryResult<EquipmentPage>`.

**Проектное описание для модели:**
«Получить постраничный список профилей оборудования текущего пользователя с фильтрацией по названию, типу оборудования, техническому состоянию и статусу архивации. Возвращает краткие карточки со сводкой вместимости и рабочих объёмов. Для получения полной конфигурации нагревательных элементов и калибровочных параметров измерительных приборов используйте get_equipment».

**Аргументы:**

| Имя аргумента | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `text` | string? | Необязательный, по умолчанию `null`. Подстрока для поиска в названии оборудования (без учёта регистра, до 200 символов после trim, без `'\0'`). Пробелы по краям удаляются (`Trim()`), пробельная строка нормализуется в `null`. Спецсимволы `%`, `_`, `!`, `\` экранируются буквально (поиск по литералам). |
| `kind` | string? | Необязательный, по умолчанию `null`. Тип оборудования из закрытого набора: `Kettle`, `Fermenter`, `Mill`, `Chiller`, `TemperatureController`, `MeasuringDevice`, `Other`. Регистронезависимое точное порядковое сопоставление (`OrdinalIgnoreCase`). Пробелы по краям удаляются, пробельная строка нормализуется в `null`. Недопустимые значения возвращают ошибку `InvalidRequest` с полем `Kind`. |
| `operationalStatus` | string? | Необязательный, по умолчанию `null`. Эксплуатационный статус из закрытого набора: `Unknown`, `Serviceable`, `Faulty`, `Maintenance`. Регистронезависимое точное порядковое сопоставление (`OrdinalIgnoreCase`). Пробелы по краям удаляются, пробельная строка нормализуется в `null`. Недопустимые значения возвращают ошибку `InvalidRequest` с полем `OperationalStatus`. |
| `includeArchived` | bool | Необязательный, по умолчанию `false`. Если `false`, возвращаются только активные записи (`ArchivedAt == null`). Если `true`, включаются также архивированные. |
| `offset` | int | Необязательный, по умолчанию 0. Смещение для пагинации (`offset >= 0`). |
| `limit` | int | Необязательный, по умолчанию 50. Количество строк на страницу (от 1 до 200). |

**Доверенный контекст:**
Требует аутентифицированного контекста пользователя (`IApplicationActorContext.UserId != Guid.Empty`). Чтение оборудования владельца не требует отдельных дискреционных прав.

**Порядок обработки и ошибки:**
1. Отмена по `CancellationToken` -> порождает `OperationCanceledException` без вызова валидатора или репозитория.
2. Проверка аутентификации (`actor.UserId == Guid.Empty`) -> `AuthenticationRequired`.
3. `query == null` -> `InvalidRequest`, поле `"query"`.
4. Пагинация: `offset < 0` -> `InvalidRequest` (поле `"Offset"`), затем `limit < 1` или `limit > 200` -> `InvalidRequest` (поле `"Limit"`).
5. Текст: содержит `'\0'` или длина после `Trim()` > 200 символов -> `InvalidRequest`, поле `"Text"`.
6. Тип оборудования: непустое значение вне закрытого словаря -> `InvalidRequest`, поле `"Kind"`.
7. Эксплуатационный статус: непустое значение вне закрытого словаря -> `InvalidRequest`, поле `"OperationalStatus"`.

Все непустые фильтры объединяются по `AND`. Поиск выполняется только по `Name` (заметки и примечания к статусу не участвуют в поиске).

**Сортировка:**
`UpdatedAt DESC`, затем `EquipmentId ASC` (детерминированный тай-брейкер).

**Бюджет:**
<= 2 SELECT (подсчёт общего количества и выборка страницы). Не загружает дочерние коллекции мощности, приборов и метаданных. При некорректных параметрах или неаутентифицированном вызове — ноль обращений к БД.

**Успешный ответ:**
Объект [EquipmentPage](../../server/src/BrewBotApp.Application/Equipment/Models/Results/EquipmentPage.cs) содержит:
- `Items`: список карточек [EquipmentSummary](../../server/src/BrewBotApp.Application/Equipment/Models/Results/EquipmentSummary.cs).
- `Query`: нормализованный отсоединённый объект [EquipmentListQuery](../../server/src/BrewBotApp.Application/Equipment/Models/Queries/EquipmentListQuery.cs).
- `TotalRows`: общее количество строк владельца до пагинации (`int`).
- `HasMore`: признак наличия следующих страниц (`(long)Offset + Items.Count < TotalRows`).

Каждый элемент [EquipmentSummary](../../server/src/BrewBotApp.Application/Equipment/Models/Results/EquipmentSummary.cs) содержит:
- `EquipmentId`: уникальный идентификатор (`Guid`).
- `Kind`: канонический тип оборудования (`string`).
- `Name`: наименование (`string`).
- `OperationalStatus`: канонический статус (`string`). Технический статус независим от архивации: `Faulty`, `Maintenance`, `Unknown` остаются видимыми, если не отфильтрованы.
- `StatusNote`: примечание к статусу (`string?`).
- `CapacityMl`: полная вместимость в мл (`decimal?`). Нулевое значение `0` сохраняется как ноль и отличается от `null` (неизвестное).
- `WorkingMinMl`: минимальный рабочий объём в мл (`decimal?`).
- `WorkingRecommendedMl`: рекомендуемый рабочий объём в мл (`decimal?`).
- `WorkingMaxMl`: максимальный рабочий объём в мл (`decimal?`).
- `FermentationMaxMl`: максимальный объём сбраживания в мл (`decimal?`).
- `CreatedAt`: метка создания аудита в UTC (`DateTimeOffset`).
- `UpdatedAt`: метка обновления аудита в UTC (`DateTimeOffset`).
- `ArchivedAt`: метка времени архивации (`DateTimeOffset?`, `null` для активного).

**Пример вызова:**
```json
{
  "kind": "Kettle",
  "operationalStatus": "Serviceable",
  "limit": 10
}
```

Ожидается страница собственных неархивных варочников в состоянии `Serviceable`, с полным
`TotalRows` до пагинации. При отсутствии совпадений `Items=[]`, `TotalRows=0`, `HasMore=false`.
Неизвестные объёмы остаются `null`; сохранённые нулевые значения остаются нулями.

---

## get_equipment

**Область:** equipment. **Когда вызывать:** требуется получить полную спецификацию оборудования пользователя, включая нагревательные мощности и измерительные сенсоры.

**Application:**
[IEquipmentQueries.GetEquipmentAsync](../../server/src/BrewBotApp.Application/Equipment/Queries/IEquipmentQueries.cs)
принимает [EquipmentDetailsQuery](../../server/src/BrewBotApp.Application/Equipment/Models/Queries/EquipmentDetailsQuery.cs)
и `CancellationToken`; возвращает `QueryResult<EquipmentDetails>`.

**Проектное описание для модели:**
«Получить подробную информацию об оборудовании по идентификатору, включая физические мощности (ТЭНы), скорость выкипания и параметры измерительного прибора (калибровка, смещение, фактор поправки сусла)».

**Аргументы:**

| Имя аргумента | JSON-тип | Обязательность и правила |
| --- | --- | --- |
| `equipmentId` | string (Guid) | Обязательный. Идентификатор оборудования. Не может быть `Guid.Empty`. |
| `includeArchived` | bool | Необязательный, по умолчанию `false`. При `false` скрывает архивированное оборудование, мощности и прибор. При `true` включает архивированные элементы с сохранением `ArchivedAt`. |

**Доверенный контекст:**
Требует аутентифицированного контекста пользователя. Доступ строго ограничен оборудованием вызывающего актора.

**Порядок обработки и ошибки:**
1. Отмена по `CancellationToken` -> `OperationCanceledException`.
2. Аутентификация актора -> `AuthenticationRequired`.
3. `query == null` -> `InvalidRequest`, поле `"query"`.
4. `EquipmentId == Guid.Empty` -> `InvalidRequest`, поле `"EquipmentId"`.
5. Оборудование не найдено, принадлежит чужому владельцу или архивировано при `includeArchived == false` -> `NotFound`, поле `"EquipmentId"`.

**Бюджет:**
<= 1 SELECT (одна явная проекция корневой записи, отфильтрованных мощностей и прибора). Ноль модификаций и отслеживания (`ChangeTracker` пуст). Фильтрация корня, мощностей и прибора по владельцу и статусу архивации выполняется строго в SQL до материализации.

**Успешный ответ:**
Объект [EquipmentDetails](../../server/src/BrewBotApp.Application/Equipment/Models/Results/EquipmentDetails.cs) содержит:
- `Equipment`: объект [EquipmentSummary](../../server/src/BrewBotApp.Application/Equipment/Models/Results/EquipmentSummary.cs).
- `BoilOffMlPerHour`: скорость выкипания в мл/ч (`decimal?`). Сохраняет `0` как ноль.
- `Notes`: заметки (`string?`).
- `ConcurrencyVersion`: версия оптимистичной блокировки (`long`, `>= 1`).
- `Powers`: упорядоченный список [EquipmentPower](../../server/src/BrewBotApp.Application/Equipment/Models/Results/EquipmentPower.cs) (сортировка: `Watts ASC`, затем `PowerId ASC`), пустой список `[]` если мощности отсутствуют или скрыты:
  - `PowerId`: идентификатор ТЭНа (`Guid`).
  - `Watts`: мощность в Ваттах (`int`).
  - `CreatedAt`: дата создания в UTC (`DateTimeOffset`).
  - `UpdatedAt`: дата обновления в UTC (`DateTimeOffset`).
  - `ConcurrencyVersion`: версия (`long`).
  - `ArchivedAt`: дата архивации (`DateTimeOffset?`).
- `MeasurementDevice`: параметры измерительного прибора [EquipmentMeasurementDevice?](../../server/src/BrewBotApp.Application/Equipment/Models/Results/EquipmentMeasurementDevice.cs), равен `null` если прибор отсутствует или скрыт архивацией:
  - `MeasurementDeviceId`: идентификатор (`Guid`).
  - `Kind`: тип прибора (`string`: `Hydrometer`, `Refractometer`, `PhMeter`, `Thermometer`, `Other`).
  - `RawOffset`: калибровочное смещение (`decimal?`). Имеет смысл только вместе с `OffsetUnit`; инструмент не изобретает единицу или поправку.
  - `OffsetUnit`: единица смещения (`string?`).
  - `CalibrationTemperatureC`: температура калибровки в °C (`decimal?`).
  - `WortCorrectionFactor`: безразмерный поправочный коэффициент сусла (`decimal?`).
  - `Notes`: заметки (`string?`).
  - `CreatedAt`: дата создания в UTC (`DateTimeOffset`).
  - `UpdatedAt`: дата обновления в UTC (`DateTimeOffset`).
  - `ConcurrencyVersion`: версия (`long`).
  - `ArchivedAt`: дата архивации (`DateTimeOffset?`).

**Пример вызова:**
```json
{
  "equipmentId": "0000000c-0000-0000-0000-000000000001",
  "includeArchived": false
}
```

Для принятой синтетической фикстуры этот вызов возвращает `Fixture Kettle A`, объём `40000` мл,
выкипание `2500.25` мл/ч, мощности `1000` и `1800` Вт в этом порядке и `MeasurementDevice=null`.
Архивная мощность `2500` Вт скрыта; `includeArchived=true` добавляет её с сохранённым `ArchivedAt`.
Это пример смысла typed-ответа; окончательная JSON-обёртка runtime-адаптера пока не реализована.
