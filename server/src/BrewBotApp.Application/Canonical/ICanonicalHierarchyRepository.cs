namespace BrewBotApp.Application.Canonical;

public interface ICanonicalHierarchyRepository
{
    Task<IReadOnlyList<CanonicalHierarchyNode>> ListNodesAsync(
        IReadOnlyCollection<string> ingredientKinds,
        CancellationToken cancellationToken = default
    );
}
