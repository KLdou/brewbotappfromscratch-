# Application: упаковки и активные резервы — APP-INV-02

Статус: **Утверждено пользователем для реализации 2026-10-11** после обсуждения отличий
упаковок от detailed. Реализация начата Gemini; Application-наработки сохранены при переходе
на файловый транспорт после подтверждённой остановки всех команд и записей.
Ветка `feat/application-inventory`, исходная ревизия `26751d960319033416265bdb9124a3774289410b`.
Непрерывная рабочая сессия `8de39634-c182-4c3c-9a46-e1d5dfe3d8ff`; пользователь сменил
исполнителя с завершившего работу Luna на Antigravity/Gemini; после первоначальной ручной
передачи пользователь активировал файловый режим в обоих чатах для той же APP-INV-02.

## Основание и границы

- [Исходная спецификация](../../requirements/ai_first_homebrewing_architecture_spec.md),
  разделы 10–12, 71 и пример A; [fresh start](../../decisions/2026-10-07-fresh-start.md).
- [Переиспользование UI](../../decisions/2026-10-07-reuse-existing-ui.md) и
  [read-модели](../../architecture/2026-10-07-ui-read-models.md).
- [Принятые repository-контракты](2026-10-10-repository-design.md), раздел 4;
  [существующие inventory queries](2026-10-10-application-inventory-queries-design.md).
- Пользователь отложил адаптеры агента и продолжает наполнять Application.
  Здесь только чтение: без LLM, HTTP endpoints, authentication adapters, калькуляторов,
  мутаций, schema/migrations, новых зависимостей или импорта данных.

## Рассмотренные варианты

1. **Страницы с TotalRows и HasMore — рекомендуется.** Сохранить существующие проекции
   упаковок/резервов, добавить owner-scoped COUNT по тем же фильтрам и тонкие Application
   обработчики. Два SQL на список, один на карточку; формат метаданных аналогичен уже
   реализованным common/detailed. COUNT обоснован точным TotalRows, в том числе за концом списка.
2. **Только look-ahead.** Запрашивать дополнительную строку для HasMore без TotalRows.
   Это дешевле, но потребует другого результата страниц и обхода текущего максимума
   repository Limit=200 для запроса 201 строк. Сейчас такое изменение не требуется.
3. **Только массивы существующего репозитория.** Минимум изменений, но нет явных
   TotalRows/HasMore. Клиенту сложнее отличить полный список от страницы.

## Сценарии и точные Application-контракты

Папки сразу разделены по сценариям. Существующие Inventory/Queries и IInventoryQueries
не меняют своих публичных контрактов и поведения. Новые классы реализуют свои интерфейсы,
используют constructor DI и регистрируются scoped в существующем AddBrewBotApplication.

`BrewBotApp.Application.Inventory.Packages`:

```csharp
public interface IInventoryPackageQueries
{
    Task<QueryResult<InventoryPackagePage>> ListPackagesAsync(
        InventoryPackageFilter query,
        CancellationToken cancellationToken = default);

    Task<QueryResult<InventoryPackageDetails>> GetPackageAsync(
        InventoryPackageQuery query,
        CancellationToken cancellationToken = default);
}

public sealed record InventoryPackageQuery(
    Guid PackageId,
    bool IncludeArchived = false);

public sealed record InventoryPackagePage(
    IReadOnlyList<InventoryPackageSummary> Items,
    InventoryPackageFilter Query,
    int TotalRows,
    bool HasMore);
```

`BrewBotApp.Application.Inventory.Reservations`:

```csharp
public interface IInventoryReservationQueries
{
    Task<QueryResult<InventoryReservationPage>> ListActiveReservationsAsync(
        InventoryReservationFilter query,
        CancellationToken cancellationToken = default);
}

public sealed record InventoryReservationPage(
    IReadOnlyList<InventoryReservationSnapshot> Items,
    InventoryReservationFilter Query,
    int TotalRows,
    bool HasMore);
```

Фильтры и DTO из Application/Inventory уже существуют и переиспользуются без изменения:

- InventoryPackageFilter: CanonicalIngredientId, IngredientKind, IncludeArchived,
  Offset=0, Limit=50. Два предметных фильтра объединяются через AND.
- InventoryReservationFilter: InventoryItemId, CanonicalIngredientId, Offset=0, Limit=50.
  Два предметных фильтра объединяются через AND.
- InventoryPackageSummary/Details и InventoryReservationSnapshot сохраняют все свои поля,
  типы, nullable-семантику и единицы; EF entities не выходят из Infrastructure.

## Значение результатов

ListPackagesAsync отвечает на «какие у меня отдельные упаковки хмеля?» и сохраняет разные
упаковки одного ингредиента, их alpha acid, состояние, даты и остаток. Это не агрегированный
GetDetailedAsync. По умолчанию скрыт архив; пустые неархивные упаковки остаются видимыми,
как в исходном package repository. Отбор и проекция IngredientKind используют сохранённый
тип упаковки, как в принятом repository-контракте; он не подменяется canonical Kind.
CanonicalName остаётся отдельным nullable-полем. Просроченные упаковки не удаляются чтением.

GetPackageAsync отвечает на «покажи сведения об этой упаковке» и возвращает существующую
карточку: initial/current amount, производитель, форма, характеристики, даты, место хранения
и примечания. Отсутствие значения характеристики остаётся null, а не придуманным нулём.

ListActiveReservationsAsync отвечает на «что у меня зарезервировано?»; фильтры позволяют
получить резервы конкретной упаковки или canonical ingredient. Active означает Status=Active.
Сохраняются package-bound и canonical-only резервы. Package-фильтр намеренно показывает
только привязанные к этой упаковке резервы: это не полная потребность по ингредиенту.
ReservedAmount уже является непогашенным резервом; FulfilledAmount повторно не вычитается.
Чтение не истекает/освобождает резерв по ExpiresAt; v1 хранит его null и освобождает явно.

Свободный остаток не рассчитывается. Разные единицы не суммируются. Требуемое количество,
исполненное количество, резерв и физический остаток остаются отдельными фактами.

## Контекст пользователя, ошибки и отмена

Каждый обработчик получает IApplicationActorContext и IInventoryRepository через конструктор.
UserId неизменяем и считывается один раз на операцию из доверенного scoped контекста.
В DTO нет UserId/permissions. Порядок: проверить отмену, считать UserId, проверить
InventoryRead, проверить query, затем обращаться к repository с этим ownerId.

- Guid.Empty UserId -> AuthenticationRequired; нет права -> PermissionDenied.
- Null query, Guid.Empty в любом переданном ID, неизвестный/пустой IngredientKind,
  Offset<0 или Limit вне 1..200 -> InvalidRequest с соответствующим Field.
- Допустимые Kind те же, что у существующих summary queries: Malt, Hop, Yeast,
  WaterAddition, Adjunct, FiningOrProcessingAid, Other, ordinal/case-sensitive.
- GetPackageAsync: отсутствующая, чужая или скрытая архивная упаковка -> NotFound,
  без раскрытия её существования. QueryFailureKind.NotFound добавляется в конец enum;
  значения существующих членов не меняются. QueryError.Field в этом случае null.
- Для списка нет совпадений -> успешная пустая страница, а не NotFound.
- Repository exceptions и OperationCanceledException распространяются без подмены пустым
  результатом. Тот же cancellation token передаётся каждому repository-вызову.
- При отказе в доступе или неверных аргументах нет вызовов к базе. Чтения не вызывают
  SaveChanges/Flush/Commit, не резервируют склад и не изменяют доменные строки.

Порядок валидации: package list — query, CanonicalIngredientId, IngredientKind, Offset, Limit;
карточка — query, PackageId; reservation list — query, InventoryItemId,
CanonicalIngredientId, Offset, Limit. Авторизация предшествует раскрытию ошибок аргументов.

## Persistence и пагинация

IInventoryRepository дополняется только двумя операциями подсчёта:

```csharp
Task<int> CountPackagesAsync(
    Guid ownerId, InventoryPackageFilter filter,
    CancellationToken cancellationToken = default);
Task<int> CountActiveReservationsAsync(
    Guid ownerId, InventoryReservationFilter filter,
    CancellationToken cancellationToken = default);
```

COUNT применяет ownerId, архив/status и предметные фильтры точно как соответствующий
List, без Skip/Take и без материализации строк. Offset/Limit не влияют на число совпадений.
На persistence-границе отвергаются Guid.Empty ownerId и null filter; Application выполняет
полную валидацию пользовательского ввода. Существующие List/Get сохраняют поведение.
Можно использовать приватные helpers для совпадения предикатов без публичного query builder.

В одном request scope последовательно COUNT, затем существующий projected List.
Один scoped UnitOfWork/DbContext; параллельные запросы на одном контексте запрещены.
Списки сортируются CreatedAt DESC, Id ASC до SQL-пагинации. TotalRows — число всех
совпадений без пагинации; HasMore = (long)Offset + Items.Count < TotalRows.
Offset=int.MaxValue безопасен; за концом списка Items пуст, TotalRows сохраняется,
HasMore=false. Query в результате содержит фактически применённые параметры.
База может измениться между COUNT, List и следующими страницами; это живое чтение,
не snapshot. Срез не вводит долгую транзакцию/блокировки или обещание единого снимка.

## Приёмка

Application tests на handwritten stubs проверяют все три сценария: identity/permissions
до repository, Guid.Empty/null/Kind/пагинацию, ownerId и cancellation token, filter forwarding,
страницы (включая пустую, последнюю, за концом и максимальный offset), NotFound без
утечки существования, сохранение nullable-фактов и ошибок, отсутствие мутаций.
DI tests проверяют оба scoped интерфейса и изоляцию двух request scopes.

Infrastructure tests проверяют count/list predicate parity: owner, архив/status,
комбинации AND, unmapped/packages/canonical-only reservations и отсутствие пагинации в COUNT.
Реальный PostgreSQL подтверждает новые COUNT и end-to-end Application сценарии с чужими
данными, пагинацией и scalar projections; два SELECT на список и один на карточку,
без отслеживания сущностей или записей. Повторять неизменённые 74-table round trips не нужно.

После финального source edit: style script, один solution build Release с bare -m,
affected Application/Infrastructure tests и focused PostgreSQL tests одновременно,
--no-build --no-restore, net10.0, VSTest MaxCpuCount=0, xUnit MaxParallelThreads=0.
Использовать существующий owned PostgreSQL harness и независимую cleanup-процедуру;
записать CPU/concurrency/elapsed/все exits. Отсутствие настоящего PostgreSQL — провал gate.
CSharpier 1.3.0, braces, camelCase private fields и this остаются обязательными.
Исполнитель пишет отчёт и останавливает все команды/записи; Codex проверяет и коммитит.
Текущая feature-ветка остаётся вне main до явной окончательной приёмки пользователем.
