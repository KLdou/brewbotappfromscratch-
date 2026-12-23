using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewMeasurementWriteRepository
{
    private async Task<IUnitOfWorkTransaction> BeginCleanMeasurementTransactionAsync(
        CancellationToken cancellationToken
    )
    {
        if (!this.dbContext.ChangeTracker.AutoDetectChangesEnabled)
        {
            this.dbContext.ChangeTracker.DetectChanges();
        }

        if (this.dbContext.ChangeTracker.HasChanges())
        {
            throw new InvalidOperationException(
                "Cannot start a brew measurement write operation when the scoped DbContext has pending unsaved changes."
            );
        }

        return await this.unitOfWork.BeginTransactionAsync(cancellationToken);
    }

    private void DetachUnchangedSession(Guid ownerId, Guid brewSessionId)
    {
        var entries = this
            .dbContext.ChangeTracker.Entries<BrewSessionRow>()
            .Where(e =>
                e.State == EntityState.Unchanged
                && e.Entity.UserId == ownerId
                && e.Entity.Id == brewSessionId
            )
            .ToList();

        foreach (var entry in entries)
        {
            entry.State = EntityState.Detached;
        }
    }

    private void DetachUnchangedMeasurement(Guid ownerId, Guid brewSessionId, Guid measurementId)
    {
        var entries = this
            .dbContext.ChangeTracker.Entries<BrewMeasurementRow>()
            .Where(e =>
                e.State == EntityState.Unchanged
                && e.Entity.UserId == ownerId
                && e.Entity.BrewSessionId == brewSessionId
                && e.Entity.Id == measurementId
            )
            .ToList();

        foreach (var entry in entries)
        {
            entry.State = EntityState.Detached;
        }
    }

    private void DetachUnchangedSelections(
        Guid ownerId,
        Guid brewSessionId,
        string role,
        string? relatedRole
    )
    {
        var entries = this
            .dbContext.ChangeTracker.Entries<BrewMeasurementSelectionRow>()
            .Where(e =>
                e.State == EntityState.Unchanged
                && e.Entity.UserId == ownerId
                && e.Entity.BrewSessionId == brewSessionId
                && (
                    string.Equals(e.Entity.Role, role, StringComparison.Ordinal)
                    || (
                        relatedRole is not null
                        && string.Equals(e.Entity.Role, relatedRole, StringComparison.Ordinal)
                    )
                )
            )
            .ToList();

        foreach (var entry in entries)
        {
            entry.State = EntityState.Detached;
        }
    }
}
