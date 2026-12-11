namespace BrewBotApp.Application.BrewPlans.Commands;

internal static class BrewPlanRetryRequestHash
{
    public static string Compute(
        Guid sourceBrewPlanId,
        string? name,
        string? notes,
        bool allowArchivedSource
    )
    {
        var writer = new BrewPlanRequestHashWriter();
        writer.WriteString("RetryBrewPlan:v1");
        writer.WriteGuid(sourceBrewPlanId);
        writer.WriteNullableString(name);
        writer.WriteNullableString(notes);
        writer.WriteBool(allowArchivedSource);
        return writer.ComputeHexDigest();
    }
}
