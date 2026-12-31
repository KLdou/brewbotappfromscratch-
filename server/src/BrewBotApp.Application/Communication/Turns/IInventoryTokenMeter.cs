namespace BrewBotApp.Application.Communication.Turns;

public enum InventoryTokenAdmissionStatus
{
    Granted = 1,
    DeniedExhausted = 2,
    Failed = 3,
}

public enum InventoryTokenSettlementStatus
{
    Settled = 1,
    Failed = 2,
}

public sealed record InventoryTokenAdmission(
    InventoryTokenAdmissionStatus Status,
    Guid AttemptId,
    int GrantedTokens,
    DateOnly? UsageDay = null
)
{
    public bool IsGranted =>
        this.Status == InventoryTokenAdmissionStatus.Granted
        && this.AttemptId != Guid.Empty
        && this.GrantedTokens > 0
        && this.UsageDay.HasValue
        && this.UsageDay.Value != default;

    public static InventoryTokenAdmission Granted(
        Guid attemptId,
        int grantedTokens,
        DateOnly usageDay
    )
    {
        if (attemptId == Guid.Empty)
        {
            throw new ArgumentException("Attempt ID must be nonempty.", nameof(attemptId));
        }

        if (grantedTokens <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(grantedTokens),
                "Granted tokens must be positive."
            );
        }

        if (usageDay == default)
        {
            throw new ArgumentOutOfRangeException(nameof(usageDay), "Usage day must be specified.");
        }

        return new InventoryTokenAdmission(
            InventoryTokenAdmissionStatus.Granted,
            attemptId,
            grantedTokens,
            usageDay
        );
    }

    public static InventoryTokenAdmission DeniedExhausted() =>
        new(InventoryTokenAdmissionStatus.DeniedExhausted, Guid.Empty, 0, null);

    public static InventoryTokenAdmission Failed() =>
        new(InventoryTokenAdmissionStatus.Failed, Guid.Empty, 0, null);
}

public interface IInventoryTokenMeter
{
    Task<InventoryTokenAdmission> ReserveAsync(
        Guid ownerUserId,
        Guid correlationId,
        int requestedTokens,
        CancellationToken cancellationToken = default
    );

    Task<InventoryTokenSettlementStatus> SettleAsync(
        Guid ownerUserId,
        InventoryTokenAdmission admission,
        long chargedTokens,
        CancellationToken cancellationToken = default
    );
}
