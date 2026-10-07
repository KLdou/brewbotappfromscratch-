# Проверка плана первого этапа — 2026-10-07

Проверен [план](../plans/2026-10-07-persistence-foundation.md) и
[дизайн](../specs/2026-10-07-monolith-persistence-design.md). По явному запросу пользователя
работали два независимых субагента **gpt-6.1-sol**, с отдельным контекстом и без реализации.
Оба выполнили первоначальный и повторный обзор; tracked-файлы рецензенты не меняли.

| Рецензент | Область | Первый итог | После исправлений |
| --- | --- | --- | --- |
| review_architecture | Identity trust, слои, EF DTO/навигации, UoW, DI | Не готов | Ready, блокеров нет |
| review_database_gates | PostgreSQL, миграции, сравнение схемы, cleanup, исполнимость | Не готов | Ready, блокеров нет |

## Замечания и решения

- COMMIT может завершиться на сервере без полученного ответа. Введена семантика unknown outcome,
  отдельное исключение, запрет автоматического retry/компенсации и проверка lost response.
- Ошибка rollback/dispose не должна скрывать исходную ошибку. План разделяет фазы UoW,
  primary exception и вторичную диагностику; phase-fault tests проверяют контракт.
- Staging и один SaveChanges не доказывают явную транзакцию. Добавлены проверки отката
  после уже выполненной SQL-записи в той же connection/transaction.
- Api должен проходить DI validation без Telegram-аутентификации. Задан scoped fail-closed
  identity context, startup/health checks и test-only подмена проверенного контекста.
- Общий runner ID не изолирует параллельные fixtures. Каждый lease получает свой UUID,
  БД/роль/registry; recovery проверяет владельца lease отдельно от parent runner.
- Конкурентная регистрация без барьера может законно пройти через existing lookup.
  Добавлен test-only barrier после двух miss и перед сохранением.
- Явно перечислены runtime privilege probes, изменяемые SQL/render файлы и structural/final
  catalog hashes; archived identity и invariant Telegram encoding имеют отдельные тесты.

Codex сверил замечания с текущими требованиями и включил исправления в план/дизайн.
После положительного повторного обзора добавлены только названия двух рекомендованных
неблокирующих тестов и итоговая метаинформация проверки.

## Границы доказательств

Подтверждено качество документационного плана в указанных областях, а не работа приложения.
Нет сборки, миграции, продуктовых тестов или подключения к PostgreSQL. Секреты и старые данные
не читались. При реализации остаются обязательными restore/build, реальная БД, schema gates
и cleanup evidence. Роль Luna для будущей реализации сохраняется; сейчас реализация не начата.

Полные transient отчёты находятся в ignored `.artifacts/persistence-foundation/`:
`plan-review-architecture.md`, `plan-review-architecture-final.md`,
`plan-review-database.md`, `plan-review-database-final.md`.
