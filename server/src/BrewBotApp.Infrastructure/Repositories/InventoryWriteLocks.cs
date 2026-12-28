using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using BrewBotApp.Infrastructure.Persistence;

namespace BrewBotApp.Infrastructure.Repositories;

internal static class InventoryWriteLocks
{
    // Shared across all write domains because uq_domain_operation_idempotency enforces
    // uniqueness on (user_id, idempotency_key) globally across domains; splitting this
    // prefix per domain would allow concurrent cross-domain collisions on the same key.
    // The existing key format and encoding are preserved byte-for-byte for valid inputs.
    public static Task AcquireIdempotencyLockAsync(
        BrewBotDbContext dbContext,
        Guid ownerId,
        string idempotencyKey,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        var lockKey = ComputeIdempotencyLockKey(ownerId, idempotencyKey);
        return AdvisoryTransactionLock.AcquireAsync(dbContext, lockKey, cancellationToken);
    }

    public static Task AcquireOwnerStockLockAsync(
        BrewBotDbContext dbContext,
        Guid ownerId,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        var lockKey = ComputeOwnerStockLockKey(ownerId);
        return AdvisoryTransactionLock.AcquireAsync(dbContext, lockKey, cancellationToken);
    }

    internal static long ComputeIdempotencyLockKey(Guid ownerId, string idempotencyKey)
    {
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner id must not be empty.", nameof(ownerId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(idempotencyKey);

        var lockInput = $"brewbot:inv-receipt:v1:{ownerId:N}:{idempotencyKey}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(lockInput));
        return BinaryPrimitives.ReadInt64BigEndian(hash.AsSpan(0, 8));
    }

    internal static long ComputeOwnerStockLockKey(Guid ownerId)
    {
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner id must not be empty.", nameof(ownerId));
        }

        var lockInput = $"brewbot:inv-stock:v1:{ownerId:N}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(lockInput));
        return BinaryPrimitives.ReadInt64BigEndian(hash.AsSpan(0, 8));
    }
}
