# Приёмка APP-MES-08C-GET · Codex · 16 декабря 2026

Принят профиль фиксированных данных `actual-results-v1` и его проверка совместимости.
Ветка `feat/application`, родитель `05ecd80`. Проверены [план](../plans/2026-12-15-brew-actual-results-get.md),
[передача Antigravity](2026-12-15-brew-actual-results-get-antigravity.md) и
[контракт схемы](2026-12-15-brew-actual-results-schema-acceptance-codex.md).
Подготовка новой постоянной БД, её положительный preflight, переключение и бизнес-логика
MES-08/09 остаются отдельными шагами. По просьбе пользователя остановка после этого коммита.

## Передача и проверка

Монитор отверг RESULT 283. Вложенный result оказался строкой. Antigravity явно указал
в ней завершение работы, путь отчёта и остановку всех записей и команд. После повторного
чтения и сообщения пользователю Codex истолковал просьбу продолжить до первой завершённой
точки как разрешение оформить эти сведения в структуре при переходе в REVIEWING 284.
Исходное сообщение сохранено побайтно в игнорируемом архиве обмена с SHA-256
`9b4f695efd61c6ba3cceb8d0cd131815f7d75ebf43c419ff4bb919729cfa5b0d`.
Подтверждение остановки есть и в отчёте. Нового поручения и повторной реализации не было.
Проверка ExternalReview показала 15 зарегистрированных версий, 9177f6df36ed остаётся PARTIAL.

Проверены явные EF-проекции без JOIN, фильтрации и отслеживания для 34, 8 и 14 полей
трёх новых таблиц. Профиль повторно читает сессию целиком с 18-м полем BoilStepId.
Эти четыре SELECT дополняют проверку предшественника. Ожидаемые данные вычисляются
отдельно от фактических. Кодирование различает null, ноль, пустые значения и порядок
кодов причин. Включены 33 таблицы, 369 строк справочника, третий владелец, разные
ревизии FG, старые неизвестные роли, изменение кипячения, одинаковые даты и более
поздний прогноз вне истории результата. Изменения пяти прежних манифестов по сравнению с
байтами Git ограничены fixtureSourceSha256. Архивы и данные прежних профилей сохранены.

## Исправления и TDD

В логах Antigravity зарегистрированы 109 падений из 234 на RED и 240 из 240 на GREEN.
Первый независимый прогон Codex дал 2556 из 2556 unit и 6 из 6 GET за 259,71 с с подготовкой.
Ревью выявило два противоречия. Codex добавил два отдельных теста. Первую попытку RED
прервал PowerShell при выводе stderr. Повторный запуск того же фильтра с захватом stderr
завершился с кодом 1 за 4,91 с. Два из четырёх тестов упали по ожидаемым причинам.

- В старом снимке с FG без OG стояло 4,78% ABV. Теперь значение null с OG_MISSING.
  Отдельный полный снимок сохраняет 5,32% ABV, 41,52 IBU и 20 000 мл.
- Прогноз при версии сессии 3 ссылался на будущую версию 4. Исправлена одна константа.
  Поздняя дата прогноза и указатель на фактический результат сохранены.

Уточнено описание хранения в первом отчёте. 60 минут получаются из 11:10 UTC минус
10:10 UTC. Плановое окончание 11:30 UTC не участвует. Запись входа хранит ссылку
на ревизию расхода и 12% альфа-кислот, суммарная горечь принадлежит расчёту.
Это пример для чтения. Он не доказывает корректность будущего автоматического пересчёта.

До обновления эталонных констант независимо восстановлены семь строк brew_calculation,
их SHA-256, общий хеш таблиц и отпечаток 36 исходных файлов. Генератор дал те же байты
с тремя ожидаемыми заменами. Повторно проверены итоговые значения.

| Объект | SHA-256 |
| --- | --- |
| brew_calculation | `57c0b313dae2ea23057d9226508b7163ff5cebfd59590078f7ddadb86eff0ea5` |
| Данные | `0a60ea2c7e6c084b62fb017e82ada13e0530d90ee43ef0950a16d1d8214f6434` |
| Исходники | `cd9c997a3f8056f757a5814b782d92df10ab0f8efb049aed8fedf4bc697b86ad` |

## Проверочные команды

```powershell
$project = 'server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj'
dotnet test $project -c Release -f net10.0 -m --no-restore --filter 'FullyQualifiedName~ActualResultFixtureDataTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet build server/tests/BrewBotApp.TestSupport/BrewBotApp.TestSupport.csproj -c Release -m --no-restore
dotnet server/tests/BrewBotApp.TestSupport/bin/Release/net10.0/BrewBotApp.TestSupport.dll generate-manifest --fixture-profile actual-results-v1 .artifacts/APP-MES-08C-GET-acceptance-codex/actual-results-fixtures.manifest.json
dotnet test $project -c Release -f net10.0 -m --no-restore --filter 'FullyQualifiedName~ActualResultFixture|FullyQualifiedName~ActualResultReadFixture|FullyQualifiedName~ReadFixtureProfileTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet restore server/BrewBotApp.slnx --locked-mode
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
git diff --check
powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1
dotnet build server/BrewBotApp.slnx -c Release --no-restore -m
dotnet test $project -c Release -f net10.0 --no-build --logger "trx;LogFileName=unit.trx" --results-directory .artifacts/APP-MES-08C-GET-final-codex -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
powershell -NoProfile -NonInteractive -File artifacts/reusable/verify-get-queries.ps1 -ReadEnvFile ./.env.get-tests.local -Scenarios fixture.profile -Configuration Release -NoBuild
```

После исправлений узкий GREEN — 242 из 242. Финальная проверка на 16 логических CPU,
два последних проекта одновременно. За 228,505 с выполнены подготовка, проверка стиля, сборка
(4,48 с, 0 предупреждений и ошибок), 2558 из 2558 модульных проверок (2 мин 29 с)
и 6 из 6 fixture.profile (15,891 с). Сверены TRX обоих запусков Codex и трёх запусков
GET вместе с передачей Antigravity. Нет пропусков или падений. Все итоговые команды
завершились кодом 0.
GET выбран для проверки несовместимости профилей на существующей постоянной БД PostgreSQL
под reader. Проверка прав, фактической схемы или дрейфа данных должна отклонять
несовместимую конфигурацию. Не запускались мутационные наборы, миграции и provision.
Существующие настройки, базы и роли сохранены.

## Проверка байтов Git

В коммите `6e68d7e` Git нормализовал 177 окончаний строк нового манифеста.
Сравнение с подтверждённым результатом генератора выявило 5926 байт вместо 6103.
В отдельном исправлении применено то же правило `-text whitespace=cr-at-eol`
в .gitattributes, что и для inventory-history. Проверка объекта индекса через
`git show :0:server/tests/BrewBotApp.TestSupport/Fixtures/Reads/actual-results-fixtures.manifest.json`
подтвердила совпадение всех 6103 байт, SHA-256
`20bdee3ff655d3e117521b25cfcce1f6e0c3fe1d0e66acf42fc2042fa8bd157c`.
Изменений в исполняемых исходниках и рабочем манифесте не потребовалось.
Повторный запуск из той же сборки прошёл за 3,41 с, 15 из 15 тестов.

```powershell
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --filter FullyQualifiedName~ActualResultReadFixtureProfileTests -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

## Очистка и передача

После сверки удалены три собственных каталога свидетельств в .artifacts
(APP-MES-08C-GET, APP-MES-08C-GET-acceptance-codex, APP-MES-08C-GET-final-codex)
и три каталога get-verification с ID `abae24ea18a94f8e9518a6cc17d3459e`,
`4ffd3a5c3ac347e39ae90d0db04ee481`, `dee19c0dad1648d3b0b867b1f65af8fe`.
Отсутствие всех шести каталогов подтверждено. Ошибок очистки нет. Для следующего диалога
сохранены локальные черновик, границы владения и промпт в .artifacts/codex-8c-provision.
Черновик нужно сверить с принятым коммитом перед назначением. В архиве обмена останутся
исходный RESULT и ссылка на принятый коммит. Файлы обмена и локальные настройки вне Git.
