namespace BrewBotApp.Infrastructure.Repositories;

/// <summary>
/// Immutable lease fence returned by <see cref="TelegramInboxLeaseTransitions"/> for a claimed
/// <see cref="Persistence.Models.Communication.TelegramInboxRow"/>.
/// </summary>
internal sealed record TelegramInboxLeaseFence(
    Guid InboxId,
    Guid LeaseToken,
    long ConcurrencyVersion,
    DateTimeOffset LeaseUntil
);
