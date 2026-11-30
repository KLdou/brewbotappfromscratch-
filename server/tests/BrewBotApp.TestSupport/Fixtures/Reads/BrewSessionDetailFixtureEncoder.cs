using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;

namespace BrewBotApp.TestSupport.Fixtures.Reads;

/// <summary>
/// Deterministically encodes candidate BrewSession detail rows in physical column order.
/// </summary>
public static class BrewSessionDetailFixtureEncoder
{
    public static string EncodeOperation(DomainOperationRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return DeterministicRowEncoder.EncodeRow(
            row.Id,
            row.UserId,
            row.Kind,
            row.IdempotencyKey,
            row.RequestHash,
            row.Status,
            row.SourceMessageId,
            row.TargetPlanId,
            row.TargetSessionId,
            row.CandidateRecipeVersionId,
            row.CandidateMeasurementRevisionId,
            row.CandidateUsageRevisionId,
            row.ExpiresAt,
            row.CommittedAt,
            row.ConfirmedPreviewHash,
            row.ConfirmedAt,
            row.ConfirmationSourceMessageId,
            row.ConfirmationCallbackDigest is null
                ? null
                : Convert.ToHexString(row.ConfirmationCallbackDigest).ToLowerInvariant(),
            row.ErrorCode,
            row.CreatedAt,
            row.UpdatedAt,
            row.ConcurrencyVersion
        );
    }

    public static string EncodeStep(BrewSessionStepRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return DeterministicRowEncoder.EncodeRow(
            row.Id,
            row.UserId,
            row.BrewSessionId,
            row.BrewPlanId,
            row.PlanStepId,
            row.ParentStepId,
            row.Kind,
            row.NameSnapshot,
            row.Position,
            row.Status,
            row.EstimatedStartAt,
            row.EstimatedEndAt,
            row.ActualStartAt,
            row.ActualEndAt,
            row.ConfirmedAt,
            row.Notes,
            row.CreatedAt,
            row.UpdatedAt,
            row.ConcurrencyVersion,
            row.PlanRevisionId
        );
    }

    public static string EncodeUsage(BrewIngredientUsageRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return DeterministicRowEncoder.EncodeRow(
            row.Id,
            row.UserId,
            row.BrewSessionId,
            row.BrewPlanId,
            row.PlanIngredientId,
            row.InventoryItemId,
            row.CanonicalIngredientId,
            row.StockMode,
            row.CurrentRevisionId,
            row.CreatedAt,
            row.UpdatedAt,
            row.ConcurrencyVersion,
            row.PlanRevisionId
        );
    }

    public static string EncodeRevision(BrewUsageRevisionRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return DeterministicRowEncoder.EncodeRow(
            row.Id,
            row.UserId,
            row.UsageId,
            row.BrewSessionId,
            row.RevisionNumber,
            row.OperationId,
            row.OriginalName,
            row.CanonicalAtUseId,
            row.Amount,
            row.Unit,
            row.IngredientKind,
            row.ManufacturerName,
            row.CountryOfOrigin,
            row.Form,
            row.CropYear,
            row.AlphaAcidPercent,
            row.ColorEbc,
            row.ExtractPercent,
            row.ExtractBasis,
            row.MoisturePercent,
            row.ConcentrationPercent,
            row.ConcentrationBasis,
            row.DensityGPerMl,
            row.GrainState,
            row.ValuationId,
            row.OccurredAt,
            row.IsVoid,
            row.Notes,
            row.CreatedAt
        );
    }
}
