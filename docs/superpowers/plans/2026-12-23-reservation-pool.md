# ER-R1-STOCK · единое правило покрытия дефицита
База feat/application 7cb835dc141e337984be54a286227fbf235a1015. Codex, 23.12.2026.
Решение пользователя от 23.12.2026 отменяет прежнюю изоляцию дефицита закреплённой упаковки:
из 50 г в A с чужим закреплённым резервом 100 г и 100 г свободных в B доступно 50 г.
Так считать в подборе, адаптации, покрытии и подтверждении. Без переноса самих привязок
или изменения фактического наличия. При дополнительных 30 г незакреплённого резерва
доступно 20 г. Две строки по 40 г: распределение 40/10, дефицит 0/30; затем 20/0, 20/40.
Проверить также избыток резерва над всем пулом, ноль, разные владельцы/единицы,
неактивные резервы и архив, не предлагать пустые и просроченные товары. Учитывать активный
закреплённый резерв при нулевом остатке неархивной упаковки, не выдавая её кандидатом.
Одна единица, владелец и canonical. Свободно=max(0, сумма физического − сумма закреплённых
− сумма незакреплённых); на конкретной упаковке не более собственного свободного и пула.
Для подбора и альтернатив отдельно сохранить правила срока годности. Не считать дважды.
Проверить существующие адаптацию, подтверждение, покрытие; не менять при соответствии.
## Расчёт замены
№4: никогда не называть свои резервы чужими, но освобождать при расчёте только резерв
целевой строки, не остальных строк того же плана. Идентификаторы проверенного плана и строки
передавать в чтение после успешного GetPlanIngredientForSubstitutionAsync; фильтр владельца
первичен. Различать две величины: ReservedByOtherPlansAmount = прежний расчёт влияния
на эту упаковку только других планов с новой формулой пула (сохранить фактический pinned);
FreeAmount = min(свободно на упаковке, свободно в пуле) с учётом также остальных своих строк.
Для unmapped только прямые резервы по упаковке. Никаких записей. Не добавлять клиентских полей.
Проверить оба слоя: 100 г и свои 60 целевой строки => 0/100; плюс чужие 15 => 15/85;
ещё свои 20 другой строки => 15/65; Draft без своих с чужими 60 => 60/40. Закреплённые
и незакреплённые, unmapped, другая единица и владелец, запрет чужой цели.
Проверить pinned с заполненными обоими ID (не считать дважды) и только с package id.
Не менять политику срока годности: подбор показывает просроченные отдельно; явная замена
по-прежнему предупреждает. Оставить выбор и ранжирование, не путать физическое покрытие
и доступность без влияния на резервы. Проверить границы потребностей 50/51, автоматический
подбор альтернатив, отсутствие нулевых кандидатов и влияние на RequiresReservationConfirmation.

## Основание и объём
ExternalReview/brewbot-review-1b01f23bae28.md №3 (расхождение верно; предложенная там
формула и два прежних sibling-теста противоречат решению пользователя, заменить эти ожидания
с комментарием почему, остальные не ослаблять) и №4. Прочитать AGENTS.md, GEMINI.md,
docs/agent-collaboration.md, docs/requirements/ai_first_homebrewing_architecture_spec.md §§10–12,
docs/decisions/2026-10-07-fresh-start.md, docs/decisions/2026-10-07-reuse-existing-ui.md,
docs/architecture/2026-10-07-ui-read-models.md, docs/decisions/2026-10-11-targeted-integration-tests.md,
docs/superpowers/specs/2026-12-09-brew-plan-lifecycle-and-reservations-design.md:49–63 и карточки ниже.
Прогнать через реальные вычисления репозиториев с раздельными упаковками/резервами, не только
готовый агрегат из mock. Для адаптации и подтверждения проверить последовательный расход.
Для покрытия проверить свободный пул по его контракту (не трактовать независимые показатели
как последовательное списание). Не менять поведение подтверждения при недостатке помимо
правила пула. Сохранить фильтры и проекции, без N+1, без раскрытия иных владельцев.
Разрешены только следующие пути (списки относительно соответствующих каталогов):
- server/src/BrewBotApp.Application/Inventory/Matching/: InventoryPackageMatchEvaluator.cs,
  InventoryMatchingQueries.cs; BrewBotApp.Application/Inventory/IInventoryMatchingRepository.cs;
- server/src/BrewBotApp.Application/BrewPlans/: IBrewPlanAdaptationReadRepository.cs,
  Queries/BrewPlanAdaptationQueries.cs, Models/Results/BrewPlanAdaptationReadModels.cs;
- server/src/BrewBotApp.Infrastructure/Repositories/: InventoryMatchingRepository.cs,
  BrewPlanAdaptationReadRepository.cs. Если покрытие или подтверждение реально расходятся,
  сообщить с доказательством, не править write path.
- server/tests/BrewBotApp.Application.Tests/: Inventory/InventoryMatchingQueriesTests.cs,
  BrewPlans/BrewPlanAdaptationQueriesTests.cs;
- server/tests/BrewBotApp.Infrastructure.Tests/Repositories/: InventoryMatchingRepositoryTests.cs,
  BrewPlanAdaptationReadRepositoryTests.cs, BrewPlanReservationReadRepositoryTests.cs,
  BrewPlanLifecycleWriteReplayTests.cs;
- обновить docs/agent-tools/inventory/package-matching.md и docs/agent-tools/plans/adaptation-and-draft.md;
- artifacts/reusable/get-test-scenarios.json только добавить недостающий plans.substitution
  с точным существующим методом из BrewPlanAdaptationReadTests и аналогично plans.adaptation
  если затронуто чтение адаптации. Не редактировать GET-тесты, runner, БД, схему, конфигурацию,
  зависимости, unrelated files, HEAD/index. Без коммита.

## Обязательные проверки
RED до реализации для обоих дефектов, в том числе новое воспроизведение на текущем коде,
затем GREEN. Для каждого проекта P = Application, Infrastructure:
dotnet test server/tests/BrewBotApp.P.Tests/BrewBotApp.P.Tests.csproj -c Release --filter "FullyQualifiedName~InventoryMatching|FullyQualifiedName~BrewPlanAdaptation|FullyQualifiedName~BrewPlanReservationReadRepositoryTests|FullyQualifiedName~BrewPlanLifecycleWriteReplayTests" --logger trx --results-directory <unique> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
После правок: dotnet tool restore; dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore;
dotnet csharpier format .; ./scripts/check-code-style.ps1; git diff --check; git status --short;
dotnet build server/BrewBotApp.slnx -c Release -m один раз. Затем параллельно те же две команды
dotnet test с --no-build и БЕЗ --filter. Только целевой GET:
./artifacts/reusable/verify-get-queries.ps1 -Scenarios 'inventory.matching,plans.substitution' -ReadEnvFile ./.env.get-tests.local -Configuration Release -NoBuild
Добавить plans.adaptation только если затронуто его чтение. Никакой иной БД/интеграции,
миграций, provisioning, fallback или раскрытия секретов. Логи/TRX в .artifacts/er-r1-stock/
отдельно для каждого прогона. Сохранить RED и финальные свидетельства до приёмки.
В docs/superpowers/reports/2026-12-23-reservation-pool-antigravity.md: задание, файлы, сценарии,
точные команды, CPU, параллелизм, время, exit, счётчики, причины RED, ограничения, очистка.
Остановить запись и команды до RESULT.

## ER-R1-STOCK-C1 · Codex review #422, 23.12.2026
Не принято. Сохранить исходный diff, отчёт и evidence. База и весь контракт выше действуют.
1. InventoryMatchingRepository:143–150 отбрасывает просроченные альтернативы, но новый
join :210–233 возвращает их pinned по canonical даже вне packageIds. EvaluateSubstitutes
:256–265 списывает их из годного пула. У нулевой просроченной упаковки та же проблема
даже в EvaluateSameCanonical :57–67 (её нет в expiredPackageIds). RED через реальный
репозиторий и вычисление: B годная 100 г, A той же группы просрочена вчера, резерв 60 г
на A, остаток A 50 либо 0 → свободно 100, не 40. Для основной и альтернативной групп,
с обоими ID и с одним package ID. Сегодня ещё годна, ноль годной по-прежнему уменьшает
пул до 40, не выдавая кандидата. Дата именно asOfDate. Без N+1. Проверь, что pinned
привязан к фактической упаковке и не попадает в две группы через OR. Сверь карточку.
2. Нет требуемого регрессионного доказательства для адаптации с двумя строками 40 г.
Проверить реальный GetStockAvailabilityForCanonicalsAsync + последовательное распределение
PreviewAdaptationAsync по данным репозитория для обоих примеров исходного плана.
Проверить также архивный pinned с обоими ID: текущий BuildActiveReservationsForCanonicalsQueryable
выбирает по canonical даже при отсутствии упаковки в пуле. Зафиксировать расхождения с
покрытием/подтверждением отдельно, не править write/coverage. Для адаптации обеспечить
исключение привязок вне неархивного пула. Добавить plans.adaptation (оба существующих метода)
и включить в GET, т.к. общая проекция ActiveReservationProjection уже изменилась.
3. Удалить противоречие в имени и комментарии теста :785,919 BrewPlanAdaptationReadRepositoryTests.
LastExcluding* в Application.Tests сейчас не проверяются: доказать передачу обоих ID, FreeAmount
не выводить из чужого резерва (100/15/65); проверить и незакреплённый резерв целевой строки.
Только прежний allowlist, проверки и команды выше; отдельное evidence .artifacts/er-r1-stock-c1/,
GET -Scenarios 'inventory.matching,plans.substitution,plans.adaptation'. Записать RED до исправлений,
финальные gates и остановку в docs/superpowers/reports/2026-12-23-reservation-pool-c1-antigravity.md.

## ER-R1-STOCK-C2 · Codex review #426, 23.12.2026
C1 сохранил границы; теперь явно расширяю только для устранения подтверждённого расхождения.
ck_inventory_reservation_identity допускает оба ID. BrewPlanReservationReadRepository:261,915
и BrewPlanLifecycleWriteRepository:495,534 считают архивный pinned через canonical, хотя
упаковки в пуле нет. Устранить только в расчёте покрытия и распределения ConfirmPlanAsync.
Дополнительно разрешены server/src/BrewBotApp.Infrastructure/Repositories/BrewPlanReservationReadRepository.cs
и серверный BrewPlanLifecycleWriteRepository.cs в той же папке, docs/agent-tools/plans/lifecycle-and-reservations.md,
artifacts/reusable/get-test-scenarios.json добавить только plans.coverage с методом
BrewBotApp.Get.IntegrationTests.Queries.BrewPlanReservationReadTests.GetPlanCoverageAsync_reads_planned_and_draft_coverage_from_live_postgresql.
Тесты в двух соответствующих исходных разрешённых файлах Coverage и LifecycleWriteReplay.
Остальной diff сохранить. Не менять иные операции записи, схему, транзакции, выбор статусов.
Для обоих путей RED реальными вычислениями: к прежним примерам добавь архивную C с обоими
ID и 75 г активного резерва, не ослабляя прежних проверок. Всё ещё 50/20 и прежнее распределение.
Ноль неархивной упаковки с активной привязкой по-прежнему влияет. Важен реальный неархивный
пакет (owner, unit, текущая canonical), не дублировать через заполненный canonical резерва,
не считать через старую группу. Незакреплённые — по canonical. Сохранить прямой учёт по
unmapped, INV-13, PackageMissingOrArchived и историю. Не менять срок годности в этих путях.
Обновить карточку покрытия и подтверждения. Если есть препятствие, сообщить, не расширять scope.
Проверки по исходному плану (весь набор), GET -Scenarios 'inventory.matching,plans.substitution,plans.adaptation,plans.coverage'.
Никаких мутационных интеграционных запусков. Отдельные логи .artifacts/er-r1-stock-c2/,
отчёт docs/superpowers/reports/2026-12-23-reservation-pool-c2-antigravity.md; сохранить C1 и R0.

## ER-R1-STOCK-C3 · Codex review #430, 23.12.2026
После C2 одно расхождение единиц: BrewPlanAdaptationReadRepository:275,300–323 хранит
packageToCanonical без Unit. Пакет A граммы 100, B мл того же canonical; активный резерв
60 г с InventoryItemId=B ошибочно уменьшает граммы A до 40, в отличие от покрытия,
замены, подбора и подтверждения. RED в BrewPlanAdaptationReadRepositoryTests: проверить
100 г остаются свободны, корректная привязка в мл учитывается только в мл. При pinned
проверять одновременно наличие пакета и pkg.Unit == res.RequiredUnit; без новых запросов.
Также заменить проверку SQL устаревшего BuildPackageReservedAmountQueryable (использован
только в тесте :1923) на реальный BuildPackageDirectReservationsQueryable и убрать мёртвый
helper. Обновить описание пула Availability адаптации в docs/agent-tools/plans/adaptation-and-draft.md.
Только эти три файла в C3, сохранить предыдущие изменения и evidence. Все проверки как в C2
включая 4 GET, отдельные логи .artifacts/er-r1-stock-c3/; отчёт
docs/superpowers/reports/2026-12-23-reservation-pool-c3-antigravity.md. Без commit.
