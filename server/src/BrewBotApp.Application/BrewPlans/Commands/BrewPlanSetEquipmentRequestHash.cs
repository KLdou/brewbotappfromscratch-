using BrewBotApp.Application.BrewPlans.Models.Commands;

namespace BrewBotApp.Application.BrewPlans.Commands;

internal static class BrewPlanSetEquipmentRequestHash
{
    public static string Compute(
        Guid brewPlanId,
        long expectedConcurrencyVersion,
        IReadOnlyList<PreparedBrewPlanEquipmentSelection> equipment,
        string? revisionName
    )
    {
        var writer = new BrewPlanRequestHashWriter();
        writer.WriteString("SetBrewPlanEquipment:v1");
        writer.WriteGuid(brewPlanId);
        writer.WriteInt64(expectedConcurrencyVersion);
        writer.WriteEquipmentSelections(equipment);
        writer.WriteNullableString(revisionName);
        return writer.ComputeHexDigest();
    }
}
