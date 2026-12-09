using BrewBotApp.Application.BrewPlans.Models.Commands;

namespace BrewBotApp.Application.BrewPlans.Commands;

internal static class BrewPlanUpdateDraftRequestHash
{
    public static string Compute(
        Guid brewPlanId,
        long expectedConcurrencyVersion,
        BrewPlanFieldPatch<string> name,
        BrewPlanFieldPatch<string?> notes,
        BrewPlanFieldPatch<string> revisionName,
        BrewPlanFieldPatch<PreparedBrewPlanTargets?> targets,
        BrewPlanFieldPatch<Guid?> beerStyleId,
        BrewPlanFieldPatch<Guid?> calculationPolicyId,
        IReadOnlyList<PreparedBrewPlanIngredient>? ingredients,
        IReadOnlyList<PreparedBrewPlanStep>? steps
    )
    {
        var writer = new BrewPlanRequestHashWriter();
        writer.WriteString("UpdateBrewPlanDraft:v1");
        writer.WriteGuid(brewPlanId);
        writer.WriteInt64(expectedConcurrencyVersion);
        writer.WriteStringPatch(name);
        writer.WriteNullableStringPatch(notes);
        writer.WriteStringPatch(revisionName);
        writer.WriteTargetsPatch(targets);
        writer.WriteGuidPatch(beerStyleId);
        writer.WriteGuidPatch(calculationPolicyId);
        writer.WriteIngredients(ingredients);
        writer.WriteSteps(steps);
        return writer.ComputeHexDigest();
    }
}
