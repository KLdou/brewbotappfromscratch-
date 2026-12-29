namespace BrewBotApp.Application.Notifications;

public enum ReminderDispatchClaimStatus
{
    Claimed = 1,
    None = 2,
    UnavailableRecipient = 3,
    Conflict = 4,
    InvalidData = 5,
    NotFound = 6,
}

public static class ReminderDispatchDeliveryKinds
{
    public const string Single = "Single";
    public const string CatchUp = "CatchUp";
}

public static class ReminderDispatchDeliveryStatuses
{
    public const string Pending = "Pending";
    public const string InFlight = "InFlight";
    public const string Retry = "Retry";
    public const string Sent = "Sent";
    public const string Failed = "Failed";
    public const string Cancelled = "Cancelled";
}

public sealed record ClaimedReminderDelivery(
    ReminderReconciliationScope Scope,
    Guid DeliveryId,
    Guid IdentityId,
    long TelegramChatId,
    string DeliveryKey,
    string DeliveryKind,
    string Body,
    Guid LeaseOwner,
    DateTimeOffset LeaseUntilUtc,
    long ConcurrencyVersion,
    int Attempts,
    DateTimeOffset ClaimedAtUtc,
    IReadOnlyList<Guid> NotificationIds
);

public sealed record ReminderDispatchClaimResult
{
    private ReminderDispatchClaimResult(
        ReminderDispatchClaimStatus status,
        ClaimedReminderDelivery? claim,
        string? field
    )
    {
        this.Status = status;
        this.Claim = claim;
        this.Field = field;
    }

    public ReminderDispatchClaimStatus Status { get; }

    public ClaimedReminderDelivery? Claim { get; }

    public string? Field { get; }

    public bool IsClaimed => this.Status == ReminderDispatchClaimStatus.Claimed;

    public static ReminderDispatchClaimResult Claimed(ClaimedReminderDelivery claim)
    {
        ArgumentNullException.ThrowIfNull(claim);
        return new ReminderDispatchClaimResult(ReminderDispatchClaimStatus.Claimed, claim, null);
    }

    public static ReminderDispatchClaimResult None() =>
        new(ReminderDispatchClaimStatus.None, null, null);

    public static ReminderDispatchClaimResult UnavailableRecipient(string field)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(field);
        return new ReminderDispatchClaimResult(
            ReminderDispatchClaimStatus.UnavailableRecipient,
            null,
            field
        );
    }

    public static ReminderDispatchClaimResult Conflict(string field)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(field);
        return new ReminderDispatchClaimResult(ReminderDispatchClaimStatus.Conflict, null, field);
    }

    public static ReminderDispatchClaimResult InvalidData(string field)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(field);
        return new ReminderDispatchClaimResult(
            ReminderDispatchClaimStatus.InvalidData,
            null,
            field
        );
    }

    public static ReminderDispatchClaimResult NotFound(string field)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(field);
        return new ReminderDispatchClaimResult(ReminderDispatchClaimStatus.NotFound, null, field);
    }
}

public interface IReminderDispatchRepository
{
    Task<ReminderDispatchClaimResult> TryClaimAsync(
        ReminderReconciliationScope scope,
        Guid workerId,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken = default
    );
}
