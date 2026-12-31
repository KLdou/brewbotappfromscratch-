# Магазины и покупки: последующий этап

Статус: **Реализована схема хранения**. Миграция: `20261231103857_TelegramReceiptOutboxLink`. Сверка с PostgreSQL 18.6 пройдена; см. [свидетельство](../verification-actual-result-inputs-2026-12-15.md). Этап бизнес-функций остаётся отдельным.

Сгенерировано из [catalog.py](../catalog.py); редактируйте исходное описание, затем запускайте render.py.

[Обзор карты](../../database-map.md) · [SVG для браузера](../svg/08-stores.svg) · [Правила схемы](../../2026-10-07-database-design.md)

В ER ниже показаны ключевые связи; полный состав колонок, составные FK и их действия перечислены в словаре.

```mermaid
erDiagram
    store ||--o{ store_offer : store_id
    canonical_ingredient o|--o{ store_offer : canonical_ingredient_id
    store_offer ||--o{ store_offer_history : store_offer_id
    store ||--o{ store_delivery_rule : store_id
    brew_plan o|--o{ shopping_list : brew_plan_id
    shopping_list ||--o{ shopping_list_item : shopping_list_id
    canonical_ingredient o|--o{ shopping_list_item : canonical_ingredient_id
    store_offer o|--o{ shopping_list_item : store_offer_id
    store {
        uuid id PK
    }
    store_offer {
        uuid id PK
        uuid store_id FK
        uuid canonical_ingredient_id FK
    }
    store_offer_history {
        uuid id PK
        uuid store_offer_id FK
    }
    store_delivery_rule {
        uuid id PK
        uuid store_id FK
    }
    shopping_list {
        uuid id PK
        uuid user_id FK
        uuid brew_plan_id FK
    }
    shopping_list_item {
        uuid id PK
        uuid user_id FK
        uuid shopping_list_id FK
        uuid canonical_ingredient_id FK
        uuid store_offer_id FK
    }
```

## store

Абстрактный магазин; парсер выбирается кодом.

Этап: Первый выпуск: только модель; парсеры позже. Владелец: глобальные/инфраструктурные данные.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `key` | `text` | нет | — | — |  |
| `name` | `text` | нет | — | — |  |
| `base_url` | `text` | нет | — | — |  |
| `default_currency` | `char(3)` | нет | — | — |  |
| `region` | `text` | да | — | — |  |
| `is_active` | `boolean` | нет | `true` | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `updated_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | UTC; timestamptz |
| `concurrency_version` | `bigint` | нет | `1` | — | Версия оптимистической конкуренции; не номер рецепта |
| `archived_at` | `timestamptz` | да | — | — | UTC; timestamptz |

PK `pk_store`: `id`.

Уникальные ограничения:

- `uq_store_key`: `(key)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

Нет.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_store_value_key`: `btrim(key) <> ''`.
- `ck_store_value_name`: `btrim(name) <> ''`.
- `ck_store_value_base_url`: `btrim(base_url) <> ''`.
- `ck_store_value_default_currency`: `default_currency ~ '^[A-Z]{3}$'`.
- `ck_store_value_region`: `btrim(region) <> ''`.
- `ck_store_value_concurrency_version`: `concurrency_version >= 1`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

Нет; нужные пути покрыты PK/UNIQUE.

## store_offer

Конкретная упаковка магазина, без глобального Product/Manufacturer.

Этап: Первый выпуск: только модель; парсеры позже. Владелец: глобальные/инфраструктурные данные.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `store_id` | `uuid` | нет | — | — |  |
| `canonical_ingredient_id` | `uuid` | да | — | — |  |
| `source_key` | `text` | да | — | — |  |
| `original_name` | `text` | нет | — | — |  |
| `url` | `text` | нет | — | — |  |
| `package_amount` | `numeric(18,6)` | нет | — | package_unit | Количество в указанной базовой единице |
| `package_unit` | `varchar(40)` | нет | — | — | g: масса; ml: объём; each: счётные единицы |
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
| `regular_price` | `numeric(18,4)` | да | — | currency / selected_currency |  |
| `current_price` | `numeric(18,4)` | да | — | currency / selected_currency |  |
| `price_whole` | `numeric(18,4)` | да | — | currency / selected_currency |  |
| `price_milled` | `numeric(18,4)` | да | — | currency / selected_currency |  |
| `currency` | `char(3)` | нет | — | — |  |
| `in_stock` | `boolean` | нет | — | — |  |
| `mapping_status` | `varchar(40)` | нет | — | — |  |
| `mapping_confirmed` | `boolean` | нет | `false` | — |  |
| `last_seen_at` | `timestamptz` | да | — | — | UTC; timestamptz |
| `last_successful_update_at` | `timestamptz` | да | — | — | UTC; timestamptz |
| `missing_since` | `timestamptz` | да | — | — | UTC; timestamptz |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `updated_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | UTC; timestamptz |
| `concurrency_version` | `bigint` | нет | `1` | — | Версия оптимистической конкуренции; не номер рецепта |
| `archived_at` | `timestamptz` | да | — | — | UTC; timestamptz |

PK `pk_store_offer`: `id`.

Уникальные ограничения:

Нет дополнительных UNIQUE.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_store_offer_store_id`: `(store_id)` → [store](08-stores.md#store) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_store_offer_canonical_ingredient_id`: `(canonical_ingredient_id)` → [canonical_ingredient](02-dictionary.md#canonical_ingredient) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_store_offer_value_source_key`: `btrim(source_key) <> ''`.
- `ck_store_offer_value_original_name`: `btrim(original_name) <> ''`.
- `ck_store_offer_value_url`: `btrim(url) <> ''`.
- `ck_store_offer_value_package_amount`: `package_amount <> 'NaN'::numeric AND package_amount >= 0`.
- `ck_store_offer_value_package_unit`: `package_unit IN ('g', 'ml', 'each')`.
- `ck_store_offer_value_ingredient_kind`: `ingredient_kind IN ('Malt', 'Hop', 'Yeast', 'WaterAddition', 'Adjunct', 'FiningOrProcessingAid', 'Other')`.
- `ck_store_offer_value_manufacturer_name`: `btrim(manufacturer_name) <> ''`.
- `ck_store_offer_value_country_of_origin`: `btrim(country_of_origin) <> ''`.
- `ck_store_offer_value_form`: `btrim(form) <> ''`.
- `ck_store_offer_value_crop_year`: `crop_year >= 1900`.
- `ck_store_offer_value_alpha_acid_percent`: `alpha_acid_percent <> 'NaN'::numeric AND alpha_acid_percent >= 0 AND alpha_acid_percent <= 100`.
- `ck_store_offer_value_color_ebc`: `color_ebc <> 'NaN'::numeric AND color_ebc >= 0`.
- `ck_store_offer_value_extract_percent`: `extract_percent <> 'NaN'::numeric AND extract_percent >= 0 AND extract_percent <= 100`.
- `ck_store_offer_value_extract_basis`: `extract_basis IN ('AsIs', 'DryBasis', 'Unknown')`.
- `ck_store_offer_value_moisture_percent`: `moisture_percent <> 'NaN'::numeric AND moisture_percent >= 0 AND moisture_percent <= 100`.
- `ck_store_offer_value_concentration_percent`: `concentration_percent <> 'NaN'::numeric AND concentration_percent >= 0 AND concentration_percent <= 100`.
- `ck_store_offer_value_concentration_basis`: `concentration_basis IN ('MassFraction', 'VolumeFraction', 'Unknown')`.
- `ck_store_offer_value_density_g_per_ml`: `density_g_per_ml <> 'NaN'::numeric AND density_g_per_ml >= 0`.
- `ck_store_offer_value_grain_state`: `grain_state IN ('Whole', 'Milled')`.
- `ck_store_offer_value_regular_price`: `regular_price <> 'NaN'::numeric AND regular_price >= 0`.
- `ck_store_offer_value_current_price`: `current_price <> 'NaN'::numeric AND current_price >= 0`.
- `ck_store_offer_value_price_whole`: `price_whole <> 'NaN'::numeric AND price_whole >= 0`.
- `ck_store_offer_value_price_milled`: `price_milled <> 'NaN'::numeric AND price_milled >= 0`.
- `ck_store_offer_value_currency`: `currency ~ '^[A-Z]{3}$'`.
- `ck_store_offer_value_mapping_status`: `mapping_status IN ('Mapped', 'NeedsReview', 'Unmapped')`.
- `ck_store_offer_value_concurrency_version`: `concurrency_version >= 1`.
- `ck_store_offer_mapping`: `(mapping_status <> 'Mapped' OR canonical_ingredient_id IS NOT NULL) AND (mapping_status <> 'Unmapped' OR canonical_ingredient_id IS NULL) AND (NOT mapping_confirmed OR mapping_status = 'Mapped')`.
- `ck_store_offer_package_count`: `package_unit <> 'each' OR package_amount = trunc(package_amount)`.
- `ck_store_offer_density_positive`: `density_g_per_ml IS NULL OR density_g_per_ml > 0`.
- `ck_store_offer_extract_basis`: `extract_percent IS NULL OR extract_basis IS NOT NULL`.
- `ck_store_offer_concentration_basis`: `concentration_percent IS NULL OR concentration_basis IS NOT NULL`.
- `ck_store_offer_positive_quantity`: `package_amount > 0`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_store_offer_source_key`: UNIQUE btree `(store_id, source_key)` WHERE `source_key IS NOT NULL`. Стабильная идентичность предложения внутри магазина.
- `ix_store_offer_active_url`: UNIQUE btree `(store_id, url)` WHERE `archived_at IS NULL`. Не дублировать активную страницу.
- `ix_store_offer_recommend`: btree `(store_id, canonical_ingredient_id, in_stock, id)` WHERE `archived_at IS NULL AND mapping_status = 'Mapped'`. Допустимые предложения магазина.
- `ix_store_offer_name`: btree `(store_id, lower(original_name) text_pattern_ops)`. Поиск изменившегося URL; имя не является уникальным.
- `ix_store_offer_ref_canonical_ingredient_id`: btree `(canonical_ingredient_id)`. FK lookup/join: canonical_ingredient.

Правила сервиса/истории:

- Подтверждённая mapping не меняется парсером; Names не уникальны. Unmapped/NeedsReview не участвуют в рекомендациях.
- URL может изменяться у той же записи; исчезновение страницы и InStock=false различаются. Нормализованная цена/кг только производная.

## store_offer_history

История только существенных изменений цены/наличия.

Этап: Первый выпуск: только модель; парсеры позже. Владелец: глобальные/инфраструктурные данные.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `store_offer_id` | `uuid` | нет | — | — |  |
| `observed_at` | `timestamptz` | нет | — | — | UTC; timestamptz |
| `regular_price` | `numeric(18,4)` | да | — | currency / selected_currency |  |
| `current_price` | `numeric(18,4)` | да | — | currency / selected_currency |  |
| `price_whole` | `numeric(18,4)` | да | — | currency / selected_currency |  |
| `price_milled` | `numeric(18,4)` | да | — | currency / selected_currency |  |
| `currency` | `char(3)` | нет | — | — |  |
| `in_stock` | `boolean` | нет | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |

PK `pk_store_offer_history`: `id`.

Уникальные ограничения:

Нет дополнительных UNIQUE.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_store_offer_history_store_offer_id`: `(store_offer_id)` → [store_offer](08-stores.md#store_offer) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_store_offer_history_value_regular_price`: `regular_price <> 'NaN'::numeric AND regular_price >= 0`.
- `ck_store_offer_history_value_current_price`: `current_price <> 'NaN'::numeric AND current_price >= 0`.
- `ck_store_offer_history_value_price_whole`: `price_whole <> 'NaN'::numeric AND price_whole >= 0`.
- `ck_store_offer_history_value_price_milled`: `price_milled <> 'NaN'::numeric AND price_milled >= 0`.
- `ck_store_offer_history_value_currency`: `currency ~ '^[A-Z]{3}$'`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_store_offer_history_history`: btree `(store_offer_id, observed_at DESC, id)`. История цены/наличия.

## store_delivery_rule

Простой диапазон subtotal и цена доставки; не движок зон.

Этап: Позже: магазины/покупки. Владелец: глобальные/инфраструктурные данные.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `store_id` | `uuid` | нет | — | — |  |
| `subtotal_from` | `numeric(18,4)` | нет | — | currency / selected_currency |  |
| `subtotal_to` | `numeric(18,4)` | да | — | currency / selected_currency |  |
| `delivery_price` | `numeric(18,4)` | нет | — | currency / selected_currency |  |
| `currency` | `char(3)` | нет | — | — |  |
| `is_active` | `boolean` | нет | `true` | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `updated_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | UTC; timestamptz |
| `concurrency_version` | `bigint` | нет | `1` | — | Версия оптимистической конкуренции; не номер рецепта |

PK `pk_store_delivery_rule`: `id`.

Уникальные ограничения:

Нет дополнительных UNIQUE.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_store_delivery_rule_store_id`: `(store_id)` → [store](08-stores.md#store) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_store_delivery_rule_value_subtotal_from`: `subtotal_from <> 'NaN'::numeric AND subtotal_from >= 0`.
- `ck_store_delivery_rule_value_subtotal_to`: `subtotal_to <> 'NaN'::numeric AND subtotal_to >= 0`.
- `ck_store_delivery_rule_value_delivery_price`: `delivery_price <> 'NaN'::numeric AND delivery_price >= 0`.
- `ck_store_delivery_rule_value_currency`: `currency ~ '^[A-Z]{3}$'`.
- `ck_store_delivery_rule_value_concurrency_version`: `concurrency_version >= 1`.
- `ck_store_delivery_rule_range`: `subtotal_to IS NULL OR subtotal_to > subtotal_from`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_store_delivery_rule_ref_store_id`: btree `(store_id)`. FK lookup/join: store.

Правила сервиса/истории:

- Диапазоны внутри store/currency не пересекаются; проверяет административный сервис под блокировкой магазина.

## shopping_list

Список и история покупки без отдельной модели Order.

Этап: Позже: магазины/покупки. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `brew_plan_id` | `uuid` | да | — | — |  |
| `status` | `varchar(40)` | нет | — | — |  |
| `completed_at` | `timestamptz` | да | — | — | UTC; timestamptz |
| `notes` | `text` | да | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `updated_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | UTC; timestamptz |
| `concurrency_version` | `bigint` | нет | `1` | — | Версия оптимистической конкуренции; не номер рецепта |
| `archived_at` | `timestamptz` | да | — | — | UTC; timestamptz |

PK `pk_shopping_list`: `id`.

Уникальные ограничения:

- `uq_shopping_list_owner`: `(user_id, id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_shopping_list_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_shopping_list_user_id_brew_plan_id`: `(user_id, brew_plan_id)` → [brew_plan](04-recipes-plans.md#brew_plan) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_shopping_list_value_status`: `status IN ('Draft', 'Open', 'Completed', 'Cancelled')`.
- `ck_shopping_list_value_notes`: `btrim(notes) <> ''`.
- `ck_shopping_list_value_concurrency_version`: `concurrency_version >= 1`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_shopping_list_ref_user_id_brew_plan_id`: btree `(user_id, brew_plan_id)`. FK lookup/join: brew_plan.

## shopping_list_item

Нужно купить и выбранный вариант упаковки; факт покупки — InventoryItem/valuation.

Этап: Позже: магазины/покупки. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `shopping_list_id` | `uuid` | нет | — | — |  |
| `canonical_ingredient_id` | `uuid` | да | — | — |  |
| `original_name` | `text` | нет | — | — |  |
| `required_amount` | `numeric(18,6)` | нет | — | required_unit | Количество в указанной базовой единице |
| `required_unit` | `varchar(40)` | нет | — | — | g: масса; ml: объём; each: счётные единицы |
| `store_offer_id` | `uuid` | да | — | — |  |
| `planned_package_count` | `integer` | да | — | — |  |
| `grain_state` | `varchar(40)` | да | — | — |  |
| `status` | `varchar(40)` | нет | — | — |  |
| `selected_package_amount` | `numeric(18,6)` | да | — | selected_package_unit |  |
| `selected_package_unit` | `varchar(40)` | да | — | — |  |
| `selected_package_price` | `numeric(18,4)` | да | — | currency / selected_currency |  |
| `selected_currency` | `char(3)` | да | — | — |  |
| `purchased_at` | `timestamptz` | да | — | — | UTC; timestamptz |
| `notes` | `text` | да | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `updated_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | UTC; timestamptz |
| `concurrency_version` | `bigint` | нет | `1` | — | Версия оптимистической конкуренции; не номер рецепта |

PK `pk_shopping_list_item`: `id`.

Уникальные ограничения:

- `uq_shopping_list_item_owner`: `(user_id, id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_shopping_list_item_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_shopping_list_item_user_id_shopping_list_id`: `(user_id, shopping_list_id)` → [shopping_list](08-stores.md#shopping_list) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_shopping_list_item_canonical_ingredient_id`: `(canonical_ingredient_id)` → [canonical_ingredient](02-dictionary.md#canonical_ingredient) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_shopping_list_item_store_offer_id`: `(store_offer_id)` → [store_offer](08-stores.md#store_offer) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_shopping_list_item_value_original_name`: `btrim(original_name) <> ''`.
- `ck_shopping_list_item_value_required_amount`: `required_amount <> 'NaN'::numeric AND required_amount >= 0`.
- `ck_shopping_list_item_value_required_unit`: `required_unit IN ('g', 'ml', 'each')`.
- `ck_shopping_list_item_value_planned_package_count`: `planned_package_count >= 1`.
- `ck_shopping_list_item_value_grain_state`: `grain_state IN ('Whole', 'Milled')`.
- `ck_shopping_list_item_value_status`: `status IN ('Planned', 'Purchased', 'Unavailable', 'Skipped')`.
- `ck_shopping_list_item_value_selected_package_amount`: `selected_package_amount <> 'NaN'::numeric AND selected_package_amount >= 0`.
- `ck_shopping_list_item_value_selected_package_unit`: `selected_package_unit IN ('g', 'ml', 'each')`.
- `ck_shopping_list_item_value_selected_package_price`: `selected_package_price <> 'NaN'::numeric AND selected_package_price >= 0`.
- `ck_shopping_list_item_value_selected_currency`: `selected_currency ~ '^[A-Z]{3}$'`.
- `ck_shopping_list_item_value_notes`: `btrim(notes) <> ''`.
- `ck_shopping_list_item_value_concurrency_version`: `concurrency_version >= 1`.
- `ck_shopping_list_item_required_count`: `required_unit <> 'each' OR required_amount = trunc(required_amount)`.
- `ck_shopping_list_item_positive_quantity`: `required_amount > 0`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_shopping_list_item_ref_user_id_shopping_list_id`: btree `(user_id, shopping_list_id)`. FK lookup/join: shopping_list.
- `ix_shopping_list_item_ref_canonical_ingredient_id`: btree `(canonical_ingredient_id)`. FK lookup/join: canonical_ingredient.
- `ix_shopping_list_item_ref_store_offer_id`: btree `(store_offer_id)`. FK lookup/join: store_offer.

Правила сервиса/истории:

- Фактическая покупка создаёт целые InventoryItem с initial_amount и valuation. Actual purchased amount — сумма пакетов, а не RequiredAmount.
