# Фактическая варка, измерения и расчёты

Статус: **Реализована схема хранения**. Миграция: `20261231103857_TelegramReceiptOutboxLink`. Сверка с PostgreSQL 18.6 пройдена; см. [свидетельство](../verification-actual-result-inputs-2026-12-15.md). Этап бизнес-функций остаётся отдельным.

Сгенерировано из [catalog.py](../catalog.py); редактируйте исходное описание, затем запускайте render.py.

[Обзор карты](../../database-map.md) · [SVG для браузера](../svg/06-brewing.svg) · [Правила схемы](../../2026-10-07-database-design.md)

В ER ниже показаны ключевые связи; полный состав колонок, составные FK и их действия перечислены в словаре.

```mermaid
erDiagram
    brew_plan ||--o| brew_session : brew_plan_id
    brew_plan ||--o| brew_session : plan_revision_id
    brew_calculation o|--o| brew_session : current_calculation_id
    brew_session_step o|--o| brew_session : boil_step_id
    brew_session_step o|--o| brew_session : mash_in_step_id
    brew_session_step o|--o| brew_session : mash_out_step_id
    brew_session_step o|--o| brew_session : gravity_check_step_id
    brew_session ||--o{ brew_session_step : brew_session_id
    brew_plan_step o|--o{ brew_session_step : plan_step_id
    brew_session_step o|--o{ brew_session_step : parent_step_id
    inventory_item o|--o{ brew_ingredient_usage : inventory_item_id
    canonical_ingredient o|--o{ brew_ingredient_usage : canonical_ingredient_id
    brew_session ||--o{ brew_ingredient_usage : brew_session_id
    brew_plan_ingredient o|--o{ brew_ingredient_usage : plan_ingredient_id
    brew_usage_revision o|--o| brew_ingredient_usage : current_revision_id
    domain_operation ||--o{ brew_usage_revision : operation_id
    canonical_ingredient o|--o{ brew_usage_revision : canonical_at_use_id
    inventory_valuation o|--o{ brew_usage_revision : valuation_id
    brew_ingredient_usage ||--o{ brew_usage_revision : usage_id
    domain_operation ||--o{ usage_ledger_allocation : operation_id
    brew_ingredient_usage ||--o{ usage_ledger_allocation : usage_id
    inventory_transaction ||--o{ usage_ledger_allocation : transaction_id
    usage_ledger_allocation o|--o{ usage_ledger_allocation : reverses_id
    brew_session ||--o{ brew_measurement : brew_session_id
    measurement_revision o|--o| brew_measurement : current_revision_id
    domain_operation ||--o{ measurement_revision : operation_id
    measurement_device o|--o{ measurement_revision : device_id
    brew_measurement ||--o{ measurement_revision : measurement_id
    brew_session_step o|--o{ measurement_revision : step_id
    measurement_revision ||--o{ measurement_correction : measurement_revision_id
    measurement_revision o|--o{ measurement_correction : original_extract_revision_id
    domain_operation ||--o{ brew_measurement_selection : operation_id
    brew_measurement ||--o{ brew_measurement_selection : measurement_id
    brew_plan ||--o{ brew_calculation : brew_plan_id
    calculation_policy o|--o{ brew_calculation : calculation_policy_id
    brew_plan_revision ||--o{ brew_calculation : plan_revision_id
    brew_session o|--o{ brew_calculation : brew_session_id
    brew_session_step o|--o{ brew_calculation : boil_step_id
    canonical_ingredient o|--o{ calculation_usage_input : canonical_at_calculation_id
    ingredient_reference o|--o{ calculation_usage_input : ingredient_reference_id
    brew_calculation ||--o{ calculation_usage_input : calculation_id
    brew_usage_revision ||--o{ calculation_usage_input : usage_revision_id
    brew_calculation ||--o{ calculation_measurement_input : calculation_id
    measurement_revision ||--o{ calculation_measurement_input : measurement_revision_id
    measurement_correction o|--o{ calculation_measurement_input : correction_id
    brew_session ||--o{ brew_event : brew_session_id
    domain_operation ||--o{ brew_event : operation_id
    brew_session_step o|--o{ brew_event : step_id
    brew_ingredient_usage o|--o{ brew_event : usage_id
    brew_measurement o|--o{ brew_event : measurement_id
    equipment ||--o{ brew_equipment_use : equipment_id
    brew_session ||--o{ brew_equipment_use : brew_session_id
    brew_plan_equipment o|--o{ brew_equipment_use : plan_equipment_id
    brew_event o|--o{ brew_equipment_use : end_event_id
    brew_session ||--o{ packaging_entry : brew_session_id
    domain_operation ||--o{ packaging_entry : operation_id
    brew_session {
        uuid id PK
        uuid user_id FK
        uuid brew_plan_id FK
        uuid current_calculation_id FK
        uuid plan_revision_id FK
        uuid boil_step_id FK
        uuid mash_in_step_id FK
        uuid mash_out_step_id FK
        uuid gravity_check_step_id FK
    }
    brew_session_step {
        uuid id PK
        uuid user_id FK
        uuid brew_session_id FK
        uuid brew_plan_id FK
        uuid plan_step_id FK
        uuid parent_step_id FK
        uuid plan_revision_id FK
    }
    brew_ingredient_usage {
        uuid id PK
        uuid user_id FK
        uuid brew_session_id FK
        uuid brew_plan_id FK
        uuid plan_ingredient_id FK
        uuid inventory_item_id FK
        uuid canonical_ingredient_id FK
        uuid current_revision_id FK
        uuid plan_revision_id FK
    }
    brew_usage_revision {
        uuid id PK
        uuid user_id FK
        uuid usage_id FK
        uuid brew_session_id FK
        uuid operation_id FK
        uuid canonical_at_use_id FK
        uuid valuation_id FK
    }
    usage_ledger_allocation {
        uuid id PK
        uuid user_id FK
        uuid usage_id FK
        uuid inventory_item_id FK
        uuid transaction_id FK
        uuid operation_id FK
        uuid reverses_id FK
    }
    brew_measurement {
        uuid id PK
        uuid user_id FK
        uuid brew_session_id FK
        uuid current_revision_id FK
    }
    measurement_revision {
        uuid id PK
        uuid user_id FK
        uuid measurement_id FK
        uuid brew_session_id FK
        uuid operation_id FK
        uuid step_id FK
        uuid device_id FK
    }
    measurement_correction {
        uuid id PK
        uuid user_id FK
        uuid measurement_revision_id FK
        uuid brew_session_id FK
        uuid original_extract_revision_id FK
    }
    brew_measurement_selection {
        uuid id PK
        uuid user_id FK
        uuid brew_session_id FK
        uuid measurement_id FK
        uuid operation_id FK
    }
    brew_calculation {
        uuid id PK
        uuid user_id FK
        uuid brew_plan_id FK
        uuid brew_session_id FK
        uuid calculation_policy_id FK
        uuid plan_revision_id FK
        uuid boil_step_id FK
    }
    calculation_usage_input {
        uuid id PK
        uuid user_id FK
        uuid calculation_id FK
        uuid brew_session_id FK
        uuid usage_revision_id FK
        uuid canonical_at_calculation_id FK
        uuid ingredient_reference_id FK
    }
    calculation_measurement_input {
        uuid id PK
        uuid user_id FK
        uuid calculation_id FK
        uuid brew_session_id FK
        uuid measurement_revision_id FK
        uuid correction_id FK
    }
    brew_event {
        uuid id PK
        uuid user_id FK
        uuid brew_session_id FK
        uuid operation_id FK
        uuid step_id FK
        uuid usage_id FK
        uuid measurement_id FK
    }
    brew_equipment_use {
        uuid id PK
        uuid user_id FK
        uuid brew_session_id FK
        uuid brew_plan_id FK
        uuid plan_equipment_id FK
        uuid equipment_id FK
        uuid end_event_id FK
        uuid plan_revision_id FK
    }
    packaging_entry {
        uuid id PK
        uuid user_id FK
        uuid brew_session_id FK
        uuid operation_id FK
    }
```

## brew_session

Одна фактическая попытка по замороженному плану.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `brew_plan_id` | `uuid` | нет | — | — |  |
| `name` | `text` | да | — | — |  |
| `status` | `varchar(40)` | нет | — | — |  |
| `started_at` | `timestamptz` | нет | — | — | UTC; timestamptz |
| `completed_at` | `timestamptz` | да | — | — | UTC; timestamptz |
| `cancelled_at` | `timestamptz` | да | — | — | UTC; timestamptz |
| `reminders_enabled` | `boolean` | нет | `true` | — |  |
| `current_calculation_id` | `uuid` | да | — | — |  |
| `internal_notes` | `text` | да | — | — |  |
| `public_notes` | `text` | да | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `updated_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | UTC; timestamptz |
| `concurrency_version` | `bigint` | нет | `1` | — | Версия оптимистической конкуренции; не номер рецепта |
| `archived_at` | `timestamptz` | да | — | — | UTC; timestamptz |
| `plan_revision_id` | `uuid` | нет | — | — |  |
| `boil_step_id` | `uuid` | да | — | — | Явно выбранный фактический шаг кипячения этой варки; может отсутствовать |
| `mash_in_step_id` | `uuid` | да | — | — | Явно выбранный фактический шаг затирания (mash-in) этой варки; может отсутствовать |
| `mash_out_step_id` | `uuid` | да | — | — | Явно выбранный фактический шаг мэш-аута (78 °C, йодная проба) этой варки; может отсутствовать |
| `gravity_check_step_id` | `uuid` | да | — | — | Явно выбранный фактический шаг окончания охлаждения или перелива для контроля плотности; может отсутствовать |

PK `pk_brew_session`: `id`.

Уникальные ограничения:

- `uq_brew_session_owner`: `(user_id, id)`.
- `uq_brew_session_one_per_plan`: `(user_id, brew_plan_id)`.
- `uq_brew_session_anchor_user_id_brew_plan_id_plan_revision_id_id`: `(user_id, brew_plan_id, plan_revision_id, id)`.
- `uq_brew_session_anchor_user_id_brew_plan_id_id`: `(user_id, brew_plan_id, id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_brew_session_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_session_user_id_brew_plan_id`: `(user_id, brew_plan_id)` → [brew_plan](04-recipes-plans.md#brew_plan) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_session_user_id_brew_plan_id_plan_revision_id`: `(user_id, brew_plan_id, plan_revision_id)` → [brew_plan](04-recipes-plans.md#brew_plan) `(user_id, id, frozen_revision_id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_session_user_id_id_current_calculation_id`: `(user_id, id, current_calculation_id)` → [brew_calculation](06-brewing.md#brew_calculation) `(user_id, brew_session_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_session_user_id_id_boil_step_id`: `(user_id, id, boil_step_id)` → [brew_session_step](06-brewing.md#brew_session_step) `(user_id, brew_session_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_session_user_id_id_mash_in_step_id`: `(user_id, id, mash_in_step_id)` → [brew_session_step](06-brewing.md#brew_session_step) `(user_id, brew_session_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_session_user_id_id_mash_out_step_id`: `(user_id, id, mash_out_step_id)` → [brew_session_step](06-brewing.md#brew_session_step) `(user_id, brew_session_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_session_user_id_id_gravity_check_step_id`: `(user_id, id, gravity_check_step_id)` → [brew_session_step](06-brewing.md#brew_session_step) `(user_id, brew_session_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_brew_session_value_name`: `btrim(name) <> ''`.
- `ck_brew_session_value_status`: `status IN ('Brewing', 'Fermenting', 'Packaging', 'Completed', 'Cancelled')`.
- `ck_brew_session_value_internal_notes`: `btrim(internal_notes) <> ''`.
- `ck_brew_session_value_public_notes`: `btrim(public_notes) <> ''`.
- `ck_brew_session_value_concurrency_version`: `concurrency_version >= 1`.
- `ck_brew_session_terminal_times`: `(status = 'Completed') = (completed_at IS NOT NULL) AND (status = 'Cancelled') = (cancelled_at IS NOT NULL)`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_brew_session_viewer`: btree `(user_id, status, updated_at DESC, id)` WHERE `archived_at IS NULL`. Изолированные списки viewer.

Правила сервиса/истории:

- UNIQUE plan: повтор старта возвращает ту же сессию. Cancelled нельзя возобновить, actual-данные можно исправлять.
- Замороженные строки BrewPlan являются операционным снимком; дублировать весь план ещё раз в JSON сессии не нужно.

## brew_session_step

Фактические экземпляры шагов; план остаётся в BrewPlanStep.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `brew_session_id` | `uuid` | нет | — | — |  |
| `brew_plan_id` | `uuid` | нет | — | — |  |
| `plan_step_id` | `uuid` | да | — | — |  |
| `parent_step_id` | `uuid` | да | — | — |  |
| `kind` | `varchar(40)` | нет | — | — |  |
| `name_snapshot` | `text` | нет | — | — |  |
| `position` | `integer` | нет | — | — |  |
| `status` | `varchar(40)` | нет | — | — |  |
| `estimated_start_at` | `timestamptz` | да | — | — | UTC; timestamptz |
| `estimated_end_at` | `timestamptz` | да | — | — | UTC; timestamptz |
| `actual_start_at` | `timestamptz` | да | — | — | UTC; timestamptz |
| `actual_end_at` | `timestamptz` | да | — | — | UTC; timestamptz |
| `confirmed_at` | `timestamptz` | да | — | — | UTC; timestamptz |
| `notes` | `text` | да | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `updated_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | UTC; timestamptz |
| `concurrency_version` | `bigint` | нет | `1` | — | Версия оптимистической конкуренции; не номер рецепта |
| `plan_revision_id` | `uuid` | нет | — | — |  |

PK `pk_brew_session_step`: `id`.

Уникальные ограничения:

- `uq_brew_session_step_owner`: `(user_id, id)`.
- `uq_brew_session_step_anchor_user_id_brew_session_id_id`: `(user_id, brew_session_id, id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_brew_session_step_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_session_step_user_id_brew_plan_id_plan_rev_7e843b744d38`: `(user_id, brew_plan_id, plan_revision_id, brew_session_id)` → [brew_session](06-brewing.md#brew_session) `(user_id, brew_plan_id, plan_revision_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_session_step_user_id_brew_plan_id_plan_rev_16a4c02beda6`: `(user_id, brew_plan_id, plan_revision_id, plan_step_id)` → [brew_plan_step](04-recipes-plans.md#brew_plan_step) `(user_id, brew_plan_id, plan_revision_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_session_step_user_id_brew_session_id_parent_step_id`: `(user_id, brew_session_id, parent_step_id)` → [brew_session_step](06-brewing.md#brew_session_step) `(user_id, brew_session_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_brew_session_step_value_kind`: `kind IN ('Action', 'Timed', 'Wait', 'Measurement', 'Heating', 'Fermentation')`.
- `ck_brew_session_step_value_name_snapshot`: `btrim(name_snapshot) <> ''`.
- `ck_brew_session_step_value_position`: `position >= 0`.
- `ck_brew_session_step_value_status`: `status IN ('Pending', 'Active', 'Completed', 'Skipped', 'Cancelled')`.
- `ck_brew_session_step_value_notes`: `btrim(notes) <> ''`.
- `ck_brew_session_step_value_concurrency_version`: `concurrency_version >= 1`.
- `ck_brew_session_step_not_self`: `parent_step_id IS NULL OR parent_step_id <> id`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_brew_session_step_ref_user_id_brew_plan_id_plan_c72d2f6416e5`: btree `(user_id, brew_plan_id, plan_revision_id, brew_session_id)`. FK lookup/join: brew_session.
- `ix_brew_session_step_ref_user_id_brew_plan_id_plan_af72448b0c37`: btree `(user_id, brew_plan_id, plan_revision_id, plan_step_id)`. FK lookup/join: brew_plan_step.
- `ix_brew_session_step_ref_user_id_brew_session_id_parent_step_id`: btree `(user_id, brew_session_id, parent_step_id)`. FK lookup/join: brew_session_step.

Правила сервиса/истории:

- Прошедший таймер не завершает шаг; actual_start управляет последующими напоминаниями.

## brew_ingredient_usage

Идентичность расхода одной упаковки; текущая классификация отдельно от снимка.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `brew_session_id` | `uuid` | нет | — | — |  |
| `brew_plan_id` | `uuid` | нет | — | — |  |
| `plan_ingredient_id` | `uuid` | да | — | — |  |
| `inventory_item_id` | `uuid` | да | — | — |  |
| `canonical_ingredient_id` | `uuid` | да | — | — |  |
| `stock_mode` | `varchar(40)` | нет | — | — |  |
| `current_revision_id` | `uuid` | да | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `updated_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | UTC; timestamptz |
| `concurrency_version` | `bigint` | нет | `1` | — | Версия оптимистической конкуренции; не номер рецепта |
| `plan_revision_id` | `uuid` | нет | — | — |  |

PK `pk_brew_ingredient_usage`: `id`.

Уникальные ограничения:

- `uq_brew_ingredient_usage_owner`: `(user_id, id)`.
- `uq_brew_ingredient_usage_anchor_user_id_inventory_item_id_id`: `(user_id, inventory_item_id, id)`.
- `uq_brew_ingredient_usage_anchor_user_id_brew_session_id_id`: `(user_id, brew_session_id, id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_brew_ingredient_usage_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_ingredient_usage_user_id_inventory_item_id`: `(user_id, inventory_item_id)` → [inventory_item](05-inventory.md#inventory_item) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_ingredient_usage_canonical_ingredient_id`: `(canonical_ingredient_id)` → [canonical_ingredient](02-dictionary.md#canonical_ingredient) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_ingredient_usage_user_id_brew_plan_id_plan_655ce8d24388`: `(user_id, brew_plan_id, plan_revision_id, brew_session_id)` → [brew_session](06-brewing.md#brew_session) `(user_id, brew_plan_id, plan_revision_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_ingredient_usage_user_id_brew_plan_id_plan_e2d6ac20b527`: `(user_id, brew_plan_id, plan_revision_id, plan_ingredient_id)` → [brew_plan_ingredient](04-recipes-plans.md#brew_plan_ingredient) `(user_id, brew_plan_id, plan_revision_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_ingredient_usage_user_id_id_current_revision_id`: `(user_id, id, current_revision_id)` → [brew_usage_revision](06-brewing.md#brew_usage_revision) `(user_id, usage_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_brew_ingredient_usage_value_stock_mode`: `stock_mode IN ('Tracked', 'AssumedAvailable')`.
- `ck_brew_ingredient_usage_value_concurrency_version`: `concurrency_version >= 1`.
- `ck_brew_ingredient_usage_tracking`: `(stock_mode = 'Tracked') = (inventory_item_id IS NOT NULL)`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_brew_ingredient_usage_ref_canonical_ingredient_id`: btree `(canonical_ingredient_id)`. FK lookup/join: canonical_ingredient.
- `ix_brew_ingredient_usage_ref_user_id_brew_plan_id__ca72803e3ad9`: btree `(user_id, brew_plan_id, plan_revision_id, brew_session_id)`. FK lookup/join: brew_session.
- `ix_brew_ingredient_usage_ref_user_id_brew_plan_id__d59c6196197d`: btree `(user_id, brew_plan_id, plan_revision_id, plan_ingredient_id)`. FK lookup/join: brew_plan_ingredient.

Правила сервиса/истории:

- Для распределения по двум упаковкам создаются два usage в одной команде. Подмена упаковки — отмена старого usage и новый usage.
- Привязка Canonical позже меняет эту классификацию с аудитом, а не original_name/характеристики исторической ревизии.

## brew_usage_revision

Неизменяемое фактическое количество и свойства; корректировка создаёт ревизию.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `usage_id` | `uuid` | нет | — | — |  |
| `brew_session_id` | `uuid` | нет | — | — |  |
| `revision_number` | `integer` | нет | — | — |  |
| `operation_id` | `uuid` | нет | — | — |  |
| `original_name` | `text` | нет | — | — |  |
| `canonical_at_use_id` | `uuid` | да | — | — |  |
| `amount` | `numeric(18,6)` | нет | — | unit | Количество в указанной базовой единице |
| `unit` | `varchar(40)` | нет | — | — | g: масса; ml: объём; each: счётные единицы |
| `ingredient_kind` | `varchar(40)` | да | — | — | Если Canonical неизвестен, тип может быть указан отдельно; NULL — неизвестный тип |
| `manufacturer_name` | `text` | да | — | — |  |
| `country_of_origin` | `text` | да | — | — |  |
| `form` | `text` | да | — | — |  |
| `crop_year` | `integer` | да | — | — |  |
| `alpha_acid_percent` | `numeric(18,6)` | да | — | % |  |
| `color_ebc` | `numeric(18,6)` | да | — | EBC |  |
| `extract_percent` | `numeric(18,6)` | да | — | % |  |
| `extract_basis` | `varchar(40)` | да | — | — |  |
| `moisture_percent` | `numeric(18,6)` | да | — | % |  |
| `concentration_percent` | `numeric(18,6)` | да | — | % |  |
| `concentration_basis` | `varchar(40)` | да | — | — |  |
| `density_g_per_ml` | `numeric(18,6)` | да | — | g/ml |  |
| `grain_state` | `varchar(40)` | да | — | — |  |
| `valuation_id` | `uuid` | да | — | — |  |
| `occurred_at` | `timestamptz` | да | — | — | UTC; timestamptz |
| `is_void` | `boolean` | нет | `false` | — |  |
| `notes` | `text` | да | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |

PK `pk_brew_usage_revision`: `id`.

Уникальные ограничения:

- `uq_brew_usage_revision_owner`: `(user_id, id)`.
- `uq_brew_usage_revision_revision`: `(user_id, usage_id, revision_number)`.
- `uq_brew_usage_revision_anchor_user_id_usage_id_id`: `(user_id, usage_id, id)`.
- `uq_brew_usage_revision_anchor_user_id_brew_session_id_id`: `(user_id, brew_session_id, id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_brew_usage_revision_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_usage_revision_user_id_operation_id`: `(user_id, operation_id)` → [domain_operation](01-identity.md#domain_operation) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_usage_revision_canonical_at_use_id`: `(canonical_at_use_id)` → [canonical_ingredient](02-dictionary.md#canonical_ingredient) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_usage_revision_user_id_valuation_id`: `(user_id, valuation_id)` → [inventory_valuation](05-inventory.md#inventory_valuation) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_usage_revision_user_id_brew_session_id_usage_id`: `(user_id, brew_session_id, usage_id)` → [brew_ingredient_usage](06-brewing.md#brew_ingredient_usage) `(user_id, brew_session_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_brew_usage_revision_value_revision_number`: `revision_number >= 1`.
- `ck_brew_usage_revision_value_original_name`: `btrim(original_name) <> ''`.
- `ck_brew_usage_revision_value_amount`: `amount <> 'NaN'::numeric AND amount >= 0`.
- `ck_brew_usage_revision_value_unit`: `unit IN ('g', 'ml', 'each')`.
- `ck_brew_usage_revision_value_ingredient_kind`: `ingredient_kind IN ('Malt', 'Hop', 'Yeast', 'WaterAddition', 'Adjunct', 'FiningOrProcessingAid', 'Other')`.
- `ck_brew_usage_revision_value_manufacturer_name`: `btrim(manufacturer_name) <> ''`.
- `ck_brew_usage_revision_value_country_of_origin`: `btrim(country_of_origin) <> ''`.
- `ck_brew_usage_revision_value_form`: `btrim(form) <> ''`.
- `ck_brew_usage_revision_value_crop_year`: `crop_year >= 1900`.
- `ck_brew_usage_revision_value_alpha_acid_percent`: `alpha_acid_percent <> 'NaN'::numeric AND alpha_acid_percent >= 0 AND alpha_acid_percent <= 100`.
- `ck_brew_usage_revision_value_color_ebc`: `color_ebc <> 'NaN'::numeric AND color_ebc >= 0`.
- `ck_brew_usage_revision_value_extract_percent`: `extract_percent <> 'NaN'::numeric AND extract_percent >= 0 AND extract_percent <= 100`.
- `ck_brew_usage_revision_value_extract_basis`: `extract_basis IN ('AsIs', 'DryBasis', 'Unknown')`.
- `ck_brew_usage_revision_value_moisture_percent`: `moisture_percent <> 'NaN'::numeric AND moisture_percent >= 0 AND moisture_percent <= 100`.
- `ck_brew_usage_revision_value_concentration_percent`: `concentration_percent <> 'NaN'::numeric AND concentration_percent >= 0 AND concentration_percent <= 100`.
- `ck_brew_usage_revision_value_concentration_basis`: `concentration_basis IN ('MassFraction', 'VolumeFraction', 'Unknown')`.
- `ck_brew_usage_revision_value_density_g_per_ml`: `density_g_per_ml <> 'NaN'::numeric AND density_g_per_ml >= 0`.
- `ck_brew_usage_revision_value_grain_state`: `grain_state IN ('Whole', 'Milled')`.
- `ck_brew_usage_revision_value_notes`: `btrim(notes) <> ''`.
- `ck_brew_usage_revision_amount_void`: `(is_void AND amount = 0) OR (NOT is_void AND amount > 0)`.
- `ck_brew_usage_revision_count`: `unit <> 'each' OR amount = trunc(amount)`.
- `ck_brew_usage_revision_density_positive`: `density_g_per_ml IS NULL OR density_g_per_ml > 0`.
- `ck_brew_usage_revision_extract_basis`: `extract_percent IS NULL OR extract_basis IS NOT NULL`.
- `ck_brew_usage_revision_concentration_basis`: `concentration_percent IS NULL OR concentration_basis IS NOT NULL`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_brew_usage_revision_ref_user_id_operation_id`: btree `(user_id, operation_id)`. FK lookup/join: domain_operation.
- `ix_brew_usage_revision_ref_canonical_at_use_id`: btree `(canonical_at_use_id)`. FK lookup/join: canonical_ingredient.
- `ix_brew_usage_revision_ref_user_id_valuation_id`: btree `(user_id, valuation_id)`. FK lookup/join: inventory_valuation.
- `ix_brew_usage_revision_ref_user_id_brew_session_id_usage_id`: btree `(user_id, brew_session_id, usage_id)`. FK lookup/join: brew_ingredient_usage.

## usage_ledger_allocation

Связь уже учтённого складского движения с расходом, без повторного списания.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `usage_id` | `uuid` | нет | — | — |  |
| `inventory_item_id` | `uuid` | нет | — | — |  |
| `transaction_id` | `uuid` | нет | — | — |  |
| `operation_id` | `uuid` | нет | — | — |  |
| `line_number` | `integer` | нет | — | — |  |
| `consumed_delta` | `numeric(18,6)` | нет | — | InventoryItem.initial_unit |  |
| `kind` | `varchar(40)` | нет | — | — |  |
| `reverses_id` | `uuid` | да | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |

PK `pk_usage_ledger_allocation`: `id`.

Уникальные ограничения:

- `uq_usage_ledger_allocation_owner`: `(user_id, id)`.
- `uq_usage_ledger_allocation_operation_line`: `(user_id, operation_id, line_number)`.
- `uq_usage_ledger_allocation_anchor_user_id_inventory_item_id_id`: `(user_id, inventory_item_id, id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_usage_ledger_allocation_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_usage_ledger_allocation_user_id_operation_id`: `(user_id, operation_id)` → [domain_operation](01-identity.md#domain_operation) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_usage_ledger_allocation_user_id_inventory_item_id_usage_id`: `(user_id, inventory_item_id, usage_id)` → [brew_ingredient_usage](06-brewing.md#brew_ingredient_usage) `(user_id, inventory_item_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_usage_ledger_allocation_user_id_inventory_item__d7681684108f`: `(user_id, inventory_item_id, transaction_id)` → [inventory_transaction](05-inventory.md#inventory_transaction) `(user_id, inventory_item_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_usage_ledger_allocation_user_id_inventory_item__8a225a3d3452`: `(user_id, inventory_item_id, reverses_id)` → [usage_ledger_allocation](06-brewing.md#usage_ledger_allocation) `(user_id, inventory_item_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_usage_ledger_allocation_value_line_number`: `line_number >= 0`.
- `ck_usage_ledger_allocation_value_consumed_delta`: `consumed_delta <> 'NaN'::numeric`.
- `ck_usage_ledger_allocation_value_kind`: `kind IN ('StockEffect', 'Associate', 'ReverseAssociation')`.
- `ck_usage_ledger_allocation_nonzero`: `consumed_delta <> 0`.
- `ck_usage_ledger_allocation_reversal`: `(kind = 'ReverseAssociation') = (reverses_id IS NOT NULL)`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_usage_ledger_allocation_ref_user_id_inventory_i_7bd855a1e5b1`: btree `(user_id, inventory_item_id, usage_id)`. FK lookup/join: brew_ingredient_usage.
- `ix_usage_ledger_allocation_ref_user_id_inventory_i_2ed2897db46b`: btree `(user_id, inventory_item_id, transaction_id)`. FK lookup/join: inventory_transaction.
- `ix_usage_ledger_allocation_ref_user_id_inventory_i_f24d01c5338a`: btree `(user_id, inventory_item_id, reverses_id)`. FK lookup/join: usage_ledger_allocation.

Правила сервиса/истории:

- Положительное consumed_delta связывает расход, отрицательное — возврат/отмену связи. Остаток меняет только InventoryTransaction.
- Сервис под блокировкой проверяет знак/доступную нераспределённую часть исходного движения и равенство состава сумме действующих связей.
- Associate не создаёт новую InventoryTransaction. ReverseAssociation сохраняет прежнюю связь и её историю.

## brew_measurement

Идентичность наблюдения и текущая принятая ревизия.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `brew_session_id` | `uuid` | нет | — | — |  |
| `kind` | `varchar(40)` | нет | — | — |  |
| `current_revision_id` | `uuid` | да | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `updated_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | UTC; timestamptz |
| `concurrency_version` | `bigint` | нет | `1` | — | Версия оптимистической конкуренции; не номер рецепта |

PK `pk_brew_measurement`: `id`.

Уникальные ограничения:

- `uq_brew_measurement_owner`: `(user_id, id)`.
- `uq_brew_measurement_anchor_user_id_brew_session_id_id`: `(user_id, brew_session_id, id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_brew_measurement_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_measurement_user_id_brew_session_id`: `(user_id, brew_session_id)` → [brew_session](06-brewing.md#brew_session) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_measurement_user_id_id_current_revision_id`: `(user_id, id, current_revision_id)` → [measurement_revision](06-brewing.md#measurement_revision) `(user_id, measurement_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_brew_measurement_value_kind`: `kind IN ('Density', 'PH', 'Temperature', 'Volume', 'Other')`.
- `ck_brew_measurement_value_concurrency_version`: `concurrency_version >= 1`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

Нет; нужные пути покрыты PK/UNIQUE.

Правила сервиса/истории:

- Несколько наблюдений за день допустимы; уникальности по дате нет.

## measurement_revision

Неизменяемый raw-замер с реальной точностью даты/времени.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `measurement_id` | `uuid` | нет | — | — |  |
| `brew_session_id` | `uuid` | нет | — | — |  |
| `revision_number` | `integer` | нет | — | — |  |
| `operation_id` | `uuid` | нет | — | — |  |
| `raw_value` | `numeric(28,12)` | нет | — | raw_unit / instrument_offset_unit |  |
| `raw_unit` | `text` | нет | — | — |  |
| `stage` | `varchar(40)` | нет | `'Unknown'` | — |  |
| `step_id` | `uuid` | да | — | — |  |
| `method` | `varchar(40)` | нет | — | — |  |
| `device_id` | `uuid` | да | — | — |  |
| `device_name_snapshot` | `text` | да | — | — |  |
| `temperature_c` | `numeric(18,6)` | да | — | °C |  |
| `observed_on` | `date` | нет | — | — |  |
| `observed_at` | `timestamptz` | да | — | — | UTC; timestamptz |
| `observed_time_zone` | `text` | нет | — | — |  |
| `time_precision` | `varchar(40)` | нет | — | — |  |
| `fermentation_context` | `varchar(40)` | нет | — | — |  |
| `instrument_offset` | `numeric(18,6)` | да | — | raw_unit / instrument_offset_unit |  |
| `instrument_offset_unit` | `text` | да | — | — |  |
| `calibration_temperature_c` | `numeric(18,6)` | да | — | °C |  |
| `wort_correction_factor` | `numeric(18,6)` | да | — | — |  |
| `is_void` | `boolean` | нет | `false` | — |  |
| `notes` | `text` | да | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |

PK `pk_measurement_revision`: `id`.

Уникальные ограничения:

- `uq_measurement_revision_owner`: `(user_id, id)`.
- `uq_measurement_revision_revision`: `(user_id, measurement_id, revision_number)`.
- `uq_measurement_revision_anchor_user_id_measurement_id_id`: `(user_id, measurement_id, id)`.
- `uq_measurement_revision_anchor_user_id_brew_session_id_id`: `(user_id, brew_session_id, id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_measurement_revision_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_measurement_revision_user_id_operation_id`: `(user_id, operation_id)` → [domain_operation](01-identity.md#domain_operation) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_measurement_revision_user_id_device_id`: `(user_id, device_id)` → [measurement_device](03-equipment-water.md#measurement_device) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_measurement_revision_user_id_brew_session_id_measurement_id`: `(user_id, brew_session_id, measurement_id)` → [brew_measurement](06-brewing.md#brew_measurement) `(user_id, brew_session_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_measurement_revision_user_id_brew_session_id_step_id`: `(user_id, brew_session_id, step_id)` → [brew_session_step](06-brewing.md#brew_session_step) `(user_id, brew_session_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_measurement_revision_value_revision_number`: `revision_number >= 1`.
- `ck_measurement_revision_value_raw_value`: `raw_value <> 'NaN'::numeric`.
- `ck_measurement_revision_value_raw_unit`: `btrim(raw_unit) <> ''`.
- `ck_measurement_revision_value_stage`: `stage IN ('Mash', 'PreBoil', 'Boil', 'PostBoil', 'IntoFermenter', 'Fermentation', 'Packaging', 'Other', 'Unknown')`.
- `ck_measurement_revision_value_method`: `method IN ('Hydrometer', 'Refractometer', 'PhMeter', 'Thermometer', 'Volumetric', 'Other', 'Unknown')`.
- `ck_measurement_revision_value_device_name_snapshot`: `btrim(device_name_snapshot) <> ''`.
- `ck_measurement_revision_value_temperature_c`: `temperature_c <> 'NaN'::numeric AND temperature_c >= -273.15`.
- `ck_measurement_revision_value_observed_time_zone`: `btrim(observed_time_zone) <> ''`.
- `ck_measurement_revision_value_time_precision`: `time_precision IN ('Date', 'Instant')`.
- `ck_measurement_revision_value_fermentation_context`: `fermentation_context IN ('BeforeAlcohol', 'AlcoholPresent', 'Unknown')`.
- `ck_measurement_revision_value_instrument_offset`: `instrument_offset <> 'NaN'::numeric`.
- `ck_measurement_revision_value_instrument_offset_unit`: `btrim(instrument_offset_unit) <> ''`.
- `ck_measurement_revision_value_calibration_temperature_c`: `calibration_temperature_c <> 'NaN'::numeric AND calibration_temperature_c >= -273.15`.
- `ck_measurement_revision_value_wort_correction_factor`: `wort_correction_factor <> 'NaN'::numeric AND wort_correction_factor >= 0`.
- `ck_measurement_revision_value_notes`: `btrim(notes) <> ''`.
- `ck_measurement_revision_precision`: `(time_precision = 'Instant') = (observed_at IS NOT NULL)`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_measurement_revision_density_date`: btree `(user_id, brew_session_id, observed_on, created_at, id)`. Серия дат, несколько показаний в день; только current-ревизии выбирает query.
- `ix_measurement_revision_ref_user_id_operation_id`: btree `(user_id, operation_id)`. FK lookup/join: domain_operation.
- `ix_measurement_revision_ref_user_id_device_id`: btree `(user_id, device_id)`. FK lookup/join: measurement_device.
- `ix_measurement_revision_ref_user_id_brew_session_i_81879a9ebe26`: btree `(user_id, brew_session_id, measurement_id)`. FK lookup/join: brew_measurement.
- `ix_measurement_revision_ref_user_id_brew_session_id_step_id`: btree `(user_id, brew_session_id, step_id)`. FK lookup/join: brew_session_step.

Правила сервиса/истории:

- Время суток для плотности не требуется. observed_on не выводится из created_at для поздней записи.
- Валидность raw_unit для kind и локальная дата observed_at проверяются кодом; сырые значения не заменяются конверсией.

## measurement_correction

Производный результат и воспроизводимые входы коррекции.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `measurement_revision_id` | `uuid` | нет | — | — |  |
| `brew_session_id` | `uuid` | нет | — | — |  |
| `original_extract_revision_id` | `uuid` | да | — | — |  |
| `formula_key` | `text` | нет | — | — |  |
| `formula_version` | `text` | нет | — | — |  |
| `corrected_value` | `numeric(28,12)` | да | — | corrected_unit |  |
| `corrected_unit` | `text` | да | — | — |  |
| `original_extract_brix` | `numeric(18,6)` | да | — | °Brix |  |
| `state` | `varchar(40)` | нет | — | — |  |
| `unavailable_reason` | `text` | да | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |

PK `pk_measurement_correction`: `id`.

Уникальные ограничения:

- `uq_measurement_correction_owner`: `(user_id, id)`.
- `uq_measurement_correction_anchor_user_id_measureme_e1d9f97a357c`: `(user_id, measurement_revision_id, id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_measurement_correction_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_measurement_correction_user_id_brew_session_id__ba69d5f087ab`: `(user_id, brew_session_id, measurement_revision_id)` → [measurement_revision](06-brewing.md#measurement_revision) `(user_id, brew_session_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_measurement_correction_user_id_brew_session_id__4fcdf2bf3286`: `(user_id, brew_session_id, original_extract_revision_id)` → [measurement_revision](06-brewing.md#measurement_revision) `(user_id, brew_session_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_measurement_correction_value_formula_key`: `btrim(formula_key) <> ''`.
- `ck_measurement_correction_value_formula_version`: `btrim(formula_version) <> ''`.
- `ck_measurement_correction_value_corrected_value`: `corrected_value <> 'NaN'::numeric`.
- `ck_measurement_correction_value_corrected_unit`: `btrim(corrected_unit) <> ''`.
- `ck_measurement_correction_value_original_extract_brix`: `original_extract_brix <> 'NaN'::numeric AND original_extract_brix >= 0 AND original_extract_brix <= 100`.
- `ck_measurement_correction_value_state`: `state IN ('Calculated', 'Unavailable')`.
- `ck_measurement_correction_value_unavailable_reason`: `btrim(unavailable_reason) <> ''`.
- `ck_measurement_correction_result`: `(state = 'Calculated' AND corrected_value IS NOT NULL AND corrected_unit IS NOT NULL AND unavailable_reason IS NULL) OR (state = 'Unavailable' AND corrected_value IS NULL AND corrected_unit IS NULL AND unavailable_reason IS NOT NULL)`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_measurement_correction_ref_user_id_brew_session_52c4da34fb6c`: btree `(user_id, brew_session_id, measurement_revision_id)`. FK lookup/join: measurement_revision.
- `ix_measurement_correction_ref_user_id_brew_session_5f0329e38105`: btree `(user_id, brew_session_id, original_extract_revision_id)`. FK lookup/join: measurement_revision.

## brew_measurement_selection

Выбор OG/FG, плотности до кипячения и четырёх объёмных контрольных точек без дублирования raw.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `brew_session_id` | `uuid` | нет | — | — |  |
| `role` | `varchar(40)` | нет | — | — |  |
| `measurement_id` | `uuid` | нет | — | — |  |
| `operation_id` | `uuid` | нет | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `updated_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | UTC; timestamptz |
| `concurrency_version` | `bigint` | нет | `1` | — | Версия оптимистической конкуренции; не номер рецепта |

PK `pk_brew_measurement_selection`: `id`.

Уникальные ограничения:

- `uq_brew_measurement_selection_owner`: `(user_id, id)`.
- `uq_brew_measurement_selection_role`: `(user_id, brew_session_id, role)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_brew_measurement_selection_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_measurement_selection_user_id_operation_id`: `(user_id, operation_id)` → [domain_operation](01-identity.md#domain_operation) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_measurement_selection_user_id_brew_session_1b6c08fe1c95`: `(user_id, brew_session_id, measurement_id)` → [brew_measurement](06-brewing.md#brew_measurement) `(user_id, brew_session_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_brew_measurement_selection_value_role`: `role IN ('OG', 'FG', 'PreBoilGravity', 'PreBoilVolume', 'PostBoilVolume', 'IntoFermenterVolume', 'PackagedVolume')`.
- `ck_brew_measurement_selection_value_concurrency_version`: `concurrency_version >= 1`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_brew_measurement_selection_ref_user_id_operation_id`: btree `(user_id, operation_id)`. FK lookup/join: domain_operation.
- `ix_brew_measurement_selection_ref_user_id_brew_ses_c141e32a3f95`: btree `(user_id, brew_session_id, measurement_id)`. FK lookup/join: brew_measurement.

## brew_calculation

Неизменяемый результат/прогноз с версиями методов и источников.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `brew_plan_id` | `uuid` | нет | — | — |  |
| `brew_session_id` | `uuid` | да | — | — |  |
| `scope` | `varchar(40)` | нет | — | — |  |
| `plan_version` | `bigint` | нет | — | — |  |
| `session_version` | `bigint` | да | — | — |  |
| `calculation_policy_id` | `uuid` | да | — | — |  |
| `engine_version` | `text` | нет | — | — |  |
| `ibu_method` | `text` | да | — | IBU |  |
| `ibu_formula_version` | `text` | да | — | IBU |  |
| `abv_method` | `text` | да | — | — |  |
| `abv_formula_version` | `text` | да | — | — |  |
| `effective_efficiency_percent` | `numeric(18,6)` | да | — | % |  |
| `effective_efficiency_basis` | `varchar(40)` | да | — | — |  |
| `efficiency_source` | `varchar(40)` | нет | — | — |  |
| `pre_boil_ml` | `numeric(18,6)` | да | — | ml |  |
| `post_boil_ml` | `numeric(18,6)` | да | — | ml |  |
| `into_fermenter_ml` | `numeric(18,6)` | да | — | ml |  |
| `packaged_ml` | `numeric(18,6)` | да | — | ml |  |
| `predicted_into_fermenter_ml` | `numeric(18,6)` | да | — | ml |  |
| `ibu` | `numeric(18,6)` | да | — | IBU |  |
| `color_ebc` | `numeric(18,6)` | да | — | EBC |  |
| `og_brix` | `numeric(18,6)` | да | — | °Brix |  |
| `fg_brix` | `numeric(18,6)` | да | — | °Brix |  |
| `abv_percent` | `numeric(18,6)` | да | — | % |  |
| `missing_input_codes` | `text[]` | нет | `'{}'::text[]` | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `plan_revision_id` | `uuid` | нет | — | — |  |
| `boil_step_id` | `uuid` | да | — | — | Неизменяемый снимок ID выбранного шага кипячения в ActualResult |
| `boil_step_version` | `bigint` | да | — | — | Неизменяемый снимок concurrency_version шага кипячения в ActualResult |
| `boil_step_status` | `varchar(40)` | да | — | — | Неизменяемый снимок статуса шага кипячения в ActualResult |
| `boil_started_at` | `timestamptz` | да | — | — | UTC; timestamptz; неизменяемый снимок фактического начала кипячения |
| `boil_ended_at` | `timestamptz` | да | — | — | UTC; timestamptz; неизменяемый снимок фактического окончания кипячения |

PK `pk_brew_calculation`: `id`.

Уникальные ограничения:

- `uq_brew_calculation_owner`: `(user_id, id)`.
- `uq_brew_calculation_anchor_user_id_brew_plan_id_pl_f3f29695167c`: `(user_id, brew_plan_id, plan_revision_id, id)`.
- `uq_brew_calculation_anchor_user_id_brew_session_id_id`: `(user_id, brew_session_id, id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_brew_calculation_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_calculation_user_id_brew_plan_id`: `(user_id, brew_plan_id)` → [brew_plan](04-recipes-plans.md#brew_plan) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_calculation_calculation_policy_id`: `(calculation_policy_id)` → [calculation_policy](02-dictionary.md#calculation_policy) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_calculation_user_id_brew_plan_id_plan_revision_id`: `(user_id, brew_plan_id, plan_revision_id)` → [brew_plan_revision](04-recipes-plans.md#brew_plan_revision) `(user_id, brew_plan_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_calculation_user_id_brew_plan_id_plan_revi_be37c80eb3b6`: `(user_id, brew_plan_id, plan_revision_id, brew_session_id)` → [brew_session](06-brewing.md#brew_session) `(user_id, brew_plan_id, plan_revision_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_calculation_user_id_brew_session_id_boil_step_id`: `(user_id, brew_session_id, boil_step_id)` → [brew_session_step](06-brewing.md#brew_session_step) `(user_id, brew_session_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_brew_calculation_value_scope`: `scope IN ('Plan', 'ActualForecast', 'ActualResult')`.
- `ck_brew_calculation_value_plan_version`: `plan_version >= 1`.
- `ck_brew_calculation_value_session_version`: `session_version >= 1`.
- `ck_brew_calculation_value_engine_version`: `btrim(engine_version) <> ''`.
- `ck_brew_calculation_value_ibu_method`: `btrim(ibu_method) <> ''`.
- `ck_brew_calculation_value_ibu_formula_version`: `btrim(ibu_formula_version) <> ''`.
- `ck_brew_calculation_value_abv_method`: `btrim(abv_method) <> ''`.
- `ck_brew_calculation_value_abv_formula_version`: `btrim(abv_formula_version) <> ''`.
- `ck_brew_calculation_value_effective_efficiency_percent`: `effective_efficiency_percent <> 'NaN'::numeric AND effective_efficiency_percent >= 0 AND effective_efficiency_percent <= 100`.
- `ck_brew_calculation_value_effective_efficiency_basis`: `effective_efficiency_basis IN ('MashExtraction', 'IntoFermenter')`.
- `ck_brew_calculation_value_efficiency_source`: `efficiency_source IN ('Policy', 'Explicit', 'ObservedCurrent', 'Unknown')`.
- `ck_brew_calculation_value_pre_boil_ml`: `pre_boil_ml <> 'NaN'::numeric AND pre_boil_ml >= 0`.
- `ck_brew_calculation_value_post_boil_ml`: `post_boil_ml <> 'NaN'::numeric AND post_boil_ml >= 0`.
- `ck_brew_calculation_value_into_fermenter_ml`: `into_fermenter_ml <> 'NaN'::numeric AND into_fermenter_ml >= 0`.
- `ck_brew_calculation_value_packaged_ml`: `packaged_ml <> 'NaN'::numeric AND packaged_ml >= 0`.
- `ck_brew_calculation_value_predicted_into_fermenter_ml`: `predicted_into_fermenter_ml <> 'NaN'::numeric AND predicted_into_fermenter_ml >= 0`.
- `ck_brew_calculation_value_ibu`: `ibu <> 'NaN'::numeric AND ibu >= 0`.
- `ck_brew_calculation_value_color_ebc`: `color_ebc <> 'NaN'::numeric AND color_ebc >= 0`.
- `ck_brew_calculation_value_og_brix`: `og_brix <> 'NaN'::numeric AND og_brix >= 0 AND og_brix <= 100`.
- `ck_brew_calculation_value_fg_brix`: `fg_brix <> 'NaN'::numeric AND fg_brix <= 100`.
- `ck_brew_calculation_value_abv_percent`: `abv_percent <> 'NaN'::numeric AND abv_percent >= 0 AND abv_percent <= 100`.
- `ck_brew_calculation_scope`: `(scope = 'Plan') = (brew_session_id IS NULL) AND (brew_session_id IS NULL) = (session_version IS NULL)`.
- `ck_brew_calculation_effective_efficiency`: `(effective_efficiency_percent IS NULL) = (effective_efficiency_basis IS NULL) AND (efficiency_source = 'Unknown') = (effective_efficiency_percent IS NULL)`.
- `ck_brew_calculation_value_boil_step_version`: `boil_step_version >= 1`.
- `ck_brew_calculation_value_boil_step_status`: `boil_step_status IN ('Pending', 'Active', 'Completed', 'Skipped', 'Cancelled')`.
- `ck_brew_calculation_boil_step_snapshot`: `(boil_step_id IS NULL AND boil_step_version IS NULL AND boil_step_status IS NULL AND boil_started_at IS NULL AND boil_ended_at IS NULL) OR (scope = 'ActualResult' AND brew_session_id IS NOT NULL AND boil_step_id IS NOT NULL AND boil_step_version IS NOT NULL AND boil_step_status IS NOT NULL AND (boil_started_at IS NULL OR boil_ended_at IS NULL OR boil_started_at <= boil_ended_at))`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_brew_calculation_history`: btree `(user_id, brew_session_id, scope, created_at DESC, id DESC)`. История расчётов сессии с устойчивой пагинацией.
- `ix_brew_calculation_ref_calculation_policy_id`: btree `(calculation_policy_id)`. FK lookup/join: calculation_policy.
- `ix_brew_calculation_ref_user_id_brew_plan_id_plan__a220783fe2f5`: btree `(user_id, brew_plan_id, plan_revision_id, brew_session_id)`. FK lookup/join: brew_session.
- `ix_brew_calculation_ref_user_id_brew_session_id_boil_step_id`: btree `(user_id, brew_session_id, boil_step_id)`. FK lookup/join: brew_session_step.

Правила сервиса/истории:

- NULL означает не рассчитано/неизвестно. measured/checkpoint и predicted_into_fermenter не подменяют друг друга.
- Новая actual-ревизия инвалидирует текущий указатель результата и инициирует расчёт кодом; старый результат остаётся в истории.

## calculation_usage_input

Точная ревизия входа исторического расчёта.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `calculation_id` | `uuid` | нет | — | — |  |
| `brew_session_id` | `uuid` | нет | — | — |  |
| `usage_revision_id` | `uuid` | нет | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `canonical_at_calculation_id` | `uuid` | да | — | — |  |
| `ingredient_reference_id` | `uuid` | да | — | — |  |
| `effective_extract_as_is_percent` | `numeric(18,6)` | да | — | % |  |
| `effective_extract_as_is_percent_source` | `varchar(40)` | нет | — | — |  |
| `effective_alpha_acid_percent` | `numeric(18,6)` | да | — | % |  |
| `effective_alpha_acid_percent_source` | `varchar(40)` | нет | — | — |  |
| `effective_color_ebc` | `numeric(18,6)` | да | — | EBC |  |
| `effective_color_ebc_source` | `varchar(40)` | нет | — | EBC |  |

PK `pk_calculation_usage_input`: `id`.

Уникальные ограничения:

- `uq_calculation_usage_input_owner`: `(user_id, id)`.
- `uq_calculation_usage_input_input`: `(user_id, calculation_id, usage_revision_id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_calculation_usage_input_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_calculation_usage_input_canonical_at_calculation_id`: `(canonical_at_calculation_id)` → [canonical_ingredient](02-dictionary.md#canonical_ingredient) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_calculation_usage_input_ingredient_reference_id`: `(ingredient_reference_id)` → [ingredient_reference](02-dictionary.md#ingredient_reference) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_calculation_usage_input_user_id_brew_session_id_409b50a1ad75`: `(user_id, brew_session_id, calculation_id)` → [brew_calculation](06-brewing.md#brew_calculation) `(user_id, brew_session_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_calculation_usage_input_user_id_brew_session_id_739b151de47c`: `(user_id, brew_session_id, usage_revision_id)` → [brew_usage_revision](06-brewing.md#brew_usage_revision) `(user_id, brew_session_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_calculation_usage_input_value_effective_extract_59d998cf1e76`: `effective_extract_as_is_percent <> 'NaN'::numeric AND effective_extract_as_is_percent >= 0 AND effective_extract_as_is_percent <= 100`.
- `ck_calculation_usage_input_value_effective_extract_02fd3e620289`: `effective_extract_as_is_percent_source IN ('Snapshot', 'Reference', 'Unknown')`.
- `ck_calculation_usage_input_effective_extract_as_is_521792a8175d`: `(effective_extract_as_is_percent_source = 'Unknown') = (effective_extract_as_is_percent IS NULL)`.
- `ck_calculation_usage_input_value_effective_alpha_acid_percent`: `effective_alpha_acid_percent <> 'NaN'::numeric AND effective_alpha_acid_percent >= 0 AND effective_alpha_acid_percent <= 100`.
- `ck_calculation_usage_input_value_effective_alpha_a_f2d89e78ccf4`: `effective_alpha_acid_percent_source IN ('Snapshot', 'Unknown')`.
- `ck_calculation_usage_input_effective_alpha_acid_percent_known`: `(effective_alpha_acid_percent_source = 'Unknown') = (effective_alpha_acid_percent IS NULL)`.
- `ck_calculation_usage_input_value_effective_color_ebc`: `effective_color_ebc <> 'NaN'::numeric AND effective_color_ebc >= 0`.
- `ck_calculation_usage_input_value_effective_color_ebc_source`: `effective_color_ebc_source IN ('Snapshot', 'Reference', 'Unknown')`.
- `ck_calculation_usage_input_effective_color_ebc_known`: `(effective_color_ebc_source = 'Unknown') = (effective_color_ebc IS NULL)`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_calculation_usage_input_ref_canonical_at_calculation_id`: btree `(canonical_at_calculation_id)`. FK lookup/join: canonical_ingredient.
- `ix_calculation_usage_input_ref_ingredient_reference_id`: btree `(ingredient_reference_id)`. FK lookup/join: ingredient_reference.
- `ix_calculation_usage_input_ref_user_id_brew_sessio_97638b14ef29`: btree `(user_id, brew_session_id, calculation_id)`. FK lookup/join: brew_calculation.
- `ix_calculation_usage_input_ref_user_id_brew_sessio_924a97dc7a55`: btree `(user_id, brew_session_id, usage_revision_id)`. FK lookup/join: brew_usage_revision.

## calculation_measurement_input

Точная ревизия входа исторического расчёта.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `calculation_id` | `uuid` | нет | — | — |  |
| `brew_session_id` | `uuid` | нет | — | — |  |
| `measurement_revision_id` | `uuid` | нет | — | — |  |
| `correction_id` | `uuid` | да | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `role` | `varchar(40)` | да | — | — | Явная роль замера именно в этом расчёте; исторические/неразмеченные входы остаются NULL |

PK `pk_calculation_measurement_input`: `id`.

Уникальные ограничения:

- `uq_calculation_measurement_input_owner`: `(user_id, id)`.
- `uq_calculation_measurement_input_input`: `(user_id, calculation_id, measurement_revision_id)`.
- `uq_calculation_measurement_input_role`: `(user_id, calculation_id, role)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_calculation_measurement_input_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_calculation_measurement_input_user_id_brew_sess_76228d82ca43`: `(user_id, brew_session_id, calculation_id)` → [brew_calculation](06-brewing.md#brew_calculation) `(user_id, brew_session_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_calculation_measurement_input_user_id_brew_sess_10d27cc78c7d`: `(user_id, brew_session_id, measurement_revision_id)` → [measurement_revision](06-brewing.md#measurement_revision) `(user_id, brew_session_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_calculation_measurement_input_user_id_measureme_9b917840b1c3`: `(user_id, measurement_revision_id, correction_id)` → [measurement_correction](06-brewing.md#measurement_correction) `(user_id, measurement_revision_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_calculation_measurement_input_value_role`: `role IN ('OG', 'FG', 'PreBoilGravity', 'PreBoilVolume', 'PostBoilVolume', 'IntoFermenterVolume', 'PackagedVolume')`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_calculation_measurement_input_ref_user_id_brew__299b30495c27`: btree `(user_id, brew_session_id, calculation_id)`. FK lookup/join: brew_calculation.
- `ix_calculation_measurement_input_ref_user_id_brew__9266b6b99589`: btree `(user_id, brew_session_id, measurement_revision_id)`. FK lookup/join: measurement_revision.
- `ix_calculation_measurement_input_ref_user_id_measu_df7285dbcf3b`: btree `(user_id, measurement_revision_id, correction_id)`. FK lookup/join: measurement_correction.

## brew_event

Дополнительная неизменяемая хронология, не event sourcing.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `brew_session_id` | `uuid` | нет | — | — |  |
| `operation_id` | `uuid` | нет | — | — |  |
| `kind` | `text` | нет | — | — |  |
| `occurred_at` | `timestamptz` | да | — | — | UTC; timestamptz |
| `description` | `text` | нет | — | — |  |
| `step_id` | `uuid` | да | — | — |  |
| `usage_id` | `uuid` | да | — | — |  |
| `measurement_id` | `uuid` | да | — | — |  |
| `metadata` | `jsonb` | да | — | — | Только поясняющий контекст; количества/измерения хранятся отдельно |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |

PK `pk_brew_event`: `id`.

Уникальные ограничения:

- `uq_brew_event_owner`: `(user_id, id)`.
- `uq_brew_event_anchor_user_id_brew_session_id_id`: `(user_id, brew_session_id, id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_brew_event_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_event_user_id_brew_session_id`: `(user_id, brew_session_id)` → [brew_session](06-brewing.md#brew_session) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_event_user_id_operation_id`: `(user_id, operation_id)` → [domain_operation](01-identity.md#domain_operation) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_event_user_id_brew_session_id_step_id`: `(user_id, brew_session_id, step_id)` → [brew_session_step](06-brewing.md#brew_session_step) `(user_id, brew_session_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_event_user_id_brew_session_id_usage_id`: `(user_id, brew_session_id, usage_id)` → [brew_ingredient_usage](06-brewing.md#brew_ingredient_usage) `(user_id, brew_session_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_event_user_id_brew_session_id_measurement_id`: `(user_id, brew_session_id, measurement_id)` → [brew_measurement](06-brewing.md#brew_measurement) `(user_id, brew_session_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_brew_event_value_kind`: `btrim(kind) <> ''`.
- `ck_brew_event_value_description`: `btrim(description) <> ''`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_brew_event_timeline`: btree `(user_id, brew_session_id, created_at, id)`. Полная история записи событий, без выдуманного occurred_at.
- `ix_brew_event_ref_user_id_operation_id`: btree `(user_id, operation_id)`. FK lookup/join: domain_operation.
- `ix_brew_event_ref_user_id_brew_session_id_step_id`: btree `(user_id, brew_session_id, step_id)`. FK lookup/join: brew_session_step.
- `ix_brew_event_ref_user_id_brew_session_id_usage_id`: btree `(user_id, brew_session_id, usage_id)`. FK lookup/join: brew_ingredient_usage.
- `ix_brew_event_ref_user_id_brew_session_id_measurement_id`: btree `(user_id, brew_session_id, measurement_id)`. FK lookup/join: brew_measurement.

## brew_equipment_use

Фактический интервал занятости и снимок применённого оборудования.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `brew_session_id` | `uuid` | нет | — | — |  |
| `brew_plan_id` | `uuid` | нет | — | — |  |
| `plan_equipment_id` | `uuid` | да | — | — |  |
| `equipment_id` | `uuid` | нет | — | — |  |
| `role` | `text` | нет | — | — |  |
| `name_snapshot` | `text` | нет | — | — |  |
| `capacity_ml` | `numeric(18,6)` | да | — | ml |  |
| `watts` | `integer` | да | — | W |  |
| `started_at` | `timestamptz` | нет | — | — | UTC; timestamptz |
| `ended_at` | `timestamptz` | да | — | — | UTC; timestamptz |
| `end_event_id` | `uuid` | да | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `updated_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | UTC; timestamptz |
| `concurrency_version` | `bigint` | нет | `1` | — | Версия оптимистической конкуренции; не номер рецепта |
| `plan_revision_id` | `uuid` | нет | — | — |  |

PK `pk_brew_equipment_use`: `id`.

Уникальные ограничения:

- `uq_brew_equipment_use_owner`: `(user_id, id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_brew_equipment_use_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_equipment_use_user_id_equipment_id`: `(user_id, equipment_id)` → [equipment](03-equipment-water.md#equipment) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_equipment_use_user_id_brew_plan_id_plan_re_95c30e23ed4c`: `(user_id, brew_plan_id, plan_revision_id, brew_session_id)` → [brew_session](06-brewing.md#brew_session) `(user_id, brew_plan_id, plan_revision_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_equipment_use_user_id_brew_plan_id_plan_re_b2d4f5e07855`: `(user_id, brew_plan_id, plan_revision_id, plan_equipment_id)` → [brew_plan_equipment](04-recipes-plans.md#brew_plan_equipment) `(user_id, brew_plan_id, plan_revision_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_equipment_use_user_id_brew_session_id_end_event_id`: `(user_id, brew_session_id, end_event_id)` → [brew_event](06-brewing.md#brew_event) `(user_id, brew_session_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_brew_equipment_use_value_role`: `btrim(role) <> ''`.
- `ck_brew_equipment_use_value_name_snapshot`: `btrim(name_snapshot) <> ''`.
- `ck_brew_equipment_use_value_capacity_ml`: `capacity_ml <> 'NaN'::numeric AND capacity_ml >= 0`.
- `ck_brew_equipment_use_value_watts`: `watts >= 1`.
- `ck_brew_equipment_use_value_concurrency_version`: `concurrency_version >= 1`.
- `ck_brew_equipment_use_end`: `(ended_at IS NULL) = (end_event_id IS NULL) AND (ended_at IS NULL OR ended_at >= started_at)`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_brew_equipment_use_occupied`: btree `(user_id, equipment_id, started_at)` WHERE `ended_at IS NULL`. Предупреждение о занятости; не запрет пересечения.
- `ix_brew_equipment_use_ref_user_id_equipment_id`: btree `(user_id, equipment_id)`. FK lookup/join: equipment.
- `ix_brew_equipment_use_ref_user_id_brew_plan_id_pla_05e5330dd066`: btree `(user_id, brew_plan_id, plan_revision_id, brew_session_id)`. FK lookup/join: brew_session.
- `ix_brew_equipment_use_ref_user_id_brew_plan_id_pla_fd4283992be3`: btree `(user_id, brew_plan_id, plan_revision_id, plan_equipment_id)`. FK lookup/join: brew_plan_equipment.
- `ix_brew_equipment_use_ref_user_id_brew_session_id_end_event_id`: btree `(user_id, brew_session_id, end_event_id)`. FK lookup/join: brew_event.

Правила сервиса/истории:

- Нет EXCLUDE/уникальности, запрещающей пересечение: конфликт — предупреждение.
- Ферментер занят с фактического заполнения до фактического освобождения при розливе/переливе; Cancelled и плановая дата его автоматически не освобождают.

## packaging_entry

Будущие количества тары, без отдельного складского учёта упаковки.

Этап: Позже. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `brew_session_id` | `uuid` | нет | — | — |  |
| `container_kind` | `text` | нет | — | — |  |
| `filled_count` | `integer` | нет | — | — |  |
| `nominal_volume_ml` | `numeric(18,6)` | нет | — | ml |  |
| `packaged_on` | `date` | нет | — | — |  |
| `operation_id` | `uuid` | нет | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |

PK `pk_packaging_entry`: `id`.

Уникальные ограничения:

- `uq_packaging_entry_owner`: `(user_id, id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_packaging_entry_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_packaging_entry_user_id_brew_session_id`: `(user_id, brew_session_id)` → [brew_session](06-brewing.md#brew_session) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_packaging_entry_user_id_operation_id`: `(user_id, operation_id)` → [domain_operation](01-identity.md#domain_operation) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_packaging_entry_value_container_kind`: `btrim(container_kind) <> ''`.
- `ck_packaging_entry_value_filled_count`: `filled_count >= 1`.
- `ck_packaging_entry_value_nominal_volume_ml`: `nominal_volume_ml <> 'NaN'::numeric AND nominal_volume_ml >= 0`.
- `ck_packaging_entry_positive_quantity`: `nominal_volume_ml > 0`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_packaging_entry_ref_user_id_brew_session_id`: btree `(user_id, brew_session_id)`. FK lookup/join: brew_session.
- `ix_packaging_entry_ref_user_id_operation_id`: btree `(user_id, operation_id)`. FK lookup/join: domain_operation.
