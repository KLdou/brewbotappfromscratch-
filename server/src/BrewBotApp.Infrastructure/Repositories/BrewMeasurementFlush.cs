using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;

namespace BrewBotApp.Infrastructure.Repositories;

internal static class BrewMeasurementFlush
{
    public static Task SaveChangesAsync(
        BrewBotDbContext dbContext,
        IUnitOfWork unitOfWork,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!dbContext.ChangeTracker.AutoDetectChangesEnabled)
        {
            dbContext.ChangeTracker.DetectChanges();
        }

        return unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
