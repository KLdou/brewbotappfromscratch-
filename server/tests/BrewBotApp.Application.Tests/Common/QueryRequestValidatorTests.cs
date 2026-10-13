using System.Collections;
using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Common.Validation;

namespace BrewBotApp.Application.Tests.Common;

public sealed class QueryRequestValidatorTests
{
    private readonly QueryRequestValidator validator = new();

    [Theory]
    [InlineData(0, 1)]
    [InlineData(0, 200)]
    [InlineData(10, 50)]
    [InlineData(int.MaxValue, 200)]
    public void ValidatePagination_ValidBounds_ReturnsNull(int offset, int limit)
    {
        var error = this.validator.ValidatePagination(offset, limit);
        Assert.Null(error);
    }

    [Fact]
    public void ValidatePagination_NegativeOffset_ReturnsOffsetError()
    {
        var error = this.validator.ValidatePagination(-1, 50);
        Assert.NotNull(error);
        Assert.Equal(QueryFailureKind.InvalidRequest, error.Kind);
        Assert.Equal("Offset", error.Field);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(201)]
    public void ValidatePagination_InvalidLimit_ReturnsLimitError(int limit)
    {
        var error = this.validator.ValidatePagination(0, limit);
        Assert.NotNull(error);
        Assert.Equal(QueryFailureKind.InvalidRequest, error.Kind);
        Assert.Equal("Limit", error.Field);
    }

    [Fact]
    public void ValidatePagination_BothOffsetAndLimitInvalid_ReturnsOffsetErrorFirst()
    {
        var error = this.validator.ValidatePagination(-1, 0);
        Assert.NotNull(error);
        Assert.Equal(QueryFailureKind.InvalidRequest, error.Kind);
        Assert.Equal("Offset", error.Field);
    }

    [Fact]
    public void SnapshotIngredients_Null_ReturnsNullSnapshotAndNoError()
    {
        var (snapshot, error) = this.validator.SnapshotIngredients(null);
        Assert.Null(snapshot);
        Assert.Null(error);
    }

    [Fact]
    public void SnapshotIngredients_EmptyList_ReturnsDetachedEmptySnapshot()
    {
        var original = new List<IngredientIdentity>();
        var (snapshot, error) = this.validator.SnapshotIngredients(original);

        Assert.NotNull(snapshot);
        Assert.Empty(snapshot);
        Assert.Null(error);
        Assert.NotSame(original, snapshot);
    }

    [Fact]
    public void SnapshotIngredients_ValidSelectionsUpToMax_ReturnsSnapshotPreservingOrderAndDuplicates()
    {
        var item1 = new IngredientIdentity("Hop", Guid.NewGuid());
        var item2 = new IngredientIdentity("Hop", item1.CanonicalIngredientId); // duplicate
        var item3 = new IngredientIdentity("Malt", null);
        var original = new List<IngredientIdentity> { item1, item2, item3 };

        var (snapshot, error) = this.validator.SnapshotIngredients(original);

        Assert.Null(error);
        Assert.NotNull(snapshot);
        Assert.Equal(3, snapshot.Count);
        Assert.Equal(item1, snapshot[0]);
        Assert.Equal(item2, snapshot[1]);
        Assert.Equal(item3, snapshot[2]);
    }

    [Fact]
    public void SnapshotIngredients_Exactly100Selections_Succeeds()
    {
        var list = Enumerable
            .Range(0, 100)
            .Select(_ => new IngredientIdentity("Hop", Guid.NewGuid()))
            .ToList();

        var (snapshot, error) = this.validator.SnapshotIngredients(list);

        Assert.Null(error);
        Assert.NotNull(snapshot);
        Assert.Equal(100, snapshot.Count);
    }

    [Fact]
    public void SnapshotIngredients_Over100Selections_RejectedBeforeEnumeratingOrCopying()
    {
        var detectingList = new EnumerationDetectingList<IngredientIdentity>(101);

        var (snapshot, error) = this.validator.SnapshotIngredients(detectingList);

        Assert.Null(snapshot);
        Assert.NotNull(error);
        Assert.Equal(QueryFailureKind.InvalidRequest, error.Kind);
        Assert.Equal("Ingredients", error.Field);
        Assert.False(
            detectingList.WasEnumerated,
            "Max-length must be rejected before copying/enumerating."
        );
    }

    [Fact]
    public void SnapshotIngredients_MutatingSourceAfterSnapshot_DoesNotMutateSnapshot()
    {
        var item = new IngredientIdentity("Hop", Guid.NewGuid());
        var original = new List<IngredientIdentity> { item };

        var (snapshot, error) = this.validator.SnapshotIngredients(original);
        Assert.Null(error);
        Assert.NotNull(snapshot);

        original.Add(new IngredientIdentity("Yeast", Guid.NewGuid()));
        original[0] = new IngredientIdentity("Malt", Guid.NewGuid());

        Assert.Single(snapshot);
        Assert.Equal(item, snapshot[0]);
    }

    [Fact]
    public void SnapshotIngredients_BothKindAndCanonicalIdNull_ReturnsIndexedError()
    {
        var list = new List<IngredientIdentity> { new("Hop", Guid.NewGuid()), new(null, null) };

        var (snapshot, error) = this.validator.SnapshotIngredients(list);

        Assert.Null(snapshot);
        Assert.NotNull(error);
        Assert.Equal(QueryFailureKind.InvalidRequest, error.Kind);
        Assert.Equal("Ingredients[1]", error.Field);
    }

    [Fact]
    public void SnapshotIngredients_InvalidKind_ReturnsIndexedField()
    {
        var list = new List<IngredientIdentity> { new("InvalidKind", null) };

        var (snapshot, error) = this.validator.SnapshotIngredients(list);

        Assert.Null(snapshot);
        Assert.NotNull(error);
        Assert.Equal(QueryFailureKind.InvalidRequest, error.Kind);
        Assert.Equal("Ingredients[0].IngredientKind", error.Field);
    }

    [Fact]
    public void SnapshotIngredients_EmptyCanonicalIngredientId_ReturnsIndexedField()
    {
        var list = new List<IngredientIdentity>
        {
            new("Hop", Guid.NewGuid()),
            new("Hop", Guid.Empty),
        };

        var (snapshot, error) = this.validator.SnapshotIngredients(list);

        Assert.Null(snapshot);
        Assert.NotNull(error);
        Assert.Equal(QueryFailureKind.InvalidRequest, error.Kind);
        Assert.Equal("Ingredients[1].CanonicalIngredientId", error.Field);
    }

    private sealed class EnumerationDetectingList<T> : IReadOnlyList<T>
    {
        private readonly int count;

        public EnumerationDetectingList(int count)
        {
            this.count = count;
        }

        public bool WasEnumerated { get; private set; }

        public int Count => this.count;

        public T this[int index]
        {
            get
            {
                this.WasEnumerated = true;
                return default!;
            }
        }

        public IEnumerator<T> GetEnumerator()
        {
            this.WasEnumerated = true;
            for (var i = 0; i < this.count; i++)
            {
                yield return default!;
            }
        }

        IEnumerator IEnumerable.GetEnumerator() => this.GetEnumerator();
    }
}
