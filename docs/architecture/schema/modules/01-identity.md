# Identity, доступ и операции

Статус: **Предложено**. Миграция: отсутствует. Сверка с PostgreSQL: не выполнялась.

Сгенерировано из [catalog.py](../catalog.py); редактируйте исходное описание, затем запускайте render.py.

[Обзор карты](../../database-map.md) · [SVG для браузера](../svg/01-identity.svg) · [Правила схемы](../../2026-10-07-database-design.md)

В ER ниже показаны ключевые связи; полный состав колонок, составные FK и их действия перечислены в словаре.

```mermaid
erDiagram
    measurement_device o|--o| user_settings : default_density_device_id
    conversation_message o|--o{ domain_operation : source_message_id
    brew_plan o|--o{ domain_operation : target_plan_id
    brew_session o|--o{ domain_operation : target_session_id
    recipe_version o|--o{ domain_operation : candidate_recipe_version_id
    measurement_revision o|--o{ domain_operation : candidate_measurement_revision_id
    brew_usage_revision o|--o{ domain_operation : candidate_usage_revision_id
    domain_operation ||--o{ operation_expectation : operation_id
    domain_operation ||--o| operation_confirmation : operation_id
    conversation_message o|--o{ operation_confirmation : source_message_id
    domain_operation ||--o{ operation_stock_line : operation_id
    inventory_item ||--o{ operation_stock_line : inventory_item_id
    brew_ingredient_usage o|--o{ operation_stock_line : existing_usage_id
    inventory_transaction o|--o{ operation_stock_line : existing_transaction_id
    domain_operation ||--o{ operation_plan_impact : operation_id
    inventory_reservation ||--o{ operation_plan_impact : reservation_id
    domain_operation ||--o{ domain_audit : operation_id
    app_user {
        uuid id PK
    }
    user_identity {
        uuid id PK
        uuid user_id FK
    }
    telegram_access {
        uuid id PK
        uuid changed_by_user_id FK
    }
    api_session {
        uuid id PK
        uuid user_id FK
    }
    user_settings {
        uuid id PK
        uuid user_id FK
        uuid default_density_device_id FK
    }
    domain_operation {
        uuid id PK
        uuid user_id FK
        uuid source_message_id FK
        uuid target_plan_id FK
        uuid target_session_id FK
        uuid candidate_recipe_version_id FK
        uuid candidate_measurement_revision_id FK
        uuid candidate_usage_revision_id FK
    }
    operation_expectation {
        uuid id PK
        uuid user_id FK
        uuid operation_id FK
    }
    operation_confirmation {
        uuid id PK
        uuid user_id FK
        uuid operation_id FK
        uuid source_message_id FK
    }
    operation_stock_line {
        uuid id PK
        uuid user_id FK
        uuid operation_id FK
        uuid inventory_item_id FK
        uuid existing_usage_id FK
        uuid existing_transaction_id FK
    }
    operation_plan_impact {
        uuid id PK
        uuid user_id FK
        uuid operation_id FK
        uuid reservation_id FK
    }
    domain_audit {
        uuid id PK
        uuid user_id FK
        uuid operation_id FK
    }
```

## app_user

Внутренний пользователь, независимо от Telegram.

Этап: Первый выпуск. Владелец: глобальные/инфраструктурные данные.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `display_name` | `text` | да | — | — |  |
| `is_admin` | `boolean` | нет | `false` | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `updated_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | UTC; timestamptz |
| `concurrency_version` | `bigint` | нет | `1` | — | Версия оптимистической конкуренции; не номер рецепта |
| `archived_at` | `timestamptz` | да | — | — | UTC; timestamptz |

PK `pk_app_user`: `id`.

Уникальные ограничения:

Нет дополнительных UNIQUE.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

Нет.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_app_user_value_display_name`: `btrim(display_name) <> ''`.
- `ck_app_user_value_concurrency_version`: `concurrency_version >= 1`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

Нет; нужные пути покрыты PK/UNIQUE.

## user_identity

Подтверждённая внешняя идентичность.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `provider` | `varchar(40)` | нет | — | — |  |
| `external_user_id` | `text` | нет | — | — |  |
| `telegram_chat_id` | `bigint` | да | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `updated_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | UTC; timestamptz |
| `concurrency_version` | `bigint` | нет | `1` | — | Версия оптимистической конкуренции; не номер рецепта |
| `archived_at` | `timestamptz` | да | — | — | UTC; timestamptz |

PK `pk_user_identity`: `id`.

Уникальные ограничения:

- `uq_user_identity_owner`: `(user_id, id)`.
- `uq_user_identity_provider_external`: `(provider, external_user_id)`.
- `uq_user_identity_one_per_user`: `(user_id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_user_identity_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_user_identity_value_provider`: `provider IN ('Telegram')`.
- `ck_user_identity_value_external_user_id`: `btrim(external_user_id) <> ''`.
- `ck_user_identity_value_concurrency_version`: `concurrency_version >= 1`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

Нет; нужные пути покрыты PK/UNIQUE.

Правила сервиса/истории:

- Первый выпуск: один Telegram-аккаунт — один BrewBot-пользователь. User и Identity создаются атомарно; объединение аккаунтов не предусмотрено.

## telegram_access

Разрешённые внешние пользователи; bootstrap до создания User.

Этап: Первый выпуск. Владелец: глобальные/инфраструктурные данные.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `telegram_user_id` | `bigint` | нет | — | — |  |
| `allowed` | `boolean` | нет | `true` | — |  |
| `changed_by_user_id` | `uuid` | да | — | — |  |
| `note` | `text` | да | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `updated_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | UTC; timestamptz |
| `concurrency_version` | `bigint` | нет | `1` | — | Версия оптимистической конкуренции; не номер рецепта |

PK `pk_telegram_access`: `id`.

Уникальные ограничения:

- `uq_telegram_access_external`: `(telegram_user_id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_telegram_access_changed_by_user_id`: `(changed_by_user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_telegram_access_value_telegram_user_id`: `telegram_user_id > 0`.
- `ck_telegram_access_value_note`: `btrim(note) <> ''`.
- `ck_telegram_access_value_concurrency_version`: `concurrency_version >= 1`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_telegram_access_ref_changed_by_user_id`: btree `(changed_by_user_id)`. FK lookup/join: app_user.

## api_session

Сессия Mini App с разрешением только на предметное чтение.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `token_digest` | `bytea` | нет | — | — |  |
| `permission` | `varchar(40)` | нет | `'Viewer'` | — |  |
| `expires_at` | `timestamptz` | нет | — | — | UTC; timestamptz |
| `revoked_at` | `timestamptz` | да | — | — | UTC; timestamptz |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `updated_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | UTC; timestamptz |
| `concurrency_version` | `bigint` | нет | `1` | — | Версия оптимистической конкуренции; не номер рецепта |

PK `pk_api_session`: `id`.

Уникальные ограничения:

- `uq_api_session_owner`: `(user_id, id)`.
- `uq_api_session_token`: `(token_digest)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_api_session_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_api_session_value_token_digest`: `octet_length(token_digest) = 32`.
- `ck_api_session_value_permission`: `permission IN ('Viewer')`.
- `ck_api_session_value_concurrency_version`: `concurrency_version >= 1`.
- `ck_api_session_expires`: `expires_at > created_at`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

Нет; нужные пути покрыты PK/UNIQUE.

Правила сервиса/истории:

- Секрет токена и Telegram initData в БД не сохраняются.

## user_settings

Настройки отображения и интерпретации ввода.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `time_zone` | `text` | нет | — | — | IANA; проверяет код |
| `language` | `varchar(16)` | нет | `'ru'` | — |  |
| `unit_system` | `varchar(40)` | нет | `'Metric'` | — |  |
| `density_unit` | `varchar(40)` | нет | `'Brix'` | — |  |
| `density_method` | `varchar(40)` | да | — | — |  |
| `default_density_device_id` | `uuid` | да | — | — |  |
| `reminders_enabled` | `boolean` | нет | `true` | — |  |
| `repeat_seconds` | `integer` | нет | `300` | s |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `updated_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | UTC; timestamptz |
| `concurrency_version` | `bigint` | нет | `1` | — | Версия оптимистической конкуренции; не номер рецепта |

PK `pk_user_settings`: `id`.

Уникальные ограничения:

- `uq_user_settings_owner`: `(user_id, id)`.
- `uq_user_settings_one_per_user`: `(user_id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_user_settings_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_user_settings_user_id_default_density_device_id`: `(user_id, default_density_device_id)` → [measurement_device](03-equipment-water.md#measurement_device) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_user_settings_value_time_zone`: `btrim(time_zone) <> ''`.
- `ck_user_settings_value_unit_system`: `unit_system IN ('Metric', 'Imperial')`.
- `ck_user_settings_value_density_unit`: `density_unit IN ('Brix', 'SG')`.
- `ck_user_settings_value_density_method`: `density_method IN ('Hydrometer', 'Refractometer')`.
- `ck_user_settings_value_repeat_seconds`: `repeat_seconds >= 1`.
- `ck_user_settings_value_concurrency_version`: `concurrency_version >= 1`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

Нет; нужные пути покрыты PK/UNIQUE.

## domain_operation

Идемпотентная команда, подготовка и подтверждение.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `kind` | `text` | нет | — | — |  |
| `idempotency_key` | `text` | нет | — | — |  |
| `request_hash` | `char(64)` | нет | — | — | SHA-256, lower-case hexadecimal; не секрет |
| `status` | `varchar(40)` | нет | — | — |  |
| `source_message_id` | `uuid` | да | — | — |  |
| `target_plan_id` | `uuid` | да | — | — |  |
| `target_session_id` | `uuid` | да | — | — |  |
| `candidate_recipe_version_id` | `uuid` | да | — | — |  |
| `candidate_measurement_revision_id` | `uuid` | да | — | — |  |
| `candidate_usage_revision_id` | `uuid` | да | — | — |  |
| `expires_at` | `timestamptz` | да | — | — | UTC; timestamptz |
| `committed_at` | `timestamptz` | да | — | — | UTC; timestamptz |
| `error_code` | `text` | да | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `updated_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | UTC; timestamptz |
| `concurrency_version` | `bigint` | нет | `1` | — | Версия оптимистической конкуренции; не номер рецепта |

PK `pk_domain_operation`: `id`.

Уникальные ограничения:

- `uq_domain_operation_owner`: `(user_id, id)`.
- `uq_domain_operation_idempotency`: `(user_id, idempotency_key)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_domain_operation_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_domain_operation_user_id_source_message_id`: `(user_id, source_message_id)` → [conversation_message](07-communication.md#conversation_message) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_domain_operation_user_id_target_plan_id`: `(user_id, target_plan_id)` → [brew_plan](04-recipes-plans.md#brew_plan) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_domain_operation_user_id_target_session_id`: `(user_id, target_session_id)` → [brew_session](06-brewing.md#brew_session) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_domain_operation_user_id_candidate_recipe_version_id`: `(user_id, candidate_recipe_version_id)` → [recipe_version](04-recipes-plans.md#recipe_version) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_domain_operation_user_id_candidate_measurement_revision_id`: `(user_id, candidate_measurement_revision_id)` → [measurement_revision](06-brewing.md#measurement_revision) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_domain_operation_user_id_candidate_usage_revision_id`: `(user_id, candidate_usage_revision_id)` → [brew_usage_revision](06-brewing.md#brew_usage_revision) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_domain_operation_value_kind`: `btrim(kind) <> ''`.
- `ck_domain_operation_value_idempotency_key`: `btrim(idempotency_key) <> ''`.
- `ck_domain_operation_value_request_hash`: `request_hash ~ '^[0-9a-f]{64}$'`.
- `ck_domain_operation_value_status`: `status IN ('Prepared', 'AwaitingConfirmation', 'Committed', 'Rejected', 'Expired')`.
- `ck_domain_operation_value_error_code`: `btrim(error_code) <> ''`.
- `ck_domain_operation_value_concurrency_version`: `concurrency_version >= 1`.
- `ck_domain_operation_pending_expiry`: `status <> 'AwaitingConfirmation' OR expires_at IS NOT NULL`.
- `ck_domain_operation_commit_time`: `(status = 'Committed') = (committed_at IS NOT NULL)`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_domain_operation_pending`: btree `(user_id, expires_at, id)` WHERE `status = 'AwaitingConfirmation'`. Ожидающие подтверждения и expiration.
- `ix_domain_operation_ref_user_id_source_message_id`: btree `(user_id, source_message_id)`. FK lookup/join: conversation_message.
- `ix_domain_operation_ref_user_id_target_plan_id`: btree `(user_id, target_plan_id)`. FK lookup/join: brew_plan.
- `ix_domain_operation_ref_user_id_target_session_id`: btree `(user_id, target_session_id)`. FK lookup/join: brew_session.
- `ix_domain_operation_ref_user_id_candidate_recipe_version_id`: btree `(user_id, candidate_recipe_version_id)`. FK lookup/join: recipe_version.
- `ix_domain_operation_ref_user_id_candidate_measurem_51ad7b468ba9`: btree `(user_id, candidate_measurement_revision_id)`. FK lookup/join: measurement_revision.
- `ix_domain_operation_ref_user_id_candidate_usage_revision_id`: btree `(user_id, candidate_usage_revision_id)`. FK lookup/join: brew_usage_revision.

Правила сервиса/истории:

- Ключ создаёт адаптер/сервер, а не модель. Один ключ с другим request_hash отклоняется.
- Ожидающая подтверждения операция не удерживает DB-транзакцию или блокировки.
- Параметры остатков находятся в operation_stock_line; рецепта/замера — в типизированной кандидатной ревизии.

## operation_expectation

Проверяемая версия затронутого корня команды.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `operation_id` | `uuid` | нет | — | — |  |
| `entity_kind` | `text` | нет | — | — |  |
| `entity_id` | `uuid` | нет | — | — |  |
| `expected_version` | `bigint` | нет | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |

PK `pk_operation_expectation`: `id`.

Уникальные ограничения:

- `uq_operation_expectation_owner`: `(user_id, id)`.
- `uq_operation_expectation_target`: `(user_id, operation_id, entity_kind, entity_id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_operation_expectation_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_operation_expectation_user_id_operation_id`: `(user_id, operation_id)` → [domain_operation](01-identity.md#domain_operation) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_operation_expectation_value_entity_kind`: `btrim(entity_kind) <> ''`.
- `ck_operation_expectation_value_expected_version`: `expected_version >= 1`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

Нет; нужные пути покрыты PK/UNIQUE.

Правила сервиса/истории:

- Вспомогательная ссылка entity_kind/entity_id не FK; допустимые корни и их версии проверяет сервис команды.

## operation_confirmation

Подтверждение конкретного превью пользователем.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `operation_id` | `uuid` | нет | — | — |  |
| `preview_hash` | `char(64)` | нет | — | — | SHA-256, lower-case hexadecimal; не секрет |
| `source_message_id` | `uuid` | да | — | — |  |
| `callback_digest` | `bytea` | да | — | — |  |
| `confirmed_at` | `timestamptz` | нет | — | — | UTC; timestamptz |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |

PK `pk_operation_confirmation`: `id`.

Уникальные ограничения:

- `uq_operation_confirmation_owner`: `(user_id, id)`.
- `uq_operation_confirmation_operation`: `(user_id, operation_id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_operation_confirmation_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_operation_confirmation_user_id_operation_id`: `(user_id, operation_id)` → [domain_operation](01-identity.md#domain_operation) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_operation_confirmation_user_id_source_message_id`: `(user_id, source_message_id)` → [conversation_message](07-communication.md#conversation_message) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_operation_confirmation_value_preview_hash`: `preview_hash ~ '^[0-9a-f]{64}$'`.
- `ck_operation_confirmation_value_callback_digest`: `octet_length(callback_digest) = 32`.
- `ck_operation_confirmation_evidence`: `num_nonnulls(source_message_id, callback_digest) = 1`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_operation_confirmation_ref_user_id_source_message_id`: btree `(user_id, source_message_id)`. FK lookup/join: conversation_message.

## operation_stock_line

Типизированные изменения склада до подтверждения.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `operation_id` | `uuid` | нет | — | — |  |
| `position` | `integer` | нет | — | — |  |
| `inventory_item_id` | `uuid` | нет | — | — |  |
| `amount_delta` | `numeric(18,6)` | нет | — | InventoryItem.initial_unit |  |
| `existing_usage_id` | `uuid` | да | — | — |  |
| `requested_actual_amount` | `numeric(18,6)` | да | — | InventoryItem.initial_unit |  |
| `existing_transaction_id` | `uuid` | да | — | — |  |
| `associate_amount` | `numeric(18,6)` | да | — | InventoryItem.initial_unit |  |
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
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |

PK `pk_operation_stock_line`: `id`.

Уникальные ограничения:

- `uq_operation_stock_line_owner`: `(user_id, id)`.
- `uq_operation_stock_line_line`: `(user_id, operation_id, position)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_operation_stock_line_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_operation_stock_line_user_id_operation_id`: `(user_id, operation_id)` → [domain_operation](01-identity.md#domain_operation) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_operation_stock_line_user_id_inventory_item_id`: `(user_id, inventory_item_id)` → [inventory_item](05-inventory.md#inventory_item) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_operation_stock_line_user_id_inventory_item_id__a09514e30104`: `(user_id, inventory_item_id, existing_usage_id)` → [brew_ingredient_usage](06-brewing.md#brew_ingredient_usage) `(user_id, inventory_item_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_operation_stock_line_user_id_inventory_item_id__7e01b4613dd7`: `(user_id, inventory_item_id, existing_transaction_id)` → [inventory_transaction](05-inventory.md#inventory_transaction) `(user_id, inventory_item_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_operation_stock_line_value_position`: `position >= 0`.
- `ck_operation_stock_line_value_amount_delta`: `amount_delta <> 'NaN'::numeric`.
- `ck_operation_stock_line_value_requested_actual_amount`: `requested_actual_amount <> 'NaN'::numeric AND requested_actual_amount >= 0`.
- `ck_operation_stock_line_value_associate_amount`: `associate_amount <> 'NaN'::numeric AND associate_amount >= 0`.
- `ck_operation_stock_line_value_ingredient_kind`: `ingredient_kind IN ('Malt', 'Hop', 'Yeast', 'WaterAddition', 'Adjunct', 'FiningOrProcessingAid', 'Other')`.
- `ck_operation_stock_line_value_manufacturer_name`: `btrim(manufacturer_name) <> ''`.
- `ck_operation_stock_line_value_country_of_origin`: `btrim(country_of_origin) <> ''`.
- `ck_operation_stock_line_value_form`: `btrim(form) <> ''`.
- `ck_operation_stock_line_value_crop_year`: `crop_year >= 1900`.
- `ck_operation_stock_line_value_alpha_acid_percent`: `alpha_acid_percent <> 'NaN'::numeric AND alpha_acid_percent >= 0 AND alpha_acid_percent <= 100`.
- `ck_operation_stock_line_value_color_ebc`: `color_ebc <> 'NaN'::numeric AND color_ebc >= 0`.
- `ck_operation_stock_line_value_extract_percent`: `extract_percent <> 'NaN'::numeric AND extract_percent >= 0 AND extract_percent <= 100`.
- `ck_operation_stock_line_value_extract_basis`: `extract_basis IN ('AsIs', 'DryBasis', 'Unknown')`.
- `ck_operation_stock_line_value_moisture_percent`: `moisture_percent <> 'NaN'::numeric AND moisture_percent >= 0 AND moisture_percent <= 100`.
- `ck_operation_stock_line_value_concentration_percent`: `concentration_percent <> 'NaN'::numeric AND concentration_percent >= 0 AND concentration_percent <= 100`.
- `ck_operation_stock_line_value_concentration_basis`: `concentration_basis IN ('MassFraction', 'VolumeFraction', 'Unknown')`.
- `ck_operation_stock_line_value_density_g_per_ml`: `density_g_per_ml <> 'NaN'::numeric AND density_g_per_ml >= 0`.
- `ck_operation_stock_line_value_grain_state`: `grain_state IN ('Whole', 'Milled')`.
- `ck_operation_stock_line_density_positive`: `density_g_per_ml IS NULL OR density_g_per_ml > 0`.
- `ck_operation_stock_line_extract_basis`: `extract_percent IS NULL OR extract_basis IS NOT NULL`.
- `ck_operation_stock_line_concentration_basis`: `concentration_percent IS NULL OR concentration_basis IS NOT NULL`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_operation_stock_line_ref_user_id_inventory_item_id`: btree `(user_id, inventory_item_id)`. FK lookup/join: inventory_item.
- `ix_operation_stock_line_ref_user_id_inventory_item_eb5f01fe7934`: btree `(user_id, inventory_item_id, existing_usage_id)`. FK lookup/join: brew_ingredient_usage.
- `ix_operation_stock_line_ref_user_id_inventory_item_743291d5bd01`: btree `(user_id, inventory_item_id, existing_transaction_id)`. FK lookup/join: inventory_transaction.

## operation_plan_impact

Превью затрагиваемых резервов и нехватки.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `operation_id` | `uuid` | нет | — | — |  |
| `reservation_id` | `uuid` | нет | — | — |  |
| `reserved_reduction` | `numeric(18,6)` | нет | — | InventoryReservation.required_unit |  |
| `resulting_deficit` | `numeric(18,6)` | нет | — | InventoryReservation.required_unit |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |

PK `pk_operation_plan_impact`: `id`.

Уникальные ограничения:

- `uq_operation_plan_impact_owner`: `(user_id, id)`.
- `uq_operation_plan_impact_reservation`: `(user_id, operation_id, reservation_id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_operation_plan_impact_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_operation_plan_impact_user_id_operation_id`: `(user_id, operation_id)` → [domain_operation](01-identity.md#domain_operation) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_operation_plan_impact_user_id_reservation_id`: `(user_id, reservation_id)` → [inventory_reservation](05-inventory.md#inventory_reservation) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_operation_plan_impact_value_reserved_reduction`: `reserved_reduction <> 'NaN'::numeric AND reserved_reduction >= 0`.
- `ck_operation_plan_impact_value_resulting_deficit`: `resulting_deficit <> 'NaN'::numeric AND resulting_deficit >= 0`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_operation_plan_impact_ref_user_id_reservation_id`: btree `(user_id, reservation_id)`. FK lookup/join: inventory_reservation.

## domain_audit

Неизменяемая история команд и изменения связей.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `operation_id` | `uuid` | нет | — | — |  |
| `entity_kind` | `text` | нет | — | — |  |
| `entity_id` | `uuid` | нет | — | — |  |
| `action` | `text` | нет | — | — |  |
| `details` | `jsonb` | да | — | — | Только дополнительный контекст/снимок аудита; первичные факты в типизированных таблицах |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |

PK `pk_domain_audit`: `id`.

Уникальные ограничения:

- `uq_domain_audit_owner`: `(user_id, id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_domain_audit_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_domain_audit_user_id_operation_id`: `(user_id, operation_id)` → [domain_operation](01-identity.md#domain_operation) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_domain_audit_value_entity_kind`: `btrim(entity_kind) <> ''`.
- `ck_domain_audit_value_action`: `btrim(action) <> ''`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_domain_audit_entity`: btree `(user_id, entity_kind, entity_id, created_at, id)`. История доменной сущности.
- `ix_domain_audit_ref_user_id_operation_id`: btree `(user_id, operation_id)`. FK lookup/join: domain_operation.

Правила сервиса/истории:

- entity_id не универсальный FK и не источник доменных данных; аудит дополняет, а не заменяет реляционные записи.
