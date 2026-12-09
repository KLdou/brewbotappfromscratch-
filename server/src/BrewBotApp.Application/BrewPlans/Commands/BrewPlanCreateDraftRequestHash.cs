using BrewBotApp.Application.BrewPlans.Models.Commands;

namespace BrewBotApp.Application.BrewPlans.Commands;

internal static class BrewPlanCreateDraftRequestHash
{
    public static string Compute(
        Guid sourceRecipeVersionId,
        string name,
        string? revisionName,
        PreparedBrewPlanTargets targets,
        Guid? beerStyleId,
        Guid? calculationPolicyId,
        string? notes,
        IReadOnlyList<PreparedBrewPlanIngredient> ingredients,
        IReadOnlyList<PreparedBrewPlanStep> steps,
        IReadOnlyList<PreparedBrewPlanEquipmentSelection> equipment,
        IReadOnlyList<PreparedBrewPlanWaterGroup> waterGroups
    )
    {
        var writer = new BrewPlanRequestHashWriter();
        writer.WriteString("CreateBrewPlanDraft:v1");
        writer.WriteGuid(sourceRecipeVersionId);
        writer.WriteString(name);
        writer.WriteNullableString(revisionName);
        writer.WriteTargets(targets);
        writer.WriteNullableGuid(beerStyleId);
        writer.WriteNullableGuid(calculationPolicyId);
        writer.WriteNullableString(notes);
        writer.WriteIngredients(ingredients);
        writer.WriteSteps(steps);
        writer.WriteEquipmentSelections(equipment);
        writer.WriteWaterGroups(waterGroups);
        return writer.ComputeHexDigest();
    }
}
