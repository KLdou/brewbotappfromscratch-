using BrewBotApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

internal static class AdvisoryTransactionLock
{
    public static Task AcquireAsync(
        BrewBotDbContext dbContext,
        long lockKey,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        if (dbContext.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException(
                "Cannot acquire a transaction-scoped advisory lock without an active database transaction on the issuing DbContext."
            );
        }

        return dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_catalog.pg_advisory_xact_lock({lockKey})",
            cancellationToken
        );
    }
}
