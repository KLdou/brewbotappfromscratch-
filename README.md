# BrewBotApp From Scratch

Новый AI-first помощник домашнего пивовара: Telegram, явные предметные команды и PostgreSQL.

Проект создан 2026-10-07 в `D:\Projects\brewbotappfromscratch` как отдельный репозиторий.

## Текущий этап

В `BrewBotApp.Application` реализованы команды и запросы для склада, рецептов, планов, варки, замеров и напоминаний. Расчёты находятся в `BrewBotApp.BrewingCalculations`, работа с PostgreSQL — в `BrewBotApp.Infrastructure`. [Свидетельство от 7 октября](docs/architecture/schema/verification-full-persistence-2026-10-07.md) относится к 74 таблицам исходной миграции, а не ко всем последующим изменениям.

Пользовательские интерфейсы (Telegram-бот, HTTP/Web API, Telegram Mini App) и интеграционные внешние каналы остаются следующими этапами разработки.

## Интеграционные проверки и персистентные GET-базы

В репозитории действует [политика точечных интеграционных проверок](docs/decisions/2026-10-11-targeted-integration-tests.md).
При рутинной разработке запускаются только затронутые GET-сценарии на персистентной тестовой БД под SELECT-only ролью.
Мутирующие интеграционные тесты (INSERT, UPDATE, DELETE, миграции, round-trip) выполняются исключительно
по прямому запросу пользователя (`-Reason UserRequested`) или при изменении схемы БД (`-Reason SchemaChanged`).

### 1. Профили персистентных GET-баз и обслуживание

Профили `actual-results-v1` (A), `session-analysis-v1` (B) и `equipment-resources-v1` (C) используют только первые две миграции сборки, без `SessionReminderSteps` (`20261007192548_InitialFullSchema`, `20261215090725_ActualResultInputs`) и **не** обслуживаются через `prepare-get-database.ps1` / `-Refresh` (этот скрипт относится только к устаревшему профилю `baseline-v1` с 16 таблицами и остановкой на `InitialFullSchema`).

- **Профиль A (`actual-results-v1`, 33 таблицы, активный `.env.get-tests.local`):** [ActualResultGetMaintenance.md](server/tests/BrewBotApp.TestSupport/Postgres/Reads/ActualResultGetMaintenance.md)
- **Профиль B (`session-analysis-v1`, 36 таблиц, `.artifacts/persistent-get-databases/session-analysis-v1/.env.get-tests.local`):** [SessionAnalysisGetMaintenance.md](server/tests/BrewBotApp.TestSupport/Postgres/Reads/SessionAnalysisGetMaintenance.md)
- **Профиль C (`equipment-resources-v1`, 39 таблиц, `.artifacts/persistent-get-databases/equipment-resources-v1/.env.get-tests.local`):** [EquipmentResourcesGetMaintenance.md](server/tests/BrewBotApp.TestSupport/Postgres/Reads/EquipmentResourcesGetMaintenance.md)

### 2. Точечные проверки GET-сценариев

Тесты выполняются под ролью без прав на запись (SELECT-only). Канонический каталог всех 48 сценариев находится в [artifacts/reusable/get-test-scenarios.json](artifacts/reusable/get-test-scenarios.json), а подробное описание — в [документации инструментов](artifacts/reusable/README.md).

```powershell
# Профиль A (активный .env.get-tests.local): проверка одного или нескольких сценариев
powershell -File artifacts/reusable/verify-get-queries.ps1 -Scenarios @('inventory.packages')
powershell -File artifacts/reusable/verify-get-queries.ps1 -Scenarios 'inventory.summary,inventory.detailed'

# Профиль B (явный файл чтения в дочернем процессе, без переключения A)
powershell -File artifacts/reusable/verify-get-queries.ps1 -ReadEnvFile .artifacts/persistent-get-databases/session-analysis-v1/.env.get-tests.local -Scenarios 'sessions.timeline,sessions.forecast.analysis' -NoBuild

# Профиль C (требуется явный файл чтения C только в дочернем процессе, без переключения A)
powershell -File artifacts/reusable/verify-get-queries.ps1 -ReadEnvFile .artifacts/persistent-get-databases/equipment-resources-v1/.env.get-tests.local -Scenarios 'account.profile,equipment.occupancy,equipment.matching,plans.reservation_events' -NoBuild

# Запуск без сценариев (выходит с кодом 0 без открытия подключений к БД)
powershell -File artifacts/reusable/verify-get-queries.ps1
```

### 3. Полные мутирующие проверки (по запросу)
Требуют явного указания причины:

```powershell
./scripts/verify-persistence.ps1 -EnvFile .env -Reason UserRequested
./scripts/cleanup-owned-test-databases.ps1 -EnvFile .env
```

## Начать здесь

1. [Исходная спецификация](docs/requirements/ai_first_homebrewing_architecture_spec.md).
2. [Принятые решения](docs/decisions/2026-10-07-fresh-start.md).
3. [Черновик архитектуры](docs/architecture/2026-10-07-system-design.md).
4. [Этапы разработки](docs/planning/2026-10-07-roadmap.md).
5. [Правила для агентов](AGENTS.md).
6. [Переиспользование существующего UI](docs/decisions/2026-10-07-reuse-existing-ui.md)
   и [требования экранов к данным](docs/architecture/2026-10-07-ui-read-models.md).
7. [Визуальная карта БД: связи, колонки и статус](docs/architecture/database-map.md).
8. [Согласованные уточнения поведения](docs/decisions/2026-10-07-product-clarifications.md).
9. [Подробный проект схемы и правила транзакций](docs/architecture/2026-10-07-database-design.md)
   и [SVG-обзор](docs/architecture/schema/svg/overview.svg).
10. [Выбор исполнителя и модели](AGENTS.md#native-codex-executor-pair-mode-only), [приёмка](docs/agent-collaboration.md),
    [файловый режим Antigravity](docs/agent-file-protocol.md) и [вход для Gemini](GEMINI.md).

## Основные решения

- Новый проект имеет собственную предметную модель, БД и тесты под новую спецификацию.
- Из старых данных переносится только справочник Unified → Canonical с его словарными данными.
- Пользователи, рецепты, запасы, варки и прочая история старого приложения не переносятся.
- .NET, EF Core и PostgreSQL остаются основой сервера.
- Проверенные расчёты и fixtures рассматриваются для выборочного переноса после проверки единиц,
  формул и зависимостей.
- Основной рабочий интерфейс — Telegram. Первый Web UI — Telegram Mini App только для
  просмотра: рецепты, планы/фактические варки, склад ингредиентов и оборудование.
  Переиспользуем подходящие экраны BrewBotApp; доступ — владельцу и выбранным тестировщикам.
- Цель первого тестового выпуска — поддержать полный базовый цикл через Telegram: запасы, рецепт,
  план, фактическую варку с расходом и замерами, завершение/отмену и просмотр данных в Mini App.
- Потребности таблиц, карточек, графиков и отчётов учитываются при проектировании БД сейчас.
  API-модели чтения связывают новую модель с переиспользуемыми компонентами.
- Codex проектирует и принимает работу. В начале сессии уточняет режим: соло или в паре
  с Antigravity/Gemini (приоритет) либо с внутренним субагентом Codex. В последнем случае
  для простых задач выбирает Luna High, для более сложных — GPT-6.2 Sol Medium,
  для особенно сложных — GPT-6.2 Sol High.
  При исчерпании лимитов или недоступности исполнителя повторно согласует выбор.
  Исполнитель реализует по одной ограниченной задаче, Codex проверяет результат и коммитит.

## Старый проект

`D:\Projects\BrewBotApp` и его worktrees остаются справочными источниками. Незавершённый Gear CRUD
не считается принятым или перенесённым. Старый план доведения UI до merge не является планом
нового проекта.

Подготовка этого репозитория не запускает приложение, не меняет существующие базы данных
и не выполняет перенос данных. Очистка старых тестовых PostgreSQL-баз остаётся отдельной задачей.

## Persistence command writes

The scoped Unit of Work save and transaction contract is documented in [Unit of Work usage](docs/architecture/2026-10-08-unit-of-work.md).
