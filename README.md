# BrewBotApp From Scratch

Новый AI-first помощник домашнего пивовара: Telegram, явные предметные команды и PostgreSQL.

Проект создан 2026-10-07 в `D:\Projects\brewbotappfromscratch` как отдельный репозиторий.

## Текущий этап

Подготовлены требования, решения и архитектура persistence. Все 74 таблицы миграции
`20261007192548_InitialFullSchema` реально применены и сверены с PostgreSQL 18.6: 1096 колонок,
234 FK, 132 дополнительных UNIQUE, 163 дополнительных индекса и 655 CHECK; расхождений с
каноническим SQL-каталогом и EF-моделью нет. Это подтверждает схему хранения, транзакционные
границы и typed round trips. Продуктовые команды, вход/авторизация, парсеры и расчёты остаются
отдельным этапом.

Итоговые команды, версии, время и ограничения записаны в
[свидетельстве приёмки PostgreSQL](docs/architecture/schema/verification-full-persistence-2026-10-07.md).

## Интеграционные проверки и персистентная GET-база

В репозитории действует [политика точечных интеграционных проверок](docs/decisions/2026-10-11-targeted-integration-tests.md).
При рутинной разработке запускаются только затронутые GET-сценарии на персистентной тестовой БД.
Мутирующие интеграционные тесты (INSERT, UPDATE, DELETE, миграции, round-trip) выполняются исключительно
по прямому запросу пользователя (`-Reason UserRequested`) или при изменении схемы БД (`-Reason SchemaChanged`).

### 1. Подготовка персистентной GET-базы
Персистентная база (`bbget_<gen>`) с ролью для чтения (`bbgetr_<gen>`) готовится отдельно и сохраняется между запусками:

```powershell
# Первичное создание или явная генерация новой базы (старые Ready-базы сохраняются)
powershell -File artifacts/reusable/prepare-get-database.ps1 -AdminEnvFile .env -Refresh

# Проверка и повторное использование уже подготовленной базы
powershell -File artifacts/reusable/prepare-get-database.ps1 -AdminEnvFile .env
```

### 2. Точечные проверки GET-сценариев
Тесты выполняются под ролью без прав на запись (SELECT-only):

```powershell
# Проверка конкретного сценария
powershell -File artifacts/reusable/verify-get-queries.ps1 -Scenarios @('inventory.packages')

# Проверка нескольких сценариев
powershell -File artifacts/reusable/verify-get-queries.ps1 -Scenarios 'inventory.summary,inventory.detailed'

# Запуск без сценариев (выходит с кодом 0 без открытия подключений к БД)
powershell -File artifacts/reusable/verify-get-queries.ps1
```

Доступные сценарии: `inventory.summary`, `inventory.detailed`, `inventory.packages`, `inventory.reservations`, `canonical.search`.
Подробнее см. [документацию инструментов](artifacts/reusable/README.md).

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
- Первый тестовый выпуск поддерживает полный базовый цикл через Telegram: запасы, рецепт,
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
