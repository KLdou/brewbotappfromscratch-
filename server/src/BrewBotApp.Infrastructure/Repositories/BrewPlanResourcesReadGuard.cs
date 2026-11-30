using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Infrastructure.Repositories;

/// <summary>
/// Pure projection validation seam for saved BrewPlan resource sections.
/// </summary>
public static class BrewPlanResourcesReadGuard
{
    public static int GetWaterKindOrder(string kind) =>
        kind switch
        {
            "Mash" => 0,
            "Sparge" => 1,
            _ => 2,
        };

    public static QueryError? ValidateSelectedRevision(
        Guid expectedOwnerId,
        Guid expectedPlanId,
        Guid expectedRevisionId,
        Guid actualRevisionId,
        Guid actualOwnerId,
        Guid actualPlanId,
        int revisionNumber
    )
    {
        if (
            expectedOwnerId == Guid.Empty
            || expectedPlanId == Guid.Empty
            || expectedRevisionId == Guid.Empty
            || actualRevisionId != expectedRevisionId
            || actualOwnerId != expectedOwnerId
            || actualPlanId != expectedPlanId
            || revisionNumber < 1
        )
        {
            return new QueryError(QueryFailureKind.InvalidData, "RevisionId");
        }

        return null;
    }

    public static QueryError? ValidateEquipment(
        Guid expectedOwnerId,
        Guid expectedPlanId,
        Guid expectedRevisionId,
        IReadOnlyList<BrewPlanEquipmentContext> equipment
    )
    {
        ArgumentNullException.ThrowIfNull(equipment);

        foreach (var item in equipment)
        {
            if (
                item.LinkId == Guid.Empty
                || item.EquipmentId == Guid.Empty
                || item.OwnerId != expectedOwnerId
                || item.PlanId != expectedPlanId
                || item.RevisionId != expectedRevisionId
                // PostgreSQL btrim(text) trims spaces. Preserve other valid saved characters.
                || string.IsNullOrEmpty(item.Role?.Trim(' '))
                || string.IsNullOrEmpty(item.NameSnapshot?.Trim(' '))
            )
            {
                return new QueryError(QueryFailureKind.InvalidData, "Equipment");
            }
        }

        return null;
    }

    public static QueryError? ValidateWaterGroups(
        Guid expectedOwnerId,
        Guid expectedPlanId,
        Guid expectedRevisionId,
        IReadOnlyList<BrewPlanWaterGroupContext> groups
    )
    {
        ArgumentNullException.ThrowIfNull(groups);

        var seenIds = new HashSet<Guid>();
        foreach (var group in groups)
        {
            if (
                group.WaterGroupId == Guid.Empty
                || !seenIds.Add(group.WaterGroupId)
                || group.OwnerId != expectedOwnerId
                || group.PlanId != expectedPlanId
                || group.RevisionId != expectedRevisionId
                || group.Kind is not ("Mash" or "Sparge")
                || string.IsNullOrWhiteSpace(group.TreatmentState)
            )
            {
                return new QueryError(QueryFailureKind.InvalidData, "WaterGroups");
            }
        }

        return null;
    }

    public static QueryError? ValidateWaterAdditions(
        Guid expectedOwnerId,
        Guid expectedPlanId,
        Guid expectedRevisionId,
        Guid expectedSourceRecipeVersionId,
        IReadOnlySet<Guid> projectedGroupIds,
        IReadOnlyList<BrewPlanWaterAdditionContext> additions
    )
    {
        ArgumentNullException.ThrowIfNull(projectedGroupIds);
        ArgumentNullException.ThrowIfNull(additions);

        var seenIngredientIds = new HashSet<Guid>();
        foreach (var addition in additions)
        {
            if (
                addition.AdditionId == Guid.Empty
                || addition.OwnerId != expectedOwnerId
                || addition.PlanId != expectedPlanId
                || addition.RevisionId != expectedRevisionId
                || addition.WaterGroupId == Guid.Empty
                || !projectedGroupIds.Contains(addition.WaterGroupId)
                || addition.ExpectedIngredientId == Guid.Empty
                || addition.Ingredient is null
                || addition.Ingredient.IngredientId != addition.ExpectedIngredientId
                || addition.Ingredient.OwnerId != expectedOwnerId
                || addition.Ingredient.PlanId != expectedPlanId
                || addition.Ingredient.RevisionId != expectedRevisionId
                || addition.Ingredient.SourceRecipeVersionId != expectedSourceRecipeVersionId
                || !seenIngredientIds.Add(addition.Ingredient.IngredientId)
            )
            {
                return new QueryError(QueryFailureKind.InvalidData, "WaterAdditions");
            }
        }

        return null;
    }
}

public sealed record BrewPlanEquipmentContext(
    Guid LinkId,
    Guid EquipmentId,
    Guid OwnerId,
    Guid PlanId,
    Guid RevisionId,
    string Role,
    string NameSnapshot
);

public sealed record BrewPlanWaterGroupContext(
    Guid WaterGroupId,
    Guid OwnerId,
    Guid PlanId,
    Guid RevisionId,
    string Kind,
    string TreatmentState
);

public sealed record BrewPlanWaterAdditionContext(
    Guid AdditionId,
    Guid OwnerId,
    Guid PlanId,
    Guid RevisionId,
    Guid WaterGroupId,
    Guid ExpectedIngredientId,
    BrewPlanWaterAdditionIngredientContext? Ingredient
);

public sealed record BrewPlanWaterAdditionIngredientContext(
    Guid IngredientId,
    Guid OwnerId,
    Guid PlanId,
    Guid RevisionId,
    Guid SourceRecipeVersionId
);
