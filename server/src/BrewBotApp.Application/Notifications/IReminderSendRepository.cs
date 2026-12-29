namespace BrewBotApp.Application.Notifications;

public sealed record ReminderSendPreparedPermit(
    ReminderReconciliationScope Scope,
    Guid DeliveryId,
    Guid IdentityId,
    long TelegramChatId,
    string DeliveryKey,
    string Body,
    Guid PermitNonce,
    DateTimeOffset LeaseUntilUtc,
    long ConcurrencyVersion,
    int Attempts,
    IReadOnlyList<Guid> NotificationIds
);

public sealed record ReminderSendPrepareResult
{
    private ReminderSendPrepareResult(
        ReminderSendPreparedPermit? permit,
        ReminderSendResult? terminalResult
    )
    {
        this.Permit = permit;
        this.TerminalResult = terminalResult;
    }

    public ReminderSendPreparedPermit? Permit { get; }

    public ReminderSendResult? TerminalResult { get; }

    public bool IsPrepared => this.Permit is not null;

    public static ReminderSendPrepareResult Prepared(ReminderSendPreparedPermit permit)
    {
        ArgumentNullException.ThrowIfNull(permit);
        return new ReminderSendPrepareResult(permit, null);
    }

    public static ReminderSendPrepareResult Terminal(ReminderSendResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return new ReminderSendPrepareResult(null, result);
    }
}

public interface IReminderSendRepository
{
    Task<ReminderSendPrepareResult> PrepareAsync(
        ClaimedReminderDelivery claim,
        CancellationToken cancellationToken = default
    );

    Task<ReminderSendResult> FinalizeAsync(
        ReminderSendPreparedPermit permit,
        ReminderSendTransportResult outcome,
        CancellationToken cancellationToken = default
    );
}
