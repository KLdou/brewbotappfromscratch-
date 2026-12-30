namespace BrewBotApp.Infrastructure.Repositories;

/// <summary>
/// Receipt returned after committing a verified private sender binding under a live inbox lease.
/// </summary>
internal sealed record TelegramInboxBindReceipt(
    TelegramInboxLeaseFence Fence,
    Guid VerifiedOwnerUserId,
    Guid IdentityId
);
