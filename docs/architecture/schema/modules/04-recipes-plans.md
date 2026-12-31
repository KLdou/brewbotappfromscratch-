# Рецепты, снимки и планы

Статус: **Реализована схема хранения**. Миграция: `20261231103857_TelegramReceiptOutboxLink`. Сверка с PostgreSQL 18.6 пройдена; см. [свидетельство](../verification-actual-result-inputs-2026-12-15.md). Этап бизнес-функций остаётся отдельным.

Сгенерировано из [catalog.py](../catalog.py); редактируйте исходное описание, затем запускайте render.py.

[Обзор карты](../../database-map.md) · [SVG для браузера](../svg/04-recipes-plans.svg) · [Правила схемы](../../2026-10-07-database-design.md)

В ER ниже показаны ключевые связи; полный состав колонок, составные FK и их действия перечислены в словаре.

```mermaid
erDiagram
    recipe o|--o{ recipe : copied_from_recipe_id
    recipe_version o|--o| recipe : current_version_id
    recipe ||--o{ recipe_version : recipe_id
    beer_style o|--o{ recipe_version : beer_style_id
    calculation_policy o|--o{ recipe_version : calculation_policy_id
    domain_operation ||--o{ recipe_version : proposal_operation_id
    recipe_version o|--o{ recipe_version : parent_version_id
    recipe_version ||--o{ recipe_ingredient : recipe_version_id
    canonical_ingredient o|--o{ recipe_ingredient : canonical_ingredient_id
    recipe_version ||--o{ recipe_step : recipe_version_id
    recipe_step o|--o{ recipe_step : parent_step_id
    recipe_ingredient o|--o{ recipe_step : ingredient_id
    recipe_version ||--o{ brew_plan : source_recipe_version_id
    brew_plan_revision ||--o| brew_plan : current_revision_id
    brew_plan_revision o|--o| brew_plan : frozen_revision_id
    brew_calculation o|--o| brew_plan : current_calculation_id
    canonical_ingredient o|--o{ brew_plan_ingredient : canonical_ingredient_id
    inventory_item o|--o{ brew_plan_ingredient : unmapped_package_id
    ingredient_reference o|--o{ brew_plan_ingredient : ingredient_reference_id
    brew_plan_revision ||--o{ brew_plan_ingredient : source_recipe_version_id
    recipe_ingredient o|--o{ brew_plan_ingredient : source_ingredient_id
    brew_plan_revision ||--o{ brew_plan_step : source_recipe_version_id
    recipe_step o|--o{ brew_plan_step : source_step_id
    brew_plan_step o|--o{ brew_plan_step : parent_step_id
    brew_plan_ingredient o|--o{ brew_plan_step : ingredient_id
    brew_plan ||--o{ brew_plan_equipment : brew_plan_id
    equipment ||--o{ brew_plan_equipment : equipment_id
    brew_plan_revision ||--o{ brew_plan_equipment : plan_revision_id
    equipment_power o|--o{ brew_plan_equipment : power_id
    brew_plan ||--o{ brew_plan_water : brew_plan_id
    water_profile o|--o{ brew_plan_water : water_profile_id
    brew_plan_revision ||--o{ brew_plan_water : plan_revision_id
    brew_plan_revision ||--o{ brew_plan_water_addition : plan_revision_id
    brew_plan_water ||--o{ brew_plan_water_addition : water_group_id
    brew_plan_ingredient ||--o| brew_plan_water_addition : ingredient_id
    beer_style o|--o{ brew_plan_revision : beer_style_id
    calculation_policy o|--o{ brew_plan_revision : calculation_policy_id
    domain_operation ||--o{ brew_plan_revision : operation_id
    brew_plan ||--o{ brew_plan_revision : source_recipe_version_id
    recipe {
        uuid id PK
        uuid user_id FK
        uuid current_version_id FK
        uuid copied_from_recipe_id FK
    }
    recipe_version {
        uuid id PK
        uuid user_id FK
        uuid recipe_id FK
        uuid parent_version_id FK
        uuid beer_style_id FK
        uuid calculation_policy_id FK
        uuid proposal_operation_id FK
    }
    recipe_ingredient {
        uuid id PK
        uuid user_id FK
        uuid recipe_version_id FK
        uuid canonical_ingredient_id FK
    }
    recipe_step {
        uuid id PK
        uuid user_id FK
        uuid recipe_version_id FK
        uuid parent_step_id FK
        uuid ingredient_id FK
    }
    brew_plan {
        uuid id PK
        uuid user_id FK
        uuid source_recipe_version_id FK
        uuid current_calculation_id FK
        uuid current_revision_id FK
        uuid frozen_revision_id FK
    }
    brew_plan_ingredient {
        uuid id PK
        uuid user_id FK
        uuid brew_plan_id FK
        uuid source_recipe_version_id FK
        uuid source_ingredient_id FK
        uuid canonical_ingredient_id FK
        uuid unmapped_package_id FK
        uuid ingredient_reference_id FK
        uuid plan_revision_id FK
    }
    brew_plan_step {
        uuid id PK
        uuid user_id FK
        uuid brew_plan_id FK
        uuid source_recipe_version_id FK
        uuid source_step_id FK
        uuid parent_step_id FK
        uuid ingredient_id FK
        uuid plan_revision_id FK
    }
    brew_plan_equipment {
        uuid id PK
        uuid user_id FK
        uuid brew_plan_id FK
        uuid equipment_id FK
        uuid power_id FK
        uuid plan_revision_id FK
    }
    brew_plan_water {
        uuid id PK
        uuid user_id FK
        uuid brew_plan_id FK
        uuid water_profile_id FK
        uuid plan_revision_id FK
    }
    brew_plan_water_addition {
        uuid id PK
        uuid user_id FK
        uuid brew_plan_id FK
        uuid water_group_id FK
        uuid ingredient_id FK
        uuid plan_revision_id FK
    }
    brew_plan_revision {
        uuid id PK
        uuid user_id FK
        uuid brew_plan_id FK
        uuid source_recipe_version_id FK
        uuid beer_style_id FK
        uuid calculation_policy_id FK
        uuid operation_id FK
    }
```

## recipe

Идентичность рецепта и принятая текущая ревизия.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `name` | `text` | нет | — | — |  |
| `state` | `varchar(40)` | нет | — | — |  |
| `visibility` | `varchar(40)` | нет | `'Private'` | — |  |
| `current_version_id` | `uuid` | да | — | — |  |
| `copied_from_recipe_id` | `uuid` | да | — | — |  |
| `internal_notes` | `text` | да | — | — |  |
| `public_notes` | `text` | да | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `updated_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | UTC; timestamptz |
| `concurrency_version` | `bigint` | нет | `1` | — | Версия оптимистической конкуренции; не номер рецепта |
| `archived_at` | `timestamptz` | да | — | — | UTC; timestamptz |

PK `pk_recipe`: `id`.

Уникальные ограничения:

- `uq_recipe_owner`: `(user_id, id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_recipe_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_recipe_copied_from_recipe_id`: `(copied_from_recipe_id)` → [recipe](04-recipes-plans.md#recipe) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_recipe_user_id_id_current_version_id`: `(user_id, id, current_version_id)` → [recipe_version](04-recipes-plans.md#recipe_version) `(user_id, recipe_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_recipe_value_name`: `btrim(name) <> ''`.
- `ck_recipe_value_state`: `state IN ('Proposed', 'Saved')`.
- `ck_recipe_value_visibility`: `visibility IN ('Private', 'Unlisted', 'Public')`.
- `ck_recipe_value_internal_notes`: `btrim(internal_notes) <> ''`.
- `ck_recipe_value_public_notes`: `btrim(public_notes) <> ''`.
- `ck_recipe_value_concurrency_version`: `concurrency_version >= 1`.
- `ck_recipe_saved_current`: `state <> 'Saved' OR current_version_id IS NOT NULL`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_recipe_viewer`: btree `(user_id, updated_at DESC, id)` WHERE `archived_at IS NULL`. Изолированные списки viewer.
- `ix_recipe_ref_copied_from_recipe_id`: btree `(copied_from_recipe_id)`. FK lookup/join: recipe.

Правила сервиса/истории:

- Proposed — внутренний черновик, не сохранённый пользователем рецепт; viewer его не показывает.
- Публичное копирование отложено; единственная намеренная межвладельческая ссылка — provenance copied_from_recipe_id.

## recipe_version

Неизменяемое содержимое ревизии, включая имя и источник.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `recipe_id` | `uuid` | нет | — | — |  |
| `revision_number` | `integer` | нет | — | — |  |
| `parent_version_id` | `uuid` | да | — | — |  |
| `name_snapshot` | `text` | нет | — | — |  |
| `beer_style_id` | `uuid` | да | — | — |  |
| `target_volume_ml` | `numeric(18,6)` | да | — | ml |  |
| `target_volume_basis` | `varchar(40)` | да | — | — |  |
| `target_og_brix` | `numeric(18,6)` | да | — | °Brix |  |
| `target_fg_brix` | `numeric(18,6)` | да | — | °Brix |  |
| `target_abv_percent` | `numeric(18,6)` | да | — | % |  |
| `target_ibu` | `numeric(18,6)` | да | — | IBU |  |
| `target_color_ebc` | `numeric(18,6)` | да | — | EBC |  |
| `efficiency_percent` | `numeric(18,6)` | да | — | % |  |
| `efficiency_basis` | `varchar(40)` | да | — | — |  |
| `calculation_policy_id` | `uuid` | да | — | — |  |
| `source_kind` | `text` | нет | — | — | Dialogue/Generated сейчас; импорт позже |
| `source_url` | `text` | да | — | — |  |
| `source_name` | `text` | да | — | — |  |
| `source_author` | `text` | да | — | — |  |
| `source_format` | `text` | да | — | — |  |
| `source_raw` | `jsonb` | да | — | — | Неизменяемый исходный материал; не замена типизированным строкам |
| `proposal_operation_id` | `uuid` | нет | — | — |  |
| `accepted_at` | `timestamptz` | да | — | — | UTC; timestamptz |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |

PK `pk_recipe_version`: `id`.

Уникальные ограничения:

- `uq_recipe_version_owner`: `(user_id, id)`.
- `uq_recipe_version_revision`: `(user_id, recipe_id, revision_number)`.
- `uq_recipe_version_anchor_user_id_recipe_id_id`: `(user_id, recipe_id, id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_recipe_version_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_recipe_version_user_id_recipe_id`: `(user_id, recipe_id)` → [recipe](04-recipes-plans.md#recipe) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_recipe_version_beer_style_id`: `(beer_style_id)` → [beer_style](02-dictionary.md#beer_style) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_recipe_version_calculation_policy_id`: `(calculation_policy_id)` → [calculation_policy](02-dictionary.md#calculation_policy) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_recipe_version_user_id_proposal_operation_id`: `(user_id, proposal_operation_id)` → [domain_operation](01-identity.md#domain_operation) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_recipe_version_user_id_recipe_id_parent_version_id`: `(user_id, recipe_id, parent_version_id)` → [recipe_version](04-recipes-plans.md#recipe_version) `(user_id, recipe_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_recipe_version_value_revision_number`: `revision_number >= 1`.
- `ck_recipe_version_value_name_snapshot`: `btrim(name_snapshot) <> ''`.
- `ck_recipe_version_value_target_volume_ml`: `target_volume_ml <> 'NaN'::numeric AND target_volume_ml >= 0`.
- `ck_recipe_version_value_target_volume_basis`: `target_volume_basis IN ('PreBoil', 'PostBoil', 'IntoFermenter', 'Packaged')`.
- `ck_recipe_version_value_target_og_brix`: `target_og_brix <> 'NaN'::numeric AND target_og_brix >= 0 AND target_og_brix <= 100`.
- `ck_recipe_version_value_target_fg_brix`: `target_fg_brix <> 'NaN'::numeric AND target_fg_brix <= 100`.
- `ck_recipe_version_value_target_abv_percent`: `target_abv_percent <> 'NaN'::numeric AND target_abv_percent >= 0 AND target_abv_percent <= 100`.
- `ck_recipe_version_value_target_ibu`: `target_ibu <> 'NaN'::numeric AND target_ibu >= 0`.
- `ck_recipe_version_value_target_color_ebc`: `target_color_ebc <> 'NaN'::numeric AND target_color_ebc >= 0`.
- `ck_recipe_version_value_efficiency_percent`: `efficiency_percent <> 'NaN'::numeric AND efficiency_percent >= 0 AND efficiency_percent <= 100`.
- `ck_recipe_version_value_efficiency_basis`: `efficiency_basis IN ('MashExtraction', 'IntoFermenter')`.
- `ck_recipe_version_value_source_kind`: `btrim(source_kind) <> ''`.
- `ck_recipe_version_value_source_url`: `btrim(source_url) <> ''`.
- `ck_recipe_version_value_source_name`: `btrim(source_name) <> ''`.
- `ck_recipe_version_value_source_author`: `btrim(source_author) <> ''`.
- `ck_recipe_version_value_source_format`: `btrim(source_format) <> ''`.
- `ck_recipe_version_volume_basis`: `(target_volume_ml IS NULL) = (target_volume_basis IS NULL)`.
- `ck_recipe_version_efficiency_basis`: `(efficiency_percent IS NULL) = (efficiency_basis IS NULL)`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_recipe_version_ref_beer_style_id`: btree `(beer_style_id)`. FK lookup/join: beer_style.
- `ix_recipe_version_ref_calculation_policy_id`: btree `(calculation_policy_id)`. FK lookup/join: calculation_policy.
- `ix_recipe_version_ref_user_id_proposal_operation_id`: btree `(user_id, proposal_operation_id)`. FK lookup/join: domain_operation.
- `ix_recipe_version_ref_user_id_recipe_id_parent_version_id`: btree `(user_id, recipe_id, parent_version_id)`. FK lookup/join: recipe_version.

Правила сервиса/истории:

- Содержимое и дети вставляются одной транзакцией; после финализации не обновляются. Единственное разрешённое завершение кандидата — accepted_at.
- Правка предложения создаёт новую кандидатную ревизию. Номера могут иметь пропуски; это не concurrency_version.

## recipe_ingredient

Исходная строка состава; AA NULL не является опорой для точной коррекции.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `recipe_version_id` | `uuid` | нет | — | — |  |
| `canonical_ingredient_id` | `uuid` | да | — | — |  |
| `original_name` | `text` | нет | — | — |  |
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
| `position` | `integer` | нет | — | — |  |
| `stage` | `varchar(40)` | нет | — | — |  |
| `notes` | `text` | да | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |

PK `pk_recipe_ingredient`: `id`.

Уникальные ограничения:

- `uq_recipe_ingredient_owner`: `(user_id, id)`.
- `uq_recipe_ingredient_anchor_user_id_recipe_version_id_id`: `(user_id, recipe_version_id, id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_recipe_ingredient_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_recipe_ingredient_user_id_recipe_version_id`: `(user_id, recipe_version_id)` → [recipe_version](04-recipes-plans.md#recipe_version) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_recipe_ingredient_canonical_ingredient_id`: `(canonical_ingredient_id)` → [canonical_ingredient](02-dictionary.md#canonical_ingredient) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_recipe_ingredient_value_original_name`: `btrim(original_name) <> ''`.
- `ck_recipe_ingredient_value_amount`: `amount <> 'NaN'::numeric AND amount >= 0`.
- `ck_recipe_ingredient_value_unit`: `unit IN ('g', 'ml', 'each')`.
- `ck_recipe_ingredient_value_ingredient_kind`: `ingredient_kind IN ('Malt', 'Hop', 'Yeast', 'WaterAddition', 'Adjunct', 'FiningOrProcessingAid', 'Other')`.
- `ck_recipe_ingredient_value_manufacturer_name`: `btrim(manufacturer_name) <> ''`.
- `ck_recipe_ingredient_value_country_of_origin`: `btrim(country_of_origin) <> ''`.
- `ck_recipe_ingredient_value_form`: `btrim(form) <> ''`.
- `ck_recipe_ingredient_value_crop_year`: `crop_year >= 1900`.
- `ck_recipe_ingredient_value_alpha_acid_percent`: `alpha_acid_percent <> 'NaN'::numeric AND alpha_acid_percent >= 0 AND alpha_acid_percent <= 100`.
- `ck_recipe_ingredient_value_color_ebc`: `color_ebc <> 'NaN'::numeric AND color_ebc >= 0`.
- `ck_recipe_ingredient_value_extract_percent`: `extract_percent <> 'NaN'::numeric AND extract_percent >= 0 AND extract_percent <= 100`.
- `ck_recipe_ingredient_value_extract_basis`: `extract_basis IN ('AsIs', 'DryBasis', 'Unknown')`.
- `ck_recipe_ingredient_value_moisture_percent`: `moisture_percent <> 'NaN'::numeric AND moisture_percent >= 0 AND moisture_percent <= 100`.
- `ck_recipe_ingredient_value_concentration_percent`: `concentration_percent <> 'NaN'::numeric AND concentration_percent >= 0 AND concentration_percent <= 100`.
- `ck_recipe_ingredient_value_concentration_basis`: `concentration_basis IN ('MassFraction', 'VolumeFraction', 'Unknown')`.
- `ck_recipe_ingredient_value_density_g_per_ml`: `density_g_per_ml <> 'NaN'::numeric AND density_g_per_ml >= 0`.
- `ck_recipe_ingredient_value_grain_state`: `grain_state IN ('Whole', 'Milled')`.
- `ck_recipe_ingredient_value_position`: `position >= 0`.
- `ck_recipe_ingredient_value_stage`: `stage IN ('Mash', 'Boil', 'Whirlpool', 'Fermentation', 'Packaging', 'WaterTreatment', 'Other')`.
- `ck_recipe_ingredient_value_notes`: `btrim(notes) <> ''`.
- `ck_recipe_ingredient_count`: `unit <> 'each' OR amount = trunc(amount)`.
- `ck_recipe_ingredient_density_positive`: `density_g_per_ml IS NULL OR density_g_per_ml > 0`.
- `ck_recipe_ingredient_extract_basis`: `extract_percent IS NULL OR extract_basis IS NOT NULL`.
- `ck_recipe_ingredient_concentration_basis`: `concentration_percent IS NULL OR concentration_basis IS NOT NULL`.
- `ck_recipe_ingredient_positive_quantity`: `amount > 0`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_recipe_ingredient_ref_canonical_ingredient_id`: btree `(canonical_ingredient_id)`. FK lookup/join: canonical_ingredient.

## recipe_step

Иерархический технологический процесс исходной ревизии.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `recipe_version_id` | `uuid` | нет | — | — |  |
| `parent_step_id` | `uuid` | да | — | — |  |
| `ingredient_id` | `uuid` | да | — | — |  |
| `kind` | `varchar(40)` | нет | — | — |  |
| `position` | `integer` | нет | — | — |  |
| `name` | `text` | нет | — | — |  |
| `description` | `text` | да | — | — |  |
| `duration_seconds` | `integer` | да | — | s |  |
| `relative_offset_seconds` | `integer` | да | — | s |  |
| `temperature_min_c` | `numeric(18,6)` | да | — | °C |  |
| `temperature_max_c` | `numeric(18,6)` | да | — | °C |  |
| `ph_min` | `numeric(18,6)` | да | — | pH |  |
| `ph_max` | `numeric(18,6)` | да | — | pH |  |
| `expected_measurement` | `varchar(40)` | да | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |

PK `pk_recipe_step`: `id`.

Уникальные ограничения:

- `uq_recipe_step_owner`: `(user_id, id)`.
- `uq_recipe_step_anchor_user_id_recipe_version_id_id`: `(user_id, recipe_version_id, id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_recipe_step_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_recipe_step_user_id_recipe_version_id`: `(user_id, recipe_version_id)` → [recipe_version](04-recipes-plans.md#recipe_version) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_recipe_step_user_id_recipe_version_id_parent_step_id`: `(user_id, recipe_version_id, parent_step_id)` → [recipe_step](04-recipes-plans.md#recipe_step) `(user_id, recipe_version_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_recipe_step_user_id_recipe_version_id_ingredient_id`: `(user_id, recipe_version_id, ingredient_id)` → [recipe_ingredient](04-recipes-plans.md#recipe_ingredient) `(user_id, recipe_version_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_recipe_step_value_kind`: `kind IN ('Action', 'Timed', 'Wait', 'Measurement', 'Heating', 'Fermentation')`.
- `ck_recipe_step_value_position`: `position >= 0`.
- `ck_recipe_step_value_name`: `btrim(name) <> ''`.
- `ck_recipe_step_value_description`: `btrim(description) <> ''`.
- `ck_recipe_step_value_duration_seconds`: `duration_seconds >= 0`.
- `ck_recipe_step_value_relative_offset_seconds`: `relative_offset_seconds >= 0`.
- `ck_recipe_step_value_temperature_min_c`: `temperature_min_c <> 'NaN'::numeric AND temperature_min_c >= -273.15`.
- `ck_recipe_step_value_temperature_max_c`: `temperature_max_c <> 'NaN'::numeric AND temperature_max_c >= -273.15`.
- `ck_recipe_step_value_ph_min`: `ph_min <> 'NaN'::numeric AND ph_min >= 0 AND ph_min <= 14`.
- `ck_recipe_step_value_ph_max`: `ph_max <> 'NaN'::numeric AND ph_max >= 0 AND ph_max <= 14`.
- `ck_recipe_step_value_expected_measurement`: `expected_measurement IN ('Density', 'PH', 'Temperature', 'Volume', 'Other')`.
- `ck_recipe_step_temperature_min_c_range`: `temperature_min_c IS NULL OR temperature_max_c IS NULL OR temperature_min_c <= temperature_max_c`.
- `ck_recipe_step_ph_min_range`: `ph_min IS NULL OR ph_max IS NULL OR ph_min <= ph_max`.
- `ck_recipe_step_not_self`: `parent_step_id IS NULL OR parent_step_id <> id`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_recipe_step_ref_user_id_recipe_version_id_parent_step_id`: btree `(user_id, recipe_version_id, parent_step_id)`. FK lookup/join: recipe_step.
- `ix_recipe_step_ref_user_id_recipe_version_id_ingredient_id`: btree `(user_id, recipe_version_id, ingredient_id)`. FK lookup/join: recipe_ingredient.

## brew_plan

Адаптированный план и ссылка на неизменяемую исходную ревизию.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `source_recipe_version_id` | `uuid` | нет | — | — |  |
| `source_recipe_name` | `text` | нет | — | — |  |
| `name` | `text` | нет | — | — |  |
| `status` | `varchar(40)` | нет | — | — |  |
| `scheduled_on` | `date` | да | — | — |  |
| `scheduled_at` | `timestamptz` | да | — | — | UTC; timestamptz |
| `schedule_time_zone` | `text` | да | — | — |  |
| `schedule_precision` | `varchar(40)` | нет | `'Unscheduled'` | — |  |
| `frozen_at` | `timestamptz` | да | — | — | UTC; timestamptz |
| `current_calculation_id` | `uuid` | да | — | — |  |
| `notes` | `text` | да | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `updated_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | UTC; timestamptz |
| `concurrency_version` | `bigint` | нет | `1` | — | Версия оптимистической конкуренции; не номер рецепта |
| `archived_at` | `timestamptz` | да | — | — | UTC; timestamptz |
| `current_revision_id` | `uuid` | нет | — | — |  |
| `frozen_revision_id` | `uuid` | да | — | — |  |

PK `pk_brew_plan`: `id`.

Уникальные ограничения:

- `uq_brew_plan_owner`: `(user_id, id)`.
- `uq_brew_plan_anchor_user_id_id_source_recipe_version_id`: `(user_id, id, source_recipe_version_id)`.
- `uq_brew_plan_anchor_user_id_id_frozen_revision_id`: `(user_id, id, frozen_revision_id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_brew_plan_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_plan_user_id_source_recipe_version_id`: `(user_id, source_recipe_version_id)` → [recipe_version](04-recipes-plans.md#recipe_version) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_plan_user_id_id_current_revision_id`: `(user_id, id, current_revision_id)` → [brew_plan_revision](04-recipes-plans.md#brew_plan_revision) `(user_id, brew_plan_id, id)`; `ON DELETE RESTRICT`; `DEFERRABLE INITIALLY DEFERRED`.
- `fk_brew_plan_user_id_id_frozen_revision_id`: `(user_id, id, frozen_revision_id)` → [brew_plan_revision](04-recipes-plans.md#brew_plan_revision) `(user_id, brew_plan_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_plan_user_id_id_current_revision_id_curren_260c84b9b1d7`: `(user_id, id, current_revision_id, current_calculation_id)` → [brew_calculation](06-brewing.md#brew_calculation) `(user_id, brew_plan_id, plan_revision_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_brew_plan_value_source_recipe_name`: `btrim(source_recipe_name) <> ''`.
- `ck_brew_plan_value_name`: `btrim(name) <> ''`.
- `ck_brew_plan_value_status`: `status IN ('Draft', 'Planned', 'Started', 'Cancelled', 'Completed')`.
- `ck_brew_plan_value_schedule_time_zone`: `btrim(schedule_time_zone) <> ''`.
- `ck_brew_plan_value_schedule_precision`: `schedule_precision IN ('Unscheduled', 'Date', 'Instant')`.
- `ck_brew_plan_value_notes`: `btrim(notes) <> ''`.
- `ck_brew_plan_value_concurrency_version`: `concurrency_version >= 1`.
- `ck_brew_plan_schedule`: `(schedule_precision = 'Unscheduled' AND scheduled_on IS NULL AND scheduled_at IS NULL AND schedule_time_zone IS NULL) OR (schedule_precision = 'Date' AND scheduled_on IS NOT NULL AND scheduled_at IS NULL AND schedule_time_zone IS NOT NULL) OR (schedule_precision = 'Instant' AND scheduled_on IS NOT NULL AND scheduled_at IS NOT NULL AND schedule_time_zone IS NOT NULL)`.
- `ck_brew_plan_frozen_revision`: `(frozen_at IS NULL) = (frozen_revision_id IS NULL) AND (frozen_revision_id IS NULL OR frozen_revision_id = current_revision_id)`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_brew_plan_viewer`: btree `(user_id, status, updated_at DESC, id)` WHERE `archived_at IS NULL`. Изолированные списки viewer.
- `ix_brew_plan_schedule`: btree `(user_id, scheduled_on DESC, scheduled_at DESC, id)` WHERE `status IN ('Draft', 'Planned')`. Поздние планы по известной дате; NULL/равные даты уточняет код.
- `ix_brew_plan_ref_user_id_source_recipe_version_id`: btree `(user_id, source_recipe_version_id)`. FK lookup/join: recipe_version.

Правила сервиса/истории:

- Изменение Recipe не обновляет план. После frozen_at содержимое и дочерние строки заморожены; lifecycle-status меняется отдельной командой.
- Ready отсутствует: обеспеченность ингредиентами вычисляется отдельно по потребностям, резервам и актуальным остаткам и не меняет lifecycle-status плана.
- Draft показывает потребность и доступность без активных резервов. Переход в Planned создаёт потребности/резервы и выделяет только доступный подходящий запас; нехватка допустима и показывается отдельно.
- Default target_volume_basis IntoFermenter задаёт сервис и записывает явно; DB не придумывает цель при NULL.

## brew_plan_ingredient

Адаптированный состав и сохранённые свойства/допущения.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `brew_plan_id` | `uuid` | нет | — | — |  |
| `source_recipe_version_id` | `uuid` | нет | — | — |  |
| `source_ingredient_id` | `uuid` | да | — | — |  |
| `canonical_ingredient_id` | `uuid` | да | — | — |  |
| `unmapped_package_id` | `uuid` | да | — | — |  |
| `original_name` | `text` | нет | — | — |  |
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
| `ingredient_reference_id` | `uuid` | да | — | — |  |
| `property_basis` | `varchar(40)` | нет | — | — |  |
| `stock_mode` | `varchar(40)` | нет | — | — |  |
| `position` | `integer` | нет | — | — |  |
| `stage` | `varchar(40)` | нет | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `plan_revision_id` | `uuid` | нет | — | — |  |

PK `pk_brew_plan_ingredient`: `id`.

Уникальные ограничения:

- `uq_brew_plan_ingredient_owner`: `(user_id, id)`.
- `uq_brew_plan_ingredient_anchor_user_id_brew_plan_i_9392b48e377a`: `(user_id, brew_plan_id, plan_revision_id, id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_brew_plan_ingredient_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_plan_ingredient_canonical_ingredient_id`: `(canonical_ingredient_id)` → [canonical_ingredient](02-dictionary.md#canonical_ingredient) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_plan_ingredient_user_id_unmapped_package_id`: `(user_id, unmapped_package_id)` → [inventory_item](05-inventory.md#inventory_item) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_plan_ingredient_ingredient_reference_id`: `(ingredient_reference_id)` → [ingredient_reference](02-dictionary.md#ingredient_reference) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_plan_ingredient_user_id_brew_plan_id_plan__376f8636a9a1`: `(user_id, brew_plan_id, plan_revision_id, source_recipe_version_id)` → [brew_plan_revision](04-recipes-plans.md#brew_plan_revision) `(user_id, brew_plan_id, id, source_recipe_version_id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_plan_ingredient_user_id_source_recipe_vers_4cd3a171460f`: `(user_id, source_recipe_version_id, source_ingredient_id)` → [recipe_ingredient](04-recipes-plans.md#recipe_ingredient) `(user_id, recipe_version_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_brew_plan_ingredient_value_original_name`: `btrim(original_name) <> ''`.
- `ck_brew_plan_ingredient_value_amount`: `amount <> 'NaN'::numeric AND amount >= 0`.
- `ck_brew_plan_ingredient_value_unit`: `unit IN ('g', 'ml', 'each')`.
- `ck_brew_plan_ingredient_value_ingredient_kind`: `ingredient_kind IN ('Malt', 'Hop', 'Yeast', 'WaterAddition', 'Adjunct', 'FiningOrProcessingAid', 'Other')`.
- `ck_brew_plan_ingredient_value_manufacturer_name`: `btrim(manufacturer_name) <> ''`.
- `ck_brew_plan_ingredient_value_country_of_origin`: `btrim(country_of_origin) <> ''`.
- `ck_brew_plan_ingredient_value_form`: `btrim(form) <> ''`.
- `ck_brew_plan_ingredient_value_crop_year`: `crop_year >= 1900`.
- `ck_brew_plan_ingredient_value_alpha_acid_percent`: `alpha_acid_percent <> 'NaN'::numeric AND alpha_acid_percent >= 0 AND alpha_acid_percent <= 100`.
- `ck_brew_plan_ingredient_value_color_ebc`: `color_ebc <> 'NaN'::numeric AND color_ebc >= 0`.
- `ck_brew_plan_ingredient_value_extract_percent`: `extract_percent <> 'NaN'::numeric AND extract_percent >= 0 AND extract_percent <= 100`.
- `ck_brew_plan_ingredient_value_extract_basis`: `extract_basis IN ('AsIs', 'DryBasis', 'Unknown')`.
- `ck_brew_plan_ingredient_value_moisture_percent`: `moisture_percent <> 'NaN'::numeric AND moisture_percent >= 0 AND moisture_percent <= 100`.
- `ck_brew_plan_ingredient_value_concentration_percent`: `concentration_percent <> 'NaN'::numeric AND concentration_percent >= 0 AND concentration_percent <= 100`.
- `ck_brew_plan_ingredient_value_concentration_basis`: `concentration_basis IN ('MassFraction', 'VolumeFraction', 'Unknown')`.
- `ck_brew_plan_ingredient_value_density_g_per_ml`: `density_g_per_ml <> 'NaN'::numeric AND density_g_per_ml >= 0`.
- `ck_brew_plan_ingredient_value_grain_state`: `grain_state IN ('Whole', 'Milled')`.
- `ck_brew_plan_ingredient_value_property_basis`: `property_basis IN ('Package', 'Recipe', 'Reference', 'Explicit', 'Unknown')`.
- `ck_brew_plan_ingredient_value_stock_mode`: `stock_mode IN ('Tracked', 'AssumedAvailable')`.
- `ck_brew_plan_ingredient_value_position`: `position >= 0`.
- `ck_brew_plan_ingredient_value_stage`: `stage IN ('Mash', 'Boil', 'Whirlpool', 'Fermentation', 'Packaging', 'WaterTreatment', 'Other')`.
- `ck_brew_plan_ingredient_unmapped_tracked`: `canonical_ingredient_id IS NOT NULL OR stock_mode = 'AssumedAvailable' OR unmapped_package_id IS NOT NULL`.
- `ck_brew_plan_ingredient_count`: `unit <> 'each' OR amount = trunc(amount)`.
- `ck_brew_plan_ingredient_density_positive`: `density_g_per_ml IS NULL OR density_g_per_ml > 0`.
- `ck_brew_plan_ingredient_extract_basis`: `extract_percent IS NULL OR extract_basis IS NOT NULL`.
- `ck_brew_plan_ingredient_concentration_basis`: `concentration_percent IS NULL OR concentration_basis IS NOT NULL`.
- `ck_brew_plan_ingredient_positive_quantity`: `amount > 0`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_brew_plan_ingredient_ref_canonical_ingredient_id`: btree `(canonical_ingredient_id)`. FK lookup/join: canonical_ingredient.
- `ix_brew_plan_ingredient_ref_user_id_unmapped_package_id`: btree `(user_id, unmapped_package_id)`. FK lookup/join: inventory_item.
- `ix_brew_plan_ingredient_ref_ingredient_reference_id`: btree `(ingredient_reference_id)`. FK lookup/join: ingredient_reference.
- `ix_brew_plan_ingredient_ref_user_id_brew_plan_id_p_dd320b58fae7`: btree `(user_id, brew_plan_id, plan_revision_id, source_recipe_version_id)`. FK lookup/join: brew_plan_revision.
- `ix_brew_plan_ingredient_ref_user_id_source_recipe__1c5545834d19`: btree `(user_id, source_recipe_version_id, source_ingredient_id)`. FK lookup/join: recipe_ingredient.

Правила сервиса/истории:

- Строка принадлежит неизменяемой ревизии плана; правка черновика создаёт новый комплект строк.

## brew_plan_step

Плановый процесс, включая брожение, с относительными смещениями.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `brew_plan_id` | `uuid` | нет | — | — |  |
| `source_recipe_version_id` | `uuid` | нет | — | — |  |
| `source_step_id` | `uuid` | да | — | — |  |
| `parent_step_id` | `uuid` | да | — | — |  |
| `ingredient_id` | `uuid` | да | — | — |  |
| `kind` | `varchar(40)` | нет | — | — |  |
| `position` | `integer` | нет | — | — |  |
| `name` | `text` | нет | — | — |  |
| `description` | `text` | да | — | — |  |
| `duration_seconds` | `integer` | да | — | s |  |
| `relative_offset_seconds` | `integer` | да | — | s |  |
| `temperature_min_c` | `numeric(18,6)` | да | — | °C |  |
| `temperature_max_c` | `numeric(18,6)` | да | — | °C |  |
| `ph_min` | `numeric(18,6)` | да | — | pH |  |
| `ph_max` | `numeric(18,6)` | да | — | pH |  |
| `expected_measurement` | `varchar(40)` | да | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `plan_revision_id` | `uuid` | нет | — | — |  |

PK `pk_brew_plan_step`: `id`.

Уникальные ограничения:

- `uq_brew_plan_step_owner`: `(user_id, id)`.
- `uq_brew_plan_step_anchor_user_id_brew_plan_id_plan_62dadaf8a052`: `(user_id, brew_plan_id, plan_revision_id, id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_brew_plan_step_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_plan_step_user_id_brew_plan_id_plan_revisi_625dcf84d1f1`: `(user_id, brew_plan_id, plan_revision_id, source_recipe_version_id)` → [brew_plan_revision](04-recipes-plans.md#brew_plan_revision) `(user_id, brew_plan_id, id, source_recipe_version_id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_plan_step_user_id_source_recipe_version_id_98cdc871d28d`: `(user_id, source_recipe_version_id, source_step_id)` → [recipe_step](04-recipes-plans.md#recipe_step) `(user_id, recipe_version_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_plan_step_user_id_brew_plan_id_plan_revisi_3846fe191a3f`: `(user_id, brew_plan_id, plan_revision_id, parent_step_id)` → [brew_plan_step](04-recipes-plans.md#brew_plan_step) `(user_id, brew_plan_id, plan_revision_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_plan_step_user_id_brew_plan_id_plan_revisi_3f6506d147b0`: `(user_id, brew_plan_id, plan_revision_id, ingredient_id)` → [brew_plan_ingredient](04-recipes-plans.md#brew_plan_ingredient) `(user_id, brew_plan_id, plan_revision_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_brew_plan_step_value_kind`: `kind IN ('Action', 'Timed', 'Wait', 'Measurement', 'Heating', 'Fermentation')`.
- `ck_brew_plan_step_value_position`: `position >= 0`.
- `ck_brew_plan_step_value_name`: `btrim(name) <> ''`.
- `ck_brew_plan_step_value_description`: `btrim(description) <> ''`.
- `ck_brew_plan_step_value_duration_seconds`: `duration_seconds >= 0`.
- `ck_brew_plan_step_value_relative_offset_seconds`: `relative_offset_seconds >= 0`.
- `ck_brew_plan_step_value_temperature_min_c`: `temperature_min_c <> 'NaN'::numeric AND temperature_min_c >= -273.15`.
- `ck_brew_plan_step_value_temperature_max_c`: `temperature_max_c <> 'NaN'::numeric AND temperature_max_c >= -273.15`.
- `ck_brew_plan_step_value_ph_min`: `ph_min <> 'NaN'::numeric AND ph_min >= 0 AND ph_min <= 14`.
- `ck_brew_plan_step_value_ph_max`: `ph_max <> 'NaN'::numeric AND ph_max >= 0 AND ph_max <= 14`.
- `ck_brew_plan_step_value_expected_measurement`: `expected_measurement IN ('Density', 'PH', 'Temperature', 'Volume', 'Other')`.
- `ck_brew_plan_step_temperature_min_c_range`: `temperature_min_c IS NULL OR temperature_max_c IS NULL OR temperature_min_c <= temperature_max_c`.
- `ck_brew_plan_step_ph_min_range`: `ph_min IS NULL OR ph_max IS NULL OR ph_min <= ph_max`.
- `ck_brew_plan_step_not_self`: `parent_step_id IS NULL OR parent_step_id <> id`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_brew_plan_step_ref_user_id_brew_plan_id_plan_re_146763173cb0`: btree `(user_id, brew_plan_id, plan_revision_id, source_recipe_version_id)`. FK lookup/join: brew_plan_revision.
- `ix_brew_plan_step_ref_user_id_source_recipe_versio_07e1661c2f6d`: btree `(user_id, source_recipe_version_id, source_step_id)`. FK lookup/join: recipe_step.
- `ix_brew_plan_step_ref_user_id_brew_plan_id_plan_re_a3c696d9884c`: btree `(user_id, brew_plan_id, plan_revision_id, parent_step_id)`. FK lookup/join: brew_plan_step.
- `ix_brew_plan_step_ref_user_id_brew_plan_id_plan_re_c705b9c12283`: btree `(user_id, brew_plan_id, plan_revision_id, ingredient_id)`. FK lookup/join: brew_plan_ingredient.

Правила сервиса/истории:

- Строка принадлежит неизменяемой ревизии плана; правка черновика создаёт новый комплект строк.

## brew_plan_equipment

Снимок выбранного оборудования и мощности.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `brew_plan_id` | `uuid` | нет | — | — |  |
| `equipment_id` | `uuid` | нет | — | — |  |
| `power_id` | `uuid` | да | — | — |  |
| `role` | `text` | нет | — | — |  |
| `name_snapshot` | `text` | нет | — | — |  |
| `capacity_ml` | `numeric(18,6)` | да | — | ml |  |
| `working_min_ml` | `numeric(18,6)` | да | — | ml |  |
| `working_max_ml` | `numeric(18,6)` | да | — | ml |  |
| `fermentation_max_ml` | `numeric(18,6)` | да | — | ml |  |
| `watts` | `integer` | да | — | W |  |
| `heating_c_per_second` | `numeric(18,6)` | да | — | °C/s |  |
| `boil_off_ml_per_hour` | `numeric(18,6)` | да | — | ml/h |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `plan_revision_id` | `uuid` | нет | — | — |  |

PK `pk_brew_plan_equipment`: `id`.

Уникальные ограничения:

- `uq_brew_plan_equipment_owner`: `(user_id, id)`.
- `uq_brew_plan_equipment_role_equipment`: `(user_id, brew_plan_id, plan_revision_id, role, equipment_id)`.
- `uq_brew_plan_equipment_anchor_user_id_brew_plan_id_99612d0957af`: `(user_id, brew_plan_id, plan_revision_id, id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_brew_plan_equipment_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_plan_equipment_user_id_brew_plan_id`: `(user_id, brew_plan_id)` → [brew_plan](04-recipes-plans.md#brew_plan) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_plan_equipment_user_id_equipment_id`: `(user_id, equipment_id)` → [equipment](03-equipment-water.md#equipment) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_plan_equipment_user_id_brew_plan_id_plan_revision_id`: `(user_id, brew_plan_id, plan_revision_id)` → [brew_plan_revision](04-recipes-plans.md#brew_plan_revision) `(user_id, brew_plan_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_plan_equipment_user_id_equipment_id_power_id`: `(user_id, equipment_id, power_id)` → [equipment_power](03-equipment-water.md#equipment_power) `(user_id, equipment_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_brew_plan_equipment_value_role`: `btrim(role) <> ''`.
- `ck_brew_plan_equipment_value_name_snapshot`: `btrim(name_snapshot) <> ''`.
- `ck_brew_plan_equipment_value_capacity_ml`: `capacity_ml <> 'NaN'::numeric AND capacity_ml >= 0`.
- `ck_brew_plan_equipment_value_working_min_ml`: `working_min_ml <> 'NaN'::numeric AND working_min_ml >= 0`.
- `ck_brew_plan_equipment_value_working_max_ml`: `working_max_ml <> 'NaN'::numeric AND working_max_ml >= 0`.
- `ck_brew_plan_equipment_value_fermentation_max_ml`: `fermentation_max_ml <> 'NaN'::numeric AND fermentation_max_ml >= 0`.
- `ck_brew_plan_equipment_value_watts`: `watts >= 1`.
- `ck_brew_plan_equipment_value_heating_c_per_second`: `heating_c_per_second <> 'NaN'::numeric AND heating_c_per_second >= 0`.
- `ck_brew_plan_equipment_value_boil_off_ml_per_hour`: `boil_off_ml_per_hour <> 'NaN'::numeric AND boil_off_ml_per_hour >= 0`.
- `ck_brew_plan_equipment_working_min_ml_range`: `working_min_ml IS NULL OR working_max_ml IS NULL OR working_min_ml <= working_max_ml`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_brew_plan_equipment_ref_user_id_equipment_id`: btree `(user_id, equipment_id)`. FK lookup/join: equipment.
- `ix_brew_plan_equipment_ref_user_id_equipment_id_power_id`: btree `(user_id, equipment_id, power_id)`. FK lookup/join: equipment_power.

Правила сервиса/истории:

- Строка принадлежит неизменяемой ревизии плана; правка черновика создаёт новый комплект строк.

## brew_plan_water

Отдельная группа Mash/Sparge, ровно один исходный источник.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `brew_plan_id` | `uuid` | нет | — | — |  |
| `kind` | `varchar(40)` | нет | — | — |  |
| `water_profile_id` | `uuid` | да | — | — |  |
| `source_name` | `text` | да | — | — |  |
| `volume_ml` | `numeric(18,6)` | да | — | ml |  |
| `source_ca_ppm` | `numeric(18,6)` | да | — | ppm | ppm, исходные/целевые/расчётные значения различаются префиксом |
| `source_mg_ppm` | `numeric(18,6)` | да | — | ppm | ppm, исходные/целевые/расчётные значения различаются префиксом |
| `source_na_ppm` | `numeric(18,6)` | да | — | ppm | ppm, исходные/целевые/расчётные значения различаются префиксом |
| `source_cl_ppm` | `numeric(18,6)` | да | — | ppm | ppm, исходные/целевые/расчётные значения различаются префиксом |
| `source_so4_ppm` | `numeric(18,6)` | да | — | ppm | ppm, исходные/целевые/расчётные значения различаются префиксом |
| `source_hco3_ppm` | `numeric(18,6)` | да | — | ppm | ppm, исходные/целевые/расчётные значения различаются префиксом |
| `source_ph` | `numeric(18,6)` | да | — | pH |  |
| `target_ca_min_ppm` | `numeric(18,6)` | да | — | ppm |  |
| `target_ca_max_ppm` | `numeric(18,6)` | да | — | ppm |  |
| `target_mg_min_ppm` | `numeric(18,6)` | да | — | ppm |  |
| `target_mg_max_ppm` | `numeric(18,6)` | да | — | ppm |  |
| `target_na_min_ppm` | `numeric(18,6)` | да | — | ppm |  |
| `target_na_max_ppm` | `numeric(18,6)` | да | — | ppm |  |
| `target_cl_min_ppm` | `numeric(18,6)` | да | — | ppm |  |
| `target_cl_max_ppm` | `numeric(18,6)` | да | — | ppm |  |
| `target_so4_min_ppm` | `numeric(18,6)` | да | — | ppm |  |
| `target_so4_max_ppm` | `numeric(18,6)` | да | — | ppm |  |
| `target_hco3_min_ppm` | `numeric(18,6)` | да | — | ppm |  |
| `target_hco3_max_ppm` | `numeric(18,6)` | да | — | ppm |  |
| `predicted_ca_ppm` | `numeric(18,6)` | да | — | ppm | ppm, исходные/целевые/расчётные значения различаются префиксом |
| `predicted_mg_ppm` | `numeric(18,6)` | да | — | ppm | ppm, исходные/целевые/расчётные значения различаются префиксом |
| `predicted_na_ppm` | `numeric(18,6)` | да | — | ppm | ppm, исходные/целевые/расчётные значения различаются префиксом |
| `predicted_cl_ppm` | `numeric(18,6)` | да | — | ppm | ppm, исходные/целевые/расчётные значения различаются префиксом |
| `predicted_so4_ppm` | `numeric(18,6)` | да | — | ppm | ppm, исходные/целевые/расчётные значения различаются префиксом |
| `predicted_hco3_ppm` | `numeric(18,6)` | да | — | ppm | ppm, исходные/целевые/расчётные значения различаются префиксом |
| `treatment_state` | `varchar(40)` | нет | — | — |  |
| `calculation_method` | `text` | да | — | — |  |
| `notes` | `text` | да | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `plan_revision_id` | `uuid` | нет | — | — |  |

PK `pk_brew_plan_water`: `id`.

Уникальные ограничения:

- `uq_brew_plan_water_owner`: `(user_id, id)`.
- `uq_brew_plan_water_group`: `(user_id, brew_plan_id, plan_revision_id, kind)`.
- `uq_brew_plan_water_anchor_user_id_brew_plan_id_pla_7d5c8e37031e`: `(user_id, brew_plan_id, plan_revision_id, id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_brew_plan_water_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_plan_water_user_id_brew_plan_id`: `(user_id, brew_plan_id)` → [brew_plan](04-recipes-plans.md#brew_plan) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_plan_water_user_id_water_profile_id`: `(user_id, water_profile_id)` → [water_profile](03-equipment-water.md#water_profile) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_plan_water_user_id_brew_plan_id_plan_revision_id`: `(user_id, brew_plan_id, plan_revision_id)` → [brew_plan_revision](04-recipes-plans.md#brew_plan_revision) `(user_id, brew_plan_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_brew_plan_water_value_kind`: `kind IN ('Mash', 'Sparge')`.
- `ck_brew_plan_water_value_source_name`: `btrim(source_name) <> ''`.
- `ck_brew_plan_water_value_volume_ml`: `volume_ml <> 'NaN'::numeric AND volume_ml >= 0`.
- `ck_brew_plan_water_value_source_ca_ppm`: `source_ca_ppm <> 'NaN'::numeric AND source_ca_ppm >= 0`.
- `ck_brew_plan_water_value_source_mg_ppm`: `source_mg_ppm <> 'NaN'::numeric AND source_mg_ppm >= 0`.
- `ck_brew_plan_water_value_source_na_ppm`: `source_na_ppm <> 'NaN'::numeric AND source_na_ppm >= 0`.
- `ck_brew_plan_water_value_source_cl_ppm`: `source_cl_ppm <> 'NaN'::numeric AND source_cl_ppm >= 0`.
- `ck_brew_plan_water_value_source_so4_ppm`: `source_so4_ppm <> 'NaN'::numeric AND source_so4_ppm >= 0`.
- `ck_brew_plan_water_value_source_hco3_ppm`: `source_hco3_ppm <> 'NaN'::numeric AND source_hco3_ppm >= 0`.
- `ck_brew_plan_water_value_source_ph`: `source_ph <> 'NaN'::numeric AND source_ph >= 0 AND source_ph <= 14`.
- `ck_brew_plan_water_value_target_ca_min_ppm`: `target_ca_min_ppm <> 'NaN'::numeric AND target_ca_min_ppm >= 0`.
- `ck_brew_plan_water_value_target_ca_max_ppm`: `target_ca_max_ppm <> 'NaN'::numeric AND target_ca_max_ppm >= 0`.
- `ck_brew_plan_water_value_target_mg_min_ppm`: `target_mg_min_ppm <> 'NaN'::numeric AND target_mg_min_ppm >= 0`.
- `ck_brew_plan_water_value_target_mg_max_ppm`: `target_mg_max_ppm <> 'NaN'::numeric AND target_mg_max_ppm >= 0`.
- `ck_brew_plan_water_value_target_na_min_ppm`: `target_na_min_ppm <> 'NaN'::numeric AND target_na_min_ppm >= 0`.
- `ck_brew_plan_water_value_target_na_max_ppm`: `target_na_max_ppm <> 'NaN'::numeric AND target_na_max_ppm >= 0`.
- `ck_brew_plan_water_value_target_cl_min_ppm`: `target_cl_min_ppm <> 'NaN'::numeric AND target_cl_min_ppm >= 0`.
- `ck_brew_plan_water_value_target_cl_max_ppm`: `target_cl_max_ppm <> 'NaN'::numeric AND target_cl_max_ppm >= 0`.
- `ck_brew_plan_water_value_target_so4_min_ppm`: `target_so4_min_ppm <> 'NaN'::numeric AND target_so4_min_ppm >= 0`.
- `ck_brew_plan_water_value_target_so4_max_ppm`: `target_so4_max_ppm <> 'NaN'::numeric AND target_so4_max_ppm >= 0`.
- `ck_brew_plan_water_value_target_hco3_min_ppm`: `target_hco3_min_ppm <> 'NaN'::numeric AND target_hco3_min_ppm >= 0`.
- `ck_brew_plan_water_value_target_hco3_max_ppm`: `target_hco3_max_ppm <> 'NaN'::numeric AND target_hco3_max_ppm >= 0`.
- `ck_brew_plan_water_value_predicted_ca_ppm`: `predicted_ca_ppm <> 'NaN'::numeric AND predicted_ca_ppm >= 0`.
- `ck_brew_plan_water_value_predicted_mg_ppm`: `predicted_mg_ppm <> 'NaN'::numeric AND predicted_mg_ppm >= 0`.
- `ck_brew_plan_water_value_predicted_na_ppm`: `predicted_na_ppm <> 'NaN'::numeric AND predicted_na_ppm >= 0`.
- `ck_brew_plan_water_value_predicted_cl_ppm`: `predicted_cl_ppm <> 'NaN'::numeric AND predicted_cl_ppm >= 0`.
- `ck_brew_plan_water_value_predicted_so4_ppm`: `predicted_so4_ppm <> 'NaN'::numeric AND predicted_so4_ppm >= 0`.
- `ck_brew_plan_water_value_predicted_hco3_ppm`: `predicted_hco3_ppm <> 'NaN'::numeric AND predicted_hco3_ppm >= 0`.
- `ck_brew_plan_water_value_treatment_state`: `treatment_state IN ('NotCalculated', 'Calculated', 'UnknownSource', 'Incomplete')`.
- `ck_brew_plan_water_value_calculation_method`: `btrim(calculation_method) <> ''`.
- `ck_brew_plan_water_value_notes`: `btrim(notes) <> ''`.
- `ck_brew_plan_water_target_ca_min_ppm_range`: `target_ca_min_ppm IS NULL OR target_ca_max_ppm IS NULL OR target_ca_min_ppm <= target_ca_max_ppm`.
- `ck_brew_plan_water_target_mg_min_ppm_range`: `target_mg_min_ppm IS NULL OR target_mg_max_ppm IS NULL OR target_mg_min_ppm <= target_mg_max_ppm`.
- `ck_brew_plan_water_target_na_min_ppm_range`: `target_na_min_ppm IS NULL OR target_na_max_ppm IS NULL OR target_na_min_ppm <= target_na_max_ppm`.
- `ck_brew_plan_water_target_cl_min_ppm_range`: `target_cl_min_ppm IS NULL OR target_cl_max_ppm IS NULL OR target_cl_min_ppm <= target_cl_max_ppm`.
- `ck_brew_plan_water_target_so4_min_ppm_range`: `target_so4_min_ppm IS NULL OR target_so4_max_ppm IS NULL OR target_so4_min_ppm <= target_so4_max_ppm`.
- `ck_brew_plan_water_target_hco3_min_ppm_range`: `target_hco3_min_ppm IS NULL OR target_hco3_max_ppm IS NULL OR target_hco3_min_ppm <= target_hco3_max_ppm`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_brew_plan_water_ref_user_id_water_profile_id`: btree `(user_id, water_profile_id)`. FK lookup/join: water_profile.

Правила сервиса/истории:

- Строка принадлежит неизменяемой ревизии плана; правка черновика создаёт новый комплект строк.

## brew_plan_water_addition

Назначение обычной строки состава группе воды; количество не дублируется.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `brew_plan_id` | `uuid` | нет | — | — |  |
| `water_group_id` | `uuid` | нет | — | — |  |
| `ingredient_id` | `uuid` | нет | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `plan_revision_id` | `uuid` | нет | — | — |  |

PK `pk_brew_plan_water_addition`: `id`.

Уникальные ограничения:

- `uq_brew_plan_water_addition_owner`: `(user_id, id)`.
- `uq_brew_plan_water_addition_ingredient`: `(user_id, brew_plan_id, plan_revision_id, ingredient_id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_brew_plan_water_addition_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_plan_water_addition_user_id_brew_plan_id_p_56f639919c91`: `(user_id, brew_plan_id, plan_revision_id)` → [brew_plan_revision](04-recipes-plans.md#brew_plan_revision) `(user_id, brew_plan_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_plan_water_addition_user_id_brew_plan_id_p_27900523c768`: `(user_id, brew_plan_id, plan_revision_id, water_group_id)` → [brew_plan_water](04-recipes-plans.md#brew_plan_water) `(user_id, brew_plan_id, plan_revision_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_plan_water_addition_user_id_brew_plan_id_p_230e9729c2d6`: `(user_id, brew_plan_id, plan_revision_id, ingredient_id)` → [brew_plan_ingredient](04-recipes-plans.md#brew_plan_ingredient) `(user_id, brew_plan_id, plan_revision_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

Нет дополнительных CHECK.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_brew_plan_water_addition_ref_user_id_brew_plan__df63f9296ebd`: btree `(user_id, brew_plan_id, plan_revision_id, water_group_id)`. FK lookup/join: brew_plan_water.

Правила сервиса/истории:

- Строка принадлежит неизменяемой ревизии плана; правка черновика создаёт новый комплект строк.

## brew_plan_revision

Неизменяемый снимок адаптированного плана; новая правка — новая ревизия.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `brew_plan_id` | `uuid` | нет | — | — |  |
| `source_recipe_version_id` | `uuid` | нет | — | — |  |
| `revision_number` | `integer` | нет | — | — |  |
| `name_snapshot` | `text` | нет | — | — |  |
| `target_volume_ml` | `numeric(18,6)` | да | — | ml |  |
| `target_volume_basis` | `varchar(40)` | да | — | — |  |
| `target_og_brix` | `numeric(18,6)` | да | — | °Brix |  |
| `target_fg_brix` | `numeric(18,6)` | да | — | °Brix |  |
| `target_abv_percent` | `numeric(18,6)` | да | — | % |  |
| `target_ibu` | `numeric(18,6)` | да | — | IBU |  |
| `target_color_ebc` | `numeric(18,6)` | да | — | EBC |  |
| `efficiency_percent` | `numeric(18,6)` | да | — | % |  |
| `efficiency_basis` | `varchar(40)` | да | — | — |  |
| `beer_style_id` | `uuid` | да | — | — |  |
| `calculation_policy_id` | `uuid` | да | — | — |  |
| `operation_id` | `uuid` | нет | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |

PK `pk_brew_plan_revision`: `id`.

Уникальные ограничения:

- `uq_brew_plan_revision_owner`: `(user_id, id)`.
- `uq_brew_plan_revision_revision`: `(user_id, brew_plan_id, revision_number)`.
- `uq_brew_plan_revision_anchor_user_id_brew_plan_id_id`: `(user_id, brew_plan_id, id)`.
- `uq_brew_plan_revision_anchor_user_id_brew_plan_id__415d7aa6d95e`: `(user_id, brew_plan_id, id, source_recipe_version_id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_brew_plan_revision_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_plan_revision_beer_style_id`: `(beer_style_id)` → [beer_style](02-dictionary.md#beer_style) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_plan_revision_calculation_policy_id`: `(calculation_policy_id)` → [calculation_policy](02-dictionary.md#calculation_policy) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_plan_revision_user_id_operation_id`: `(user_id, operation_id)` → [domain_operation](01-identity.md#domain_operation) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_plan_revision_user_id_brew_plan_id_source__5ba23f42e2f8`: `(user_id, brew_plan_id, source_recipe_version_id)` → [brew_plan](04-recipes-plans.md#brew_plan) `(user_id, id, source_recipe_version_id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_brew_plan_revision_value_revision_number`: `revision_number >= 1`.
- `ck_brew_plan_revision_value_name_snapshot`: `btrim(name_snapshot) <> ''`.
- `ck_brew_plan_revision_value_target_volume_ml`: `target_volume_ml <> 'NaN'::numeric AND target_volume_ml >= 0`.
- `ck_brew_plan_revision_value_target_volume_basis`: `target_volume_basis IN ('PreBoil', 'PostBoil', 'IntoFermenter', 'Packaged')`.
- `ck_brew_plan_revision_value_target_og_brix`: `target_og_brix <> 'NaN'::numeric AND target_og_brix >= 0 AND target_og_brix <= 100`.
- `ck_brew_plan_revision_value_target_fg_brix`: `target_fg_brix <> 'NaN'::numeric AND target_fg_brix <= 100`.
- `ck_brew_plan_revision_value_target_abv_percent`: `target_abv_percent <> 'NaN'::numeric AND target_abv_percent >= 0 AND target_abv_percent <= 100`.
- `ck_brew_plan_revision_value_target_ibu`: `target_ibu <> 'NaN'::numeric AND target_ibu >= 0`.
- `ck_brew_plan_revision_value_target_color_ebc`: `target_color_ebc <> 'NaN'::numeric AND target_color_ebc >= 0`.
- `ck_brew_plan_revision_value_efficiency_percent`: `efficiency_percent <> 'NaN'::numeric AND efficiency_percent >= 0 AND efficiency_percent <= 100`.
- `ck_brew_plan_revision_value_efficiency_basis`: `efficiency_basis IN ('MashExtraction', 'IntoFermenter')`.
- `ck_brew_plan_revision_volume_basis`: `(target_volume_ml IS NULL) = (target_volume_basis IS NULL)`.
- `ck_brew_plan_revision_efficiency_basis`: `(efficiency_percent IS NULL) = (efficiency_basis IS NULL)`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_brew_plan_revision_ref_beer_style_id`: btree `(beer_style_id)`. FK lookup/join: beer_style.
- `ix_brew_plan_revision_ref_calculation_policy_id`: btree `(calculation_policy_id)`. FK lookup/join: calculation_policy.
- `ix_brew_plan_revision_ref_user_id_operation_id`: btree `(user_id, operation_id)`. FK lookup/join: domain_operation.
- `ix_brew_plan_revision_ref_user_id_brew_plan_id_sou_d0bf51e45611`: btree `(user_id, brew_plan_id, source_recipe_version_id)`. FK lookup/join: brew_plan.

Правила сервиса/истории:

- После вставки не изменяется. Старт замораживает указатель BrewPlan.frozen_revision_id; новая версия Recipe на него не влияет.
