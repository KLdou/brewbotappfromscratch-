using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using BrewBotApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

internal static class BrewSessionWriteLocks
{
    public static Task AcquireOwnerSessionLockAsync(
        BrewBotDbContext dbContext,
        Guid ownerId,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner id must not be empty.", nameof(ownerId));
        }

        var lockKey = ComputeOwnerSessionLockKey(ownerId);
        return dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_catalog.pg_advisory_xact_lock({lockKey})",
            cancellationToken
        );
    }

    internal static long ComputeOwnerSessionLockKey(Guid ownerId)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"brewbot:brew-session:v1:{ownerId:N}"));
        return BinaryPrimitives.ReadInt64BigEndian(hash);
    }
}
