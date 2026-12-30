using System.Globalization;
using BrewBotApp.Application.Communication.Telegram;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

/// <summary>
/// Read-only PostgreSQL/EF Core repository that resolves a trusted Telegram numeric sender ID
/// to an existing active and currently allowed user identity.
/// </summary>
public sealed class TelegramIdentityReadRepository : ITelegramIdentityResolver
{
    internal const string TelegramProvider = "Telegram";

    private readonly IUnitOfWork unitOfWork;

    internal sealed record TelegramIdentityCandidate(Guid UserId, Guid IdentityId, bool Allowed);

    public TelegramIdentityReadRepository(IUnitOfWork unitOfWork)
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    internal static IQueryable<TelegramIdentityCandidate> BuildResolveQueryable(
        IQueryable<UserIdentityRow> identities,
        IQueryable<AppUserRow> users,
        IQueryable<TelegramAccessRow> allowlist,
        long telegramUserId
    )
    {
        var externalUserId = telegramUserId.ToString(CultureInfo.InvariantCulture);

        return (
            from identity in identities.AsNoTracking()
            join user in users.AsNoTracking() on identity.UserId equals user.Id
            from access in allowlist.AsNoTracking()
            where
                identity.Provider == TelegramIdentityReadRepository.TelegramProvider
                && identity.ExternalUserId == externalUserId
                && identity.ArchivedAt == null
                && identity.Id != Guid.Empty
                && identity.UserId != Guid.Empty
                && user.ArchivedAt == null
                && user.Id != Guid.Empty
                && access.TelegramUserId == telegramUserId
            orderby identity.Id, user.Id, access.Id
            select new TelegramIdentityCandidate(user.Id, identity.Id, access.Allowed)
        ).Take(2);
    }

    public async Task<TelegramIdentityLink?> ResolveAsync(
        long telegramUserId,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (telegramUserId <= 0L)
        {
            return null;
        }

        var candidates = await TelegramIdentityReadRepository
            .BuildResolveQueryable(
                this.unitOfWork.GetTable<UserIdentityRow>(),
                this.unitOfWork.GetTable<AppUserRow>(),
                this.unitOfWork.GetTable<TelegramAccessRow>(),
                telegramUserId
            )
            .ToListAsync(cancellationToken);

        if (candidates.Count != 1)
        {
            return null;
        }

        var candidate = candidates[0];
        if (
            !candidate.Allowed
            || candidate.UserId == Guid.Empty
            || candidate.IdentityId == Guid.Empty
        )
        {
            return null;
        }

        return new TelegramIdentityLink(candidate.UserId, candidate.IdentityId);
    }
}
