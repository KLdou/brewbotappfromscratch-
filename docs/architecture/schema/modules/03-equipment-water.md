# Оборудование, приборы и исходная вода

Статус: **Реализована схема хранения**. Миграция: `20261231103857_TelegramReceiptOutboxLink`. Сверка с PostgreSQL 18.6 пройдена; см. [свидетельство](../verification-actual-result-inputs-2026-12-15.md). Этап бизнес-функций остаётся отдельным.

Сгенерировано из [catalog.py](../catalog.py); редактируйте исходное описание, затем запускайте render.py.

[Обзор карты](../../database-map.md) · [SVG для браузера](../svg/03-equipment-water.svg) · [Правила схемы](../../2026-10-07-database-design.md)

В ER ниже показаны ключевые связи; полный состав колонок, составные FK и их действия перечислены в словаре.

```mermaid
erDiagram
    equipment ||--o{ equipment_power : equipment_id
    equipment ||--o{ equipment_performance : equipment_id
    domain_operation o|--o{ equipment_performance : decision_operation_id
    equipment_power o|--o{ equipment_performance : power_id
    equipment ||--o| measurement_device : equipment_id
    knowledge_document_version o|--o{ water_profile : source_document_version_id
    equipment {
        uuid id PK
        uuid user_id FK
    }
    equipment_power {
        uuid id PK
        uuid user_id FK
        uuid equipment_id FK
    }
    equipment_performance {
        uuid id PK
        uuid user_id FK
        uuid equipment_id FK
        uuid power_id FK
        uuid decision_operation_id FK
    }
    measurement_device {
        uuid id PK
        uuid user_id FK
        uuid equipment_id FK
    }
    water_profile {
        uuid id PK
        uuid user_id FK
        uuid source_document_version_id FK
    }
```

## equipment

Отдельное оборудование; неизвестные ограничения остаются NULL.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `kind` | `varchar(40)` | нет | — | — |  |
| `name` | `text` | нет | — | — |  |
| `operational_status` | `varchar(40)` | нет | `'Unknown'` | — | Техническое состояние; не занятость. Unknown не означает исправность |
| `status_note` | `text` | да | — | — | Пояснение состояния, например: не работает нагреватель |
| `capacity_ml` | `numeric(18,6)` | да | — | ml |  |
| `working_min_ml` | `numeric(18,6)` | да | — | ml |  |
| `working_recommended_ml` | `numeric(18,6)` | да | — | ml |  |
| `working_max_ml` | `numeric(18,6)` | да | — | ml |  |
| `fermentation_max_ml` | `numeric(18,6)` | да | — | ml |  |
| `boil_off_ml_per_hour` | `numeric(18,6)` | да | — | ml/h |  |
| `notes` | `text` | да | — | — |  |
| `metadata` | `jsonb` | да | — | — | Не расчётные параметры |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `updated_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | UTC; timestamptz |
| `concurrency_version` | `bigint` | нет | `1` | — | Версия оптимистической конкуренции; не номер рецепта |
| `archived_at` | `timestamptz` | да | — | — | UTC; timestamptz |

PK `pk_equipment`: `id`.

Уникальные ограничения:

- `uq_equipment_owner`: `(user_id, id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_equipment_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_equipment_value_kind`: `kind IN ('Kettle', 'Fermenter', 'Mill', 'Chiller', 'TemperatureController', 'MeasuringDevice', 'Other')`.
- `ck_equipment_value_name`: `btrim(name) <> ''`.
- `ck_equipment_value_operational_status`: `operational_status IN ('Unknown', 'Serviceable', 'Faulty', 'Maintenance')`.
- `ck_equipment_value_status_note`: `btrim(status_note) <> ''`.
- `ck_equipment_value_capacity_ml`: `capacity_ml <> 'NaN'::numeric AND capacity_ml >= 0`.
- `ck_equipment_value_working_min_ml`: `working_min_ml <> 'NaN'::numeric AND working_min_ml >= 0`.
- `ck_equipment_value_working_recommended_ml`: `working_recommended_ml <> 'NaN'::numeric AND working_recommended_ml >= 0`.
- `ck_equipment_value_working_max_ml`: `working_max_ml <> 'NaN'::numeric AND working_max_ml >= 0`.
- `ck_equipment_value_fermentation_max_ml`: `fermentation_max_ml <> 'NaN'::numeric AND fermentation_max_ml >= 0`.
- `ck_equipment_value_boil_off_ml_per_hour`: `boil_off_ml_per_hour <> 'NaN'::numeric AND boil_off_ml_per_hour >= 0`.
- `ck_equipment_value_notes`: `btrim(notes) <> ''`.
- `ck_equipment_value_concurrency_version`: `concurrency_version >= 1`.
- `ck_equipment_working_min_ml_range`: `working_min_ml IS NULL OR working_max_ml IS NULL OR working_min_ml <= working_max_ml`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_equipment_viewer`: btree `(user_id, updated_at DESC, id)` WHERE `archived_at IS NULL`. Изолированные списки viewer.

Правила сервиса/истории:

- Изменение operational_status/status_note выполняет Application с optimistic version и domain_audit; отдельная таблица текущего состояния не нужна.
- Занятость определяется открытыми фактическими интервалами BrewEquipmentUse. Изменение технического состояния или архивирование автоматически их не закрывает.

## equipment_power

Известный уровень мощности, в ваттах.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `equipment_id` | `uuid` | нет | — | — |  |
| `watts` | `integer` | нет | — | W |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `updated_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | UTC; timestamptz |
| `concurrency_version` | `bigint` | нет | `1` | — | Версия оптимистической конкуренции; не номер рецепта |
| `archived_at` | `timestamptz` | да | — | — | UTC; timestamptz |

PK `pk_equipment_power`: `id`.

Уникальные ограничения:

- `uq_equipment_power_owner`: `(user_id, id)`.
- `uq_equipment_power_watts`: `(user_id, equipment_id, watts)`.
- `uq_equipment_power_anchor_user_id_equipment_id_id`: `(user_id, equipment_id, id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_equipment_power_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_equipment_power_user_id_equipment_id`: `(user_id, equipment_id)` → [equipment](03-equipment-water.md#equipment) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_equipment_power_value_watts`: `watts >= 1`.
- `ck_equipment_power_value_concurrency_version`: `concurrency_version >= 1`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

Нет; нужные пути покрыты PK/UNIQUE.

## equipment_performance

Предложение параметров по истории, без автоперезаписи оборудования.

Этап: После базового цикла. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `equipment_id` | `uuid` | нет | — | — |  |
| `power_id` | `uuid` | да | — | — |  |
| `heating_c_per_second` | `numeric(18,6)` | да | — | °C/s |  |
| `boil_off_ml_per_hour` | `numeric(18,6)` | да | — | ml/h |  |
| `sample_count` | `integer` | нет | — | — |  |
| `sample_from` | `timestamptz` | нет | — | — | UTC; timestamptz |
| `sample_to` | `timestamptz` | нет | — | — | UTC; timestamptz |
| `state` | `varchar(40)` | нет | — | — |  |
| `decision_operation_id` | `uuid` | да | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `updated_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | UTC; timestamptz |
| `concurrency_version` | `bigint` | нет | `1` | — | Версия оптимистической конкуренции; не номер рецепта |

PK `pk_equipment_performance`: `id`.

Уникальные ограничения:

- `uq_equipment_performance_owner`: `(user_id, id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_equipment_performance_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_equipment_performance_user_id_equipment_id`: `(user_id, equipment_id)` → [equipment](03-equipment-water.md#equipment) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_equipment_performance_user_id_decision_operation_id`: `(user_id, decision_operation_id)` → [domain_operation](01-identity.md#domain_operation) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_equipment_performance_user_id_equipment_id_power_id`: `(user_id, equipment_id, power_id)` → [equipment_power](03-equipment-water.md#equipment_power) `(user_id, equipment_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_equipment_performance_value_heating_c_per_second`: `heating_c_per_second <> 'NaN'::numeric AND heating_c_per_second >= 0`.
- `ck_equipment_performance_value_boil_off_ml_per_hour`: `boil_off_ml_per_hour <> 'NaN'::numeric AND boil_off_ml_per_hour >= 0`.
- `ck_equipment_performance_value_sample_count`: `sample_count >= 1`.
- `ck_equipment_performance_value_state`: `state IN ('Suggested', 'Accepted', 'Dismissed')`.
- `ck_equipment_performance_value_concurrency_version`: `concurrency_version >= 1`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_equipment_performance_ref_user_id_equipment_id`: btree `(user_id, equipment_id)`. FK lookup/join: equipment.
- `ix_equipment_performance_ref_user_id_decision_operation_id`: btree `(user_id, decision_operation_id)`. FK lookup/join: domain_operation.
- `ix_equipment_performance_ref_user_id_equipment_id_power_id`: btree `(user_id, equipment_id, power_id)`. FK lookup/join: equipment_power.

## measurement_device

Подтип Equipment с текущими параметрами; история калибровок не создаётся.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `equipment_id` | `uuid` | нет | — | — |  |
| `kind` | `varchar(40)` | нет | — | — |  |
| `raw_offset` | `numeric(18,6)` | да | — | — |  |
| `offset_unit` | `text` | да | — | — |  |
| `calibration_temperature_c` | `numeric(18,6)` | да | — | °C |  |
| `wort_correction_factor` | `numeric(18,6)` | да | — | — |  |
| `notes` | `text` | да | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `updated_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | UTC; timestamptz |
| `concurrency_version` | `bigint` | нет | `1` | — | Версия оптимистической конкуренции; не номер рецепта |
| `archived_at` | `timestamptz` | да | — | — | UTC; timestamptz |

PK `pk_measurement_device`: `id`.

Уникальные ограничения:

- `uq_measurement_device_owner`: `(user_id, id)`.
- `uq_measurement_device_equipment`: `(user_id, equipment_id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_measurement_device_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_measurement_device_user_id_equipment_id`: `(user_id, equipment_id)` → [equipment](03-equipment-water.md#equipment) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_measurement_device_value_kind`: `kind IN ('Hydrometer', 'Refractometer', 'PhMeter', 'Thermometer', 'Other')`.
- `ck_measurement_device_value_raw_offset`: `raw_offset <> 'NaN'::numeric`.
- `ck_measurement_device_value_offset_unit`: `btrim(offset_unit) <> ''`.
- `ck_measurement_device_value_calibration_temperature_c`: `calibration_temperature_c <> 'NaN'::numeric AND calibration_temperature_c >= -273.15`.
- `ck_measurement_device_value_wort_correction_factor`: `wort_correction_factor <> 'NaN'::numeric AND wort_correction_factor >= 0`.
- `ck_measurement_device_value_notes`: `btrim(notes) <> ''`.
- `ck_measurement_device_value_concurrency_version`: `concurrency_version >= 1`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

Нет; нужные пути покрыты PK/UNIQUE.

## water_profile

Один переиспользуемый источник воды.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `name` | `text` | нет | — | — |  |
| `ca_ppm` | `numeric(18,6)` | да | — | ppm | ppm, исходные/целевые/расчётные значения различаются префиксом |
| `mg_ppm` | `numeric(18,6)` | да | — | ppm | ppm, исходные/целевые/расчётные значения различаются префиксом |
| `na_ppm` | `numeric(18,6)` | да | — | ppm | ppm, исходные/целевые/расчётные значения различаются префиксом |
| `cl_ppm` | `numeric(18,6)` | да | — | ppm | ppm, исходные/целевые/расчётные значения различаются префиксом |
| `so4_ppm` | `numeric(18,6)` | да | — | ppm | ppm, исходные/целевые/расчётные значения различаются префиксом |
| `hco3_ppm` | `numeric(18,6)` | да | — | ppm | ppm, исходные/целевые/расчётные значения различаются префиксом |
| `ph` | `numeric(18,6)` | да | — | pH |  |
| `source_document_version_id` | `uuid` | да | — | — |  |
| `notes` | `text` | да | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `updated_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | UTC; timestamptz |
| `concurrency_version` | `bigint` | нет | `1` | — | Версия оптимистической конкуренции; не номер рецепта |
| `archived_at` | `timestamptz` | да | — | — | UTC; timestamptz |

PK `pk_water_profile`: `id`.

Уникальные ограничения:

- `uq_water_profile_owner`: `(user_id, id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_water_profile_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_water_profile_source_document_version_id`: `(source_document_version_id)` → [knowledge_document_version](09-knowledge-sharing.md#knowledge_document_version) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_water_profile_value_name`: `btrim(name) <> ''`.
- `ck_water_profile_value_ca_ppm`: `ca_ppm <> 'NaN'::numeric AND ca_ppm >= 0`.
- `ck_water_profile_value_mg_ppm`: `mg_ppm <> 'NaN'::numeric AND mg_ppm >= 0`.
- `ck_water_profile_value_na_ppm`: `na_ppm <> 'NaN'::numeric AND na_ppm >= 0`.
- `ck_water_profile_value_cl_ppm`: `cl_ppm <> 'NaN'::numeric AND cl_ppm >= 0`.
- `ck_water_profile_value_so4_ppm`: `so4_ppm <> 'NaN'::numeric AND so4_ppm >= 0`.
- `ck_water_profile_value_hco3_ppm`: `hco3_ppm <> 'NaN'::numeric AND hco3_ppm >= 0`.
- `ck_water_profile_value_ph`: `ph <> 'NaN'::numeric AND ph >= 0 AND ph <= 14`.
- `ck_water_profile_value_notes`: `btrim(notes) <> ''`.
- `ck_water_profile_value_concurrency_version`: `concurrency_version >= 1`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_water_profile_ref_source_document_version_id`: btree `(source_document_version_id)`. FK lookup/join: knowledge_document_version.
