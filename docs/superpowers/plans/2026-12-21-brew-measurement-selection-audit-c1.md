# APP-MES-08C-AUDIT-C1 — точная проверка исторических значений

Раунд 1, feat/application, база a8c535b529425fa46150146fc8fd5aaeee6e7dba, поверх остановленного RESULT #366.
Не откатывать его изменения, не перезаписывать отчёт и свидетельства. Сохраняются все
условия [основного задания](2026-12-21-brew-measurement-selection-audit.md) и AGENTS.md.
После первого прохода Codex проверил реализацию и тесты: множество ссылок и сопоставление
исторических строк реализованы, но сравнение чисел начинается **после** потери точности
в старом парсере, а часть обязательных отрицательных проверок §3 отсутствует.

## Изменять только

- server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementSelectionAuditSnapshots.cs.
- server/tests/BrewBotApp.Infrastructure.Tests/Repositories/:
  BrewMeasurementWriteSelectionHistoryTests.cs, BrewMeasurementWriteSqlTranslationTests.cs,
  при необходимости BrewMeasurementWriteSelectionTransactionTests.cs.
- docs/superpowers/reports/2026-12-21-brew-measurement-selection-audit-c1-antigravity.md, временные данные .artifacts/APP-MES-08C-AUDIT-C1/.

Не менять иные файлы. Реальные дефекты вне этих путей — сообщить с доказательствами.
Сохранить v1 и v2, семантику значений и отсутствие изменений в формате записи.

## Сначала поведенческий RED, затем исправление и GREEN

1. Воспроизвести через настоящие ChangeSelection и Correct: заменить в валидном JSON только
   rawValue "21.45" на "21.450000000000000000000000000001" или "2,1.45";
   correctedValue "21450" на "21450.00000000000000000000000001". Codex подтвердил,
   что decimal.TryParse(NumberStyles.Number, InvariantCulture) даёт исходные значения.
   Должно быть InvalidData(IdempotencyKey) без записи, а не успех. Проверить аналогичный
   путь nullable originalExtractBrix. Не принимать тихое округление и разделители групп.
   Нужна общая точная проверка десятичных строк, а не ограничения по длине фикстур.
   Старый и новый writer сериализуют decimal.ToString(InvariantCulture): сохранить
   эквивалентные масштабы в пределах decimal, ноль, отрицательные допустимые числа и null.
   createdAt оба writer пишут через UTC DateTimeOffset O; исключить потерю значащих
   долей секунды сверх точности, разбор времени без зоны и зависимость от локальных настроек.
   Сравнивать момент по UTC; сохранить штатный O и эквивалентный явный offset.
   Не менять числовые типы, JSON, хеши, 8A. Новые тесты на уже работающие проверки
   ниже не требуют искусственного RED.
2. Закрыть пробелы §3 на валидном baseline и независимо восстановленных мутациях:
   потерянный ID коррекции, отсутствующая ревизия, историческая строка другого владельца
   или другой сессии при совпадающем ID, номер/метод/единица снимка, FormulaVersion,
   CreatedAt и nullable-поля поправки, неизвестная schemaVersion, порча previousSelection
   при подтверждённой замене. Проверить повтор такой замены после истечения срока и
   следующих изменений: исходные ID, время, версия, порядок, ни новых записей, ни чтения
   текущего состояния. Clear OG с зависимой FG: успешный replay Unavailable, отказ при
   подмене зависимой ревизии на неподходящий тип даже при совпадении JSON со строкой.
   Проверить Correct с непустым полем подтверждения. Не копировать тестовый UoW ещё раз.
3. SQL: для реальных batch-проекций проверить в WHERE привязку к владельцу, варке и
   запрошенным ID и ключи JOIN, а не только присутствие имён таблиц. Для операции и
   аудита — фильтры владельца и операции. Проверить отсутствие N+1 счётчиками чтений
   на паре поправок. В дополнение к уже проверенному сбою flush через EfUnitOfWork
   показать успешный и отклонённый replay через EfUnitOfWork с инструментированной
   сессией: чистый rollback, без flush/commit и изменений. Достаточно переиспользовать
   существующее покрытие, если оно действительно проверяет это (указать тесты).
4. Использовать небольшие тематические тесты или параметризацию. В отчёте отразить
   конкретные проверки, RED, новые и прежние ограничения. Не изменять старый отчёт.

## 4. Проверки и отчёт

До реализации поведенческий RED, после GREEN для тех же случаев; компиляция, NotImplemented
и отказ конфигурации не RED. Сохранять логи, TRX и exit code каждого процесса до анализа
в отдельном каталоге задания. К тестам добавлять --logger и --results-directory перед --,
отдельные имена каждого этапа. Например, для RED --logger "trx;LogFileName=red.trx"
--results-directory .artifacts/APP-MES-08C-AUDIT-C1; для GREEN и финальных проектов
соответственно green.trx, infra.trx, app.trx.
Сверить число тестов, отсутствие пропусков и код каждого процесса. Вывод по AGENTS.md. Все команды из корня.

```powershell
git status --short --branch
git rev-parse HEAD
[Environment]::ProcessorCount
dotnet restore server/BrewBotApp.slnx --locked-mode
$infra = 'server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj'
dotnet test $infra -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~BrewMeasurementWrite" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1
git diff --check
dotnet build server/BrewBotApp.slnx -c Release --no-restore -m
dotnet test $infra -c Release -f net10.0 --no-build -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release -f net10.0 --no-build -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

Последние два проекта параллельно на одной сборке. Путь чтения клиентских GET не затрагивается;
нет интеграционных запусков. Различать доказательства Npgsql-трансляции и реального исполнения.
В отчёте перечислить пути, команды, результаты, ограничения, границы исторической совместимости
и результаты тестирования без сервера. Удалить лишние временные файлы, сохранить свидетельства
до приёмки. Остановить все команды и записи, передать RESULT, продолжать scripted wait.

Codex во время RUNNING готовит только следующий черновик под .artifacts/codex-8c-roles/ по принятому коммиту. Соблюдать STOP и файловый протокол.
