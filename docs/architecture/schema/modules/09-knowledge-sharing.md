# Источники знаний, последующий RAG и публикация

Статус: **Реализована схема хранения**. Миграция: `20261231103857_TelegramReceiptOutboxLink`. Сверка с PostgreSQL 18.6 пройдена; см. [свидетельство](../verification-actual-result-inputs-2026-12-15.md). Этап бизнес-функций остаётся отдельным.

Сгенерировано из [catalog.py](../catalog.py); редактируйте исходное описание, затем запускайте render.py.

[Обзор карты](../../database-map.md) · [SVG для браузера](../svg/09-knowledge-sharing.svg) · [Правила схемы](../../2026-10-07-database-design.md)

В ER ниже показаны ключевые связи; полный состав колонок, составные FK и их действия перечислены в словаре.

```mermaid
erDiagram
    knowledge_document_version o|--o| knowledge_document : current_version_id
    knowledge_document ||--o{ knowledge_document_version : document_id
    knowledge_document_version ||--o{ knowledge_chunk : document_version_id
    conversation_message ||--o{ answer_source : message_id
    knowledge_document_version o|--o{ answer_source : document_version_id
    knowledge_chunk o|--o{ answer_source : chunk_id
    recipe ||--o{ recipe_share : recipe_id
    recipe_version ||--o{ recipe_share : recipe_version_id
    brew_session ||--o{ brew_session_share : brew_session_id
    recipe o|--o{ asset : recipe_id
    brew_session o|--o{ asset : brew_session_id
    knowledge_document {
        uuid id PK
        uuid current_version_id FK
    }
    knowledge_document_version {
        uuid id PK
        uuid document_id FK
    }
    knowledge_chunk {
        uuid id PK
        uuid document_version_id FK
    }
    answer_source {
        uuid id PK
        uuid user_id FK
        uuid message_id FK
        uuid document_version_id FK
        uuid chunk_id FK
    }
    recipe_share {
        uuid id PK
        uuid user_id FK
        uuid recipe_id FK
        uuid recipe_version_id FK
    }
    brew_session_share {
        uuid id PK
        uuid user_id FK
        uuid brew_session_id FK
    }
    asset {
        uuid id PK
        uuid user_id FK
        uuid recipe_id FK
        uuid brew_session_id FK
    }
```

## knowledge_document

Глобальный источник: справочник, книга, документ.

Этап: Первый выпуск. Владелец: глобальные/инфраструктурные данные.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `key` | `text` | нет | — | — |  |
| `title` | `text` | нет | — | — |  |
| `kind` | `varchar(40)` | нет | — | — |  |
| `current_version_id` | `uuid` | да | — | — |  |
| `is_active` | `boolean` | нет | `true` | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `updated_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | UTC; timestamptz |
| `concurrency_version` | `bigint` | нет | `1` | — | Версия оптимистической конкуренции; не номер рецепта |

PK `pk_knowledge_document`: `id`.

Уникальные ограничения:

- `uq_knowledge_document_key`: `(key)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_knowledge_document_id_current_version_id`: `(id, current_version_id)` → [knowledge_document_version](09-knowledge-sharing.md#knowledge_document_version) `(document_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_knowledge_document_value_key`: `btrim(key) <> ''`.
- `ck_knowledge_document_value_title`: `btrim(title) <> ''`.
- `ck_knowledge_document_value_kind`: `kind IN ('MarkdownGuide', 'Book', 'Article', 'Manufacturer', 'Other')`.
- `ck_knowledge_document_value_concurrency_version`: `concurrency_version >= 1`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

Нет; нужные пути покрыты PK/UNIQUE.

## knowledge_document_version

Неизменяемая редакция и происхождение источника.

Этап: Первый выпуск. Владелец: глобальные/инфраструктурные данные.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `document_id` | `uuid` | нет | — | — |  |
| `edition` | `text` | нет | — | — |  |
| `content_hash` | `char(64)` | нет | — | — | SHA-256, lower-case hexadecimal; не секрет |
| `title` | `text` | нет | — | — |  |
| `author` | `text` | да | — | — |  |
| `url` | `text` | да | — | — |  |
| `source_locator` | `text` | да | — | — |  |
| `git_revision` | `text` | да | — | — |  |
| `content_text` | `text` | да | — | — |  |
| `verified_at` | `timestamptz` | да | — | — | UTC; timestamptz |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |

PK `pk_knowledge_document_version`: `id`.

Уникальные ограничения:

- `uq_knowledge_document_version_content`: `(document_id, content_hash)`.
- `uq_knowledge_document_version_anchor_document_id_id`: `(document_id, id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_knowledge_document_version_document_id`: `(document_id)` → [knowledge_document](09-knowledge-sharing.md#knowledge_document) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_knowledge_document_version_value_edition`: `btrim(edition) <> ''`.
- `ck_knowledge_document_version_value_content_hash`: `content_hash ~ '^[0-9a-f]{64}$'`.
- `ck_knowledge_document_version_value_title`: `btrim(title) <> ''`.
- `ck_knowledge_document_version_value_author`: `btrim(author) <> ''`.
- `ck_knowledge_document_version_value_url`: `btrim(url) <> ''`.
- `ck_knowledge_document_version_value_source_locator`: `btrim(source_locator) <> ''`.
- `ck_knowledge_document_version_value_git_revision`: `btrim(git_revision) <> ''`.
- `ck_knowledge_document_version_value_content_text`: `btrim(content_text) <> ''`.
- `ck_knowledge_document_version_content_location`: `content_text IS NOT NULL OR source_locator IS NOT NULL OR url IS NOT NULL`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

Нет; нужные пути покрыты PK/UNIQUE.

Правила сервиса/истории:

- Для Markdown source_locator — относительный путь, git_revision фиксирует редакцию. Не выдумывать книгу/ссылку.
- Отсутствие доступного проверенного содержания не разрешает приписывать источнику ответ.

## knowledge_chunk

Неизменяемый фрагмент глобального источника; полнотекстовый поиск.

Этап: Позже: RAG. Владелец: глобальные/инфраструктурные данные.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `document_version_id` | `uuid` | нет | — | — |  |
| `position` | `integer` | нет | — | — |  |
| `text` | `text` | нет | — | — |  |
| `locator` | `text` | да | — | — |  |
| `content_hash` | `char(64)` | нет | — | — | SHA-256, lower-case hexadecimal; не секрет |
| `search_text` | `tsvector` | нет | `GENERATED: to_tsvector('simple'::regconfig, text)` | — | Хранимая generated-колонка; не вводится клиентом |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |

PK `pk_knowledge_chunk`: `id`.

Уникальные ограничения:

- `uq_knowledge_chunk_position`: `(document_version_id, position)`.
- `uq_knowledge_chunk_anchor_document_version_id_id`: `(document_version_id, id)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_knowledge_chunk_document_version_id`: `(document_version_id)` → [knowledge_document_version](09-knowledge-sharing.md#knowledge_document_version) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_knowledge_chunk_value_position`: `position >= 0`.
- `ck_knowledge_chunk_value_text`: `btrim(text) <> ''`.
- `ck_knowledge_chunk_value_locator`: `btrim(locator) <> ''`.
- `ck_knowledge_chunk_value_content_hash`: `content_hash ~ '^[0-9a-f]{64}$'`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_knowledge_chunk_search`: gin `(search_text)`. Полнотекстовый поиск; embedding/index — отдельный последующий дизайн.

## answer_source

Происхождение конкретной части ответа.

Этап: Первый выпуск. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `message_id` | `uuid` | нет | — | — |  |
| `position` | `integer` | нет | — | — |  |
| `kind` | `varchar(40)` | нет | — | — |  |
| `document_version_id` | `uuid` | да | — | — |  |
| `chunk_id` | `uuid` | да | — | — |  |
| `locator` | `text` | да | — | — |  |
| `claim_label` | `text` | да | — | — |  |
| `retrieval_score` | `numeric(18,6)` | да | — | — |  |
| `expires_at` | `timestamptz` | нет | — | — | UTC; timestamptz |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |

PK `pk_answer_source`: `id`.

Уникальные ограничения:

- `uq_answer_source_owner`: `(user_id, id)`.
- `uq_answer_source_position`: `(user_id, message_id, position)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_answer_source_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_answer_source_user_id_message_id`: `(user_id, message_id)` → [conversation_message](07-communication.md#conversation_message) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_answer_source_document_version_id`: `(document_version_id)` → [knowledge_document_version](09-knowledge-sharing.md#knowledge_document_version) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_answer_source_document_version_id_chunk_id`: `(document_version_id, chunk_id)` → [knowledge_chunk](09-knowledge-sharing.md#knowledge_chunk) `(document_version_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_answer_source_value_position`: `position >= 0`.
- `ck_answer_source_value_kind`: `kind IN ('Markdown', 'Rag', 'ModelGeneral')`.
- `ck_answer_source_value_locator`: `btrim(locator) <> ''`.
- `ck_answer_source_value_claim_label`: `btrim(claim_label) <> ''`.
- `ck_answer_source_value_retrieval_score`: `retrieval_score <> 'NaN'::numeric`.
- `ck_answer_source_source`: `(kind = 'ModelGeneral' AND document_version_id IS NULL AND chunk_id IS NULL) OR (kind = 'Markdown' AND document_version_id IS NOT NULL AND chunk_id IS NULL) OR (kind = 'Rag' AND document_version_id IS NOT NULL AND chunk_id IS NOT NULL)`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_answer_source_retention`: btree `(expires_at, id)`. Удаление trace использования источников.
- `ix_answer_source_ref_document_version_id`: btree `(document_version_id)`. FK lookup/join: knowledge_document_version.
- `ix_answer_source_ref_document_version_id_chunk_id`: btree `(document_version_id, chunk_id)`. FK lookup/join: knowledge_chunk.

Правила сервиса/истории:

- Для ModelGeneral ссылки NULL. Markdown требует реальную document-version; Rag — реальный chunk той же версии.
- Trace можно очищать примерно через 30 дней; сами источники остаются. Ошибка удаления trace не меняет домен.

## recipe_share

Будущий случайный публичный токен с ограниченным сроком.

Этап: Позже: sharing. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `recipe_id` | `uuid` | нет | — | — |  |
| `token_digest` | `bytea` | нет | — | — |  |
| `expires_at` | `timestamptz` | нет | — | — | UTC; timestamptz |
| `revoked_at` | `timestamptz` | да | — | — | UTC; timestamptz |
| `recipe_version_id` | `uuid` | нет | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `updated_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | UTC; timestamptz |
| `concurrency_version` | `bigint` | нет | `1` | — | Версия оптимистической конкуренции; не номер рецепта |

PK `pk_recipe_share`: `id`.

Уникальные ограничения:

- `uq_recipe_share_owner`: `(user_id, id)`.
- `uq_recipe_share_token`: `(token_digest)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_recipe_share_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_recipe_share_user_id_recipe_id`: `(user_id, recipe_id)` → [recipe](04-recipes-plans.md#recipe) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_recipe_share_user_id_recipe_id_recipe_version_id`: `(user_id, recipe_id, recipe_version_id)` → [recipe_version](04-recipes-plans.md#recipe_version) `(user_id, recipe_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_recipe_share_value_token_digest`: `octet_length(token_digest) = 32`.
- `ck_recipe_share_value_concurrency_version`: `concurrency_version >= 1`.
- `ck_recipe_share_expiry`: `expires_at > created_at`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_recipe_share_ref_user_id_recipe_id`: btree `(user_id, recipe_id)`. FK lookup/join: recipe.
- `ix_recipe_share_ref_user_id_recipe_id_recipe_version_id`: btree `(user_id, recipe_id, recipe_version_id)`. FK lookup/join: recipe_version.

Правила сервиса/истории:

- Хранится SHA-256 токена; публичный ответ — отдельная allowlist-проекция без внутренних IDs, цен, склада и private notes.

## brew_session_share

Будущий случайный публичный токен с ограниченным сроком.

Этап: Позже: sharing. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `brew_session_id` | `uuid` | нет | — | — |  |
| `token_digest` | `bytea` | нет | — | — |  |
| `expires_at` | `timestamptz` | нет | — | — | UTC; timestamptz |
| `revoked_at` | `timestamptz` | да | — | — | UTC; timestamptz |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `updated_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | UTC; timestamptz |
| `concurrency_version` | `bigint` | нет | `1` | — | Версия оптимистической конкуренции; не номер рецепта |

PK `pk_brew_session_share`: `id`.

Уникальные ограничения:

- `uq_brew_session_share_owner`: `(user_id, id)`.
- `uq_brew_session_share_token`: `(token_digest)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_brew_session_share_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_brew_session_share_user_id_brew_session_id`: `(user_id, brew_session_id)` → [brew_session](06-brewing.md#brew_session) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_brew_session_share_value_token_digest`: `octet_length(token_digest) = 32`.
- `ck_brew_session_share_value_concurrency_version`: `concurrency_version >= 1`.
- `ck_brew_session_share_expiry`: `expires_at > created_at`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_brew_session_share_ref_user_id_brew_session_id`: btree `(user_id, brew_session_id)`. FK lookup/join: brew_session.

Правила сервиса/истории:

- Хранится SHA-256 токена; публичный ответ — отдельная allowlist-проекция без внутренних IDs, цен, склада и private notes.

## asset

Метаданные пользовательского файла; файл вне PostgreSQL.

Этап: Позже: файлы. Владелец: user_id.

| Колонка | PostgreSQL | NULL | DB default / generated | Единица | Назначение |
| --- | --- | --- | --- | --- | --- |
| `id` | `uuid` | нет | — | — | UUID создаёт приложение; DB default отсутствует |
| `user_id` | `uuid` | нет | — | — | Владелец; берётся из аутентифицированного контекста |
| `storage_key` | `text` | нет | — | — |  |
| `kind` | `varchar(40)` | нет | — | — |  |
| `mime_type` | `text` | нет | — | — |  |
| `size_bytes` | `bigint` | нет | — | bytes |  |
| `content_hash` | `char(64)` | нет | — | — | SHA-256, lower-case hexadecimal; не секрет |
| `recipe_id` | `uuid` | да | — | — |  |
| `brew_session_id` | `uuid` | да | — | — |  |
| `created_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | Время записи, не время физического события |
| `updated_at` | `timestamptz` | нет | `CURRENT_TIMESTAMP` | — | UTC; timestamptz |
| `concurrency_version` | `bigint` | нет | `1` | — | Версия оптимистической конкуренции; не номер рецепта |
| `archived_at` | `timestamptz` | да | — | — | UTC; timestamptz |

PK `pk_asset`: `id`.

Уникальные ограничения:

- `uq_asset_owner`: `(user_id, id)`.
- `uq_asset_storage`: `(storage_key)`.

Внешние ключи (все `ON UPDATE NO ACTION`, `MATCH SIMPLE`):

- `fk_asset_user_id`: `(user_id)` → [app_user](01-identity.md#app_user) `(id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_asset_user_id_recipe_id`: `(user_id, recipe_id)` → [recipe](04-recipes-plans.md#recipe) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.
- `fk_asset_user_id_brew_session_id`: `(user_id, brew_session_id)` → [brew_session](06-brewing.md#brew_session) `(user_id, id)`; `ON DELETE RESTRICT`; `NOT DEFERRABLE`.

CHECK (NULL допустим только у nullable-колонок; NOT NULL задан отдельно):

- `ck_asset_value_storage_key`: `btrim(storage_key) <> ''`.
- `ck_asset_value_kind`: `kind IN ('Label', 'Qr', 'BrewImage', 'Other')`.
- `ck_asset_value_mime_type`: `btrim(mime_type) <> ''`.
- `ck_asset_value_size_bytes`: `size_bytes >= 0`.
- `ck_asset_value_content_hash`: `content_hash ~ '^[0-9a-f]{64}$'`.
- `ck_asset_value_concurrency_version`: `concurrency_version >= 1`.

Индексы сверх автоматически создаваемых PK/UNIQUE:

- `ix_asset_ref_user_id_recipe_id`: btree `(user_id, recipe_id)`. FK lookup/join: recipe.
- `ix_asset_ref_user_id_brew_session_id`: btree `(user_id, brew_session_id)`. FK lookup/join: brew_session.
