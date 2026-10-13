using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.Common.Validation;

public interface IQueryRequestValidator
{
    QueryError? ValidatePagination(int offset, int limit);
    (IReadOnlyList<IngredientIdentity>? Snapshot, QueryError? Error) SnapshotIngredients(
        IReadOnlyList<IngredientIdentity>? ingredients
    );
}
