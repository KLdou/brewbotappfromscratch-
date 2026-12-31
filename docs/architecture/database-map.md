# Карта базы данных

Обновлено: 2026-12-31. **Схема хранения реализована и проверена для всех 78 таблиц.**
Миграции `20261007192548_InitialFullSchema`, `20261215090725_ActualResultInputs`, `20261229113734_SessionReminderSteps`, `20261230194522_TelegramReplyOutbox`, `20261231040645_AiQuotaReservation`, `20261231085617_InventoryReceiptJournal` и `20261231103857_TelegramReceiptOutboxLink` применены к реальному PostgreSQL 18.6; сравнение исходного
каталога, EF-модели и live-каталога прошло без различий. Это подтверждает только persistence-слой:
вход, парсеры, расчёты, бизнес-команды и авторизация остаются отдельным этапом.

Начать с [общего SVG для браузера](schema/svg/overview.svg), затем открыть нужный модуль.
Полный [реестр таблиц и fingerprints](schema/table-register.md),
[машиночитаемый каталог](schema/catalog.json),
[обоснование схемы и транзакций](2026-10-07-database-design.md),
[экспорт и процедура сверки](schema/README.md).

## Общий обзор

```mermaid
flowchart LR
    Identity["User / Identity / Allowlist"] --> Operations["Typed operations / Confirmation / Audit"]
    Canonical["Canonical / Tags / Style / Reference"] --> Inventory["Physical packages / Valuation"]
    Canonical --> Recipes["Recipe / immutable RecipeVersion"]
    Canonical --> Stores["Store / Offer / Price history"]
    Recipes --> Plans["BrewPlan / immutable PlanRevision"]
    Equipment["Equipment / Power / WaterProfile"] --> Plans
    Plans --> Reservations["Requirements / Reservations / History"]
    Inventory -. "Unmapped: selected package" .-> Reservations
    Plans --> Sessions["BrewSession -> frozen PlanRevision"]
    Sessions --> Actuals["Usage revisions / Steps / Equipment use"]
    Inventory --> Ledger["Immutable InventoryTransaction"]
    Ledger --> Allocation["Usage allocation: no second deduction"]
    Actuals --> Allocation
    Sessions --> Measurements["Raw measurement revisions / Corrections"]
    Actuals --> Results["Versioned calculations + input revisions"]
    Measurements --> Results
    Sessions --> Notifications["Domain notification / Outbox / Catch-up batch"]
    Telegram["Inbox / Conversation / Tool trace"] --> Operations
    Knowledge["Verified source editions / Answer attribution"] --> Telegram
```

Обзор показывает основные зависимости, а не каждый FK. В модульных словарях перечислены
**все** колонки, PK/UQ, составные FK с actions, CHECK и индексы. SVG модулей показывает
локальные таблицы и внешние контекстные узлы. Live-каталог доказал совпадение схемы; диаграммы
служат индексом для этих проверенных физических таблиц.

## Модули и словари колонок

| Модуль | Содержание | Схема для браузера |
| --- | --- | --- |
| [Identity и операции](schema/modules/01-identity.md) | User/Telegram identities, allowlist, Viewer sessions, settings, idempotency, typed stock previews, confirmation, audit | [SVG](schema/svg/01-identity.svg) |
| [Глобальный словарь](schema/modules/02-dictionary.md) | Canonical hierarchy/aliases/tags, BeerStyle ranges, reference properties and policy versions | [SVG](schema/svg/02-dictionary.svg) |
| [Оборудование и исходная вода](schema/modules/03-equipment-water.md) | Individual equipment, watts, devices/calibration inputs, source ions; later learning suggestions | [SVG](schema/svg/03-equipment-water.svg) |
| [Рецепты и планы](schema/modules/04-recipes-plans.md) | Immutable recipe/plan revisions, typed ingredients/workflow, equipment/water snapshots | [SVG](schema/svg/04-recipes-plans.svg) |
| [Склад](schema/modules/05-inventory.md) | Physical packages, immutable ledger/valuation, canonical or package-bound reservations, mapping/reservation history | [SVG](schema/svg/05-inventory.svg) |
| [Фактическая варка](schema/modules/06-brewing.md) | Session/actual steps, revisioned usage/raw readings, correction, ledger association, calculation provenance, actual equipment occupancy | [SVG](schema/svg/06-brewing.svg) |
| [Коммуникация](schema/modules/07-communication.md) | Telegram deduplication, context/tool trace, domain notifications, delivery outbox and summary membership | [SVG](schema/svg/07-communication.svg) |
| [Магазины и покупки](schema/modules/08-stores.md) | Generic Store/Offer/history; later shopping and simple delivery bands, no Product/Manufacturer master | [SVG](schema/svg/08-stores.svg) |
| [Знания и последующие публикации](schema/modules/09-knowledge-sharing.md) | Source editions/attribution first; chunks, random shares and file metadata later | [SVG](schema/svg/09-knowledge-sharing.svg) |

Точные количества и SHA-256 описаний автоматически обновляются в реестре. Показана целевая
схема, включая явно отложенные таблицы; это не план единой большой задачи или первого релиза
со всеми функциями. Столбцы-ссылки на отложенные таблицы вводятся вместе с соответствующим
модулем. Vector dimension/index не выдуманы: они требуют отдельного будущего embedding-дизайна.

## Как читать ограничения

- PostgreSQL schema — `brew`; имена в словаре физические `snake_case`.
- `NULL = да` означает неизвестное/неуказанное; default `—` означает отсутствие DB default.
- UUID создаёт приложение. `concurrency_version` не является номером ревизии рецепта/плана.
- Owned-записи имеют обязательный `user_id` и составные owner/context FK. Global Canonical
  не является пользовательским. Все FK пока предложены с `ON DELETE RESTRICT`.
- Разные единицы и разные смысловые значения не сливаются: raw/corrected, planned/actual,
  predicted/measured, current/snapshot. Числа расчётов не спрятаны в JSON.
- CHECK проверяет одну строку. Суммы ledger/allocations/reservations и переходы состояний
  выполняются/проверяются кодом сервисов в транзакции. Агент вызывает эти сервисы через тулы.
- PK/UQ уже создают индексы; отдельно перечислены только дополнительные индексы.
  Их назначение указано рядом, performance ещё не проверен на реальных queries.

## Статус и доказательства

Логическое разделение 15 таблиц фактической варки, расхода, измерений и расчётов
[согласовано пользователем](../decisions/2026-10-07-product-clarifications.md#структура-фактической-варки-расхода-и-измерений).
Это согласование назначения таблиц; физические определения каталога пока предложены.
packaging_entry остаётся отложенной таблицей.

Назначение и разделение семи таблиц коммуникации и уведомлений также
[согласовано](../decisions/2026-10-07-product-clarifications.md#структура-коммуникации-и-уведомлений),
включая отдельные напоминания, отправки и связи для общей сводки. Проверена структура хранения;
продуктовая доставка, подтверждение действий, неизменяемые переходы lifecycle и права актёров
должны обеспечиваться будущими Application-командами и проверяться отдельно.

| Статус | Значение | Сейчас |
| --- | --- | --- |
| Предложено | Техническое решение для обзора | Нет |
| Согласовано | Дизайн принят пользователем, но ещё не реализован | Нет |
| Реализована схема хранения | Применена миграция, пройдены persistence gates и сравнение PostgreSQL catalogs | Все 78 таблиц |

Migration ID: `20261231103857_TelegramReceiptOutboxLink` (поверх `20261007192548_InitialFullSchema`, `20261215090725_ActualResultInputs`, `20261229113734_SessionReminderSteps`, `20261230194522_TelegramReplyOutbox`, `20261231040645_AiQuotaReservation` и `20261231085617_InventoryReceiptJournal`); PostgreSQL 18.6; актуальный протокол и ограничения в
[свидетельстве 2026-12-31](schema/verification-receipt-ack-2026-12-31.md) (предыдущие прогоны: [verification-receipt-journal-2026-12-31.md](schema/verification-receipt-journal-2026-12-31.md), [verification-ai-quota-2026-12-31.md](schema/verification-ai-quota-2026-12-31.md), [verification-telegram-reply-outbox-2026-12-30.md](schema/verification-telegram-reply-outbox-2026-12-30.md), [verification-session-reminder-steps-2026-12-29.md](schema/verification-session-reminder-steps-2026-12-29.md), [verification-actual-result-inputs-2026-12-15.md](schema/verification-actual-result-inputs-2026-12-15.md), [verification-full-persistence-2026-10-07.md](schema/verification-full-persistence-2026-10-07.md)). В
[каталоге](schema/catalog.json) для всех строк установлены migration и `catalog_verified = true`.
SQL-ограничения не доказывают Application-only подтверждение команд, actor authorization,
суммы ledger/reservations или lifecycle-переходы.

## Обновление карты

Изменить [catalog.py](schema/catalog.py), согласовать поведение в проекте схемы, затем:

```powershell
python -B docs/architecture/schema/render.py
python -B docs/architecture/schema/render.py --check
```

Для schema migration дополнительно обязательна [реальная каталожная сверка](schema/README.md).
Старую БД и данные этот экспорт не читает. Unified transfer остаётся отдельной read-only
инвентаризацией с counts/hashes и mapping; пользователи/варки/запасы старого проекта не переносятся.
