# APP-MES-08B · выбор точек и поправки MES-06/07

Одна задача, round 0. Начать после READY и claim в основном checkout
`D:\Projects\brewbotappfromscratch` на feat/application. База реализации 563514c,
точный HEAD в назначении. Прочитать AGENTS.md, GEMINI.md, docs/agent-collaboration.md,
docs/agent-file-protocol.md, [спецификацию и её источники](../specs/2026-12-14-brew-measurements-and-actual-results-design.md),
[уточнения 8A](2026-12-14-brew-measurements-input-consistency.md), [приёмку](../reports/2026-12-14-brew-measurements-input-consistency-acceptance-codex.md),
[схему](../../architecture/schema/modules/06-brewing.md) и
[формулы](../../../server/src/BrewBotApp.BrewingCalculations/FORMULAS.md).
Версии, стиль и правила Context7 из [плана 8A](2026-12-14-brew-measurements-and-actual-results.md).
При противоречии сообщить Codex. Задача не включает 8C, миграции, адаптеры и изменения GET.

## 1. Команды и тесты Application

- [ ] До реализации подготовить компилируемые контракты и RED для настоящих сценариев.
  Ввести IBrewMeasurementSelectionCommands с ChangeSelectionAsync и CorrectAsync,
  отдельный IBrewMeasurementSelectionWriteRepository, подготовленные запросы с RequestHash.
  Каждая команда принимает CancellationToken, возвращает Task<CommandResult<T>>.
  Отмена, затем CheckMutationAccess до валидации и любого обращения к хранилищу,
  в том числе до replay. Проверить обе команды с отсутствующим актором и viewer.
- [ ] Общие обязательные поля команд ChangeBrewMeasurementSelectionCommand и
  CorrectBrewMeasurementCommand — IdempotencyKey, BrewSessionId, ExpectedSessionConcurrencyVersion,
  MeasurementId, ExpectedCurrentRevisionId, как в Revise. Только ChangeSelection имеет
  обязательные Role и Action (Set либо Clear) и необязательный ConfirmedPreviewHash.
  Set указывает новое наблюдение, Clear указывает именно снимаемое. Отклонять пустые
  GUID, версии < 1, неверные ключи, значения словарей и хеши с InvalidRequest по полю.
  Нормализовать как в 8A. Не принимать владельца, калибровку, исходную OG, время,
  согласие или рассчитанные поля от клиента. Хешировать все поля нормализованного
  намерения кроме ключа, с разными префиксами и однозначным кодированием.
- [ ] Результаты содержат SessionId (BrewSessionId), версию сессии, ID наблюдения и ревизии,
  Committed, WasReplayed, OperationId?, CommittedAt?, сохранённые поправки с ID и точными
  входами (использовать BrewMeasurementCorrection). Для ChangeSelection также действие,
  роль, прежний и новый выбор с идентификаторами наблюдений и ревизий, Preview?.
  Предпросмотр показывает старое и новое показания с единицами, последствия для зависимых
  поправок и расчёта, IssuedAtUtc, ExpiresAtUtc и PreviewHash. До записи нет новых ID,
  сохранённых поправок или фиктивного времени commit. Время в UTC до микросекунд.

## 2. Правила вычисления

- [ ] Чистый сервис Application через DI зависит от IMeasurementCorrectionCalculator и
  IUnitConversionCalculator. Только снимок указанной ревизии, без чтения текущего прибора,
  настроек и плана. Хранить отдельную MeasurementCorrectionRow с ключом, версией,
  CreatedAt и ссылкой на целевую ревизию. Calculated даёт одно значение и единицу.
  Unavailable даёт null для обоих и стабильную причину. Никогда не изменять историю.
  Отсутствие входа не препятствует выбору совместимой точки. Ошибка целостности связей
  прерывает команду. По запросу Correct можно обработать и невыбранное наблюдение.
- [ ] Ареометр SG/Brix через CorrectHydrometerReading, учесть температуру образца,
  калибровки и смещение в его единице. Хранить CorrectedSg, hydrometer_temp_lyons.
  Равные температуры 20 °C, 1.050 SG со смещением −0.002 SG дают 1.048 SG.
  При отсутствии любой температуры, неподдерживаемой единице смещения или выходе
  за границы сохранить Unavailable. Не применять температуру шага или настройки.
- [ ] Рефрактометр только raw Brix. До алкоголя через CorrectRefractometerReading
  сохранять CorrectedBrix с единицей Brix, refractometer_wcf. 13 / 1.04 = 12.500.
  При AlcoholPresent использовать TerrillCubic (штатная модель), сохранять CorrectedSg
  с refractometer_terrill_cubic. При исходных 12.5 Brix и raw 6.24 Brix, WCF 1.04,
  без смещения, ожидается 1.01117 SG после округления калькулятора. В обоих случаях
  учесть снимок смещения. Для SG с двойной шкалы, неизвестного контекста, отсутствующего
  WCF, невозможного преобразования или отсутствующей пригодной OG для AlcoholPresent
  сохранить причину недоступности. Запрещено напрямую переводить 7 Brix в FG.
- [ ] Начальный экстракт берётся только из текущей явно выбранной OG этой варки.
  Использовать её скорректированный Brix (для ареометра CorrectedBrix того же расчёта
  Lyons), с точностью калькулятора 3 знака. Передать именно это значение как
  OriginalExtractBrix, OriginalGravitySg=null, не делить OG повторно на WCF.
  Сохранить этот же decimal без дополнительного округления numeric(18,6)
  и OriginalExtractRevisionId. При непригодной выбранной OG допустима её ссылка
  с null-значением, при отсутствии OG обе ссылки на исходный вход пусты.
  Арифметика только в калькуляторах. Проверять состояния метрик, диапазон, переполнение
  и представимость до сохранения, включая исторические некорректные входы.
- [ ] Все четыре объёмные точки обрабатывать через ConvertVolume, unit_conversion_volume,
  Milliliters в ml. Проверить 21.45 L → 21450, 1 US_fl_oz → 29.57, остальные единицы,
  явный 0 и 0.001 ml → 0.00 ml с сохранением raw, запретом деления на ноль.
  Не подставлять записи тары. Неподдерживаемую приборную поправку (PH, Temperature,
  Other, несовместимое смещение) обозначать Unavailable с явной причиной.
  Для невыбираемой формулы использовать версионированный ключ политики
  measurement_correction_unavailable 1.0.0, не приписывать результат выдуманной формуле.
  Для применимой формулы брать настоящий ключ и версию, включая неуспешную попытку.
  Проверить реальные калькуляторы независимыми числами и входы через тестовые реализации.

## 3. Изменение выбора, подтверждение, согласованность

- [ ] Проверить реальный порядок idempotency → replay → Session внутри одной транзакции
  scoped UoW. Изоляция по владельцу и сессии для каждой связи. Чужая/отсутствующая
  цель → NotFound, архив, Cancelled, устаревшая версия или ревизия, void, переполнение
  версии → Conflict с полем, повреждённая связь → InvalidData. Completed разрешён.
  Загружать пакетно только нужные данные. Проверить перевод SQL и отсутствие N+1.
- [ ] Применить BrewMeasurementRoleRules.IsCompatible к шести ролям. Проверить несовместимые
  пары, FG BeforeAlcohol и Unknown, неверный шаг объёма, два замера на одну дату.
  Первый Set свободной роли по явному запросу сразу записывает выбор. Повторное назначение
  той же точки под другим ключом, попытка снять чужой/пустой выбор, лишнее подтверждение
  дают Conflict. Замена обновляет существующую строку с контролем конкурентности.
  Снятие удаляет только текущую связь. История в operation, event и audit. Один выбор на роль.
- [ ] Замена/снятие требуют чистого preview и подтверждения по всем правилам 563514c.
  Переиспользовать общий код проверки свидетельства и времени для Revise и ChangeSelection
  без ослабления тестов 8A. Для ChangeSelection вид операции BrewMeasurementSelectionChange.
  Хеш связывает владельца, ключ, намерение без хеша, снимки, текущий выбор и версию, версии
  и ID затронутых ревизий, расчёт, коды последствий, выдачу и срок. Пересчитать под
  блокировкой, протестировать неверный ключ, другую роль/действие/снимок, отсутствие,
  просрочку, обе формы согласия и replay после истечения. В preview и при отказе
  нет SaveChanges, новых строк и потребления ключа. Не сохранять digest в аудите.
- [ ] При Set и подтверждённом Revise выбранной точки автоматически вычислить и добавить
  её поправку. При назначении, замене, снятии или исправлении OG также обновить поправку
  выбранной зависимой FG (рефрактометр с AlcoholPresent), включая переходы из/в Unavailable.
  Использовать новое состояние до commit, включая новую ещё не сохранённую ревизию.
  Старую FG-поправку оставить в истории, не считать применимой по дате или одному FG ID.
  Проверить OG R1 → R2 при той же FG, замену OG, её снятие, новую OG при ранее отсутствующей,
  независимую FG и отсутствие побочных действий на обычной записи. Применимость определяется
  точными входами, методом и версией. Для Correct использовать тот же расчёт без изменения
  ролей. Не создавать зависимость от случайного порядка поправок с одинаковым временем.
  При изменении выбранных входов сбрасывать CurrentCalculationId с сохранением истории
  до подключения 8C. Явный Correct без изменения выбранных входов не сбрасывает результат.
- [ ] Каждая новая запись продвигает сессию ровно один раз, в том числе с фиксированными
  часами. Сохранить операцию с TargetSessionId, один event, версионированный аудит
  и изменения атомарно. Correct имеет вид BrewMeasurementCorrect. Точный повтор возвращает
  исходный результат после последующих изменений. Проверить несовпадение намерения и
  повреждение аудита, отмену, конфликт версий, rollback с реальным EfUnitOfWork на
  перехваченной транзакции. Добавить компилируемые PostgreSQL-тесты назначения, замены,
  снятия, расчёта и ревизии OG с зависимой FG, чтения истории, конкуренции, изоляции и
  отката. Не запускать их. Не менять старые ответы replay и формат хеша запроса 8A.

## 4. Разрешённые файлы и передача

Только перечисленные пути. Скобки обозначают перечисление имён, создавать лишь необходимые файлы.

- В `server/src/BrewBotApp.Application/BrewMeasurements/` разрешены
  `Commands/{IBrewMeasurementSelectionCommands,BrewMeasurementSelectionCommands,BrewMeasurementSelectionHash}.cs`,
  `{IBrewMeasurementSelectionWriteRepository,BrewMeasurementSelectionValidation,IBrewMeasurementCorrectionService,BrewMeasurementCorrectionService,BrewMeasurementRoleRules}.cs`,
  `Models/Commands/{ChangeBrewMeasurementSelectionCommand,CorrectBrewMeasurementCommand,PreparedChangeBrewMeasurementSelection,PreparedCorrectBrewMeasurement}.cs`,
  `Models/Results/{BrewMeasurementSelectionResult,BrewMeasurementSelectionPreview,BrewMeasurementSelectionSnapshot,BrewMeasurementCorrectionResult,BrewMeasurementCorrectionOutcome,BrewMeasurementCorrectionInput}.cs`.
- В `server/src/BrewBotApp.Infrastructure/` разрешены `DependencyInjection.cs` и в Repositories
  `BrewMeasurementWriteRepository{,.Revisions,.Confirmation,.Projections,.Selections,.Corrections,.SelectionReplay}.cs`,
  `BrewMeasurementSelectionAuditSnapshots.cs`. Предпочтителен тот же scoped репозиторий
  с отдельным интерфейсом для новых команд. Калькуляторы уже зарегистрированы в AddBrewBotApplication.
- В `server/tests/BrewBotApp.Application.Tests/BrewMeasurements/` только
  `BrewMeasurement{SelectionCommands,SelectionHash,CorrectionService,SelectionValidation}Tests.cs`.
  В `server/tests/BrewBotApp.Infrastructure.Tests/Repositories/` только
  `BrewMeasurementWrite{Selection,Correction,SelectionReplay,SelectionTransaction,Repository,Lock,Confirmation,Replay,Transaction,Registration,SqlTranslation}Tests.cs`
  и `TestBrewMeasurementConfirmationContext.cs`. В `server/tests/BrewBotApp.Postgres.IntegrationTests/Commands/`
  только `BrewMeasurementSlice8BDatabaseTests.cs`, `PostgresCommandTestServiceCollectionExtensions.cs`
  и `BrewMeasurementSlice8ADatabaseTests.cs` для переиспользования исходной фикстуры.
  Прежние ожидания, включая доступ, исторический снимок, отказ до подтверждения и rollback, сохранить.
- `docs/agent-tools/measurements/selection-and-corrections.md` с якорями
  brew_measurement_change_selection и brew_measurement_correct, `docs/agent-tools/README.md`,
  `docs/agent-tools/measurements/record-and-revise.md` для изменившихся последствий.
  Все входы, выходы, ошибки, права, единицы, nullable, подтверждения, границы
  применимости, история, примеры JSON. Адаптера пока нет.
- Полный отчёт `docs/superpowers/reports/2026-12-14-brew-measurements-selection-and-corrections-antigravity.md`.
  Временные файлы только в `.artifacts/APP-MES-08B/`. Не менять планы, спецификацию,
  реестр, другие файлы, EF-конфигурацию, общую транзакцию, калькуляторы, зависимости
  и инструменты. Не читать ExternalReview. Не делать git add, commit, merge, push.

Проверки обязательны в следующем порядке.

- [ ] Проверить HEAD, git status --short --branch и [Environment]::ProcessorCount.
  `dotnet restore server/BrewBotApp.slnx --locked-mode`. Выполнять RED до соответствующей
  реализации и GREEN по каждому слою ровно командами раздела 3 плана 8A с фильтрами
  FullyQualifiedName~BrewMeasurement и FullyQualifiedName~BrewMeasurementWrite.
  Записать фактические имена, ожидаемые и полученные результаты и exit codes в отчёте,
  сохранить до приёмки вывод RED. Ошибки компиляции, DI, исключения заглушек, отсутствие
  тестов и конфигурации не подтверждают RED.
- [ ] После финальной правки выполнить точные блоки раздела 3 плана 8A от dotnet tool restore
  до трёх параллельных тестовых проектов включительно, CSharpier из корня. После каждой
  команды, включая единственную финальную `dotnet build server/BrewBotApp.slnx -c Release -m --no-restore`,
  при ненулевом коде остановить дальнейшие проверки до устранения причины. Проверить
  git diff --check, область изменений, ссылки и примеры JSON. Только командные изменения.
  По [целевой политике](../../decisions/2026-10-11-targeted-integration-tests.md) без БД,
  без GET и изменяющих запусков. При необходимости изменить чтение или схему сообщить блокер.
- [ ] Зафиксировать CPU, параллелизм, время, файлы, точные команды, фактические результаты,
  ограничения и очистку. Остановить все команды и записи, передать RESULT и продолжить
  scripted wait. Соблюдать STOP.
