using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using Xunit;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class RepositoryTests
{
    private readonly RepositoryTestUnitOfWork uow = new();

    private static InventoryItemRow CreateItem(string name, decimal amount, Guid? id = null) =>
        new()
        {
            Id = id ?? Guid.NewGuid(),
            UserId = Guid.NewGuid(),
            OriginalName = name,
            InitialAmount = 1000m,
            InitialUnit = "g",
            CurrentAmount = amount,
            PackageState = "Sealed",
            CreatedAt = DateTimeOffset.UtcNow,
            ConcurrencyVersion = 1,
        };

    private static Guid ThrowFailure(Exception ex) => throw ex;

    [Fact]
    public void Constructor_NullUnitOfWork_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => new Repository<InventoryItemRow>(null!));
    }

    [Fact]
    public async Task ListAsync_FiltersProjectsOrdersAndPaginates()
    {
        var id1 = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var id2 = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var id3 = Guid.Parse("00000000-0000-0000-0000-000000000003");
        var id4 = Guid.Parse("00000000-0000-0000-0000-000000000004");

        var items = new[]
        {
            CreateItem("Cascade", 100m, id1),
            CreateItem("Citra", 0m, id2),
            CreateItem("Amarillo", 50m, id3),
            CreateItem("Centennial", 75m, id4),
        };
        this.uow.RegisterTable(items);

        var repository = new Repository<InventoryItemRow>(this.uow);

        // Filter: CurrentAmount > 0 (Amarillo, Cascade, Centennial)
        // Order: OriginalName asc, Id asc -> Amarillo (id3), Cascade (id1), Centennial (id4)
        // Skip 1, Take 2 -> Cascade (id1), Centennial (id4)
        var actual = await repository.ListAsync(
            x => x.CurrentAmount > 0,
            x => new { x.Id, x.OriginalName },
            q => q.OrderBy(x => x.OriginalName).ThenBy(x => x.Id),
            offset: 1,
            limit: 2
        );

        var expectedIds = new[] { id1, id4 };
        Assert.Equal(expectedIds, actual.Select(x => x.Id));
        Assert.Equal(0, this.uow.SaveChangesCallCount);
        Assert.Equal(0, this.uow.BeginTransactionCallCount);
        Assert.Equal(0, this.uow.DisposeCallCount);
    }

    [Fact]
    public async Task ListAsync_NegativeOffset_ThrowsArgumentOutOfRangeException()
    {
        var repository = new Repository<InventoryItemRow>(this.uow);

        var ex = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            repository.ListAsync(
                x => true,
                x => x.Id,
                q => q.OrderBy(x => x.Id),
                offset: -1,
                limit: 10
            )
        );

        Assert.Equal("offset", ex.ParamName);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(201)]
    public async Task ListAsync_InvalidLimit_ThrowsArgumentOutOfRangeException(int invalidLimit)
    {
        var repository = new Repository<InventoryItemRow>(this.uow);

        var ex = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            repository.ListAsync(
                x => true,
                x => x.Id,
                q => q.OrderBy(x => x.Id),
                offset: 0,
                limit: invalidLimit
            )
        );

        Assert.Equal("limit", ex.ParamName);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(200)]
    public async Task ListAsync_ValidBoundaryLimits_Accepted(int validLimit)
    {
        this.uow.RegisterTable(new[] { CreateItem("Test", 10m) });
        var repository = new Repository<InventoryItemRow>(this.uow);

        var result = await repository.ListAsync(
            x => true,
            x => x.Id,
            q => q.OrderBy(x => x.Id),
            offset: 0,
            limit: validLimit
        );

        Assert.Single(result);
    }

    [Fact]
    public async Task ListAsync_NullArguments_ThrowArgumentNullException()
    {
        var repository = new Repository<InventoryItemRow>(this.uow);

        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repository.ListAsync<object>(null!, x => x.Id, q => q.OrderBy(x => x.Id), 0, 10)
        );

        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repository.ListAsync<object>(x => true, null!, q => q.OrderBy(x => x.Id), 0, 10)
        );

        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repository.ListAsync<object>(x => true, x => x.Id, null!, 0, 10)
        );
    }

    [Fact]
    public async Task ListAsync_CancelledToken_ThrowsOperationCanceledException()
    {
        this.uow.RegisterTable(new[] { CreateItem("Item", 10m) });
        IRepository<InventoryItemRow> repository = new Repository<InventoryItemRow>(this.uow);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var ex = await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repository.ListAsync(
                x => true,
                x => x.Id,
                q => q.OrderBy(x => x.Id),
                offset: 0,
                limit: 10,
                cancellationToken: cts.Token
            )
        );

        Assert.Equal(cts.Token, ex.CancellationToken);
    }

    [Fact]
    public async Task ListAsync_InjectedExecutionFailure_PropagatesExactExceptionInstance()
    {
        var expectedException = new InvalidOperationException("Injected query execution failure");
        this.uow.RegisterTable(new[] { CreateItem("Item", 10m) });
        IRepository<InventoryItemRow> repository = new Repository<InventoryItemRow>(this.uow);

        var actual = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repository.ListAsync(
                x => true,
                x => ThrowFailure(expectedException),
                q => q.OrderBy(x => x.Id),
                offset: 0,
                limit: 10
            )
        );

        Assert.Same(expectedException, actual);
    }

    [Fact]
    public async Task FindAsync_MatchingEntity_ReturnsProjectedResult()
    {
        var id = Guid.NewGuid();
        this.uow.RegisterTable(new[] { CreateItem("Pilsner", 500m, id) });
        var repository = new Repository<InventoryItemRow>(this.uow);

        var result = await repository.FindAsync(x => x.Id == id, x => new { x.Id, x.OriginalName });

        Assert.NotNull(result);
        Assert.Equal(id, result.Id);
        Assert.Equal("Pilsner", result.OriginalName);
        Assert.Equal(0, this.uow.SaveChangesCallCount);
    }

    [Fact]
    public async Task FindAsync_NoMatchingEntity_ReturnsNull()
    {
        this.uow.RegisterTable(new[] { CreateItem("Pilsner", 500m) });
        var repository = new Repository<InventoryItemRow>(this.uow);

        var result = await repository.FindAsync(
            x => x.OriginalName == "NonExistent",
            x => new { x.Id, x.OriginalName }
        );

        Assert.Null(result);
    }

    [Fact]
    public async Task FindAsync_NullArguments_ThrowArgumentNullException()
    {
        var repository = new Repository<InventoryItemRow>(this.uow);

        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repository.FindAsync<object>(null!, x => x.Id)
        );

        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repository.FindAsync<object>(x => true, null!)
        );
    }

    [Fact]
    public async Task FindAsync_CancelledToken_ThrowsOperationCanceledException()
    {
        this.uow.RegisterTable(new[] { CreateItem("Item", 10m) });
        IRepository<InventoryItemRow> repository = new Repository<InventoryItemRow>(this.uow);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var ex = await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repository.FindAsync(x => true, x => new { x.Id }, cancellationToken: cts.Token)
        );

        Assert.Equal(cts.Token, ex.CancellationToken);
    }

    [Fact]
    public async Task AnyAsync_ReturnsExpectedBoolean()
    {
        this.uow.RegisterTable(new[] { CreateItem("Saaz", 100m) });
        IRepository<InventoryItemRow> repository = new Repository<InventoryItemRow>(this.uow);

        Assert.True(await repository.AnyAsync(x => x.OriginalName == "Saaz"));
        Assert.False(await repository.AnyAsync(x => x.OriginalName == "Citra"));

        await Assert.ThrowsAsync<ArgumentNullException>(() => repository.AnyAsync(null!));
    }

    [Fact]
    public async Task AnyAsync_CancelledToken_ThrowsOperationCanceledException()
    {
        this.uow.RegisterTable(new[] { CreateItem("Item", 10m) });
        IRepository<InventoryItemRow> repository = new Repository<InventoryItemRow>(this.uow);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var ex = await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repository.AnyAsync(x => true, cancellationToken: cts.Token)
        );

        Assert.Equal(cts.Token, ex.CancellationToken);
    }

    [Fact]
    public async Task CountAsync_ReturnsExpectedCount()
    {
        this.uow.RegisterTable(
            new[] { CreateItem("Malt A", 10m), CreateItem("Malt B", 20m), CreateItem("Hop A", 5m) }
        );
        IRepository<InventoryItemRow> repository = new Repository<InventoryItemRow>(this.uow);

        Assert.Equal(2, await repository.CountAsync(x => x.OriginalName.StartsWith("Malt")));
        Assert.Equal(0, await repository.CountAsync(x => x.OriginalName == "Yeast"));

        await Assert.ThrowsAsync<ArgumentNullException>(() => repository.CountAsync(null!));
    }

    [Fact]
    public async Task CountAsync_CancelledToken_ThrowsOperationCanceledException()
    {
        this.uow.RegisterTable(new[] { CreateItem("Item", 10m) });
        IRepository<InventoryItemRow> repository = new Repository<InventoryItemRow>(this.uow);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var ex = await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repository.CountAsync(x => true, cancellationToken: cts.Token)
        );

        Assert.Equal(cts.Token, ex.CancellationToken);
    }

    [Fact]
    public async Task GetForUpdateAsync_ReturnsSingleMatchingRow()
    {
        var id = Guid.NewGuid();
        var item = CreateItem("Magnum", 250m, id);
        this.uow.RegisterTable(new[] { item });
        IRepository<InventoryItemRow> repository = new Repository<InventoryItemRow>(this.uow);

        var result = await repository.GetForUpdateAsync(x => x.Id == id);

        Assert.NotNull(result);
        Assert.Same(item, result);
        Assert.Equal(0, this.uow.SaveChangesCallCount);
    }

    [Fact]
    public async Task GetForUpdateAsync_NoMatch_ReturnsNull()
    {
        this.uow.RegisterTable(new[] { CreateItem("Magnum", 250m) });
        IRepository<InventoryItemRow> repository = new Repository<InventoryItemRow>(this.uow);

        var result = await repository.GetForUpdateAsync(x => x.OriginalName == "None");

        Assert.Null(result);
    }

    [Fact]
    public async Task GetForUpdateAsync_MultipleMatches_ThrowsInvalidOperationException()
    {
        this.uow.RegisterTable(new[] { CreateItem("Magnum", 100m), CreateItem("Magnum", 200m) });
        IRepository<InventoryItemRow> repository = new Repository<InventoryItemRow>(this.uow);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repository.GetForUpdateAsync(x => x.OriginalName == "Magnum")
        );
    }

    [Fact]
    public async Task GetForUpdateAsync_NullPredicate_ThrowsArgumentNullException()
    {
        IRepository<InventoryItemRow> repository = new Repository<InventoryItemRow>(this.uow);

        await Assert.ThrowsAsync<ArgumentNullException>(() => repository.GetForUpdateAsync(null!));
    }

    [Fact]
    public async Task GetForUpdateAsync_CancelledToken_ThrowsOperationCanceledException()
    {
        this.uow.RegisterTable(new[] { CreateItem("Item", 10m) });
        IRepository<InventoryItemRow> repository = new Repository<InventoryItemRow>(this.uow);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var ex = await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repository.GetForUpdateAsync(x => true, cancellationToken: cts.Token)
        );

        Assert.Equal(cts.Token, ex.CancellationToken);
    }

    [Fact]
    public void Add_DelegatesToUnitOfWork_AndDoesNotSave()
    {
        var repository = new Repository<InventoryItemRow>(this.uow);
        var item = CreateItem("Test", 10m);

        repository.Add(item);

        Assert.Single(this.uow.AddedEntities);
        Assert.Same(item, this.uow.AddedEntities[0]);
        Assert.Equal(0, this.uow.SaveChangesCallCount);

        Assert.Throws<ArgumentNullException>(() => repository.Add(null!));
    }

    [Fact]
    public void AddRange_DelegatesToUnitOfWork_AndDoesNotSave()
    {
        var repository = new Repository<InventoryItemRow>(this.uow);
        var items = new[] { CreateItem("A", 10m), CreateItem("B", 20m) };

        repository.AddRange(items);

        Assert.Equal(2, this.uow.AddedEntities.Count);
        Assert.Equal(0, this.uow.SaveChangesCallCount);

        Assert.Throws<ArgumentNullException>(() => repository.AddRange(null!));
    }

    [Fact]
    public void Remove_DelegatesToUnitOfWork_AndDoesNotSave()
    {
        var repository = new Repository<InventoryItemRow>(this.uow);
        var item = CreateItem("Test", 10m);

        repository.Remove(item);

        Assert.Single(this.uow.RemovedEntities);
        Assert.Same(item, this.uow.RemovedEntities[0]);
        Assert.Equal(0, this.uow.SaveChangesCallCount);

        Assert.Throws<ArgumentNullException>(() => repository.Remove(null!));
    }

    [Fact]
    public void RemoveRange_DelegatesToUnitOfWork_AndDoesNotSave()
    {
        var repository = new Repository<InventoryItemRow>(this.uow);
        var items = new[] { CreateItem("A", 10m), CreateItem("B", 20m) };

        repository.RemoveRange(items);

        Assert.Equal(2, this.uow.RemovedEntities.Count);
        Assert.Equal(0, this.uow.SaveChangesCallCount);

        Assert.Throws<ArgumentNullException>(() => repository.RemoveRange(null!));
    }
}
