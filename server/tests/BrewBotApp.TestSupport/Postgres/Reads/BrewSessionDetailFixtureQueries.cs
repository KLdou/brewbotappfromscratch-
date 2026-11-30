using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.TestSupport.Postgres.Reads;

/// <summary>
/// Untracked scalar projections used by BrewSession detail fixture preflight.
/// </summary>
public static class BrewSessionDetailFixtureQueries
{
    public static IQueryable<DomainOperationRow> Operations(BrewBotDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context
            .Set<DomainOperationRow>()
            .AsNoTracking()
            .Select(row => new DomainOperationRow
            {
                Id = row.Id,
                UserId = row.UserId,
                Kind = row.Kind,
                IdempotencyKey = row.IdempotencyKey,
                RequestHash = row.RequestHash,
                Status = row.Status,
                SourceMessageId = row.SourceMessageId,
                TargetPlanId = row.TargetPlanId,
                TargetSessionId = row.TargetSessionId,
                CandidateRecipeVersionId = row.CandidateRecipeVersionId,
                CandidateMeasurementRevisionId = row.CandidateMeasurementRevisionId,
                CandidateUsageRevisionId = row.CandidateUsageRevisionId,
                ExpiresAt = row.ExpiresAt,
                CommittedAt = row.CommittedAt,
                ConfirmedPreviewHash = row.ConfirmedPreviewHash,
                ConfirmedAt = row.ConfirmedAt,
                ConfirmationSourceMessageId = row.ConfirmationSourceMessageId,
                ConfirmationCallbackDigest = row.ConfirmationCallbackDigest,
                ErrorCode = row.ErrorCode,
                CreatedAt = row.CreatedAt,
                UpdatedAt = row.UpdatedAt,
                ConcurrencyVersion = row.ConcurrencyVersion,
            });
    }

    public static IQueryable<BrewSessionStepRow> Steps(BrewBotDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context
            .Set<BrewSessionStepRow>()
            .AsNoTracking()
            .Select(row => new BrewSessionStepRow
            {
                Id = row.Id,
                UserId = row.UserId,
                BrewSessionId = row.BrewSessionId,
                BrewPlanId = row.BrewPlanId,
                PlanStepId = row.PlanStepId,
                ParentStepId = row.ParentStepId,
                Kind = row.Kind,
                NameSnapshot = row.NameSnapshot,
                Position = row.Position,
                Status = row.Status,
                EstimatedStartAt = row.EstimatedStartAt,
                EstimatedEndAt = row.EstimatedEndAt,
                ActualStartAt = row.ActualStartAt,
                ActualEndAt = row.ActualEndAt,
                ConfirmedAt = row.ConfirmedAt,
                Notes = row.Notes,
                CreatedAt = row.CreatedAt,
                UpdatedAt = row.UpdatedAt,
                ConcurrencyVersion = row.ConcurrencyVersion,
                PlanRevisionId = row.PlanRevisionId,
            });
    }

    public static IQueryable<BrewIngredientUsageRow> Usages(BrewBotDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context
            .Set<BrewIngredientUsageRow>()
            .AsNoTracking()
            .Select(row => new BrewIngredientUsageRow
            {
                Id = row.Id,
                UserId = row.UserId,
                BrewSessionId = row.BrewSessionId,
                BrewPlanId = row.BrewPlanId,
                PlanIngredientId = row.PlanIngredientId,
                InventoryItemId = row.InventoryItemId,
                CanonicalIngredientId = row.CanonicalIngredientId,
                StockMode = row.StockMode,
                CurrentRevisionId = row.CurrentRevisionId,
                CreatedAt = row.CreatedAt,
                UpdatedAt = row.UpdatedAt,
                ConcurrencyVersion = row.ConcurrencyVersion,
                PlanRevisionId = row.PlanRevisionId,
            });
    }

    public static IQueryable<BrewUsageRevisionRow> Revisions(BrewBotDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context
            .Set<BrewUsageRevisionRow>()
            .AsNoTracking()
            .Select(row => new BrewUsageRevisionRow
            {
                Id = row.Id,
                UserId = row.UserId,
                UsageId = row.UsageId,
                BrewSessionId = row.BrewSessionId,
                RevisionNumber = row.RevisionNumber,
                OperationId = row.OperationId,
                OriginalName = row.OriginalName,
                CanonicalAtUseId = row.CanonicalAtUseId,
                Amount = row.Amount,
                Unit = row.Unit,
                IngredientKind = row.IngredientKind,
                ManufacturerName = row.ManufacturerName,
                CountryOfOrigin = row.CountryOfOrigin,
                Form = row.Form,
                CropYear = row.CropYear,
                AlphaAcidPercent = row.AlphaAcidPercent,
                ColorEbc = row.ColorEbc,
                ExtractPercent = row.ExtractPercent,
                ExtractBasis = row.ExtractBasis,
                MoisturePercent = row.MoisturePercent,
                ConcentrationPercent = row.ConcentrationPercent,
                ConcentrationBasis = row.ConcentrationBasis,
                DensityGPerMl = row.DensityGPerMl,
                GrainState = row.GrainState,
                ValuationId = row.ValuationId,
                OccurredAt = row.OccurredAt,
                IsVoid = row.IsVoid,
                Notes = row.Notes,
                CreatedAt = row.CreatedAt,
            });
    }
}
