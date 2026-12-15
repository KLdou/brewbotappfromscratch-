using BrewBotApp.Infrastructure.Persistence.Models.Brewing;

namespace BrewBotApp.TestSupport.Fixtures.Reads;

/// <summary>Deterministic 18-column BrewSession encoder for the ActualResultInputs schema.</summary>
public static class ActualResultSessionFixtureEncoder
{
    public static string EncodeBrewSession(BrewSessionRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return DeterministicRowEncoder.EncodeRow(
            row.Id,
            row.UserId,
            row.BrewPlanId,
            row.Name,
            row.Status,
            row.StartedAt,
            row.CompletedAt,
            row.CancelledAt,
            row.RemindersEnabled,
            row.CurrentCalculationId,
            row.InternalNotes,
            row.PublicNotes,
            row.CreatedAt,
            row.UpdatedAt,
            row.ConcurrencyVersion,
            row.ArchivedAt,
            row.PlanRevisionId,
            row.BoilStepId
        );
    }
}
