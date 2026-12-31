namespace BrewBotApp.Infrastructure.Repositories;

internal sealed record AiQuotaReservationResult(
    AiQuotaReservationStatus Status,
    int GrantedUnits,
    DateOnly? UsageDay
)
{
    public bool IsGranted =>
        this.Status == AiQuotaReservationStatus.Granted
        && this.GrantedUnits > 0
        && this.UsageDay.HasValue;

    public static AiQuotaReservationResult Granted(int grantedUnits, DateOnly usageDay) =>
        grantedUnits > 0
            ? new AiQuotaReservationResult(AiQuotaReservationStatus.Granted, grantedUnits, usageDay)
            : throw new ArgumentOutOfRangeException(
                nameof(grantedUnits),
                "Granted units must be positive."
            );

    public static AiQuotaReservationResult DeniedExhausted(DateOnly usageDay) =>
        new(AiQuotaReservationStatus.DeniedExhausted, 0, usageDay);

    public static AiQuotaReservationResult AttemptConflict() =>
        new(AiQuotaReservationStatus.AttemptConflict, 0, null);

    public static AiQuotaReservationResult OwnerNotFound() =>
        new(AiQuotaReservationStatus.OwnerNotFound, 0, null);
}
