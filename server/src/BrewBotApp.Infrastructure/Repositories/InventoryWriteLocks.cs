using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using BrewBotApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

internal static class InventoryWriteLocks
{
    public static Task AcquireIdempotencyLockAsync(
        BrewBotDbContext dbContext,
        Guid ownerId,
        string idempotencyKey,
        CancellationToken cancellationToken
    )
    {
        var lockKey = ComputeIdempotencyLockKey(ownerId, idempotencyKey);
        return dbContext.Database.ExecuteSqlAsync(
            $"SELECT pg_catalog.pg_advisory_xact_lock({lockKey})",
            cancellationToken
        );
    }

    public static Task AcquireOwnerStockLockAsync(
        BrewBotDbContext dbContext,
        Guid ownerId,
        CancellationToken cancellationToken
    )
    {
        var lockKey = ComputeOwnerStockLockKey(ownerId);
        return dbContext.Database.ExecuteSqlAsync(
            $"SELECT pg_catalog.pg_advisory_xact_lock({lockKey})",
            cancellationToken
        );
    }

    internal static long ComputeIdempotencyLockKey(Guid ownerId, string idempotencyKey)
    {
        var lockInput = $"brewbot:inv-receipt:v1:{ownerId:N}:{idempotencyKey}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(lockInput));
        return BinaryPrimitives.ReadInt64BigEndian(hash.AsSpan(0, 8));
    }

    internal static long ComputeOwnerStockLockKey(Guid ownerId)
    {
        var lockInput = $"brewbot:inv-stock:v1:{ownerId:N}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(lockInput));
        return BinaryPrimitives.ReadInt64BigEndian(hash.AsSpan(0, 8));
    }
}
