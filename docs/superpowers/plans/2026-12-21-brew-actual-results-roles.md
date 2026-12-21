# APP-MES-08C-ROLES — явная плотность до кипячения

База feat/application: 4eacf447e5db3abeac04874999471113350cec5b. Исполнитель Antigravity, без commit.
[План 8C](2026-12-15-brew-actual-results.md) §2, [спецификация](../specs/2026-12-14-brew-measurements-and-actual-results-design.md)
§§8A–8C, в том числе решения 15 и 21 декабря, имеют приоритет над старым перечнем
из шести ролей. Схема уже разрешает седьмую роль. Применить AGENTS.md, GEMINI.md,
правила совместной работы, файлового обмена и целевых интеграций.

## 1. Результат

Владелец через существующие команды 8B и 8A явно выбирает, заменяет, снимает и исправляет
плотность до кипячения. Никакого автоматического выбора. На входе trim/ordinal ignore case
как у остальных ролей; далее строго PreBoilGravity. Единая матрица совместимости
BrewMeasurementRoleRules для команд, проверки данных и BrewActualResultCalculator
(убрать временную особую проверку): только Density + PreBoil + BeforeAlcohol.
Совместимость не зависит от возможности вычислить поправку. Не превращать эту роль
в OG, источник поправки FG, объём или показатель эффективности.

В обоих видах предпросмотра (изменение назначения и ревизии) объяснять последствия
для Tinseth IBU и делать их частью подтверждения: отдельный стабильный код для
PreBoilGravity и дополнительный для PostBoilVolume с сохранением кода объёмной точки.
При снятии явно объяснять недоступность IBU без этого входа. Не обещать готовый пересчёт.
После 4eacf44 для повтора ChangeSelection использовать штатный аудит v2 с независимыми связями, не менять его. Не менять формат запроса, версии хешей или алгоритм replay. Изменившийся набор последствий
инвалидирует соответствующие незавершённые preview, не уже записанные операции.
Сохранить историю и текущее обнуление CurrentCalculationId с одним продвижением версии
сессии. Оставить прочие роли, зависимости OG/FG, транзакции, аудит и подтверждение без регрессий.

## 2. Допустимая запись

- server/src/BrewBotApp.Application/BrewMeasurements/:
  BrewMeasurementSelectionValidation.cs, BrewMeasurementRoleRules.cs, BrewActualResultCalculator.cs.
- Только если есть дополнительная преграда в командах, обосновать в отчёте:
  server/src/BrewBotApp.Infrastructure/Repositories/BrewMeasurementWriteRepository.Selections.cs
  и BrewMeasurementWriteRepository.Revisions.cs в том же каталоге.
- server/tests/BrewBotApp.Application.Tests/BrewMeasurements/:
  BrewMeasurementSelectionValidationTests.cs, BrewMeasurementValidationTests.cs,
  BrewMeasurementSelectionCommandsTests.cs, BrewMeasurementSelectionHashTests.cs,
  BrewActualResultBitternessTests.cs, BrewMeasurementPreBoilGravityTests.cs.
- server/tests/BrewBotApp.Infrastructure.Tests/Repositories/:
  BrewMeasurementWriteSelectionTests.cs, BrewMeasurementWriteDependencyTests.cs,
  BrewMeasurementWriteSelectionReplayTests.cs, BrewMeasurementWriteRepositoryTests.cs,
  BrewMeasurementWritePreBoilGravityTests.cs.
- docs/agent-tools/measurements/: list.md, detail.md, record-and-revise.md,
  selection-and-corrections.md. Согласовать все перечисления, совместимость, ограничения
  и последствия; не объявлять готовыми будущие API или автоматическое сохранение результата.
- docs/superpowers/reports/2026-12-21-brew-actual-results-roles-antigravity.md;
  временные свидетельства только .artifacts/APP-MES-08C-ROLES/.

Не менять этот план, схему, миграции, GET, SQL-проекции, иные карточки, формулы, контракты
подтверждения/аудита или инструменты. Не подключать автоматический 8C writer, команду сохранения
или выбор шага. При противоречии или необходимости расширения — остановленный отчёт Codex.

## 3. Проверяемые сценарии

Дополнять, а не ослаблять старые тесты. Делить проверки на небольшие тесты по сценарию. В отчёте дать точные команды запуска тестов с фильтрами и параметрами. Использовать настоящие валидаторы, калькулятор,
обработчики и путь репозитория с существующим тестовым UoW, не имитировать результат команд.
Переиспользовать достаточное покрытие общих правил с указанием конкретных тестов в отчёте.

1. Нормализация Set/Clear с пробелами и разным регистром, сохранение шести прежних ролей,
   отказ неизвестным и пустым именам. Положительная матрица выше; отрицательно проверить
   Volume, иную стадию, AlcoholPresent, неизвестный контекст и обратную подмену OG.
   Несовместимое назначение — Conflict(Role), несовместимая предлагаемая ревизия —
   Conflict(Selections), повреждённая текущая привязка — InvalidData(Selections); без записей.
2. Два замера за один день, первый явный Set не требует подтверждения, выбирается именно
   заданный ID. Владение, чужой замер/иная варка, отсутствие права записи, устаревшие
   версия и ревизия. Поправка связана с точной ревизией, не с OG: например, 13 Brix
   при WCF 1.04 → 12.5 Brix; ареометр при равных температурах 20°C, 1.050 с поправкой
   −0.002 → 1.048 SG. Отдельно совместимый факт с недоступной поправкой: запись
   Unavailable с причиной без подстановки сырого значения.
3. Замена, снятие и Revise R1 → R2 выбранного замера: preview без записи, правильные
   последствия и коды для обеих ролей IBU, hash без доверенного согласия, устаревший
   preview / 30-минутное окно, успех с подтверждением. При Revise роль остаётся на том же
   MeasurementId. Старые поправки и расчёты неизменны, текущий указатель очищается,
   нет лишней FG-поправки или изменений OG. Проверить версии, корректный аудит
   (связи с созданными поправками для ChangeSelection, не расширять Revise), чистый
   идемпотентный повтор после дальнейшего изменения состояния без новых записей.
4. Для IBU нужна именно пригодная скорректированная PreBoilGravity и положительный
   PostBoilVolume, даже для внесения с нулевым временем. Нет подмены OG или другим
   объёмом. ABV не зависит от выбора PreBoilGravity. Неизвестный вид расхода всегда
   оставляет IBU, метод и версию пустыми и требует уточнения.

## 4. Проверки и отчёт

До реализации поведенческий RED, после GREEN для тех же случаев; компиляция, NotImplemented
и отказ конфигурации не RED. Сохранять логи, TRX и exit code каждого процесса до анализа
в отдельном каталоге задания. К тестам добавлять --logger и --results-directory перед --,
отдельные имена каждого этапа. Например, для RED --logger "trx;LogFileName=red.trx"
--results-directory .artifacts/APP-MES-08C-ROLES; для GREEN и финальных проектов
соответственно green.trx, infra.trx, app.trx.
Для целевых Application использовать red-app.trx и green-app.trx. Сверить число
тестов, отсутствие пропусков и код каждого процесса. Вывод по AGENTS.md. Все команды из корня.

```powershell
git status --short --branch
git rev-parse HEAD
[Environment]::ProcessorCount
dotnet restore server/BrewBotApp.slnx --locked-mode
$infra = 'server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj'
dotnet test $infra -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~BrewMeasurementWrite" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release -f net10.0 -m --no-restore --filter "FullyQualifiedName~BrewMeasurement|FullyQualifiedName~BrewActualResult" -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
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

Codex во время RUNNING готовит только следующий черновик под .artifacts/codex-8c-boil/ по принятому коммиту. Соблюдать STOP и файловый протокол.
