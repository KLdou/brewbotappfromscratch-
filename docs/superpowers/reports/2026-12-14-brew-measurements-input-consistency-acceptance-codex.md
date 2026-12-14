# APP-MES-08A-INPUT · независимая приёмка

14 декабря 2026, feat/application, база 9ce6e34. После PAUSED 259 восстановлен тот же
round 0. RESULT 261 подтвердил остановку, REVIEWING 262. Проверены
[задание](../plans/2026-12-14-brew-measurements-input-consistency.md),
[спецификация](../specs/2026-12-14-brew-measurements-and-actual-results-design.md),
[отчёт](2026-12-14-brew-measurements-input-consistency-antigravity.md) и изменения всех
файлов, включая новые. Входящий разбор 9177f6df36ed относится к документации
9978682..9177f6d. Его версия зарегистрирована в external-reviews.csv.

## Проверка замечаний 8A

1. Подтверждение проверяется в транзакции после получения блокировок. В DI нет
   доверенного поставщика по умолчанию. Вызов только с хешем отклонён. В тестах
   проверены обе формы согласия, чужие и противоречивые сообщения, ключ, субъект,
   изменённая цель, граница срока в одну микросекунду, чистый отказ, копия дайджеста,
   запись в DomainOperation, повтор после истечения и проверка права до повтора.
   Согласие через реальный адаптер пока недоступно.
2. Сверил обязательность 13 ключей Revise и трёх Record, явный null, нулевой объём,
   использование исторического метода и снимка при прежнем ID, очистку данных прибора,
   сохранение остальных полей. Порядок сериализации намерения v1 и разбор аудита 8A
   сохранены. В хеш просмотра v2 входят время, снимки, роли и стабильные коды.
3. Проверены ключи Account и Equipment и порядок после проверки повтора до Session.
   Убрал дублирование условия загрузки настроек и блокировки. В тесте PostgreSQL
   заменил сигнал до начала команды на перехват попытки взять конкретную блокировку
   Account. Когда обновляющая транзакция уже владеет обеими блокировками, ожидается
   только новый согласованный набор. Ограничил ожидание и обеспечил ожидание обеих задач.
4. Раздельные исходные условия для обычного исправления и заранее выбранной OG проверены
   ещё в a6ef7a0. Дополнительно проверен v4 → R1/v5 без роли → R2/v6 без просмотра.
5. Матрица FG покрывает обе стадии с AlcoholPresent и явным BeforeAlcohol, отказ Unknown.
   Проверены границы numeric, эквивалентность UTC и локального времени, точность и
   конфликт при смене калибровки нового прибора. Пересчёт и применимость старых
   поправок, точность входов, роли и длительность охмеления остаются для 8B/8C.

## Воспроизведение RED

Исходный вывод до паузы недоступен. Для независимой проверки выгрузил git archive
9ce6e34 с server, global.json, Directory.Build.props, Directory.Packages.props и .editorconfig
в .artifacts/codex-08ai-262/base. Продуктовые файлы в выгрузке исходные.
Взял из новых тестов первые четыре метода BrewMeasurementReplacementTests, два RecordAsync
из BrewMeasurementWriteLockTests и первый ReviseAsync из BrewMeasurementWriteConfirmationTests
с SeedSelectedOgAsync. Для исходных сигнатур убраны новые аргументы контекста и переход
на Replacement, оставлен BrewObservationInput. Ожидания сохранены.

После dotnet restore server/BrewBotApp.slnx --locked-mode для каждого из двух проектов
выполнено `dotnet test server/tests/BrewBotApp.<suite>.Tests/BrewBotApp.<suite>.Tests.csproj -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~BrewMeasurementReplacementTests|FullyQualifiedName~BrewMeasurementWriteLockTests|FullyQualifiedName~BrewMeasurementWriteConfirmationTests" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.

- Application, exit 1 за 23,00 с. При исключении каждого ключа Revise (13 случаев) и
  обязательных ключей Record (3 случая) отсутствовал ожидаемый JsonException. Два
  положительных контроля прошли.
- Infrastructure, exit 1 за 33,90 с. С настройками и default device пропущены Account
  и Equipment, с явным прибором пропущен Equipment. Правка выбранной OG по одному
  хешу успешно записалась вместо PermissionDenied. Итого три поведенческих отказа.

## Проверки на итоговом коде

16 логических CPU. Независимо выполнены locked restore (1,78 с), dotnet tool restore
(0,48 с), dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006
--no-restore (30,05 с), dotnet csharpier format . (1,42 с), scripts/check-code-style.ps1
(32,61 с, 1414 файлов), git diff --check. Одна сборка
`dotnet build server/BrewBotApp.slnx -c Release -m --no-restore` за 9,24 с без ошибок
и предупреждений. Переход к тестам только при exit 0. Проверены пути 17 ссылок карточки
и 101 ссылки каталога, оба примера JSON и состав ключей Revise.

Три параллельных запуска `dotnet test server/tests/BrewBotApp.<suite>.Tests/BrewBotApp.<suite>.Tests.csproj -c Release -f net10.0 --no-build -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`
вернули exit 0. Application 1015 за 3,70 с, Infrastructure 2359 за 117,84 с,
BrewingCalculations 188 за 2,70 с. Итого 3562, без отказов и пропусков.

Дополнительно те же команды первых двух проектов с фильтрами из плана и TRX.
Application 122 за 2,51 с (Commands 8, Queries 31, Replacement 24, RequestHash 2,
Validation 57). Infrastructure 28 за 7,81 с (Confirmation 5, Lock 3, Registration 2,
Replay 5, Repository 8, SqlTranslation 1, Transaction 4). Все прошли, включая
воспроизведённые выше случаи RED.

Изменён только путь команд. GET и схема прежние. По целевой политике PostgreSQL-тесты
записи скомпилированы, выполнение на БД отложено. Конкурентная сериализация, FK и
атомарная запись подтверждения на реальном сервере остаются непроверенными.
Задания PowerShell удалены, временная выгрузка, архив, логи и TRX из
.artifacts/codex-08ai-262 удалены вместе с каталогом. У исполнителя временного
каталога не осталось. Сохранены оба отчёта и протокол. Коммит фиксируется в архиве
обмена до передачи 8B.
