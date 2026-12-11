namespace BrewBotApp.Application.BrewPlans.Commands;

internal static class BrewPlanScheduleRequestHash
{
    public static string Compute(
        Guid brewPlanId,
        long expectedConcurrencyVersion,
        string schedulePrecision,
        DateOnly? scheduledOn,
        DateTimeOffset? scheduledAt,
        string? scheduleTimeZone
    )
    {
        var writer = new BrewPlanRequestHashWriter();
        writer.WriteString("ScheduleBrewPlan:v1");
        writer.WriteGuid(brewPlanId);
        writer.WriteInt64(expectedConcurrencyVersion);
        writer.WriteString(schedulePrecision);
        writer.WriteNullableDateOnly(scheduledOn);
        writer.WriteNullableDateTimeOffset(scheduledAt);
        writer.WriteNullableString(scheduleTimeZone);
        return writer.ComputeHexDigest();
    }
}
