namespace BrewBotApp.Application.BrewPlans.Commands;

internal static class BrewPlanArchiveRequestHash
{
    public static string Compute(Guid brewPlanId, long expectedConcurrencyVersion)
    {
        var writer = new BrewPlanRequestHashWriter();
        writer.WriteString("ArchiveBrewPlan:v1");
        writer.WriteGuid(brewPlanId);
        writer.WriteInt64(expectedConcurrencyVersion);
        return writer.ComputeHexDigest();
    }
}
