# Telegram, диалоги и уведомления

Статус: **Реализована схема хранения**. Миграция: `20261231103857_TelegramReceiptOutboxLink`. Сверка с PostgreSQL 18.6 пройдена; см. [свидетельство](../verification-actual-result-inputs-2026-12-15.md). Этап бизнес-функций остаётся отдельным.

Сгенерировано из [catalog.py](../catalog.py); редактируйте исходное описание, затем запускайте render.py.

[Обзор карты](../../database-map.md) · [SVG для браузера](../svg/07-communication.svg) · [Правила схемы](../../2026-10-07-database-design.md)

В ER ниже показаны ключевые связи; полный состав колонок, составные FK и их действия перечислены в словаре.

```mermaid
erDiagram
    user_identity ||--o{ conversation : identity_id
    brew_plan o|--o{ conversation : active_plan_id
    brew_session o|--o{ conversation : active_session_id
    conversation ||--o{ conversation_message : conversation_id
    telegram_inbox o|--o{ conversation_message : inbox_id
    brew_plan o|--o{ conversation_message : brew_plan_id
    brew_session o|--o{ conversation_message : brew_session_id
    conversation o|--o{ tool_execution : conversation_id
    conversation_message o|--o{ tool_execution : message_id
    domain_operation o|--o{ tool_execution : operation_id
    brew_plan o|--o{ notification : brew_plan_id
    brew_session o|--o{ notification : brew_session_id
    brew_session_step o|--o{ notification : step_id
    user_identity ||--o{ notification_delivery : identity_id
    notification_delivery ||--o{ notification_delivery_item : delivery_id
    notification ||--o{ notification_delivery_item : notification_id
    conversation_message ||--o| telegram_reply_outbox : message_id
    inventory_receipt_journal o|--o{ telegram_reply_outbox : receipt_journal_id
    inventory_receipt_journal ||--o{ inventory_receipt_journal_update : journal_id
    telegram_inbox {
        uuid id PK
        uuid verified_user_id FK
    }
    conversation {
        uuid id PK
        uuid user_id FK
        uuid identity_id FK
        uuid active_plan_id FK
        uuid active_session_id FK
    }
    conversation_message {
        uuid id PK
        uuid user_id FK
        uuid conversation_id FK
        uuid inbox_id FK
        uuid brew_plan_id FK
        uuid brew_session_id FK
    }
    tool_execution {
        uuid id PK
        uuid user_id FK
        uuid conversation_id FK
        uuid message_id FK
        uuid operation_id FK
    }
    notification {
        uuid id PK
        uuid user_id FK
        uuid brew_plan_id FK
        uuid brew_session_id FK
        uuid step_id FK
    }
    notification_delivery {
        uuid id PK
        uuid user_id FK
        uuid identity_id FK
    }
    notification_delivery_item {
        uuid id PK
        uuid user_id FK
        uuid delivery_id FK
        uuid notification_id FK
    }
    telegram_reply_outbox {
        uuid id PK
        uuid user_id FK
        uuid message_id FK
        uuid receipt_journal_id FK
    }
    ai_quota_reservation {
        uuid id PK
        uuid user_id FK
    }
    inventory_receipt_journal {
        uuid id PK
        uuid user_id FK
    }
    inventory_receipt_journal_update {
        text bot_key PK
        bigint update_id PK
        uuid journal_id FK
    }
```

## telegram_inbox

Дедупликация входящих updates до доверенного actor-контекста.

Этап: Первый выпуск. Владелец: глобальные/инфраструктурные данные.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `bot_key` | `text` | нет | — | — |  |
| `update_id` | `bigint` | нет | — | — |  |
| `telegram_user_id` | `bigint` | да | — | — |  |
| `verified_user_id` | `uuid` | да | — | — |  |
| `chat_id` | `bigint` | да | — | — |  |
| `status` | `varchar(40)` | нет | — | — |  |
| `raw_update` | `jsonb` | да | — | — | Транспортный payload с ограниченным сроком хранения; без credentials |
| `lease_until` | `timestamptz` | да | — | — | UTC; timestamptz |
| `lease_owner` | `uuid` | да | — | — |  |
| `attempts` | `integer` | нет | `0` | — |  |
| `error_code` | `text` | да | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `updated_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | UTC; timestamptz |
| `concurrency_version` | `bigint` | нет | `1` | — | Версия оптимистической конкуренции; не номер рецепта |

PK `pk_telegram_inbox`: `id`.

Уникальные ограничения:

- `uq_telegram_inbox_delivery`: `(bot_key, update_id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_telegram_inbox_verified_user_id`: `(verified_user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_telegram_inbox_value_bot_key`: `btrim(bot_key) <> ''`.
- `ck_telegram_inbox_value_status`: `status IN ('Received', 'Claimed', 'Processed', 'Rejected', 'Failed')`.
- `ck_telegram_inbox_value_attempts`: `attempts >= 0`.
- `ck_telegram_inbox_value_error_code`: `btrim(error_code) <> ''`.
- `ck_telegram_inbox_value_concurrency_version`: `concurrency_version >= 1`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_telegram_inbox_work`: btree `(status, lease_until, created_at, id)`. Повтор обработки после падения worker.
- `ix_telegram_inbox_ref_verified_user_id`: btree `(verified_user_id)`. FK lookup/join: app_user.

Правила сервиса/истории:

- Техническая карантинная таблица не является пользовательским доменом. После проверки allowlist фиксируется verified_user_id; чтение только инфраструктурой.

## conversation

Ограниченный логический контекст внутри Telegram-чата.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `identity_id` | `uuid` | нет | — | — |  |
| `title` | `text` | да | — | — |  |
| `active_plan_id` | `uuid` | да | — | — |  |
| `active_session_id` | `uuid` | да | — | — |  |
| `summary` | `text` | да | — | — |  |
| `summary_as_of` | `timestamptz` | да | — | — | UTC; timestamptz |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `updated_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | UTC; timestamptz |
| `concurrency_version` | `bigint` | нет | `1` | — | Версия оптимистической конкуренции; не номер рецепта |
| `archived_at` | `timestamptz` | да | — | — | UTC; timestamptz |

PK `pk_conversation`: `id`.

Уникальные ограничения:

- `uq_conversation_owner`: `(user_id, id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_conversation_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_conversation_user_id_identity_id`: `(user_id, identity_id)` → [user_identity](01-identity.md#user_identity) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_conversation_user_id_active_plan_id`: `(user_id, active_plan_id)` → [brew_plan](04-recipes-plans.md#brew_plan) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_conversation_user_id_active_session_id`: `(user_id, active_session_id)` → [brew_session](06-brewing.md#brew_session) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_conversation_value_title`: `btrim(title) <> ''`.
- `ck_conversation_value_summary`: `btrim(summary) <> ''`.
- `ck_conversation_value_concurrency_version`: `concurrency_version >= 1`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_conversation_ref_user_id_identity_id`: btree `(user_id, identity_id)`. FK lookup/join: user_identity.
- `ix_conversation_ref_user_id_active_plan_id`: btree `(user_id, active_plan_id)`. FK lookup/join: brew_plan.
- `ix_conversation_ref_user_id_active_session_id`: btree `(user_id, active_session_id)`. FK lookup/join: brew_session.

Правила сервиса/истории:

- Summary не является источником остатков и результатов. При нескольких активных варках контекст уточняется.

## conversation_message

Текст сообщения или успешная транскрипция.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `conversation_id` | `uuid` | нет | — | — |  |
| `inbox_id` | `uuid` | да | — | — |  |
| `role` | `varchar(40)` | нет | — | — |  |
| `kind` | `varchar(40)` | нет | — | — |  |
| `text` | `text` | нет | — | — |  |
| `raw_transcript` | `text` | да | — | — |  |
| `raw_transcript_expires_at` | `timestamptz` | да | — | — | UTC; timestamptz |
| `bot_key` | `text` | да | — | — |  |
| `chat_id` | `bigint` | да | — | — |  |
| `telegram_message_id` | `bigint` | да | — | — |  |
| `brew_plan_id` | `uuid` | да | — | — |  |
| `brew_session_id` | `uuid` | да | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |

PK `pk_conversation_message`: `id`.

Уникальные ограничения:

- `uq_conversation_message_owner`: `(user_id, id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_conversation_message_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_conversation_message_user_id_conversation_id`: `(user_id, conversation_id)` → [conversation](07-communication.md#conversation) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_conversation_message_inbox_id`: `(inbox_id)` → [telegram_inbox](07-communication.md#telegram_inbox) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_conversation_message_user_id_brew_plan_id`: `(user_id, brew_plan_id)` → [brew_plan](04-recipes-plans.md#brew_plan) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_conversation_message_user_id_brew_session_id`: `(user_id, brew_session_id)` → [brew_session](06-brewing.md#brew_session) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_conversation_message_value_role`: `role IN ('User', 'Assistant', 'System', 'Tool')`.
- `ck_conversation_message_value_kind`: `kind IN ('Text', 'VoiceTranscript', 'ToolResult')`.
- `ck_conversation_message_value_text`: `btrim(text) <> ''`.
- `ck_conversation_message_value_raw_transcript`: `btrim(raw_transcript) <> ''`.
- `ck_conversation_message_value_bot_key`: `btrim(bot_key) <> ''`.
- `ck_conversation_message_telegram_tuple`: `num_nonnulls(bot_key, chat_id, telegram_message_id) IN (0, 3)`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_conversation_message_incoming_message`: UNIQUE btree `(bot_key, chat_id, telegram_message_id)` WHERE `role = 'User' AND telegram_message_id IS NOT NULL`. Не обрабатывать исходное входящее сообщение дважды.
- `ix_conversation_message_inbox`: UNIQUE btree `(inbox_id)` WHERE `inbox_id IS NOT NULL`. Один обработанный update — одно пользовательское сообщение.
- `ix_conversation_message_context`: btree `(user_id, conversation_id, created_at DESC, id)`. Ограниченная выборка контекста.
- `ix_conversation_message_ref_inbox_id`: btree `(inbox_id)`. FK lookup/join: telegram_inbox.
- `ix_conversation_message_ref_user_id_brew_plan_id`: btree `(user_id, brew_plan_id)`. FK lookup/join: brew_plan.
- `ix_conversation_message_ref_user_id_brew_session_id`: btree `(user_id, brew_session_id)`. FK lookup/join: brew_session.

Правила сервиса/истории:

- Оригинал audio временный, удаляется после успешной транскрипции. RawTranscript очищается примерно через 30 дней.
- Редактирование старого Telegram-сообщения не повторяет исходную предметную команду; коррекция проходит отдельный путь.

## tool_execution

Ограниченно хранимый трассировочный журнал тулов.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `conversation_id` | `uuid` | да | — | — |  |
| `message_id` | `uuid` | да | — | — |  |
| `operation_id` | `uuid` | да | — | — |  |
| `tool_name` | `text` | нет | — | — |  |
| `arguments` | `jsonb` | да | — | — |  |
| `result` | `jsonb` | да | — | — |  |
| `status` | `varchar(40)` | нет | — | — |  |
| `started_at` | `timestamptz` | нет | — | — | UTC; timestamptz |
| `finished_at` | `timestamptz` | да | — | — | UTC; timestamptz |
| `error_code` | `text` | да | — | — |  |
| `expires_at` | `timestamptz` | нет | — | — | UTC; timestamptz |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `updated_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | UTC; timestamptz |
| `concurrency_version` | `bigint` | нет | `1` | — | Версия оптимистической конкуренции; не номер рецепта |

PK `pk_tool_execution`: `id`.

Уникальные ограничения:

- `uq_tool_execution_owner`: `(user_id, id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_tool_execution_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_tool_execution_user_id_conversation_id`: `(user_id, conversation_id)` → [conversation](07-communication.md#conversation) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_tool_execution_user_id_message_id`: `(user_id, message_id)` → [conversation_message](07-communication.md#conversation_message) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_tool_execution_user_id_operation_id`: `(user_id, operation_id)` → [domain_operation](01-identity.md#domain_operation) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_tool_execution_value_tool_name`: `btrim(tool_name) <> ''`.
- `ck_tool_execution_value_status`: `status IN ('Started', 'Succeeded', 'Failed')`.
- `ck_tool_execution_value_error_code`: `btrim(error_code) <> ''`.
- `ck_tool_execution_value_concurrency_version`: `concurrency_version >= 1`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_tool_execution_retention`: btree `(expires_at, id)`. Независимое удаление истёкших трасс.
- `ix_tool_execution_ref_user_id_conversation_id`: btree `(user_id, conversation_id)`. FK lookup/join: conversation.
- `ix_tool_execution_ref_user_id_message_id`: btree `(user_id, message_id)`. FK lookup/join: conversation_message.
- `ix_tool_execution_ref_user_id_operation_id`: btree `(user_id, operation_id)`. FK lookup/join: domain_operation.

Правила сервиса/истории:

- Около 30 дней; редактирование/удаление trace не меняет DomainOperation, склад, actual или аудит. JSON — трасса транспорта, не первичные факты.

## notification

Предметное напоминание, отдельно от отправки сообщения.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `kind` | `varchar(40)` | нет | — | — |  |
| `brew_plan_id` | `uuid` | да | — | — |  |
| `brew_session_id` | `uuid` | да | — | — |  |
| `step_id` | `uuid` | да | — | — |  |
| `deduplication_key` | `text` | нет | — | — |  |
| `planned_at` | `timestamptz` | нет | — | — | UTC; timestamptz |
| `basis_actual_start_at` | `timestamptz` | да | — | — | UTC; timestamptz |
| `delay_seconds` | `integer` | да | — | s |  |
| `schedule_generation` | `integer` | нет | `1` | — |  |
| `repeat_seconds` | `integer` | да | — | s |  |
| `status` | `varchar(40)` | нет | — | — |  |
| `acknowledged_at` | `timestamptz` | да | — | — | UTC; timestamptz |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `updated_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | UTC; timestamptz |
| `concurrency_version` | `bigint` | нет | `1` | — | Версия оптимистической конкуренции; не номер рецепта |

PK `pk_notification`: `id`.

Уникальные ограничения:

- `uq_notification_owner`: `(user_id, id)`.
- `uq_notification_logical`: `(user_id, deduplication_key, schedule_generation)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_notification_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_notification_user_id_brew_plan_id`: `(user_id, brew_plan_id)` → [brew_plan](04-recipes-plans.md#brew_plan) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_notification_user_id_brew_session_id`: `(user_id, brew_session_id)` → [brew_session](06-brewing.md#brew_session) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_notification_user_id_brew_session_id_step_id`: `(user_id, brew_session_id, step_id)` → [brew_session_step](06-brewing.md#brew_session_step) `(user_id, brew_session_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_notification_user_id_brew_plan_id_brew_session_id`: `(user_id, brew_plan_id, brew_session_id)` → [brew_session](06-brewing.md#brew_session) `(user_id, brew_plan_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_notification_value_kind`: `kind IN ('StepDue', 'MashPh', 'PlanOverdue', 'Custom', 'WaterSalts', 'BoilGravity', 'FinalWortGravity', 'IodineTest')`.
- `ck_notification_value_deduplication_key`: `btrim(deduplication_key) <> ''`.
- `ck_notification_value_delay_seconds`: `delay_seconds >= 0`.
- `ck_notification_value_schedule_generation`: `schedule_generation >= 1`.
- `ck_notification_value_repeat_seconds`: `repeat_seconds >= 1`.
- `ck_notification_value_status`: `status IN ('Pending', 'Sent', 'Acknowledged', 'Failed', 'Superseded', 'Cancelled')`.
- `ck_notification_value_concurrency_version`: `concurrency_version >= 1`.
- `ck_notification_mash_ph_delay`: `kind <> 'MashPh' OR (basis_actual_start_at IS NOT NULL AND step_id IS NOT NULL AND delay_seconds IS NOT NULL AND delay_seconds BETWEEN 600 AND 1200)`.
- `ck_notification_step_session`: `step_id IS NULL OR brew_session_id IS NOT NULL`.
- `ck_notification_session_plan`: `brew_session_id IS NULL OR brew_plan_id IS NOT NULL`.
- `ck_notification_checkpoint_target`: `(kind <> 'WaterSalts' OR (brew_session_id IS NOT NULL AND step_id IS NULL)) AND (kind NOT IN ('BoilGravity', 'FinalWortGravity', 'IodineTest') OR step_id IS NOT NULL)`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_notification_owner_due`: btree `(user_id, status, planned_at, id)`. Предметные просроченные напоминания пользователя.
- `ix_notification_due`: btree `(planned_at, id)` WHERE `status = 'Pending'`. Глобальный планировщик: due-очередь.
- `ix_notification_ref_user_id_brew_plan_id`: btree `(user_id, brew_plan_id)`. FK lookup/join: brew_plan.
- `ix_notification_ref_user_id_brew_session_id`: btree `(user_id, brew_session_id)`. FK lookup/join: brew_session.
- `ix_notification_ref_user_id_brew_session_id_step_id`: btree `(user_id, brew_session_id, step_id)`. FK lookup/join: brew_session_step.
- `ix_notification_ref_user_id_brew_plan_id_brew_session_id`: btree `(user_id, brew_plan_id, brew_session_id)`. FK lookup/join: brew_session.

Правила сервиса/истории:

- MashPh привязан к фактическому mash-in; время в пределах 10–20 минут — версионированная политика планировщика, не догадка LLM.
- После простоя один логический catch-up batch; состояние шагов не завершается автоматически.

## notification_delivery

Транспортный outbox: одна отправка, в том числе общая сводка.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `identity_id` | `uuid` | нет | — | — |  |
| `delivery_key` | `text` | нет | — | — |  |
| `kind` | `varchar(40)` | нет | — | — |  |
| `body` | `text` | нет | — | — |  |
| `status` | `varchar(40)` | нет | — | — |  |
| `not_before` | `timestamptz` | нет | — | — | UTC; timestamptz |
| `sent_at` | `timestamptz` | да | — | — | UTC; timestamptz |
| `telegram_message_id` | `bigint` | да | — | — |  |
| `lease_until` | `timestamptz` | да | — | — | UTC; timestamptz |
| `lease_owner` | `uuid` | да | — | — |  |
| `attempts` | `integer` | нет | `0` | — |  |
| `error_code` | `text` | да | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `updated_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | UTC; timestamptz |
| `concurrency_version` | `bigint` | нет | `1` | — | Версия оптимистической конкуренции; не номер рецепта |

PK `pk_notification_delivery`: `id`.

Уникальные ограничения:

- `uq_notification_delivery_owner`: `(user_id, id)`.
- `uq_notification_delivery_logical`: `(user_id, delivery_key)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_notification_delivery_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_notification_delivery_user_id_identity_id`: `(user_id, identity_id)` → [user_identity](01-identity.md#user_identity) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_notification_delivery_value_delivery_key`: `btrim(delivery_key) <> ''`.
- `ck_notification_delivery_value_kind`: `kind IN ('Single', 'CatchUp')`.
- `ck_notification_delivery_value_body`: `btrim(body) <> ''`.
- `ck_notification_delivery_value_status`: `status IN ('Pending', 'InFlight', 'Retry', 'Sent', 'Failed', 'Cancelled')`.
- `ck_notification_delivery_value_attempts`: `attempts >= 0`.
- `ck_notification_delivery_value_error_code`: `btrim(error_code) <> ''`.
- `ck_notification_delivery_value_concurrency_version`: `concurrency_version >= 1`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_notification_delivery_work`: btree `(not_before, id)` WHERE `status IN ('Pending', 'Retry', 'InFlight')`. Outbox lease/retry worker.
- `ix_notification_delivery_ref_user_id_identity_id`: btree `(user_id, identity_id)`. FK lookup/join: user_identity.

## notification_delivery_item

Напоминания, включённые в конкретную отправку/сводку.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `delivery_id` | `uuid` | нет | — | — |  |
| `notification_id` | `uuid` | нет | — | — |  |
| `position` | `integer` | нет | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |

PK `pk_notification_delivery_item`: `id`.

Уникальные ограничения:

- `uq_notification_delivery_item_owner`: `(user_id, id)`.
- `uq_notification_delivery_item_pair`: `(user_id, delivery_id, notification_id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_notification_delivery_item_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_notification_delivery_item_user_id_delivery_id`: `(user_id, delivery_id)` → [notification_delivery](07-communication.md#notification_delivery) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_notification_delivery_item_user_id_notification_id`: `(user_id, notification_id)` → [notification](07-communication.md#notification) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_notification_delivery_item_value_position`: `position >= 0`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_notification_delivery_item_ref_user_id_notification_id`: btree `(user_id, notification_id)`. FK lookup/join: notification.

## telegram_reply_outbox

Durable outbox для одного приватного plain-text ответа на исходное User-сообщение Telegram.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `message_id` | `uuid` | нет | — | — | Исходное User-сообщение в conversation_message; не inbox_id |
| `plain_text` | `text` | нет | — | — | Непустой текст ответа <= 4096 символов в DB; строгая проверка UTF-16 в store |
| `status` | `varchar(40)` | нет | — | — |  |
| `attempts` | `integer` | нет | `0` | — |  |
| `lease_token` | `uuid` | да | — | — |  |
| `lease_until` | `timestamptz` | да | — | — | UTC; timestamptz |
| `sent_telegram_message_id` | `bigint` | да | — | — | Положительный Telegram message_id подтверждённой отправки |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `updated_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | UTC; timestamptz |
| `concurrency_version` | `bigint` | нет | `1` | — | Версия оптимистической конкуренции; не номер рецепта |
| `receipt_journal_id` | `uuid` | да | — | — | Необязательная ссылка на запись brew.inventory_receipt_journal того же владельца |

PK `pk_telegram_reply_outbox`: `id`.

Уникальные ограничения:

- `uq_telegram_reply_outbox_owner`: `(user_id, id)`.
- `uq_telegram_reply_outbox_message`: `(message_id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_telegram_reply_outbox_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_telegram_reply_outbox_user_id_message_id`: `(user_id, message_id)` → [conversation_message](07-communication.md#conversation_message) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_telegram_reply_outbox_user_id_receipt_journal_id`: `(user_id, receipt_journal_id)` → [inventory_receipt_journal](07-communication.md#inventory_receipt_journal) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_telegram_reply_outbox_value_plain_text`: `btrim(plain_text) <> '' AND char_length(plain_text) <= 4096`.
- `ck_telegram_reply_outbox_value_status`: `status IN ('Pending', 'Claimed', 'Sent', 'Suppressed')`.
- `ck_telegram_reply_outbox_value_attempts`: `attempts >= 0`.
- `ck_telegram_reply_outbox_value_concurrency_version`: `concurrency_version >= 1`.
- `ck_telegram_reply_outbox_timestamps`: `updated_at >= created_at`.
- `ck_telegram_reply_outbox_attempts_by_status`: `status = 'Pending' OR attempts >= 1`.
- `ck_telegram_reply_outbox_lease_state`: `(status = 'Claimed' AND lease_token IS NOT NULL AND lease_token <> '00000000-0000-0000-0000-000000000000'::uuid AND lease_until IS NOT NULL AND lease_until > updated_at) OR (status <> 'Claimed' AND lease_token IS NULL AND lease_until IS NULL)`.
- `ck_telegram_reply_outbox_sent_message_id`: `(status = 'Sent' AND sent_telegram_message_id IS NOT NULL AND sent_telegram_message_id > 0) OR (status <> 'Sent' AND sent_telegram_message_id IS NULL)`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_telegram_reply_outbox_work`: btree `(status, lease_until, created_at, id)`. Планирование и повтор доставки приватных ответов Telegram.
- `ix_telegram_reply_outbox_receipt_journal`: UNIQUE btree `(receipt_journal_id)` WHERE `receipt_journal_id IS NOT NULL`. Один durable outbox на одну запись журнала прихода склада.
- `ix_telegram_reply_outbox_ref_user_id_receipt_journal_id`: btree `(user_id, receipt_journal_id)`. FK lookup/join: inventory_receipt_journal.

Правила сервиса/истории:

- Одна запись на исходное User-сообщение; маршрут и identity берутся только из conversation_message/conversation/verified inbox, без дублирования в outbox.
- DB CHECK гарантирует непустой plain_text <= 4096 символов и согласованность status/attempts/lease_token/lease_until/sent_telegram_message_id без UNKNOWN-ловушек; роль источника, UTF-16, неизменяемость терминальных исходов и fence проверяют store-команды.

## ai_quota_reservation

Атомарное дневное резервирование и расчёт квоты для попыток вызова модели и транскрибации.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `correlation_id` | `uuid` | нет | — | — | Непустой UUID для трассировки; не уникален |
| `usage_day` | `date` | нет | — | — | UTC календарный день резервирования |
| `resource` | `varchar(40)` | нет | — | — | Тип расходуемого ресурса |
| `reserved_units` | `integer` | нет | — | — | Зарезервированные единицы > 0 |
| `charged_units` | `bigint` | да | — | — | NULL пока попытка не завершена; иначе фактически списанные единицы >= 0 (могут превышать резерв) |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `updated_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | UTC; timestamptz |
| `concurrency_version` | `bigint` | нет | `1` | — | Версия оптимистической конкуренции; не номер рецепта |

PK `pk_ai_quota_reservation`: `id`.

Уникальные ограничения:

- `uq_ai_quota_reservation_owner`: `(user_id, id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_ai_quota_reservation_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_ai_quota_reservation_value_correlation_id`: `correlation_id <> '00000000-0000-0000-0000-000000000000'::uuid`.
- `ck_ai_quota_reservation_value_resource`: `resource IN ('Tokens', 'AudioSeconds')`.
- `ck_ai_quota_reservation_value_reserved_units`: `reserved_units > 0`.
- `ck_ai_quota_reservation_value_charged_units`: `charged_units IS NULL OR charged_units >= 0`.
- `ck_ai_quota_reservation_value_concurrency_version`: `concurrency_version >= 1`.
- `ck_ai_quota_reservation_value_id`: `id <> '00000000-0000-0000-0000-000000000000'::uuid`.
- `ck_ai_quota_reservation_value_user_id`: `user_id <> '00000000-0000-0000-0000-000000000000'::uuid`.
- `ck_ai_quota_reservation_timestamps`: `updated_at >= created_at`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_ai_quota_reservation_usage_day`: btree `(user_id, usage_day, resource)`. Подсчёт дневного использования квоты по владельцу, дню и ресурсу.

Правила сервиса/истории:

- Одна строка на попытку (attempt id); без контента и внешних идентификаторов платформ.
- Списание выполняется один раз на исходном usage_day даже после полуночи; неизвестный/упавший вызов остаётся учтённым по reserved_units.

## inventory_receipt_journal

Долговечный журнал выполнения и доставки прихода склада с fencing token.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `bot_key` | `text` | нет | — | — | Непустой обрезанный ключ бота |
| `chat_key` | `text` | нет | — | — | Непустой обрезанный ключ чата |
| `thread_key` | `text` | да | — | — | Необязательный обрезанный ключ треда (access fence, не идентичность сообщения) |
| `primary_update_id` | `bigint` | нет | — | — | Первичный положительный Telegram update_id |
| `telegram_message_id` | `bigint` | нет | — | — | Положительный Telegram message_id |
| `correlation_id` | `uuid` | нет | — | — | Непустой UUID корреляции |
| `arguments_json` | `jsonb` | нет | — | — | Типизированный ограниченный снимок InventoryReceiptArguments (decimal как строка, без raw inbound/model) |
| `idempotency_key` | `text` | нет | — | — | Глобально уникальный нормализованный серверный ключ (1..256 UTF-8 байт) |
| `execution_state` | `varchar(40)` | нет | — | — | Состояние выполнения команды прихода |
| `delivery_state` | `varchar(40)` | нет | — | — | Состояние доставки подтверждения |
| `lease_until` | `timestamptz` | да | — | — | UTC срок аренды; только при Executing или Delivering |
| `receipt_result_json` | `jsonb` | да | — | — | Типизированный снимок RecordInventoryReceiptResult; только при Succeeded |
| `command_error_json` | `jsonb` | да | — | — | Типизированный снимок CommandError; только при Failed |
| `delivery_failure_code` | `varchar(40)` | да | — | — | Безопасный код отказа доставки (delivery_failed/delivery_exception) |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `updated_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | UTC; timestamptz |
| `concurrency_version` | `bigint` | нет | `1` | — | Версия оптимистической конкуренции; не номер рецепта |

PK `pk_inventory_receipt_journal`: `id`.

Уникальные ограничения:

- `uq_inventory_receipt_journal_owner`: `(user_id, id)`.
- `uq_inventory_receipt_journal_bot_id`: `(bot_key, id)`.
- `uq_inventory_receipt_journal_bot_chat_message`: `(bot_key, chat_key, telegram_message_id)`.
- `uq_inventory_receipt_journal_idempotency_key`: `(idempotency_key)`.
- `uq_inventory_receipt_journal_bot_primary_update`: `(bot_key, primary_update_id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_inventory_receipt_journal_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_inventory_receipt_journal_value_bot_key`: `btrim(bot_key) <> '' AND bot_key = btrim(bot_key)`.
- `ck_inventory_receipt_journal_value_chat_key`: `btrim(chat_key) <> '' AND chat_key = btrim(chat_key)`.
- `ck_inventory_receipt_journal_value_thread_key`: `thread_key IS NULL OR (btrim(thread_key) <> '' AND thread_key = btrim(thread_key))`.
- `ck_inventory_receipt_journal_value_primary_update_id`: `primary_update_id > 0`.
- `ck_inventory_receipt_journal_value_telegram_message_id`: `telegram_message_id > 0`.
- `ck_inventory_receipt_journal_value_correlation_id`: `correlation_id <> '00000000-0000-0000-0000-000000000000'::uuid`.
- `ck_inventory_receipt_journal_value_arguments_json`: `(jsonb_typeof(arguments_json) = 'object' AND octet_length(arguments_json::text) <= 16384 AND arguments_json ?& ARRAY['originalName', 'amount', 'unit', 'canonicalIngredientId', 'ingredientKind', 'purchasedOn'] AND (arguments_json - ARRAY['originalName', 'amount', 'unit', 'canonicalIngredientId', 'ingredientKind', 'purchasedOn']) = '{}'::jsonb AND jsonb_typeof(arguments_json -> 'originalName') = 'string' AND btrim(arguments_json ->> 'originalName') <> '' AND jsonb_typeof(arguments_json -> 'amount') = 'string' AND (arguments_json ->> 'amount') ~ '^-?[0-9]+(\.[0-9]+)?$' AND jsonb_typeof(arguments_json -> 'unit') = 'string' AND btrim(arguments_json ->> 'unit') <> '' AND (jsonb_typeof(arguments_json -> 'canonicalIngredientId') = 'null' OR (jsonb_typeof(arguments_json -> 'canonicalIngredientId') = 'string' AND (arguments_json ->> 'canonicalIngredientId') ~ '^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$' AND lower(arguments_json ->> 'canonicalIngredientId') <> '00000000-0000-0000-0000-000000000000')) AND (jsonb_typeof(arguments_json -> 'ingredientKind') = 'null' OR (jsonb_typeof(arguments_json -> 'ingredientKind') = 'string' AND btrim(arguments_json ->> 'ingredientKind') <> '')) AND (jsonb_typeof(arguments_json -> 'purchasedOn') = 'null' OR (jsonb_typeof(arguments_json -> 'purchasedOn') = 'string' AND (arguments_json ->> 'purchasedOn') ~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}$'))) IS TRUE`.
- `ck_inventory_receipt_journal_value_idempotency_key`: `btrim(idempotency_key) <> '' AND idempotency_key = btrim(idempotency_key) AND octet_length(idempotency_key) BETWEEN 1 AND 256`.
- `ck_inventory_receipt_journal_value_execution_state`: `execution_state IN ('Prepared', 'Executing', 'CommitOutcomeUnknown', 'Succeeded', 'Failed')`.
- `ck_inventory_receipt_journal_value_delivery_state`: `delivery_state IN ('NotReady', 'Pending', 'Delivering', 'Failed', 'Delivered')`.
- `ck_inventory_receipt_journal_value_receipt_result_json`: `receipt_result_json IS NULL OR ((jsonb_typeof(receipt_result_json) = 'object' AND octet_length(receipt_result_json::text) <= 16384 AND receipt_result_json ?& ARRAY['operationId', 'inventoryItemId', 'inventoryTransactionId', 'receivedAmount', 'unit', 'committedAt', 'wasReplayed'] AND (receipt_result_json - ARRAY['operationId', 'inventoryItemId', 'inventoryTransactionId', 'receivedAmount', 'unit', 'committedAt', 'wasReplayed']) = '{}'::jsonb AND jsonb_typeof(receipt_result_json -> 'operationId') = 'string' AND (receipt_result_json ->> 'operationId') ~ '^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$' AND lower(receipt_result_json ->> 'operationId') <> '00000000-0000-0000-0000-000000000000' AND jsonb_typeof(receipt_result_json -> 'inventoryItemId') = 'string' AND (receipt_result_json ->> 'inventoryItemId') ~ '^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$' AND lower(receipt_result_json ->> 'inventoryItemId') <> '00000000-0000-0000-0000-000000000000' AND jsonb_typeof(receipt_result_json -> 'inventoryTransactionId') = 'string' AND (receipt_result_json ->> 'inventoryTransactionId') ~ '^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$' AND lower(receipt_result_json ->> 'inventoryTransactionId') <> '00000000-0000-0000-0000-000000000000' AND jsonb_typeof(receipt_result_json -> 'receivedAmount') = 'string' AND (receipt_result_json ->> 'receivedAmount') ~ '^-?[0-9]+(\.[0-9]+)?$' AND jsonb_typeof(receipt_result_json -> 'unit') = 'string' AND btrim(receipt_result_json ->> 'unit') <> '' AND jsonb_typeof(receipt_result_json -> 'committedAt') = 'string' AND (receipt_result_json ->> 'committedAt') ~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}(\.[0-9]{1,7})?(Z|[+-][0-9]{2}:[0-9]{2})$' AND jsonb_typeof(receipt_result_json -> 'wasReplayed') = 'boolean') IS TRUE)`.
- `ck_inventory_receipt_journal_value_command_error_json`: `command_error_json IS NULL OR ((jsonb_typeof(command_error_json) = 'object' AND octet_length(command_error_json::text) <= 4096 AND command_error_json ?& ARRAY['kind', 'field'] AND (command_error_json - ARRAY['kind', 'field']) = '{}'::jsonb AND jsonb_typeof(command_error_json -> 'kind') = 'string' AND (command_error_json ->> 'kind') IN ('AuthenticationRequired', 'PermissionDenied', 'InvalidRequest', 'InvalidData', 'NotFound', 'Conflict') AND (jsonb_typeof(command_error_json -> 'field') = 'null' OR (jsonb_typeof(command_error_json -> 'field') = 'string' AND btrim(command_error_json ->> 'field') <> ''))) IS TRUE)`.
- `ck_inventory_receipt_journal_value_delivery_failure_code`: `delivery_failure_code IS NULL OR delivery_failure_code IN ('delivery_failed', 'delivery_exception')`.
- `ck_inventory_receipt_journal_value_concurrency_version`: `concurrency_version >= 1`.
- `ck_inventory_receipt_journal_value_id`: `id <> '00000000-0000-0000-0000-000000000000'::uuid`.
- `ck_inventory_receipt_journal_value_user_id`: `user_id <> '00000000-0000-0000-0000-000000000000'::uuid`.
- `ck_inventory_receipt_journal_timestamps`: `updated_at >= created_at`.
- `ck_inventory_receipt_journal_state_matrix`: `((execution_state = 'Prepared' AND delivery_state = 'NotReady' AND lease_until IS NULL AND receipt_result_json IS NULL AND command_error_json IS NULL AND delivery_failure_code IS NULL) OR (execution_state = 'Executing' AND delivery_state = 'NotReady' AND lease_until IS NOT NULL AND lease_until > updated_at AND receipt_result_json IS NULL AND command_error_json IS NULL AND delivery_failure_code IS NULL) OR (execution_state = 'CommitOutcomeUnknown' AND delivery_state = 'NotReady' AND lease_until IS NULL AND receipt_result_json IS NULL AND command_error_json IS NULL AND delivery_failure_code IS NULL) OR (execution_state = 'Failed' AND delivery_state = 'NotReady' AND lease_until IS NULL AND receipt_result_json IS NULL AND command_error_json IS NOT NULL AND delivery_failure_code IS NULL) OR (execution_state = 'Succeeded' AND receipt_result_json IS NOT NULL AND command_error_json IS NULL AND ((delivery_state = 'Pending' AND lease_until IS NULL AND delivery_failure_code IS NULL) OR (delivery_state = 'Delivering' AND lease_until IS NOT NULL AND lease_until > updated_at AND delivery_failure_code IS NULL) OR (delivery_state = 'Failed' AND lease_until IS NULL AND delivery_failure_code IS NOT NULL) OR (delivery_state = 'Delivered' AND lease_until IS NULL AND delivery_failure_code IS NULL)))) IS TRUE`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

Нет; нужные пути покрыты PK/UNIQUE.

Правила сервиса/истории:

- Неизменяемая идентичность и аргументы первого победителя; thread_key является access fence, а не частью уникальности сообщения.
- DB CHECK защищает матрицу состояний, lease, payload JSONB и коды отказа с явным IS TRUE против PostgreSQL UNKNOWN; fencing token — монотонный concurrency_version.

## inventory_receipt_journal_update

Сопоставление каждого Telegram update_id (включая первичный) записи журнала того же бота.

Этап: Первый выпуск. Владелец: глобальные/инфраструктурные данные.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `bot_key` | `text` | нет | — | — | Непустой обрезанный ключ бота |
| `update_id` | `bigint` | нет | — | — | Положительный Telegram update_id |
| `journal_id` | `uuid` | нет | — | — | Непустой UUID записи журнала |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |

PK `pk_inventory_receipt_journal_update`: `bot_key, update_id`.

Уникальные ограничения:

Нет дополнительных UNIQUE.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_inventory_receipt_journal_update_journal`: `(bot_key, journal_id)` → [inventory_receipt_journal](07-communication.md#inventory_receipt_journal) `(bot_key, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_inventory_receipt_journal_update_value_bot_key`: `btrim(bot_key) <> '' AND bot_key = btrim(bot_key)`.
- `ck_inventory_receipt_journal_update_value_update_id`: `update_id > 0`.
- `ck_inventory_receipt_journal_update_value_journal_id`: `journal_id <> '00000000-0000-0000-0000-000000000000'::uuid`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_inventory_receipt_journal_update_journal`: btree `(bot_key, journal_id)`. FK lookup/join: inventory_receipt_journal.

Правила сервиса/истории:

- Композитный FK (bot_key, journal_id) гарантирует привязку алиаса только к записи того же бота.
