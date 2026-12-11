namespace BrewBotApp.Application.BrewPlans.Commands;

internal static class BrewPlanConfirmRequestHash
{
    public static string Compute(Guid brewPlanId, long expectedConcurrencyVersion)
    {
        var writer = new BrewPlanRequestHashWriter();
        writer.WriteString("ConfirmBrewPlan:v1");
        writer.WriteGuid(brewPlanId);
        writer.WriteInt64(expectedConcurrencyVersion);
        return writer.ComputeHexDigest();
    }
}
