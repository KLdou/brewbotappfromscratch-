using System.Linq.Expressions;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Repositories;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class InventoryPackageHistoryRepositoryTests
{
    private readonly RepositoryTestUnitOfWork uow = new();
    private readonly IInventoryRepository repository;
    private readonly Guid ownerA = Guid.NewGuid();
    private readonly Guid ownerB = Guid.NewGuid();

    public InventoryPackageHistoryRepositoryTests()
    {
        this.repository = new InventoryRepository(this.uow);
    }

    [Fact]
    public async Task Public_boundary_guards_reject_cancelled_or_invalid_inputs_before_touching_tables()
    {
        var packageId = Guid.NewGuid();
        var itemProbe = new CountingRepository<InventoryItemRow>(this.uow);
        var txProbe = new CountingRepository<InventoryTransactionRow>(this.uow);
        this.uow.RegisterRepository(itemProbe);
        this.uow.RegisterRepository(txProbe);
        var repo = new InventoryRepository(this.uow);

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.GetPackageHistoryAsync(
                this.ownerA,
                new InventoryPackageHistoryQuery(packageId),
                cts.Token
            )
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.GetPackageHistoryAsync(Guid.Empty, new InventoryPackageHistoryQuery(packageId))
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repo.GetPackageHistoryAsync(this.ownerA, null!)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.GetPackageHistoryAsync(this.ownerA, new InventoryPackageHistoryQuery(Guid.Empty))
        );
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            repo.GetPackageHistoryAsync(
                this.ownerA,
                new InventoryPackageHistoryQuery(packageId, Offset: -1)
            )
        );
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            repo.GetPackageHistoryAsync(
                this.ownerA,
                new InventoryPackageHistoryQuery(packageId, Limit: 0)
            )
        );
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            repo.GetPackageHistoryAsync(
                this.ownerA,
                new InventoryPackageHistoryQuery(packageId, Limit: 201)
            )
        );

        Assert.Equal(0, itemProbe.FindCalls);
        Assert.Equal(0, txProbe.CountCalls);
        Assert.Equal(0, txProbe.ListCalls);
    }

    [Fact]
    public async Task Missing_foreign_and_hidden_archived_packages_return_null_while_archived_opt_in_and_active_zero_balance_remain_visible()
    {
        var activeZeroId = Guid.NewGuid();
        var archivedId = Guid.NewGuid();
        var foreignArchivedId = Guid.NewGuid();
        var t0 = new DateTimeOffset(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);

        this.uow.RegisterTable([
            CreatePackage(activeZeroId, this.ownerA, "ml", currentAmount: 0m),
            CreatePackage(archivedId, this.ownerA, "each", currentAmount: 0m, archivedAt: t0),
            CreatePackage(foreignArchivedId, this.ownerB, "g", currentAmount: 100m, archivedAt: t0),
        ]);
        this.uow.RegisterTable([
            CreateTransaction(
                Guid.NewGuid(),
                this.ownerA,
                archivedId,
                "Waste",
                -2m,
                "Archived discard",
                t0
            ),
            CreateTransaction(
                Guid.NewGuid(),
                this.ownerB,
                foreignArchivedId,
                "Receipt",
                100m,
                "Foreign receipt",
                t0
            ),
        ]);

        var missing = await this.repository.GetPackageHistoryAsync(
            this.ownerA,
            new InventoryPackageHistoryQuery(Guid.NewGuid(), IncludeArchived: true)
        );
        var foreign = await this.repository.GetPackageHistoryAsync(
            this.ownerA,
            new InventoryPackageHistoryQuery(foreignArchivedId, IncludeArchived: true)
        );
        var hiddenArchived = await this.repository.GetPackageHistoryAsync(
            this.ownerA,
            new InventoryPackageHistoryQuery(archivedId, IncludeArchived: false)
        );
        var activeZero = await this.repository.GetPackageHistoryAsync(
            this.ownerA,
            new InventoryPackageHistoryQuery(activeZeroId)
        );
        var visibleArchived = await this.repository.GetPackageHistoryAsync(
            this.ownerA,
            new InventoryPackageHistoryQuery(archivedId, IncludeArchived: true)
        );

        Assert.Null(missing);
        Assert.Null(foreign);
        Assert.Null(hiddenArchived);

        Assert.NotNull(activeZero);
        Assert.Equal(activeZeroId, activeZero!.PackageId);
        Assert.Equal("ml", activeZero.Unit);
        Assert.Empty(activeZero.Items);
        Assert.Equal(0, activeZero.TotalRows);
        Assert.False(activeZero.HasMore);

        Assert.NotNull(visibleArchived);
        Assert.Equal("each", visibleArchived!.Unit);
        var archivedMovement = Assert.Single(visibleArchived.Items);
        Assert.Equal(-2m, archivedMovement.AmountDelta);
        Assert.Equal("each", archivedMovement.Unit);
        Assert.Equal("Waste", archivedMovement.Kind);
    }

    [Fact]
    public async Task Mixed_owner_ledger_rows_on_owned_package_are_excluded_from_count_and_page()
    {
        var packageId = Guid.NewGuid();
        var t0 = new DateTimeOffset(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);
        var ownedTxId = Guid.NewGuid();
        var foreignInjectedTxId = Guid.NewGuid();

        this.uow.RegisterTable([CreatePackage(packageId, this.ownerA, "ml", currentAmount: 250m)]);
        this.uow.RegisterTable([
            CreateTransaction(ownedTxId, this.ownerA, packageId, "Purchase", 250m, "Owned", t0),
            CreateTransaction(
                foreignInjectedTxId,
                this.ownerB,
                packageId,
                "Receipt",
                9999m,
                "Malicious cross-owner row",
                t0.AddMinutes(5)
            ),
        ]);

        var page = await this.repository.GetPackageHistoryAsync(
            this.ownerA,
            new InventoryPackageHistoryQuery(packageId)
        );

        Assert.NotNull(page);
        Assert.Equal(1, page!.TotalRows);
        Assert.False(page.HasMore);
        var item = Assert.Single(page.Items);
        Assert.Equal(ownedTxId, item.Id);
        Assert.Equal("Purchase", item.Kind);
        Assert.Equal("ml", item.Unit);
    }

    [Fact]
    public async Task History_orders_created_desc_then_id_asc_preserves_verbatim_fields_and_skips_page_query_when_offset_reaches_total()
    {
        var packageId = Guid.NewGuid();
        var txProbe = new CountingRepository<InventoryTransactionRow>(this.uow);
        this.uow.RegisterRepository(txProbe);
        var repo = new InventoryRepository(this.uow);

        var t0 = new DateTimeOffset(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);
        var tTie = t0.AddMinutes(2);
        var idLow = Guid.Parse("0000003b-0000-0000-0000-000000000002");
        var idHigh = Guid.Parse("0000003b-0000-0000-0000-000000000003");
        var idOld = Guid.Parse("0000003b-0000-0000-0000-000000000001");
        var idNewest = Guid.Parse("0000003b-0000-0000-0000-000000000004");
        var opTie = Guid.NewGuid();

        this.uow.RegisterTable([CreatePackage(packageId, this.ownerA, "g", currentAmount: 0m)]);
        this.uow.RegisterTable([
            CreateTransaction(
                idOld,
                this.ownerA,
                packageId,
                "Receipt",
                173m,
                "Initial receipt",
                t0
            ),
            CreateTransaction(
                idHigh,
                this.ownerA,
                packageId,
                "Correction",
                0.125m,
                "  correction spacing  ",
                tTie,
                occurredAt: null,
                correctionOfId: idLow,
                operationId: opTie
            ),
            CreateTransaction(
                idLow,
                this.ownerA,
                packageId,
                "ManualAdjustment",
                -100m,
                "Recount minus hundred",
                tTie,
                occurredAt: t0.AddMinutes(1)
            ),
            CreateTransaction(
                idNewest,
                this.ownerA,
                packageId,
                "Waste",
                -30m,
                "Discard waste",
                t0.AddMinutes(3),
                occurredAt: t0.AddDays(-1)
            ),
        ]);

        var page1 = await repo.GetPackageHistoryAsync(
            this.ownerA,
            new InventoryPackageHistoryQuery(packageId, false, Offset: 0, Limit: 2)
        );
        var page2 = await repo.GetPackageHistoryAsync(
            this.ownerA,
            new InventoryPackageHistoryQuery(packageId, false, Offset: 2, Limit: 2)
        );
        var beyondEnd = await repo.GetPackageHistoryAsync(
            this.ownerA,
            new InventoryPackageHistoryQuery(packageId, false, Offset: int.MaxValue, Limit: 50)
        );

        Assert.NotNull(page1);
        Assert.Equal(4, page1!.TotalRows);
        Assert.True(page1.HasMore);
        Assert.Equal([idNewest, idLow], page1.Items.Select(x => x.Id));

        Assert.NotNull(page2);
        Assert.Equal(4, page2!.TotalRows);
        Assert.False(page2.HasMore);
        Assert.Equal([idHigh, idOld], page2.Items.Select(x => x.Id));
        var correction = page2.Items[0];
        Assert.Equal("Correction", correction.Kind);
        Assert.Equal(0.125m, correction.AmountDelta);
        Assert.Equal("g", correction.Unit);
        Assert.Equal("  correction spacing  ", correction.Reason);
        Assert.Null(correction.OccurredAt);
        Assert.Equal(tTie, correction.CreatedAt);
        Assert.Equal(idLow, correction.CorrectionOfId);
        Assert.Equal(opTie, correction.OperationId);

        Assert.NotNull(beyondEnd);
        Assert.Equal(4, beyondEnd!.TotalRows);
        Assert.Empty(beyondEnd.Items);
        Assert.False(beyondEnd.HasMore);

        Assert.Equal(3, txProbe.CountCalls);
        Assert.Equal(2, txProbe.ListCalls);
    }

    private static InventoryItemRow CreatePackage(
        Guid id,
        Guid ownerId,
        string initialUnit,
        decimal currentAmount,
        DateTimeOffset? archivedAt = null
    )
    {
        var created = new DateTimeOffset(2026, 10, 10, 12, 0, 0, TimeSpan.Zero);
        return new InventoryItemRow
        {
            Id = id,
            UserId = ownerId,
            OriginalName = "Fixture Package",
            InitialUnit = initialUnit,
            InitialAmount = 500m,
            CurrentAmount = currentAmount,
            PackageState = "Open",
            CreatedAt = created,
            UpdatedAt = created,
            ArchivedAt = archivedAt,
            ConcurrencyVersion = 1,
        };
    }

    private static InventoryTransactionRow CreateTransaction(
        Guid id,
        Guid ownerId,
        Guid packageId,
        string kind,
        decimal delta,
        string reason,
        DateTimeOffset createdAt,
        DateTimeOffset? occurredAt = null,
        Guid? correctionOfId = null,
        Guid? operationId = null
    ) =>
        new()
        {
            Id = id,
            UserId = ownerId,
            InventoryItemId = packageId,
            OperationId = operationId ?? Guid.NewGuid(),
            LineNumber = 0,
            Kind = kind,
            AmountDelta = delta,
            Reason = reason,
            OccurredAt = occurredAt,
            CorrectionOfId = correctionOfId,
            CreatedAt = createdAt,
        };

    private sealed class CountingRepository<T>(IUnitOfWork uow) : IRepository<T>
        where T : class
    {
        private readonly IRepository<T> inner =
            new global::BrewBotApp.Infrastructure.Persistence.Repository<T>(uow);

        public int FindCalls { get; private set; }
        public int CountCalls { get; private set; }
        public int ListCalls { get; private set; }

        public Task<TResult?> FindAsync<TResult>(
            Expression<Func<T, bool>> predicate,
            Expression<Func<T, TResult>> selector,
            CancellationToken cancellationToken = default
        )
            where TResult : class
        {
            this.FindCalls++;
            return this.inner.FindAsync(predicate, selector, cancellationToken);
        }

        public Task<IReadOnlyList<TResult>> ListAsync<TResult>(
            Expression<Func<T, bool>> predicate,
            Expression<Func<T, TResult>> selector,
            Func<IQueryable<T>, IOrderedQueryable<T>> orderBy,
            int offset,
            int limit,
            CancellationToken cancellationToken = default
        )
        {
            this.ListCalls++;
            return this.inner.ListAsync(
                predicate,
                selector,
                orderBy,
                offset,
                limit,
                cancellationToken
            );
        }

        public Task<int> CountAsync(
            Expression<Func<T, bool>> predicate,
            CancellationToken cancellationToken = default
        )
        {
            this.CountCalls++;
            return this.inner.CountAsync(predicate, cancellationToken);
        }

        public Task<bool> AnyAsync(
            Expression<Func<T, bool>> predicate,
            CancellationToken cancellationToken = default
        ) => this.inner.AnyAsync(predicate, cancellationToken);

        public Task<T?> GetForUpdateAsync(
            Expression<Func<T, bool>> predicate,
            CancellationToken cancellationToken = default
        ) => this.inner.GetForUpdateAsync(predicate, cancellationToken);

        public void Add(T entity) => this.inner.Add(entity);

        public void AddRange(IEnumerable<T> entities) => this.inner.AddRange(entities);

        public void Remove(T entity) => this.inner.Remove(entity);

        public void RemoveRange(IEnumerable<T> entities) => this.inner.RemoveRange(entities);
    }
}
