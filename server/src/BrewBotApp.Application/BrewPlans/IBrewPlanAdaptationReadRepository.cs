using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.BrewPlans;

public interface IBrewPlanAdaptationReadRepository
{
    Task<QueryResult<BrewPlanSourceRecipeVersionRead>> GetSourceRecipeVersionAsync(
        Guid ownerId,
        Guid recipeVersionId,
        bool includeArchivedRecipe,
        CancellationToken cancellationToken = default
    );

    Task<BrewPlanCalculationPolicyRead?> GetCalculationPolicyAsync(
        Guid calculationPolicyId,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyDictionary<Guid, BrewPlanEquipmentCandidateRead>> GetEquipmentCandidatesAsync(
        Guid ownerId,
        IReadOnlyCollection<Guid> equipmentIds,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyDictionary<Guid, BrewPlanWaterProfileSummaryRead>> GetWaterProfilesAsync(
        Guid ownerId,
        IReadOnlyCollection<Guid> waterProfileIds,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<BrewPlanCanonicalStockPoolRead>> GetStockAvailabilityForCanonicalsAsync(
        Guid ownerId,
        IReadOnlyCollection<Guid> canonicalIds,
        CancellationToken cancellationToken = default
    );

    Task<QueryResult<BrewPlanSubstitutionTargetRead>> GetPlanIngredientForSubstitutionAsync(
        Guid ownerId,
        Guid brewPlanId,
        Guid planIngredientId,
        Guid? revisionId,
        CancellationToken cancellationToken = default
    );

    Task<BrewPlanReplacementPackageRead?> GetReplacementPackageAsync(
        Guid ownerId,
        Guid packageId,
        Guid? excludingBrewPlanId = null,
        Guid? excludingPlanIngredientId = null,
        CancellationToken cancellationToken = default
    );

    Task<BrewPlanCanonicalReferenceRead?> GetCanonicalWithLatestReferenceAsync(
        Guid canonicalIngredientId,
        CancellationToken cancellationToken = default
    );
}
