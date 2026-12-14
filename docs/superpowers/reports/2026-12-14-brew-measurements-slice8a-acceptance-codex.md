# APP-MES-08A · независимая приёмка после C1

14 декабря 2026, feat/application. База 9177f6d, отдельное согласованное исключение
форматирования 13d5c83. Приняты команды записи и исправления MES-01…05, история
через неизменный MES-08, карточки будущих инструментов. Назначение ролей и автоматические
поправки остаются в 8B, фактические результаты в 8C.

Проверены [план](../plans/2026-12-14-brew-measurements-and-actual-results.md),
[первый результат](2026-12-14-brew-measurements-slice8a-antigravity.md),
[замечания](../plans/2026-12-14-brew-measurements-slice8a-c1.md) и
[отчёт C1](2026-12-14-brew-measurements-slice8a-c1-antigravity.md). Перед проверками
исполнитель подтвердил остановку обеих итераций. В отчёте C1 зафиксированы 5 и 6
поведенческих отказов до исправления. Проверил изоляцию владельца, выбор единиц,
дату отдельно от времени, запрет Cancelled, проверку шага, сохранение калибровки,
условия подтверждения и сохранение ролей, версии и чтение неизменного аудита.

Сверил SaveCoreAsync и RollbackCleanCoreAsync с обработкой ошибок. Падение второго
flush в тесте с настоящим EfUnitOfWork сохраняет исходное исключение, откатывает
транзакцию один раз и исключает commit. Устранены ошибки фикстуры с немедленным FK
и видом MeasuringDevice. В тесте PostgreSQL я заменил поиск строки SQL на перехват
второго SaveChanges с проверкой перехода от нового якоря без указателя к изменённому
CurrentRevisionId и тождества намеренно выброшенного исключения. Это исключает ложный
успех при иной InvalidOperationException. Проверил 14 ссылок карточки и оба примера JSON.

## Независимые проверки

16 логических CPU. После последней правки теста выполнены dotnet tool restore,
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore,
форматирование CSharpier в server и проверка стиля. Первое выполнение корневого скрипта
остановилось на внешнем Calculators. Отдельный dotnet csharpier check . показал 160
замечаний только в этом каталоге. IDE --verify-no-changes и dotnet csharpier check server
прошли на 1403 файлах. После изменения .csharpierignore по решению пользователя корневые
dotnet csharpier check ., dotnet csharpier format . и scripts/check-code-style.ps1
прошли на 1405 файлах. SHA-256 всех 312 внешних файлов совпали до и после проверки (52.46 с).

- `dotnet build server/BrewBotApp.slnx -c Release -m --no-restore` выполнена один раз,
  10.09 с, 0 ошибок и предупреждений.
- Одновременно `dotnet test server/tests/BrewBotApp.<suite>.Tests/BrewBotApp.<suite>.Tests.csproj -c Release -f net10.0 --no-build -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.
  Application 988 за 3.74 с, Infrastructure 2349 за 120.17 с, BrewingCalculations 188
  за 2.84 с. Всего 3525, 0 отказов и пропусков, 122.68 с общего времени.
- GET и схема не менялись. По целевой политике тесты записи PostgreSQL скомпилированы,
  запуск отложен. Живые FK, конкурентная запись и двухфазный откат требуют отдельного прогона.
- git diff --check прошёл. Временных файлов проверки нет, задания PowerShell удалены.
  Каталоги APP-MES-08A и APP-MES-08A-C1 под .artifacts отсутствуют. Отчёты и запись
  протокола сохранены. Коммит реализации фиксируется в архиве обмена перед 8B.
