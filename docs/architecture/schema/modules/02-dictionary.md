# Глобальные справочники и расчётные допущения

Статус: **Реализована схема хранения**. Миграция: `20261231103857_TelegramReceiptOutboxLink`. Сверка с PostgreSQL 18.6 пройдена; см. [свидетельство](../verification-actual-result-inputs-2026-12-15.md). Этап бизнес-функций остаётся отдельным.

Сгенерировано из [catalog.py](../catalog.py); редактируйте исходное описание, затем запускайте render.py.

[Обзор карты](../../database-map.md) · [SVG для браузера](../svg/02-dictionary.svg) · [Правила схемы](../../2026-10-07-database-design.md)

В ER ниже показаны ключевые связи; полный состав колонок, составные FK и их действия перечислены в словаре.

```mermaid
erDiagram
    canonical_ingredient o|--o{ canonical_ingredient : parent_id
    canonical_ingredient ||--o{ canonical_ingredient_tag : canonical_ingredient_id
    ingredient_tag ||--o{ canonical_ingredient_tag : tag_id
    knowledge_document_version o|--o{ beer_style : source_document_version_id
    canonical_ingredient ||--o{ ingredient_reference : canonical_ingredient_id
    knowledge_document_version ||--o{ ingredient_reference : source_document_version_id
    knowledge_document_version ||--o{ calculation_policy : source_document_version_id
    canonical_ingredient {
        uuid id PK
        uuid parent_id FK
    }
    ingredient_tag {
        uuid id PK
    }
    canonical_ingredient_tag {
        uuid canonical_ingredient_id PK
        uuid tag_id PK
    }
    beer_style {
        uuid id PK
        uuid source_document_version_id FK
    }
    ingredient_reference {
        uuid id PK
        uuid canonical_ingredient_id FK
        uuid source_document_version_id FK
    }
    calculation_policy {
        uuid id PK
        uuid source_document_version_id FK
    }
```

## canonical_ingredient

Глобальная административная идентичность ингредиента.

Этап: Первый выпуск. Владелец: глобальные/инфраструктурные данные.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `canonical_key` | `varchar(100)` | нет | — | — |  |
| `kind` | `varchar(40)` | нет | — | — |  |
| `parent_id` | `uuid` | да | — | — |  |
| `name` | `text` | нет | — | — |  |
| `aliases` | `text[]` | нет | `'{}'::text[]` | — | Сохраняются исходные алиасы; неоднозначность допустима |
| `description` | `text` | да | — | — |  |
| `is_active` | `boolean` | нет | `true` | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `updated_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | UTC; timestamptz |
| `concurrency_version` | `bigint` | нет | `1` | — | Версия оптимистической конкуренции; не номер рецепта |
| `default_stock_mode` | `varchar(40)` | нет | `'Tracked'` | — | Глобальная явно настроенная политика бытового ингредиента; пользователь может переопределить |

PK `pk_canonical_ingredient`: `id`.

Уникальные ограничения:

- `uq_canonical_ingredient_key`: `(canonical_key)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_canonical_ingredient_parent_id`: `(parent_id)` → [canonical_ingredient](02-dictionary.md#canonical_ingredient) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_canonical_ingredient_value_canonical_key`: `btrim(canonical_key) <> ''`.
- `ck_canonical_ingredient_value_kind`: `kind IN ('Malt', 'Hop', 'Yeast', 'WaterAddition', 'Adjunct', 'FiningOrProcessingAid', 'Other')`.
- `ck_canonical_ingredient_value_name`: `btrim(name) <> ''`.
- `ck_canonical_ingredient_value_description`: `btrim(description) <> ''`.
- `ck_canonical_ingredient_value_concurrency_version`: `concurrency_version >= 1`.
- `ck_canonical_ingredient_stock_mode`: `default_stock_mode IN ('Tracked', 'AssumedAvailable')`.
- `ck_canonical_ingredient_not_self`: `parent_id IS NULL OR parent_id <> id`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_canonical_ingredient_name_prefix`: btree `(lower(name) text_pattern_ops)`. Точное/префиксное имя; не обещает fuzzy-поиск.
- `ix_canonical_ingredient_aliases`: gin `(aliases)`. Точное попадание в text[]; insensitive fallback проверяет код.
- `ix_canonical_ingredient_ref_parent_id`: btree `(parent_id)`. FK lookup/join: canonical_ingredient.

Правила сервиса/истории:

- Изменения дерева сериализуются advisory lock; одинаковый kind и отсутствие циклов проверяются внутри транзакции.
- Только административные команды; импорт Unified сохраняет проверенные IDs, ключи, имена и алиасы.

## ingredient_tag

Независимая глобальная классификация.

Этап: Первый выпуск. Владелец: глобальные/инфраструктурные данные.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `key` | `varchar(100)` | нет | — | — |  |
| `name` | `text` | нет | — | — |  |
| `category` | `text` | да | — | — |  |
| `description` | `text` | да | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `updated_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | UTC; timestamptz |
| `concurrency_version` | `bigint` | нет | `1` | — | Версия оптимистической конкуренции; не номер рецепта |

PK `pk_ingredient_tag`: `id`.

Уникальные ограничения:

- `uq_ingredient_tag_key`: `(key)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

Нет.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_ingredient_tag_value_key`: `btrim(key) <> ''`.
- `ck_ingredient_tag_value_name`: `btrim(name) <> ''`.
- `ck_ingredient_tag_value_category`: `btrim(category) <> ''`.
- `ck_ingredient_tag_value_description`: `btrim(description) <> ''`.
- `ck_ingredient_tag_value_concurrency_version`: `concurrency_version >= 1`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

Нет; нужные пути покрыты PK/UNIQUE.

## canonical_ingredient_tag

Связь ингредиента с тегом.

Этап: Первый выпуск. Владелец: глобальные/инфраструктурные данные.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `canonical_ingredient_id` | `uuid` | нет | — | — |  |
| `tag_id` | `uuid` | нет | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |

PK `pk_canonical_ingredient_tag`: `canonical_ingredient_id, tag_id`.

Уникальные ограничения:

Нет дополнительных UNIQUE.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_canonical_ingredient_tag_canonical_ingredient_id`: `(canonical_ingredient_id)` → [canonical_ingredient](02-dictionary.md#canonical_ingredient) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_canonical_ingredient_tag_tag_id`: `(tag_id)` → [ingredient_tag](02-dictionary.md#ingredient_tag) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

Нет дополнительных CHECK.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_canonical_ingredient_tag_ref_tag_id`: btree `(tag_id)`. FK lookup/join: ingredient_tag.

## beer_style

Стиль с явным стандартом/версией и диапазонами.

Этап: Первый выпуск. Владелец: глобальные/инфраструктурные данные.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `standard` | `text` | нет | — | — |  |
| `standard_version` | `text` | нет | — | — |  |
| `dataset_revision` | `text` | нет | — | — |  |
| `code` | `text` | нет | — | — |  |
| `name` | `text` | нет | — | — |  |
| `description` | `text` | да | — | — |  |
| `og_brix_min` | `numeric(18,6)` | да | — | °Brix |  |
| `og_brix_max` | `numeric(18,6)` | да | — | °Brix |  |
| `fg_brix_min` | `numeric(18,6)` | да | — | °Brix |  |
| `fg_brix_max` | `numeric(18,6)` | да | — | °Brix |  |
| `abv_percent_min` | `numeric(18,6)` | да | — | % |  |
| `abv_percent_max` | `numeric(18,6)` | да | — | % |  |
| `ibu_min` | `numeric(18,6)` | да | — | IBU |  |
| `ibu_max` | `numeric(18,6)` | да | — | IBU |  |
| `color_ebc_min` | `numeric(18,6)` | да | — | EBC |  |
| `color_ebc_max` | `numeric(18,6)` | да | — | EBC |  |
| `ca_min_ppm` | `numeric(18,6)` | да | — | ppm |  |
| `ca_max_ppm` | `numeric(18,6)` | да | — | ppm |  |
| `mg_min_ppm` | `numeric(18,6)` | да | — | ppm |  |
| `mg_max_ppm` | `numeric(18,6)` | да | — | ppm |  |
| `na_min_ppm` | `numeric(18,6)` | да | — | ppm |  |
| `na_max_ppm` | `numeric(18,6)` | да | — | ppm |  |
| `cl_min_ppm` | `numeric(18,6)` | да | — | ppm |  |
| `cl_max_ppm` | `numeric(18,6)` | да | — | ppm |  |
| `so4_min_ppm` | `numeric(18,6)` | да | — | ppm |  |
| `so4_max_ppm` | `numeric(18,6)` | да | — | ppm |  |
| `hco3_min_ppm` | `numeric(18,6)` | да | — | ppm |  |
| `hco3_max_ppm` | `numeric(18,6)` | да | — | ppm |  |
| `chloride_sulfate_preference` | `varchar(40)` | да | — | — |  |
| `source_document_version_id` | `uuid` | да | — | — |  |
| `is_active` | `boolean` | нет | `true` | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |

PK `pk_beer_style`: `id`.

Уникальные ограничения:

- `uq_beer_style_standard_code`: `(standard, standard_version, dataset_revision, code)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_beer_style_source_document_version_id`: `(source_document_version_id)` → [knowledge_document_version](09-knowledge-sharing.md#knowledge_document_version) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_beer_style_value_standard`: `btrim(standard) <> ''`.
- `ck_beer_style_value_standard_version`: `btrim(standard_version) <> ''`.
- `ck_beer_style_value_dataset_revision`: `btrim(dataset_revision) <> ''`.
- `ck_beer_style_value_code`: `btrim(code) <> ''`.
- `ck_beer_style_value_name`: `btrim(name) <> ''`.
- `ck_beer_style_value_description`: `btrim(description) <> ''`.
- `ck_beer_style_value_og_brix_min`: `og_brix_min <> 'NaN'::numeric AND og_brix_min >= 0 AND og_brix_min <= 100`.
- `ck_beer_style_value_og_brix_max`: `og_brix_max <> 'NaN'::numeric AND og_brix_max >= 0 AND og_brix_max <= 100`.
- `ck_beer_style_value_fg_brix_min`: `fg_brix_min <> 'NaN'::numeric AND fg_brix_min <= 100`.
- `ck_beer_style_value_fg_brix_max`: `fg_brix_max <> 'NaN'::numeric AND fg_brix_max <= 100`.
- `ck_beer_style_value_abv_percent_min`: `abv_percent_min <> 'NaN'::numeric AND abv_percent_min >= 0 AND abv_percent_min <= 100`.
- `ck_beer_style_value_abv_percent_max`: `abv_percent_max <> 'NaN'::numeric AND abv_percent_max >= 0 AND abv_percent_max <= 100`.
- `ck_beer_style_value_ibu_min`: `ibu_min <> 'NaN'::numeric AND ibu_min >= 0`.
- `ck_beer_style_value_ibu_max`: `ibu_max <> 'NaN'::numeric AND ibu_max >= 0`.
- `ck_beer_style_value_color_ebc_min`: `color_ebc_min <> 'NaN'::numeric AND color_ebc_min >= 0`.
- `ck_beer_style_value_color_ebc_max`: `color_ebc_max <> 'NaN'::numeric AND color_ebc_max >= 0`.
- `ck_beer_style_value_ca_min_ppm`: `ca_min_ppm <> 'NaN'::numeric AND ca_min_ppm >= 0`.
- `ck_beer_style_value_ca_max_ppm`: `ca_max_ppm <> 'NaN'::numeric AND ca_max_ppm >= 0`.
- `ck_beer_style_value_mg_min_ppm`: `mg_min_ppm <> 'NaN'::numeric AND mg_min_ppm >= 0`.
- `ck_beer_style_value_mg_max_ppm`: `mg_max_ppm <> 'NaN'::numeric AND mg_max_ppm >= 0`.
- `ck_beer_style_value_na_min_ppm`: `na_min_ppm <> 'NaN'::numeric AND na_min_ppm >= 0`.
- `ck_beer_style_value_na_max_ppm`: `na_max_ppm <> 'NaN'::numeric AND na_max_ppm >= 0`.
- `ck_beer_style_value_cl_min_ppm`: `cl_min_ppm <> 'NaN'::numeric AND cl_min_ppm >= 0`.
- `ck_beer_style_value_cl_max_ppm`: `cl_max_ppm <> 'NaN'::numeric AND cl_max_ppm >= 0`.
- `ck_beer_style_value_so4_min_ppm`: `so4_min_ppm <> 'NaN'::numeric AND so4_min_ppm >= 0`.
- `ck_beer_style_value_so4_max_ppm`: `so4_max_ppm <> 'NaN'::numeric AND so4_max_ppm >= 0`.
- `ck_beer_style_value_hco3_min_ppm`: `hco3_min_ppm <> 'NaN'::numeric AND hco3_min_ppm >= 0`.
- `ck_beer_style_value_hco3_max_ppm`: `hco3_max_ppm <> 'NaN'::numeric AND hco3_max_ppm >= 0`.
- `ck_beer_style_value_chloride_sulfate_preference`: `chloride_sulfate_preference IN ('Malt', 'Balanced', 'Hop')`.
- `ck_beer_style_og_brix_min_range`: `og_brix_min IS NULL OR og_brix_max IS NULL OR og_brix_min <= og_brix_max`.
- `ck_beer_style_fg_brix_min_range`: `fg_brix_min IS NULL OR fg_brix_max IS NULL OR fg_brix_min <= fg_brix_max`.
- `ck_beer_style_abv_percent_min_range`: `abv_percent_min IS NULL OR abv_percent_max IS NULL OR abv_percent_min <= abv_percent_max`.
- `ck_beer_style_ibu_min_range`: `ibu_min IS NULL OR ibu_max IS NULL OR ibu_min <= ibu_max`.
- `ck_beer_style_color_ebc_min_range`: `color_ebc_min IS NULL OR color_ebc_max IS NULL OR color_ebc_min <= color_ebc_max`.
- `ck_beer_style_ca_min_ppm_range`: `ca_min_ppm IS NULL OR ca_max_ppm IS NULL OR ca_min_ppm <= ca_max_ppm`.
- `ck_beer_style_mg_min_ppm_range`: `mg_min_ppm IS NULL OR mg_max_ppm IS NULL OR mg_min_ppm <= mg_max_ppm`.
- `ck_beer_style_na_min_ppm_range`: `na_min_ppm IS NULL OR na_max_ppm IS NULL OR na_min_ppm <= na_max_ppm`.
- `ck_beer_style_cl_min_ppm_range`: `cl_min_ppm IS NULL OR cl_max_ppm IS NULL OR cl_min_ppm <= cl_max_ppm`.
- `ck_beer_style_so4_min_ppm_range`: `so4_min_ppm IS NULL OR so4_max_ppm IS NULL OR so4_min_ppm <= so4_max_ppm`.
- `ck_beer_style_hco3_min_ppm_range`: `hco3_min_ppm IS NULL OR hco3_max_ppm IS NULL OR hco3_min_ppm <= hco3_max_ppm`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_beer_style_ref_source_document_version_id`: btree `(source_document_version_id)`. FK lookup/join: knowledge_document_version.

Правила сервиса/истории:

- Изменение содержимого создаёт новую dataset_revision; старый рецепт сохраняет прежние диапазоны. Отдельно разрешается только отключить выбор через is_active.
- Диапазоны ионов воды и chloride/sulfate preference входят в стиль; отдельная таблица рекомендаций не выделяется. Неизвестные значения NULL; исходная вода хранится отдельно в WaterProfile.

## ingredient_reference

Версионированные средние справочные свойства.

Этап: Первый выпуск. Владелец: глобальные/инфраструктурные данные.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `canonical_ingredient_id` | `uuid` | нет | — | — |  |
| `revision_number` | `integer` | нет | — | — |  |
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
| `source_document_version_id` | `uuid` | нет | — | — |  |
| `source_locator` | `text` | да | — | — |  |
| `effective_from` | `timestamptz` | нет | — | — | UTC; timestamptz |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |

PK `pk_ingredient_reference`: `id`.

Уникальные ограничения:

- `uq_ingredient_reference_revision`: `(canonical_ingredient_id, revision_number)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_ingredient_reference_canonical_ingredient_id`: `(canonical_ingredient_id)` → [canonical_ingredient](02-dictionary.md#canonical_ingredient) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_ingredient_reference_source_document_version_id`: `(source_document_version_id)` → [knowledge_document_version](09-knowledge-sharing.md#knowledge_document_version) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_ingredient_reference_value_revision_number`: `revision_number >= 1`.
- `ck_ingredient_reference_value_ingredient_kind`: `ingredient_kind IN ('Malt', 'Hop', 'Yeast', 'WaterAddition', 'Adjunct', 'FiningOrProcessingAid', 'Other')`.
- `ck_ingredient_reference_value_manufacturer_name`: `btrim(manufacturer_name) <> ''`.
- `ck_ingredient_reference_value_country_of_origin`: `btrim(country_of_origin) <> ''`.
- `ck_ingredient_reference_value_form`: `btrim(form) <> ''`.
- `ck_ingredient_reference_value_crop_year`: `crop_year >= 1900`.
- `ck_ingredient_reference_value_alpha_acid_percent`: `alpha_acid_percent <> 'NaN'::numeric AND alpha_acid_percent >= 0 AND alpha_acid_percent <= 100`.
- `ck_ingredient_reference_value_color_ebc`: `color_ebc <> 'NaN'::numeric AND color_ebc >= 0`.
- `ck_ingredient_reference_value_extract_percent`: `extract_percent <> 'NaN'::numeric AND extract_percent >= 0 AND extract_percent <= 100`.
- `ck_ingredient_reference_value_extract_basis`: `extract_basis IN ('AsIs', 'DryBasis', 'Unknown')`.
- `ck_ingredient_reference_value_moisture_percent`: `moisture_percent <> 'NaN'::numeric AND moisture_percent >= 0 AND moisture_percent <= 100`.
- `ck_ingredient_reference_value_concentration_percent`: `concentration_percent <> 'NaN'::numeric AND concentration_percent >= 0 AND concentration_percent <= 100`.
- `ck_ingredient_reference_value_concentration_basis`: `concentration_basis IN ('MassFraction', 'VolumeFraction', 'Unknown')`.
- `ck_ingredient_reference_value_density_g_per_ml`: `density_g_per_ml <> 'NaN'::numeric AND density_g_per_ml >= 0`.
- `ck_ingredient_reference_value_grain_state`: `grain_state IN ('Whole', 'Milled')`.
- `ck_ingredient_reference_value_source_locator`: `btrim(source_locator) <> ''`.
- `ck_ingredient_reference_density_positive`: `density_g_per_ml IS NULL OR density_g_per_ml > 0`.
- `ck_ingredient_reference_extract_basis`: `extract_percent IS NULL OR extract_basis IS NOT NULL`.
- `ck_ingredient_reference_concentration_basis`: `concentration_percent IS NULL OR concentration_basis IS NOT NULL`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_ingredient_reference_ref_source_document_version_id`: btree `(source_document_version_id)`. FK lookup/join: knowledge_document_version.

Правила сервиса/истории:

- Числа не засеваются без проверки источника и смысла extract/efficiency. Изменение создаёт новую запись.

## calculation_policy

Неизменяемая версия явно применённых стартовых допущений.

Этап: Первый выпуск. Владелец: глобальные/инфраструктурные данные.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `key` | `text` | нет | — | — |  |
| `revision_number` | `integer` | нет | — | — |  |
| `initial_efficiency_percent` | `numeric(18,6)` | нет | — | % |  |
| `efficiency_basis` | `varchar(40)` | нет | — | — |  |
| `malt_absorption_ml_per_g` | `numeric(18,6)` | да | — | ml/g |  |
| `source_document_version_id` | `uuid` | нет | — | — |  |
| `description` | `text` | нет | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |

PK `pk_calculation_policy`: `id`.

Уникальные ограничения:

- `uq_calculation_policy_revision`: `(key, revision_number)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_calculation_policy_source_document_version_id`: `(source_document_version_id)` → [knowledge_document_version](09-knowledge-sharing.md#knowledge_document_version) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_calculation_policy_value_key`: `btrim(key) <> ''`.
- `ck_calculation_policy_value_revision_number`: `revision_number >= 1`.
- `ck_calculation_policy_value_initial_efficiency_percent`: `initial_efficiency_percent <> 'NaN'::numeric AND initial_efficiency_percent >= 0 AND initial_efficiency_percent <= 100`.
- `ck_calculation_policy_value_efficiency_basis`: `efficiency_basis IN ('MashExtraction', 'IntoFermenter')`.
- `ck_calculation_policy_value_malt_absorption_ml_per_g`: `malt_absorption_ml_per_g <> 'NaN'::numeric AND malt_absorption_ml_per_g >= 0`.
- `ck_calculation_policy_value_description`: `btrim(description) <> ''`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_calculation_policy_ref_source_document_version_id`: btree `(source_document_version_id)`. FK lookup/join: knowledge_document_version.
