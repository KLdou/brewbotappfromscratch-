using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.TestSupport.Postgres.Reads;

/// <summary>Untracked 18-column BrewSession projection for the ActualResultInputs schema.</summary>
public static class ActualResultSessionFixtureQueries
{
    public static IQueryable<BrewSessionRow> Sessions(BrewBotDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context
            .Set<BrewSessionRow>()
            .AsNoTracking()
            .Select(row => new BrewSessionRow
            {
                Id = row.Id,
                UserId = row.UserId,
                BrewPlanId = row.BrewPlanId,
                Name = row.Name,
                Status = row.Status,
                StartedAt = row.StartedAt,
                CompletedAt = row.CompletedAt,
                CancelledAt = row.CancelledAt,
                RemindersEnabled = row.RemindersEnabled,
                CurrentCalculationId = row.CurrentCalculationId,
                InternalNotes = row.InternalNotes,
                PublicNotes = row.PublicNotes,
                CreatedAt = row.CreatedAt,
                UpdatedAt = row.UpdatedAt,
                ConcurrencyVersion = row.ConcurrencyVersion,
                ArchivedAt = row.ArchivedAt,
                PlanRevisionId = row.PlanRevisionId,
                BoilStepId = row.BoilStepId,
            });
    }
}
