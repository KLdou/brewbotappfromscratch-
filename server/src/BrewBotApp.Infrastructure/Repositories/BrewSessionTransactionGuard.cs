using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;

namespace BrewBotApp.Infrastructure.Repositories;

internal static class BrewSessionTransactionGuard
{
    public static Task<IUnitOfWorkTransaction> BeginCleanTransactionAsync(
        BrewBotDbContext dbContext,
        IUnitOfWork unitOfWork,
        CancellationToken cancellationToken
    )
    {
        dbContext.ChangeTracker.DetectChanges();
        if (dbContext.ChangeTracker.HasChanges())
        {
            throw new InvalidOperationException(
                "Cannot begin a brew session write transaction when the scoped DbContext already has pending tracked changes."
            );
        }

        EnsureAutoDetectChangesEnabled(dbContext, "a brew session write transaction");

        return unitOfWork.BeginTransactionAsync(cancellationToken);
    }

    public static void EnsureAutoDetectChangesEnabled(
        BrewBotDbContext dbContext,
        string operationDescription
    )
    {
        if (!dbContext.ChangeTracker.AutoDetectChangesEnabled)
        {
            throw new InvalidOperationException(
                $"Cannot begin {operationDescription} when ChangeTracker.AutoDetectChangesEnabled is false on the scoped DbContext. Enable AutoDetectChangesEnabled before invoking this operation."
            );
        }
    }
}
