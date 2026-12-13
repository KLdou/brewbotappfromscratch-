using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Inventory.Models.Queries;

namespace BrewBotApp.Application.Tests.Common;

public sealed class QueryResultTests
{
    [Fact]
    public void Success_requires_a_non_null_value()
    {
        Assert.Throws<ArgumentNullException>(() => QueryResult<object>.Success(null!));
    }

    [Fact]
    public void Failure_requires_a_non_null_error_and_exposes_exclusive_state()
    {
        Assert.Throws<ArgumentNullException>(() => QueryResult<object>.Failure(null!));

        var result = QueryResult<object>.Failure(
            new QueryError(QueryFailureKind.InvalidRequest, "query")
        );

        Assert.False(result.IsSuccess);
        Assert.Null(result.Value);
        Assert.Equal("query", result.Error!.Field);
    }

    [Fact]
    public void Query_dto_has_no_writable_owner_or_permission_and_actor_identity_is_read_only()
    {
        Assert.DoesNotContain(
            typeof(InventoryDetailedQuery)
                .GetProperties()
                .Concat(typeof(InventoryCommonQuery).GetProperties()),
            property =>
                property.Name.Contains("UserId", StringComparison.Ordinal)
                || property.Name.Contains("Permission", StringComparison.Ordinal)
        );
        var actorProperties = typeof(IApplicationActorContext)
            .GetProperties()
            .OrderBy(p => p.Name, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(["CanMutateDomain", "UserId"], actorProperties.Select(p => p.Name).ToArray());
        Assert.All(actorProperties, property => Assert.Null(property.SetMethod));
        Assert.DoesNotContain(typeof(IApplicationActorContext).GetMethods(), m => !m.IsSpecialName);
    }
}
