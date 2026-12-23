# ER-R1-WHIRLPOOL · Codex 2026-12-23
База feat/application bc7ae0a8cce7ada2f00785b9ed32719ae1ba3066. Закрыть R1 №5–6.
Прочитать AGENTS.md, GEMINI.md, docs/agent-collaboration.md, docs/requirements/ai_first_homebrewing_architecture_spec.md
§56, docs/decisions/2026-10-07-fresh-start.md, docs/decisions/2026-10-07-reuse-existing-ui.md,
docs/architecture/2026-10-07-ui-read-models.md, docs/decisions/2026-10-11-targeted-integration-tests.md,
docs/superpowers/specs/2026-12-09-brew-plan-draft-and-adaptation-design.md §2 и обе карточки.
Codex сверил 1b01f23 и текущий код. В BrewPlanAdaptationQueries при ScaleRecipe и summary
теряются Errors, прежние цели выглядят пересчитанными, статус зависит лишь от MissingInputs.
При смещении за пределами родителя Math.Max подменяет неизвестное время нулём, в отличие от RecipePreviewQueries.
## Контракт и обязательные сценарии
- Предпросмотр адаптации остаётся read-only, типы и авторизация прежние. Обработать статусы
  и ошибки обоих вызовов независимо. InvalidInput/ошибки расчёта не могут дать Success.
  Для недостоверного расчёта с ошибкой вернуть Unavailable внутри успешного QueryResult
  с конкретными Diagnostics (код, поле, идентифицируемый источник шага/хмеля), не терять
  MissingInputs, предупреждения и допущения. Не дублировать одну и ту же ошибку. Не выдавать
  прежние OG/FG/ABV/IBU/цвет за рассчитанные при ошибке, не подставлять нули. Не сообщать
  успешное масштабирование при провале ScaleRecipe: сохранить исходные количества с
  отсутствующими факторами общего масштабирования и явной диагностикой вместо тихого
  линейного fallback при смене эффективности. Сохранить обычный разрешённый fallback при
  неполных данных без ошибки, статус Partial неполных результатов, валидные сценарии и
  независимые поля (объём, basis и др.). Не менять контракт ошибок recipe preview.
- Поведенческий RED и GREEN с настоящим калькулятором: полный рецепт, солод, Whirlpool,
  AA%, форма, длительность, объём до кипения, аттенюация, изменённая эффективность, прежние
  цели-маркеры. 101°C => OutOfRangeTemperature, недостоверные цели не возвращаются,
  нет ложного пересчёта массы. 100°C и 80°C проходят без этой ошибки, нормальный расчёт.
  Отдельно проверить ошибку summary без ошибки scaling, не только первую ветку. Не выдумывать
  температуру при отсутствии. Сохранить регрессии Boil, missing и owner.
- В обоих предпросмотрах для родителя 600 с и offset 500/600/700 без своей длительности:
  100 с / известный 0 / пропуск непригодного шага. При отсутствии следующего пригодного
  вернуть MissingHopWhirlpoolTime, не считать нулём. Второй пригодный шаг после плохого:
  использовать именно его время и температуру. Своя длительность приоритетна, отсутствие
  смещения наследует время родителя. Проверять наблюдаемые результаты или захват входов
  калькулятора, не тестировать сами приватные методы. По возможности использовать общее
  внутреннее правило длительности для разных DTO без лишнего рефакторинга. Не менять валидацию.
## Только разрешённые пути
- server/src/BrewBotApp.Application/BrewPlans/Queries/BrewPlanAdaptationQueries.cs
- server/src/BrewBotApp.Application/Recipes/Queries/RecipePreviewQueries.cs только если нужно общее правило
- опционально server/src/BrewBotApp.Application/Recipes/HopStepTiming.cs (internal static helper)
- server/tests/BrewBotApp.Application.Tests/BrewPlans/BrewPlanAdaptationQueriesTests.cs
- server/tests/BrewBotApp.Application.Tests/Recipes/RecipePreviewQueriesTests.cs
- docs/agent-tools/plans/adaptation-and-draft.md и docs/agent-tools/recipes/preview-and-commands.md
- docs/superpowers/reports/2026-12-23-whirlpool-preview-antigravity.md
Без иных файлов, изменения калькулятора, DTO, записи, БД, зависимостей, HEAD/index и commit.
## Проверки
Сначала тесты и реальные поведенческие RED до production для обоих дефектов; затем GREEN.
dotnet test server/tests/BrewBotApp.Application.Tests/BrewBotApp.Application.Tests.csproj -c Release --filter "FullyQualifiedName~BrewPlanAdaptationQueriesTests|FullyQualifiedName~RecipePreviewQueriesTests" --logger trx --results-directory <unique> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
dotnet tool restore; dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .; ./scripts/check-code-style.ps1; git diff --check; git status --short
dotnet build server/BrewBotApp.slnx -c Release -m один раз после правок, затем та же команда
dotnet test с --no-build без --filter. Чтение БД не меняется: без интеграционных тестов.
Логи и TRX в .artifacts/er-r1-whirlpool/ по прогонам. Сохранить RED и итоговые свидетельства
до приёмки. В отчёт включить файлы, точные команды, результаты, время, exit, CPU, параллелизм,
ограничения, очистку и подтверждение остановки всех записей и команд. Затем RESULT, scripted wait.

## C1 · Codex review #438
Сохранить R0. Два пробела в исходном контракте:
1. BrewPlanAdaptationQueries:345–362 копирует scalingResult.MissingInputs только при ошибке.
ScaleRecipe:3428,3830 может вернуть Unavailable или Partial без Errors; статус scaling
и его недостающие входы тогда потеряны. Итог :558 не учитывает и summary Unavailable.
Не повышать такие вычисления до Success. Сохранять коды пропусков и диагностику без
дублирования; неполнота или отсутствие данных без ошибки с допустимым fallback => Partial,
а не потеря данных или запрет fallback. Ошибка => Unavailable как в R0. Проверить RED
изолированно от успешного другого вызова (допустим controlled calculator double для статусов;
реальные R0 оставить). Не менять валидные расчёты или статус при пропуске вызова без причины ошибки.
2. В обоих тестах offset500 проверяется лишь IBU > 0. Сравнить с явными 100 сек при той же
температуре, а не только со знаком. Проверить отсутствующую температуру без подстановки,
отличая её от неизвестного времени. Не ослаблять тесты.
Только BrewPlanAdaptationQueries.cs, BrewPlanAdaptationQueriesTests.cs, RecipePreviewQueriesTests.cs
и карточка адаптации из списка выше. Gates как в R0; .artifacts/er-r1-whirlpool-c1/;
отчёт docs/superpowers/reports/2026-12-23-whirlpool-preview-c1-antigravity.md.
