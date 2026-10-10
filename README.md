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

## Проверка persistence foundation

Установлен и закреплён .NET SDK 10.0.401. Реальные PostgreSQL integration gates требуют
`BREWBOT_TEST_ADMIN_CONNECTION` в Process/User environment либо локальный `.env`, переданный
скрипту явно. `.env` не добавляется в Git. Harness подключается к maintenance-базе `postgres`,
создаёт уникальные временные БД и роли и отказывает при отсутствующей или placeholder-настройке.

```powershell
./scripts/verify-persistence.ps1 -EnvFile D:/Projects/brewbotappfromscratch/.env
./scripts/cleanup-owned-test-databases.ps1 -EnvFile D:/Projects/brewbotappfromscratch/.env
```

Runner собирает solution один раз, запускает независимые test projects параллельно и сохраняет
TRX/логи в `.artifacts/persistence-verification/`. Cleanup проверяет ownership-маркеры и не
удаляет незарегистрированные ресурсы.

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
10. [Выбор Antigravity/Luna на сессию и приёмка](docs/agent-collaboration.md),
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
- Codex проектирует и принимает работу. В начале каждой рабочей сессии спрашивает исполнителя:
  Antigravity/Gemini (приоритет) или Luna внутри Codex; выбор действует в этой непрерывной сессии.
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
