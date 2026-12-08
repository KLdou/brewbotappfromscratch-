using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using BrewBotApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

internal static class WaterWriteLocks
{
    public static Task AcquireOwnerWaterProfileLockAsync(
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

        var lockKey = ComputeAdvisoryLockKey($"brewbot:water-profile:v1:{ownerId:N}");
        return dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_catalog.pg_advisory_xact_lock({lockKey})",
            cancellationToken
        );
    }

    private static long ComputeAdvisoryLockKey(string scopeKey)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(scopeKey));
        return BinaryPrimitives.ReadInt64BigEndian(hash);
    }
}
