namespace BrewBotApp.Infrastructure.Repositories;

internal sealed record AiQuotaSettlementResult(
    AiQuotaSettlementStatus Status,
    long? ChargedUnits,
    DateOnly? UsageDay
)
{
    public static AiQuotaSettlementResult Settled(long chargedUnits, DateOnly usageDay) =>
        chargedUnits >= 0
            ? new AiQuotaSettlementResult(AiQuotaSettlementStatus.Settled, chargedUnits, usageDay)
            : throw new ArgumentOutOfRangeException(
                nameof(chargedUnits),
                "Charged units must be nonnegative."
            );

    public static AiQuotaSettlementResult AlreadySettled(long chargedUnits, DateOnly usageDay) =>
        chargedUnits >= 0
            ? new AiQuotaSettlementResult(
                AiQuotaSettlementStatus.AlreadySettled,
                chargedUnits,
                usageDay
            )
            : throw new ArgumentOutOfRangeException(
                nameof(chargedUnits),
                "Charged units must be nonnegative."
            );

    public static AiQuotaSettlementResult Conflict() =>
        new(AiQuotaSettlementStatus.Conflict, null, null);

    public static AiQuotaSettlementResult NotFound() =>
        new(AiQuotaSettlementStatus.NotFound, null, null);
}
