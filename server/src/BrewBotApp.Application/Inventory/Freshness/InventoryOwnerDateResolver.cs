namespace BrewBotApp.Application.Inventory.Freshness;

internal static class InventoryOwnerDateResolver
{
    public static DateOnly ResolveLocalDate(DateTimeOffset utcNow, string? timeZoneId)
    {
        if (
            !string.IsNullOrWhiteSpace(timeZoneId)
            && TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId.Trim(), out var timeZone)
        )
        {
            var local = TimeZoneInfo.ConvertTime(utcNow, timeZone);
            return DateOnly.FromDateTime(local.Date);
        }

        return DateOnly.FromDateTime(utcNow.UtcDateTime);
    }

    public static DateOnly AddDaysClamped(DateOnly start, int days)
    {
        var maxAdd = DateOnly.MaxValue.DayNumber - start.DayNumber;
        return days >= maxAdd ? DateOnly.MaxValue : start.AddDays(days);
    }
}
