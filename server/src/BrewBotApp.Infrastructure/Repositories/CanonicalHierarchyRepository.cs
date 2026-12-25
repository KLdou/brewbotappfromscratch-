using BrewBotApp.Application.Canonical;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed class CanonicalHierarchyRepository : ICanonicalHierarchyRepository
{
    private readonly IUnitOfWork unitOfWork;

    public CanonicalHierarchyRepository(IUnitOfWork unitOfWork)
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    public async Task<IReadOnlyList<CanonicalHierarchyNode>> ListNodesAsync(
        IReadOnlyCollection<string> ingredientKinds,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(ingredientKinds);
        cancellationToken.ThrowIfCancellationRequested();
        if (ingredientKinds.Count == 0)
        {
            return [];
        }

        return await this
            .unitOfWork.GetTable<CanonicalIngredientRow>()
            .AsNoTracking()
            .Where(x => ingredientKinds.Contains(x.Kind))
            .Select(x => new CanonicalHierarchyNode(x.Id, x.ParentId, x.Kind, x.Name))
            .ToListAsync(cancellationToken);
    }
}
