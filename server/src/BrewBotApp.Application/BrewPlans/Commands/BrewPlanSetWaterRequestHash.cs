using BrewBotApp.Application.BrewPlans.Models.Commands;

namespace BrewBotApp.Application.BrewPlans.Commands;

internal static class BrewPlanSetWaterRequestHash
{
    public static string Compute(
        Guid brewPlanId,
        long expectedConcurrencyVersion,
        IReadOnlyList<PreparedBrewPlanWaterGroup> waterGroups,
        string? revisionName
    )
    {
        var writer = new BrewPlanRequestHashWriter();
        writer.WriteString("SetBrewPlanWater:v1");
        writer.WriteGuid(brewPlanId);
        writer.WriteInt64(expectedConcurrencyVersion);
        writer.WriteWaterGroups(waterGroups);
        writer.WriteNullableString(revisionName);
        return writer.ComputeHexDigest();
    }
}
