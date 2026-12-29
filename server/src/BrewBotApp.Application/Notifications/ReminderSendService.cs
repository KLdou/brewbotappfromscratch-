using BrewBotApp.Application.BrewSessions;

namespace BrewBotApp.Application.Notifications;

public sealed class ReminderSendService : IReminderSendService
{
    private readonly IReminderSendRepository repository;
    private readonly TimeProvider timeProvider;

    public ReminderSendService(
        IReminderSendRepository repository,
        TimeProvider? timeProvider = null
    )
    {
        this.repository = repository ?? throw new ArgumentNullException(nameof(repository));
        this.timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async Task<ReminderSendResult> SendAsync(
        ClaimedReminderDelivery claim,
        IReminderSendTransport transport,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(claim);
        ArgumentNullException.ThrowIfNull(transport);
        cancellationToken.ThrowIfCancellationRequested();

        var prepare = await this.repository.PrepareAsync(claim, cancellationToken);
        if (!prepare.IsPrepared)
        {
            return prepare.TerminalResult!;
        }

        var permit = prepare.Permit!;

        cancellationToken.ThrowIfCancellationRequested();

        var nowBeforeIo = BrewSessionValidation.NormalizeUtcToMicroseconds(
            this.timeProvider.GetUtcNow()
        );
        if (nowBeforeIo >= permit.LeaseUntilUtc)
        {
            return ReminderSendResult.StaleClaim(permit.DeliveryId, "LeaseUntil");
        }

        var request = new ReminderSendTransportRequest(
            permit.TelegramChatId,
            permit.Body,
            permit.DeliveryKey
        );

        var outcome = await transport.SendAsync(request, cancellationToken);
        if (outcome is null)
        {
            throw new InvalidOperationException(
                "Reminder send transport returned a null delivery outcome."
            );
        }

        if (
            outcome.Kind == ReminderSendTransportOutcomeKind.Sent
            && outcome.ExternalMessageId.HasValue
            && outcome.ExternalMessageId.Value <= 0L
        )
        {
            throw new InvalidOperationException(
                "Reminder send transport returned a non-positive external message ID."
            );
        }

        return await this.repository.FinalizeAsync(permit, outcome, cancellationToken);
    }
}
