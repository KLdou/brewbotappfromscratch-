# Упаковки, складской журнал и резервы

Статус: **Реализована схема хранения**. Миграция: `20261231103857_TelegramReceiptOutboxLink`. Сверка с PostgreSQL 18.6 пройдена; см. [свидетельство](../verification-actual-result-inputs-2026-12-15.md). Этап бизнес-функций остаётся отдельным.

Сгенерировано из [catalog.py](../catalog.py); редактируйте исходное описание, затем запускайте render.py.

[Обзор карты](../../database-map.md) · [SVG для браузера](../svg/05-inventory.svg) · [Правила схемы](../../2026-10-07-database-design.md)

В ER ниже показаны ключевые связи; полный состав колонок, составные FK и их действия перечислены в словаре.

```mermaid
erDiagram
    canonical_ingredient o|--o{ inventory_item : canonical_ingredient_id
    shopping_list_item o|--o{ inventory_item : shopping_list_item_id
    inventory_valuation o|--o| inventory_item : current_valuation_id
    inventory_item ||--o{ inventory_valuation : inventory_item_id
    domain_operation ||--o{ inventory_valuation : operation_id
    inventory_item ||--o{ inventory_transaction : inventory_item_id
    domain_operation ||--o{ inventory_transaction : operation_id
    inventory_transaction o|--o{ inventory_transaction : correction_of_id
    canonical_ingredient o|--o{ inventory_reservation : canonical_ingredient_id
    inventory_item o|--o{ inventory_reservation : inventory_item_id
    brew_plan_revision ||--o{ inventory_reservation : plan_revision_id
    brew_plan_ingredient ||--o| inventory_reservation : plan_ingredient_id
    inventory_reservation ||--o{ reservation_event : reservation_id
    domain_operation ||--o{ reservation_event : operation_id
    inventory_item ||--o{ inventory_mapping_event : inventory_item_id
    canonical_ingredient o|--o{ inventory_mapping_event : old_canonical_id
    canonical_ingredient o|--o{ inventory_mapping_event : new_canonical_id
    domain_operation ||--o{ inventory_mapping_event : operation_id
    canonical_ingredient ||--o{ ingredient_stock_policy : canonical_ingredient_id
    inventory_item {
        uuid id PK
        uuid user_id FK
        uuid canonical_ingredient_id FK
        uuid shopping_list_item_id FK
        uuid current_valuation_id FK
    }
    inventory_valuation {
        uuid id PK
        uuid user_id FK
        uuid inventory_item_id FK
        uuid operation_id FK
    }
    inventory_transaction {
        uuid id PK
        uuid user_id FK
        uuid inventory_item_id FK
        uuid operation_id FK
        uuid correction_of_id FK
    }
    inventory_reservation {
        uuid id PK
        uuid user_id FK
        uuid brew_plan_id FK
        uuid plan_ingredient_id FK
        uuid canonical_ingredient_id FK
        uuid inventory_item_id FK
        uuid plan_revision_id FK
    }
    reservation_event {
        uuid id PK
        uuid user_id FK
        uuid reservation_id FK
        uuid operation_id FK
    }
    inventory_mapping_event {
        uuid id PK
        uuid user_id FK
        uuid inventory_item_id FK
        uuid old_canonical_id FK
        uuid new_canonical_id FK
        uuid operation_id FK
    }
    ingredient_stock_policy {
        uuid id PK
        uuid user_id FK
        uuid canonical_ingredient_id FK
    }
```

## inventory_item

Одна физическая упаковка/партия.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `canonical_ingredient_id` | `uuid` | да | — | — |  |
| `original_name` | `text` | нет | — | — |  |
| `initial_amount` | `numeric(18,6)` | нет | — | initial_unit | Количество в указанной базовой единице |
| `initial_unit` | `varchar(40)` | нет | — | — | g: масса; ml: объём; each: счётные единицы |
| `current_amount` | `numeric(18,6)` | нет | — | initial_unit |  |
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
| `package_state` | `varchar(40)` | нет | `'Unknown'` | — |  |
| `purchased_on` | `date` | да | — | — |  |
| `opened_on` | `date` | да | — | — |  |
| `best_before` | `date` | да | — | — |  |
| `milled_on` | `date` | да | — | — |  |
| `storage_location` | `text` | да | — | — |  |
| `shopping_list_item_id` | `uuid` | да | — | — |  |
| `current_valuation_id` | `uuid` | да | — | — |  |
| `notes` | `text` | да | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `updated_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | UTC; timestamptz |
| `concurrency_version` | `bigint` | нет | `1` | — | Версия оптимистической конкуренции; не номер рецепта |
| `archived_at` | `timestamptz` | да | — | — | UTC; timestamptz |

PK `pk_inventory_item`: `id`.

Уникальные ограничения:

- `uq_inventory_item_owner`: `(user_id, id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_inventory_item_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_inventory_item_canonical_ingredient_id`: `(canonical_ingredient_id)` → [canonical_ingredient](02-dictionary.md#canonical_ingredient) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_inventory_item_user_id_shopping_list_item_id`: `(user_id, shopping_list_item_id)` → [shopping_list_item](08-stores.md#shopping_list_item) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_inventory_item_user_id_id_current_valuation_id`: `(user_id, id, current_valuation_id)` → [inventory_valuation](05-inventory.md#inventory_valuation) `(user_id, inventory_item_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_inventory_item_value_original_name`: `btrim(original_name) <> ''`.
- `ck_inventory_item_value_initial_amount`: `initial_amount <> 'NaN'::numeric AND initial_amount >= 0`.
- `ck_inventory_item_value_initial_unit`: `initial_unit IN ('g', 'ml', 'each')`.
- `ck_inventory_item_value_current_amount`: `current_amount <> 'NaN'::numeric AND current_amount >= 0`.
- `ck_inventory_item_value_ingredient_kind`: `ingredient_kind IN ('Malt', 'Hop', 'Yeast', 'WaterAddition', 'Adjunct', 'FiningOrProcessingAid', 'Other')`.
- `ck_inventory_item_value_manufacturer_name`: `btrim(manufacturer_name) <> ''`.
- `ck_inventory_item_value_country_of_origin`: `btrim(country_of_origin) <> ''`.
- `ck_inventory_item_value_form`: `btrim(form) <> ''`.
- `ck_inventory_item_value_crop_year`: `crop_year >= 1900`.
- `ck_inventory_item_value_alpha_acid_percent`: `alpha_acid_percent <> 'NaN'::numeric AND alpha_acid_percent >= 0 AND alpha_acid_percent <= 100`.
- `ck_inventory_item_value_color_ebc`: `color_ebc <> 'NaN'::numeric AND color_ebc >= 0`.
- `ck_inventory_item_value_extract_percent`: `extract_percent <> 'NaN'::numeric AND extract_percent >= 0 AND extract_percent <= 100`.
- `ck_inventory_item_value_extract_basis`: `extract_basis IN ('AsIs', 'DryBasis', 'Unknown')`.
- `ck_inventory_item_value_moisture_percent`: `moisture_percent <> 'NaN'::numeric AND moisture_percent >= 0 AND moisture_percent <= 100`.
- `ck_inventory_item_value_concentration_percent`: `concentration_percent <> 'NaN'::numeric AND concentration_percent >= 0 AND concentration_percent <= 100`.
- `ck_inventory_item_value_concentration_basis`: `concentration_basis IN ('MassFraction', 'VolumeFraction', 'Unknown')`.
- `ck_inventory_item_value_density_g_per_ml`: `density_g_per_ml <> 'NaN'::numeric AND density_g_per_ml >= 0`.
- `ck_inventory_item_value_grain_state`: `grain_state IN ('Whole', 'Milled')`.
- `ck_inventory_item_value_package_state`: `package_state IN ('Sealed', 'Open', 'Unknown')`.
- `ck_inventory_item_value_storage_location`: `btrim(storage_location) <> ''`.
- `ck_inventory_item_value_notes`: `btrim(notes) <> ''`.
- `ck_inventory_item_value_concurrency_version`: `concurrency_version >= 1`.
- `ck_inventory_item_initial_count`: `initial_unit <> 'each' OR initial_amount = trunc(initial_amount)`.
- `ck_inventory_item_density_positive`: `density_g_per_ml IS NULL OR density_g_per_ml > 0`.
- `ck_inventory_item_extract_basis`: `extract_percent IS NULL OR extract_basis IS NOT NULL`.
- `ck_inventory_item_concentration_basis`: `concentration_percent IS NULL OR concentration_basis IS NOT NULL`.
- `ck_inventory_item_current_count`: `initial_unit <> 'each' OR current_amount = trunc(current_amount)`.
- `ck_inventory_item_initial_positive`: `initial_amount > 0`.
- `ck_inventory_item_open_date`: `opened_on IS NULL OR package_state = 'Open'`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_inventory_item_active_canonical`: btree `(user_id, canonical_ingredient_id, initial_unit, id)` WHERE `archived_at IS NULL`. Физический остаток по ингредиенту и размерности.
- `ix_inventory_item_open_choice`: btree `(user_id, canonical_ingredient_id, best_before, opened_on, id)` WHERE `archived_at IS NULL AND package_state = 'Open' AND current_amount > 0`. Кандидаты открытых упаковок, включая неизвестную дату открытия; срок на дату операции проверяет код.
- `ix_inventory_item_ref_canonical_ingredient_id`: btree `(canonical_ingredient_id)`. FK lookup/join: canonical_ingredient.
- `ix_inventory_item_ref_user_id_shopping_list_item_id`: btree `(user_id, shopping_list_item_id)`. FK lookup/join: shopping_list_item.

Правила сервиса/истории:

- initial_amount/unit неизменяемы; current_amount — проверяемая проекция суммы журнала с начальным приходом.
- Одна упаковка не объединяется с другой по имени/Canonical. Разные размерности не суммируются.

## inventory_valuation

Неизменяемая стоимость упаковки/базового количества.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `inventory_item_id` | `uuid` | нет | — | — |  |
| `price` | `numeric(18,4)` | нет | — | currency / selected_currency |  |
| `currency` | `char(3)` | нет | — | — |  |
| `basis_amount` | `numeric(18,6)` | нет | — | basis_unit |  |
| `basis_unit` | `varchar(40)` | нет | — | — |  |
| `source` | `text` | нет | — | — |  |
| `operation_id` | `uuid` | нет | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |

PK `pk_inventory_valuation`: `id`.

Уникальные ограничения:

- `uq_inventory_valuation_owner`: `(user_id, id)`.
- `uq_inventory_valuation_anchor_user_id_inventory_item_id_id`: `(user_id, inventory_item_id, id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_inventory_valuation_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_inventory_valuation_user_id_inventory_item_id`: `(user_id, inventory_item_id)` → [inventory_item](05-inventory.md#inventory_item) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_inventory_valuation_user_id_operation_id`: `(user_id, operation_id)` → [domain_operation](01-identity.md#domain_operation) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_inventory_valuation_value_price`: `price <> 'NaN'::numeric AND price >= 0`.
- `ck_inventory_valuation_value_currency`: `currency ~ '^[A-Z]{3}$'`.
- `ck_inventory_valuation_value_basis_amount`: `basis_amount <> 'NaN'::numeric AND basis_amount >= 0`.
- `ck_inventory_valuation_value_basis_unit`: `basis_unit IN ('g', 'ml', 'each')`.
- `ck_inventory_valuation_value_source`: `btrim(source) <> ''`.
- `ck_inventory_valuation_basis_positive`: `basis_amount > 0`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_inventory_valuation_ref_user_id_operation_id`: btree `(user_id, operation_id)`. FK lookup/join: domain_operation.

Правила сервиса/истории:

- Цена неизвестна: строки нет. Коррекция цены создаёт новую строку; старые usage-ревизии сохраняют прежнюю valuation_id.

## inventory_transaction

Неизменяемое изменение количества; нет обязательной ссылки на варку.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `inventory_item_id` | `uuid` | нет | — | — |  |
| `operation_id` | `uuid` | нет | — | — |  |
| `line_number` | `integer` | нет | — | — |  |
| `kind` | `varchar(40)` | нет | — | — |  |
| `amount_delta` | `numeric(18,6)` | нет | — | InventoryItem.initial_unit |  |
| `correction_of_id` | `uuid` | да | — | — |  |
| `occurred_at` | `timestamptz` | да | — | — | UTC; timestamptz |
| `reason` | `text` | нет | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |

PK `pk_inventory_transaction`: `id`.

Уникальные ограничения:

- `uq_inventory_transaction_owner`: `(user_id, id)`.
- `uq_inventory_transaction_operation_line`: `(user_id, operation_id, line_number)`.
- `uq_inventory_transaction_anchor_user_id_inventory_item_id_id`: `(user_id, inventory_item_id, id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_inventory_transaction_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_inventory_transaction_user_id_inventory_item_id`: `(user_id, inventory_item_id)` → [inventory_item](05-inventory.md#inventory_item) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_inventory_transaction_user_id_operation_id`: `(user_id, operation_id)` → [domain_operation](01-identity.md#domain_operation) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_inventory_transaction_user_id_inventory_item_id_d11e0dfda39b`: `(user_id, inventory_item_id, correction_of_id)` → [inventory_transaction](05-inventory.md#inventory_transaction) `(user_id, inventory_item_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_inventory_transaction_value_line_number`: `line_number >= 0`.
- `ck_inventory_transaction_value_kind`: `kind IN ('Receipt', 'Purchase', 'BrewUsage', 'ManualAdjustment', 'Waste', 'Correction', 'Return', 'Other')`.
- `ck_inventory_transaction_value_amount_delta`: `amount_delta <> 'NaN'::numeric`.
- `ck_inventory_transaction_value_reason`: `btrim(reason) <> ''`.
- `ck_inventory_transaction_nonzero`: `amount_delta <> 0`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_inventory_transaction_history`: btree `(user_id, inventory_item_id, created_at DESC, id)`. История упаковки с устойчивой пагинацией.
- `ix_inventory_transaction_ref_user_id_inventory_ite_6a8e7e40f0c5`: btree `(user_id, inventory_item_id, correction_of_id)`. FK lookup/join: inventory_transaction.

## inventory_reservation

Потребность плана и текущая выделенная часть; дефицит вычисляется.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `brew_plan_id` | `uuid` | нет | — | — |  |
| `plan_ingredient_id` | `uuid` | нет | — | — |  |
| `canonical_ingredient_id` | `uuid` | да | — | — |  |
| `inventory_item_id` | `uuid` | да | — | — |  |
| `required_amount` | `numeric(18,6)` | нет | — | required_unit | Количество в указанной базовой единице |
| `required_unit` | `varchar(40)` | нет | — | — | g: масса; ml: объём; each: счётные единицы |
| `fulfilled_amount` | `numeric(18,6)` | нет | — | required_unit |  |
| `reserved_amount` | `numeric(18,6)` | нет | — | required_unit |  |
| `status` | `varchar(40)` | нет | — | — |  |
| `expires_at` | `timestamptz` | да | — | — | UTC; timestamptz |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `updated_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | UTC; timestamptz |
| `concurrency_version` | `bigint` | нет | `1` | — | Версия оптимистической конкуренции; не номер рецепта |
| `plan_revision_id` | `uuid` | нет | — | — |  |

PK `pk_inventory_reservation`: `id`.

Уникальные ограничения:

- `uq_inventory_reservation_owner`: `(user_id, id)`.
- `uq_inventory_reservation_ingredient`: `(user_id, brew_plan_id, plan_ingredient_id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_inventory_reservation_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_inventory_reservation_canonical_ingredient_id`: `(canonical_ingredient_id)` → [canonical_ingredient](02-dictionary.md#canonical_ingredient) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_inventory_reservation_user_id_inventory_item_id`: `(user_id, inventory_item_id)` → [inventory_item](05-inventory.md#inventory_item) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_inventory_reservation_user_id_brew_plan_id_plan_revision_id`: `(user_id, brew_plan_id, plan_revision_id)` → [brew_plan_revision](04-recipes-plans.md#brew_plan_revision) `(user_id, brew_plan_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_inventory_reservation_user_id_brew_plan_id_plan_e84eb1875763`: `(user_id, brew_plan_id, plan_revision_id, plan_ingredient_id)` → [brew_plan_ingredient](04-recipes-plans.md#brew_plan_ingredient) `(user_id, brew_plan_id, plan_revision_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_inventory_reservation_value_required_amount`: `required_amount <> 'NaN'::numeric AND required_amount >= 0`.
- `ck_inventory_reservation_value_required_unit`: `required_unit IN ('g', 'ml', 'each')`.
- `ck_inventory_reservation_value_fulfilled_amount`: `fulfilled_amount <> 'NaN'::numeric AND fulfilled_amount >= 0`.
- `ck_inventory_reservation_value_reserved_amount`: `reserved_amount <> 'NaN'::numeric AND reserved_amount >= 0`.
- `ck_inventory_reservation_value_status`: `status IN ('Active', 'Fulfilled', 'Released', 'Cancelled')`.
- `ck_inventory_reservation_value_concurrency_version`: `concurrency_version >= 1`.
- `ck_inventory_reservation_identity`: `canonical_ingredient_id IS NOT NULL OR inventory_item_id IS NOT NULL`.
- `ck_inventory_reservation_accounting`: `fulfilled_amount + reserved_amount <= required_amount`.
- `ck_inventory_reservation_inactive`: `status = 'Active' OR reserved_amount = 0`.
- `ck_inventory_reservation_required_count`: `required_unit <> 'each' OR required_amount = trunc(required_amount)`.
- `ck_inventory_reservation_count`: `required_unit <> 'each' OR (fulfilled_amount = trunc(fulfilled_amount) AND reserved_amount = trunc(reserved_amount))`.
- `ck_inventory_reservation_positive_quantity`: `required_amount > 0`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_inventory_reservation_active_requirement`: btree `(user_id, canonical_ingredient_id, required_unit, brew_plan_id)` WHERE `status = 'Active'`. Чужие резервы и общая доступность.
- `ix_inventory_reservation_active_package`: btree `(user_id, inventory_item_id)` WHERE `status = 'Active' AND inventory_item_id IS NOT NULL`. Резервы конкретной несопоставленной упаковки.
- `ix_inventory_reservation_ref_canonical_ingredient_id`: btree `(canonical_ingredient_id)`. FK lookup/join: canonical_ingredient.
- `ix_inventory_reservation_ref_user_id_inventory_item_id`: btree `(user_id, inventory_item_id)`. FK lookup/join: inventory_item.
- `ix_inventory_reservation_ref_user_id_brew_plan_id__b9eb6bf119b6`: btree `(user_id, brew_plan_id, plan_revision_id)`. FK lookup/join: brew_plan_revision.

Правила сервиса/истории:

- Потребность без Canonical обязательно привязана к конкретной упаковке; с Canonical может быть без упаковки.
- Первое выделение происходит при переходе плана Draft -> Planned одной Application-командой. Draft использует строки состава для предварительного расчёта, а не активные reservations.
- required_amount не стирается при потере обеспечения. deficit = max(required - fulfilled - reserved, 0).
- Плановая дата варки не expires_at; в первом выпуске expires_at NULL, освобождение по явной операции.

## reservation_event

История выделения, расхода, освобождения и дефицита.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `reservation_id` | `uuid` | нет | — | — |  |
| `operation_id` | `uuid` | нет | — | — |  |
| `reserved_delta` | `numeric(18,6)` | нет | — | InventoryReservation.required_unit |  |
| `fulfilled_delta` | `numeric(18,6)` | нет | — | InventoryReservation.required_unit |  |
| `reason` | `text` | нет | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |

PK `pk_reservation_event`: `id`.

Уникальные ограничения:

- `uq_reservation_event_owner`: `(user_id, id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_reservation_event_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_reservation_event_user_id_reservation_id`: `(user_id, reservation_id)` → [inventory_reservation](05-inventory.md#inventory_reservation) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_reservation_event_user_id_operation_id`: `(user_id, operation_id)` → [domain_operation](01-identity.md#domain_operation) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_reservation_event_value_reserved_delta`: `reserved_delta <> 'NaN'::numeric`.
- `ck_reservation_event_value_fulfilled_delta`: `fulfilled_delta <> 'NaN'::numeric`.
- `ck_reservation_event_value_reason`: `btrim(reason) <> ''`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_reservation_event_ref_user_id_reservation_id`: btree `(user_id, reservation_id)`. FK lookup/join: inventory_reservation.
- `ix_reservation_event_ref_user_id_operation_id`: btree `(user_id, operation_id)`. FK lookup/join: domain_operation.

## inventory_mapping_event

История подтверждённой канонической классификации упаковки.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `inventory_item_id` | `uuid` | нет | — | — |  |
| `old_canonical_id` | `uuid` | да | — | — |  |
| `new_canonical_id` | `uuid` | да | — | — |  |
| `operation_id` | `uuid` | нет | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |

PK `pk_inventory_mapping_event`: `id`.

Уникальные ограничения:

- `uq_inventory_mapping_event_owner`: `(user_id, id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_inventory_mapping_event_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_inventory_mapping_event_user_id_inventory_item_id`: `(user_id, inventory_item_id)` → [inventory_item](05-inventory.md#inventory_item) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_inventory_mapping_event_old_canonical_id`: `(old_canonical_id)` → [canonical_ingredient](02-dictionary.md#canonical_ingredient) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_inventory_mapping_event_new_canonical_id`: `(new_canonical_id)` → [canonical_ingredient](02-dictionary.md#canonical_ingredient) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_inventory_mapping_event_user_id_operation_id`: `(user_id, operation_id)` → [domain_operation](01-identity.md#domain_operation) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

Нет дополнительных CHECK.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_inventory_mapping_event_ref_user_id_inventory_item_id`: btree `(user_id, inventory_item_id)`. FK lookup/join: inventory_item.
- `ix_inventory_mapping_event_ref_old_canonical_id`: btree `(old_canonical_id)`. FK lookup/join: canonical_ingredient.
- `ix_inventory_mapping_event_ref_new_canonical_id`: btree `(new_canonical_id)`. FK lookup/join: canonical_ingredient.
- `ix_inventory_mapping_event_ref_user_id_operation_id`: btree `(user_id, operation_id)`. FK lookup/join: domain_operation.

Правила сервиса/истории:

- Команда меняет текущую классификацию связанных actual-usage; исходные снимки свойств не переписываются.

## ingredient_stock_policy

Явное пользовательское исключение для бытовых ингредиентов.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `canonical_ingredient_id` | `uuid` | нет | — | — |  |
| `mode` | `varchar(40)` | нет | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `updated_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | UTC; timestamptz |
| `concurrency_version` | `bigint` | нет | `1` | — | Версия оптимистической конкуренции; не номер рецепта |

PK `pk_ingredient_stock_policy`: `id`.

Уникальные ограничения:

- `uq_ingredient_stock_policy_owner`: `(user_id, id)`.
- `uq_ingredient_stock_policy_ingredient`: `(user_id, canonical_ingredient_id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_ingredient_stock_policy_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_ingredient_stock_policy_canonical_ingredient_id`: `(canonical_ingredient_id)` → [canonical_ingredient](02-dictionary.md#canonical_ingredient) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_ingredient_stock_policy_value_mode`: `mode IN ('Tracked', 'AssumedAvailable')`.
- `ck_ingredient_stock_policy_value_concurrency_version`: `concurrency_version >= 1`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_ingredient_stock_policy_ref_canonical_ingredient_id`: btree `(canonical_ingredient_id)`. FK lookup/join: canonical_ingredient.

Правила сервиса/истории:

- Никакой массовой фиктивной записи соли/сахара на склад; расход без склада допускается только по явной политике.
