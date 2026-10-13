using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.Common.Validation;

public sealed class QueryRequestValidator : IQueryRequestValidator
{
    public QueryError? ValidatePagination(int offset, int limit)
    {
        if (offset < 0)
        {
            return new QueryError(QueryFailureKind.InvalidRequest, "Offset");
        }

        if (limit is < 1 or > 200)
        {
            return new QueryError(QueryFailureKind.InvalidRequest, "Limit");
        }

        return null;
    }

    public (IReadOnlyList<IngredientIdentity>? Snapshot, QueryError? Error) SnapshotIngredients(
        IReadOnlyList<IngredientIdentity>? ingredients
    )
    {
        if (ingredients is null)
        {
            return (null, null);
        }

        if (ingredients.Count == 0)
        {
            return (Array.Empty<IngredientIdentity>(), null);
        }

        if (ingredients.Count > IngredientSelectionValidation.MaxSelections)
        {
            return (null, new QueryError(QueryFailureKind.InvalidRequest, "Ingredients"));
        }

        var snapshot = ingredients.ToArray();
        var error = IngredientSelectionValidation.Validate(snapshot);
        if (error is not null)
        {
            return (null, error);
        }

        return (snapshot, null);
    }
}
