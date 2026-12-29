using System.Globalization;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

internal static class ReminderDispatchRecipientStore
{
    internal const string TelegramProvider = "Telegram";

    internal sealed record RecipientCandidateProjection(
        Guid UserId,
        Guid IdentityId,
        string ExternalUserId,
        long? TelegramChatId,
        DateTimeOffset? UserArchivedAt,
        DateTimeOffset? IdentityArchivedAt
    );

    internal sealed record ResolvedTelegramRecipient(
        Guid UserId,
        Guid IdentityId,
        long TelegramUserId,
        long TelegramChatId
    );

    internal sealed record RecipientResolution(
        ResolvedTelegramRecipient? Recipient,
        string? UnavailableField
    )
    {
        public bool IsAvailable => this.Recipient is not null;
    }

    internal static IQueryable<RecipientCandidateProjection> BuildRecipientQueryable(
        IQueryable<AppUserRow> users,
        IQueryable<UserIdentityRow> identities,
        Guid ownerId
    ) =>
        from user in users.AsNoTracking()
        join identity in identities.AsNoTracking() on user.Id equals identity.UserId
        where
            user.Id == ownerId
            && identity.UserId == ownerId
            && identity.Provider == TelegramProvider
        orderby identity.Id
        select new RecipientCandidateProjection(
            user.Id,
            identity.Id,
            identity.ExternalUserId,
            identity.TelegramChatId,
            user.ArchivedAt,
            identity.ArchivedAt
        );

    internal static IQueryable<bool> BuildTelegramAllowlistQueryable(
        IQueryable<TelegramAccessRow> allowlist,
        long telegramUserId
    ) =>
        allowlist
            .AsNoTracking()
            .Where(a => a.TelegramUserId == telegramUserId && a.Allowed)
            .Select(a => a.Allowed);

    internal static async Task<RecipientResolution> ResolveAsync(
        IUnitOfWork unitOfWork,
        Guid ownerId,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(unitOfWork);
        cancellationToken.ThrowIfCancellationRequested();

        var candidates = await BuildRecipientQueryable(
                unitOfWork.GetTable<AppUserRow>(),
                unitOfWork.GetTable<UserIdentityRow>(),
                ownerId
            )
            .ToListAsync(cancellationToken);

        if (candidates.Count == 0)
        {
            return new RecipientResolution(null, "UserIdentity");
        }

        if (candidates.Count > 1)
        {
            return new RecipientResolution(null, "UserIdentity");
        }

        var candidate = candidates[0];
        if (candidate.UserArchivedAt.HasValue)
        {
            return new RecipientResolution(null, "AppUser");
        }

        if (candidate.IdentityArchivedAt.HasValue)
        {
            return new RecipientResolution(null, "UserIdentity");
        }

        if (!candidate.TelegramChatId.HasValue || candidate.TelegramChatId.Value <= 0L)
        {
            return new RecipientResolution(null, "TelegramChatId");
        }

        if (!TryParseExactPositiveTelegramUserId(candidate.ExternalUserId, out var telegramUserId))
        {
            return new RecipientResolution(null, "ExternalUserId");
        }

        if (candidate.TelegramChatId.Value != telegramUserId)
        {
            return new RecipientResolution(null, "TelegramChatId");
        }

        var isAllowed = await BuildTelegramAllowlistQueryable(
                unitOfWork.GetTable<TelegramAccessRow>(),
                telegramUserId
            )
            .AnyAsync(cancellationToken);

        if (!isAllowed)
        {
            return new RecipientResolution(null, "TelegramAccess");
        }

        return new RecipientResolution(
            new ResolvedTelegramRecipient(
                candidate.UserId,
                candidate.IdentityId,
                telegramUserId,
                candidate.TelegramChatId.Value
            ),
            null
        );
    }

    internal static bool TryParseExactPositiveTelegramUserId(
        string? externalUserId,
        out long telegramUserId
    )
    {
        if (
            string.IsNullOrEmpty(externalUserId)
            || !long.TryParse(
                externalUserId,
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out telegramUserId
            )
            || telegramUserId <= 0L
        )
        {
            telegramUserId = 0L;
            return false;
        }

        if (
            !string.Equals(
                telegramUserId.ToString(CultureInfo.InvariantCulture),
                externalUserId,
                StringComparison.Ordinal
            )
        )
        {
            telegramUserId = 0L;
            return false;
        }

        return true;
    }
}
