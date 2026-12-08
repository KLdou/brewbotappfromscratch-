using BrewBotApp.Application.Persistence;
using BrewBotApp.Application.Recipes;
using BrewBotApp.Application.Recipes.Models.Results;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed class RecipePreviewReadRepository : IRecipePreviewReadRepository
{
    private readonly IUnitOfWork unitOfWork;

    public RecipePreviewReadRepository(IUnitOfWork unitOfWork)
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    public async Task<
        IReadOnlyDictionary<Guid, RecipeCanonicalIngredientSummary>
    > GetCanonicalIngredientsByIdsAsync(
        IReadOnlyList<Guid> canonicalIngredientIds,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(canonicalIngredientIds);

        var distinctIds = canonicalIngredientIds.Distinct().ToArray();
        if (distinctIds.Length == 0)
        {
            return new Dictionary<Guid, RecipeCanonicalIngredientSummary>();
        }

        var items = await BuildCanonicalBatchQueryable(
                this.unitOfWork.GetTable<CanonicalIngredientRow>(),
                distinctIds
            )
            .ToListAsync(cancellationToken);

        return items.ToDictionary(item => item.CanonicalIngredientId);
    }

    public Task<RecipeCalculationPolicySummary?> GetCalculationPolicyAsync(
        Guid calculationPolicyId,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (calculationPolicyId == Guid.Empty)
        {
            throw new ArgumentException(
                "Calculation policy id cannot be empty.",
                nameof(calculationPolicyId)
            );
        }

        return BuildCalculationPolicyQueryable(
                this.unitOfWork.GetTable<CalculationPolicyRow>(),
                calculationPolicyId
            )
            .FirstOrDefaultAsync(cancellationToken);
    }

    internal static IQueryable<RecipeCanonicalIngredientSummary> BuildCanonicalBatchQueryable(
        IQueryable<CanonicalIngredientRow> source,
        Guid[] distinctIds
    ) =>
        source
            .AsNoTracking()
            .Where(row => distinctIds.Contains(row.Id))
            .Select(row => new RecipeCanonicalIngredientSummary(
                row.Id,
                row.Kind,
                row.Name,
                row.IsActive
            ));

    internal static IQueryable<RecipeCalculationPolicySummary> BuildCalculationPolicyQueryable(
        IQueryable<CalculationPolicyRow> source,
        Guid calculationPolicyId
    ) =>
        source
            .AsNoTracking()
            .Where(row => row.Id == calculationPolicyId)
            .Select(row => new RecipeCalculationPolicySummary(
                row.Id,
                row.Key,
                row.RevisionNumber,
                row.InitialEfficiencyPercent,
                row.EfficiencyBasis
            ));
}
