using BrewBotApp.Application.BrewPlans.Models.Queries;
using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.BrewPlans.Queries;

public interface IBrewPlanAdaptationQueries
{
    Task<QueryResult<BrewPlanAdaptationPreview>> PreviewAdaptationAsync(
        BrewPlanAdaptationPreviewQuery query,
        CancellationToken cancellationToken = default
    );

    Task<QueryResult<BrewPlanSubstitutionCalculation>> CalculateIngredientSubstitutionAsync(
        BrewPlanSubstitutionQuery query,
        CancellationToken cancellationToken = default
    );
}
