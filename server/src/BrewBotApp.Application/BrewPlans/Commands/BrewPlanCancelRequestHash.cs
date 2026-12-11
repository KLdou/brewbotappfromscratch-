namespace BrewBotApp.Application.BrewPlans.Commands;

internal static class BrewPlanCancelRequestHash
{
    public static string Compute(Guid brewPlanId, long expectedConcurrencyVersion, string? reason)
    {
        var writer = new BrewPlanRequestHashWriter();
        writer.WriteString("CancelBrewPlan:v1");
        writer.WriteGuid(brewPlanId);
        writer.WriteInt64(expectedConcurrencyVersion);
        writer.WriteNullableString(reason);
        return writer.ComputeHexDigest();
    }
}
