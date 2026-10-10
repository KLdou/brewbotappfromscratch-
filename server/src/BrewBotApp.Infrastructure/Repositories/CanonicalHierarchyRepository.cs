using BrewBotApp.Application.Canonical;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed class CanonicalHierarchyRepository : ICanonicalHierarchyRepository
{
    private readonly IUnitOfWork _unitOfWork;

    public CanonicalHierarchyRepository(IUnitOfWork unitOfWork)
    {
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    public async Task<IReadOnlyList<CanonicalHierarchyNode>> ListNodesAsync(
        IReadOnlyCollection<string> ingredientKinds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ingredientKinds);
        if (ingredientKinds.Count == 0)
            return [];

        return await _unitOfWork.GetTable<CanonicalIngredientRow>()
            .Where(x => ingredientKinds.Contains(x.Kind))
            .Select(x => new CanonicalHierarchyNode(x.Id, x.ParentId, x.Kind, x.Name))
            .ToListAsync(cancellationToken);
    }
}
