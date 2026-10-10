# Первый Application-срез: остатки common и detailed

Дата: 2026-10-10. Статус: **реализован и проверен Codex; окончательная пользовательская приёмка ожидается**.
Пользователь согласовал запросы остатков, два представления и группировку common
по верхней родительской группе внутри типа. Common применяется только к запросу
всего склада; вопрос об одном типе или ингредиенте получает detailed.
Пользователь разрешил применять план и потребовал разделять Application по сценариям.
Исполнитель текущей сессии — Luna/native.

## Основания

- [Требования](../../requirements/ai_first_homebrewing_architecture_spec.md),
  [новый проект](../../decisions/2026-10-07-fresh-start.md),
  [уточнения](../../decisions/2026-10-07-product-clarifications.md).
- [Каталог намерений](../../planning/2026-10-09-user-command-catalog.md), INV-01/INV-02.
- [Viewer](../../decisions/2026-10-07-reuse-existing-ui.md) и
  [read models](../../architecture/2026-10-07-ui-read-models.md).
- [Репозитории](2026-10-10-repository-design.md) и
  [свидетельство интеграции](../reports/2026-10-10-repository-integration-codex.md).
- [Политика сотрудничества](../../agent-collaboration.md), включая Context7 MCP.

Worktree: `D:/Projects/brewbotappfromscratch/.worktrees/application-inventory`.
Ветка: `feat/application-inventory`, база `085b3c7`.
Ранее обсуждавшийся первый срез карточек упаковок и резервов заменён этим дизайном.
Существующие repository methods и DTO сохраняют свою семантику.

## Поведение

Приложение без HTTP и LLM отвечает на запросы количества хмеля, солода, дрожжей
и полного списка ингредиентов. Отсутствие фильтра типа включает все типы,
включая записи с неизвестным типом; отдельных handlers для каждого типа не требуется.

Выбор представления определяется областью и явно запрошенной детализацией:

| Просьба | Представление | Область |
| --- | --- | --- |
| «Перечисли все ингредиенты», «Что у меня есть на складе?» | common | Все типы |
| «Сколько у меня хмеля?» | detailed | Hop |
| «Сколько солода?» | detailed | Malt |
| «Сколько дрожжей?» | detailed | Yeast |
| «Сколько Magnum?» | detailed | Явно выбранный CanonicalIngredientId |
| «Покажи весь склад подробно» | detailed | Все типы |

Common не используется для ограниченного типа или конкретного ингредиента.
Это проверяется контрактом Application, а не только инструкцией агенту.
Явная просьба о полном подробном списке по-прежнему допускает detailed.

**common** показывает остатки по верхним узлам фактической иерархии внутри типов.
Примеры: базовый/карамельный солод, горький/ароматный/горько-ароматный хмель.
Это примеры существующих parent-групп, не новые seed, tags или классификация по имени.

**detailed** показывает каждый CanonicalIngredient с суммой фактических остатков
и количеством упаковок. Несопоставленные упаковки возвращаются отдельно.
Общая строка нескольких партий одного Canonical не утверждает их эквивалентность
для расчётов; конкретные свойства по-прежнему находятся на физических упаковках.

Amount означает CurrentAmount, не свободный остаток. Резервы не вычитаются;
FreeAmount и ReservedAmount не добавляются. Это только фактическая часть INV-02.
Агрегация величин относится к read projection, без пивоваренных формул.

Не входят: приходы/расходы, внесение в варку, изменения резервов, история изменений,
калькуляторы, импорт словаря, новые parent/tag relationships, endpoints, AI tools,
authentication adapters, UI, schema/migrations, новые зависимости.
Фактическое внесение хмеля можно учитывать без IBU, но это будущая отдельная
атомарная команда usage + stock + reservations + history.

## Группировка и область данных

Тип mapped stock — CanonicalIngredient.Kind; тип unmapped stock — сохранённый
InventoryItem.IngredientKind, допускающий неизвестное значение. Производная проекция
не переписывает упаковки и не меняет existing package filter semantics.

Detailed группирует по CanonicalIngredientId + Unit. Без Canonical ключом остаётся
InventoryItemId + Unit; одинаковые OriginalName не доказывают общий ингредиент.
Имя mapped строки — Canonical.Name, unmapped — OriginalName.

Common следует по ParentId до узла с ParentId=null внутри того же Kind.
Для цепочки «Базовый солод → Pilsner → разновидность» группа — «Базовый солод».
Ингредиент без parent используется как собственная верхняя группа; новая группа
не придумывается. Ключ — Kind + RootIngredientId + Unit.

Unmapped stock в common входит в явно обозначенную группу без сопоставления
внутри своего известного или неизвестного типа, отдельно по Unit. Это категория
неопределённых остатков, не объединённая Canonical identity; detailed сохраняет
идентичность каждой упаковки. Служебные названия локализует внешний адаптер.

g, ml и each не складываются и не преобразуются друг в друга. Каждый физический
остаток учитывается ровно один раз, без дублирования суммы на уровнях дерева.
Итоги и число упаковок вычисляются до пагинации.

Цикл, отсутствующий предок или переход между Kind в используемой цепочке дают
InvalidData без частичного успешного ответа. Неиспользуемые некорректные ветви
не блокируют чтение. Неактивный Canonical не исключает имеющийся stock и предков.

По умолчанию выбираются неархивные упаковки с CurrentAmount > 0. IncludeArchived
и IncludeEmpty явно изменяют область. Ответ содержит применённые фильтры:
активный склад не выдаётся за количество с учётом архива.

## Application-контракты

Application организован по сценариям, а не общей папкой всех handlers. Склад находится
в `Inventory`, его новые запросы — в `Inventory/Queries`; существующие складские DTO и
repository boundary сохраняют пути. Общие контекст пользователя и разрешения находятся
в `Common/Identity`, результаты запросов — в `Common/Queries`. Глобальная иерархия
словаря имеет собственный boundary в `Canonical`. Существующий `Persistence` сохраняется.
Варка, рецепты и другие сценарии получат отдельные папки при появлении реализации;
пустые модули заранее не создаются. Infrastructure повторяет соответствующие boundaries
в репозиториях, не переносит бизнес-сценарии в persistence.

IInventoryQueries / InventoryQueries получают через конструктор IInventoryRepository,
ICanonicalHierarchyRepository и IApplicationActorContext.

Операции принимают InventorySummaryQuery и CancellationToken cancellationToken=default:

- GetCommonAsync возвращает Task<QueryResult<InventorySummaryPage<InventoryCommonBalance>>>.
- GetDetailedAsync возвращает Task<QueryResult<InventorySummaryPage<InventoryIngredientBalance>>>.

InventorySummaryQuery: string? IngredientKind=null, Guid? CanonicalIngredientId=null,
bool IncludeArchived=false, bool IncludeEmpty=false, int Offset=0, int Limit=50.
Допустимые Kind: Malt, Hop,
Yeast, WaterAddition, Adjunct, FiningOrProcessingAid, Other. Null отключает фильтр;
пустая, пробельная или неизвестная строка ошибочна. Offset >= 0, Limit 1..200.
CanonicalIngredientId допускает null, но не Guid.Empty. При двух фильтрах они
комбинируются через AND; отсутствие stock даёт пустую страницу без проверки
существования чужих упаковок. Имя/алиас сначала должно быть разрешено в ID;
неоднозначное имя требует выбора, а не автоматического объединения.
Сам поиск по имени/алиасу не включён в этот срез.

GetCommonAsync принимает только query без IngredientKind и CanonicalIngredientId.
Ненулевой предметный фильтр даёт InvalidRequest с соответствующим Field до
обращения к репозиторию. GetDetailedAsync поддерживает оба фильтра или их отсутствие.

InventorySummaryPage<T>: IReadOnlyList<T> Items, InventorySummaryQuery Query,
int TotalRows, bool HasMore. TotalRows — число строк этого представления после
группировки, до пагинации, не число упаковок. HasMore означает наличие строк
после текущей страницы. Пустой склад и offset за концом — успешная пустая страница.
Первую страницу нельзя выдавать за весь список.

InventoryIngredientBalance: Guid? CanonicalIngredientId, Guid? InventoryItemId,
string Name, string? IngredientKind, string Unit, decimal Amount, long PackageCount.
Ровно один ID заполнен; InventoryItemId используется только для unmapped.

InventoryCommonBalance: string? IngredientKind, Guid? RootIngredientId,
string? RootName, string Unit, decimal Amount, long PackageCount, bool IsUnmapped.
Mapped строки содержат root ID/name; unmapped содержат null.

Порядок common: Kind, RootName, RootIngredientId, Unit. Порядок detailed:
Kind, Name, CanonicalIngredientId, InventoryItemId, Unit. Строки сравниваются ordinal,
null идёт первым; UUID tie-breakers обеспечивают полный порядок. Изменение живого
склада между запросами может изменить страницы; snapshot/cursor не входит в срез.

## Контекст и ошибки

К моменту вызова Application пользователь уже идентифицирован доверенным
транспортом/сессией. Используется стабильный внутренний UserId существующего
пользователя; новые запросы, чаты, запуски модели или tool calls его не пересоздают.

IApplicationActorContext: Guid UserId с getter без setter и
bool HasPermission(ApplicationPermission permission); начальное разрешение InventoryRead.
Доверенная инфраструктура создаёт неизменяемый scoped контекст из проверенной
личности до вызова Application. Один запрос и вызванные для него AI tools используют
один и тот же UserId. Другой пользователь получает отдельный контекст; общего
изменяемого singleton/static current user нет.

UserId и permissions отсутствуют в query DTO и будущих tool arguments. Агент
не назначает UserId себе или пользователю, не подменяет его и не выбирает владельца
через текст сообщения, аргументы инструмента или операцию смены контекста.
Связывание внешней идентичности со стабильным внутренним UserId принадлежит
доверенной Identity-инфраструктуре. Реальная аутентификация не входит в этот срез.

Порядок: проверить отмену → прочитать UserId один раз → проверить InventoryRead →
проверить query/Kind/CanonicalIngredientId/Offset/Limit → вызвать репозитории.
Guid.Empty UserId означает нарушение
доверенного контракта и даёт AuthenticationRequired без доступа к данным;
повторный вход внутри Application не выполняется. Отсутствие разрешения —
PermissionDenied, неверные входы —
InvalidRequest. До успешной проверки репозитории не вызываются.

QueryResult<T> содержит либо ненулевое Value, либо QueryError; фабрики/конструктор
исключают противоречие. QueryError: QueryFailureKind Kind, string? Field.
Kinds: AuthenticationRequired, PermissionDenied, InvalidRequest, InvalidData.
Field — имя неверного параметра, для повреждённой цепочки — CanonicalHierarchy.
Первый входной дефект выбирается в порядке query, IngredientKind,
CanonicalIngredientId, Offset, Limit. Ограничение области common проверяется
при валидации соответствующего поля.
Ошибки репозитория и OperationCanceledException распространяются без подмены
пустым ответом. HTTP-коды и тексты сообщений определяет внешний адаптер.

Application остаётся BCL-only, без EF, Infrastructure, SQL и service location.
Application передаёт установленный UserId как ownerId каждого stock-запроса.
Persistence повторно ограничивает им SQL; ID предметного объекта не заменяет
проверку владельца. Повторный запрос и последующие вызовы tools не могут переключить
ownerId по указанию модели. Переназначение пользователей/владельцев не входит
в эти read-контракты.

## Получение данных и регистрация

Расширить IInventoryRepository методом ListIngredientBalancesAsync(ownerId,
InventoryBalanceFilter filter, CancellationToken). Результат — IReadOnlyList
InventoryIngredientBalance. Filter содержит IngredientKind, CanonicalIngredientId,
IncludeArchived, IncludeEmpty,
без пагинации. Один SQL выполняет owner/filter, скалярный GroupBy,
Sum(CurrentAmount), LongCount и Select до materialization.
Возвращаются все компактные строки агрегатов выбранного склада, не EF entities
или физические упаковки. Полный промежуточный набор нужен для common.

Добавить ICanonicalHierarchyRepository.ListNodesAsync(ingredientKinds, CancellationToken)
и CanonicalHierarchyNode(Guid Id, Guid? ParentId, string Kind, string Name).
Один SQL проецирует только эти четыре поля всех узлов нужных Kind, включая
неактивные. Это глобальное чтение словаря, без stock другого пользователя.

Detailed использует один stock SELECT. Common при наличии mapped stock — два
последовательных SELECT: агрегаты stock и узлы нужных типов. При пустом складе
или только unmapped stock второй SELECT не выполняется. Обход parent chains,
окончательная common агрегация и пагинация работают над полными скалярными
проекциями в Application; запроса на каждый узел нет.

Два чтения — осознанный начальный компромисс для произвольной глубины через
существующий mockable UoW/LINQ boundary, без нового raw-SQL API или загрузочного
графа. Единый transaction snapshot stock и изменяемого словаря не обещается.
Если использованная цепочка больше не разрешается, возвращается InvalidData.
Рост проекций оптимизируется отдельным проверенным изменением; обрезающий лимит
не должен искажать суммы. Данные не кэшируются между пользовательскими операциями.

Новые реализации используют текущий scoped IUnitOfWork/GetTable<T> для специальных
проекций; generic repository interface не расширяется. Нет SaveChanges, tracking,
собственных transactions/commit, lazy loading, N+1, автоматического исправления данных.

Infrastructure.DependencyInjection.AddBrewBotApplication регистрирует IInventoryQueries
как scoped; AddBrewBotPersistence дополнительно регистрирует ICanonicalHierarchyRepository.
IApplicationActorContext не получает permissive default: host предоставляет доверенную
scoped реализацию. Без неё автоматическое разрешение запросов должно отказать.

## Проверки

Новый Application.Tests с production reference только на Application использует
handwritten repository/actor fakes и существующие pinned xUnit/VSTest пакеты.
Покрытие: разрешения, доверенный owner, неверные параметры, отмена, пустые страницы,
суммы, единицы, полная агрегация до пагинации, произвольная глубина, leaf-as-root,
unmapped/unknown Kind, неактивные предки, повреждённые используемые цепочки,
отсутствие частичного успеха и отсутствие запроса hierarchy в detailed.
Проверить передачу одного установленного UserId во все stock-запросы операции,
отказ при Guid.Empty и отсутствие UserId/permissions в query DTO.
Два независимых DI scope с разными доверенными пользователями не обмениваются
контекстом или результатами. Изменение пользовательских фильтров не меняет ownerId.
Проверки отсутствия UserId в реальных tool schemas и запрета его подмены через
транспорт обязательны при добавлении соответствующих адаптеров, а не заявляются
выполненными этим срезом без API/AI tools.
Отдельные примеры закрепляют таблицу выбора режима: один тип или ингредиент —
detailed, общий список — common, явно полный подробный список — detailed.
Прямой вызов common с фильтром отклоняется без repository calls; фильтры detailed
по типу и Canonical ID передаются в persistence и комбинируются через AND.

Пример: Pilsner 1000+500 g и Pale Ale 200 g под Base Malt, Caramel 300 g под
другой группой. Detailed: 1500/200/300 g. Common: Base Malt 1700 g в трёх
упаковках, Caramel 300 g в одной. Yeast в g/ml/each — три отдельных строки.
Одноимённые unmapped упаковки сохраняются раздельно в detailed.

Infrastructure.Tests проверяет mockable UoW boundary, проекции и scoped DI.
Новые реальные Npgsql/PostgreSQL tests обязательны: перевод GroupBy/nullable joins,
owner isolation, hierarchy projection, отсутствие tracking/writes, ограниченное число
SELECT, >50 упаковок одного ингредиента без усечения суммы, архив/нулевые остатки,
три единицы. Application+PostgreSQL проверка доказывает common для дерева глубже
двух уровней и согласованность сумм common/detailed на неизменяемой fixture.
Отсутствующая/неверная PostgreSQL configuration приводит к failure, без fallback.
Используется существующий owned-database harness и независимая cleanup ресурсов.

После последнего source edit один solution build Release с bare -m. Application.Tests,
Infrastructure.Tests и затронутые PostgreSQL tests запускаются параллельно,
Release/net10.0, --no-build --no-restore,
`-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.
Сохраняются collection locks и runner cleanup после interruption. Отчёт фиксирует
CPU, commands/exits/counts/elapsed, ownership evidence, cleanup и retained items.
Старые 74-table round trips не дублируются. Новые schema changes не предлагаются;
документальная подготовка не считается выполнением implementation gates.

## Документация и передача

Реально использован Context7 MCP: resolve Entity Framework Core, затем query
/dotnet/entityframework.docs о скалярном GroupBy/Sum/Count.
Основание: [официальная документация EF Core](https://learn.microsoft.com/en-us/ef/core/querying/complex-query-operators#groupby).
Перевод конкретных запросов на pinned Npgsql доказывается PostgreSQL tests.

По одобренному пользователем плану задача APP-INV-01 реализована Luna
gpt-6-luna/medium/fork_turns=none и независимо проверена Codex:
[приёмка](../reports/2026-10-10-application-inventory-queries-codex.md).
Merge в main требует окончательной пользовательской приёмки фичи.
Будущие расчётные сценарии переиспользуют typed
repositories/проекции по известной потребности, без внутреннего HTTP и обязательной
цепочки экранных GET.
