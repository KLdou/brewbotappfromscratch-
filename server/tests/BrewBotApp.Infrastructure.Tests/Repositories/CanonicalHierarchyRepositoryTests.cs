using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Repositories;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class CanonicalHierarchyRepositoryTests
{
    [Fact]
    public async Task ListNodesAsync_projects_requested_kind_nodes_including_inactive_nodes()
    {
        var unitOfWork = new RepositoryTestUnitOfWork();
        var malt = Node("Malt", "Inactive parent", active: false);
        var hop = Node("Hop", "Hop");
        unitOfWork.RegisterTable([malt, hop]);
        var repository = new CanonicalHierarchyRepository(unitOfWork);

        var result = await repository.ListNodesAsync(["Malt"]);

        var node = Assert.Single(result);
        Assert.Equal(malt.Id, node.Id);
        Assert.Null(node.ParentId);
        Assert.Equal("Malt", node.Kind);
        Assert.Equal("Inactive parent", node.Name);
    }

    private static CanonicalIngredientRow Node(string kind, string name, bool active = true) =>
        new()
        {
            Id = Guid.NewGuid(),
            Kind = kind,
            Name = name,
            CanonicalKey = Guid.NewGuid().ToString("N"),
            Aliases = [],
            DefaultStockMode = "Tracked",
            IsActive = active,
        };
}
