using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.TestSupport.Postgres.Reads;

/// <summary>Untracked scalar projections for session-analysis-v1 tables.</summary>
public static class SessionAnalysisFixtureQueries
{
    public static IQueryable<IngredientReferenceRow> IngredientReferences(BrewBotDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context
            .Set<IngredientReferenceRow>()
            .AsNoTracking()
            .Select(row => new IngredientReferenceRow
            {
                Id = row.Id,
                CanonicalIngredientId = row.CanonicalIngredientId,
                RevisionNumber = row.RevisionNumber,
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
                SourceDocumentVersionId = row.SourceDocumentVersionId,
                SourceLocator = row.SourceLocator,
                EffectiveFrom = row.EffectiveFrom,
                CreatedAt = row.CreatedAt,
            });
    }

    public static IQueryable<BrewEventRow> BrewEvents(BrewBotDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context
            .Set<BrewEventRow>()
            .AsNoTracking()
            .Select(row => new BrewEventRow
            {
                Id = row.Id,
                UserId = row.UserId,
                BrewSessionId = row.BrewSessionId,
                OperationId = row.OperationId,
                Kind = row.Kind,
                OccurredAt = row.OccurredAt,
                Description = row.Description,
                StepId = row.StepId,
                UsageId = row.UsageId,
                MeasurementId = row.MeasurementId,
                Metadata = row.Metadata,
                CreatedAt = row.CreatedAt,
            });
    }

    public static IQueryable<UsageLedgerAllocationRow> UsageLedgerAllocations(
        BrewBotDbContext context
    )
    {
        ArgumentNullException.ThrowIfNull(context);
        return context
            .Set<UsageLedgerAllocationRow>()
            .AsNoTracking()
            .Select(row => new UsageLedgerAllocationRow
            {
                Id = row.Id,
                UserId = row.UserId,
                UsageId = row.UsageId,
                InventoryItemId = row.InventoryItemId,
                TransactionId = row.TransactionId,
                OperationId = row.OperationId,
                LineNumber = row.LineNumber,
                ConsumedDelta = row.ConsumedDelta,
                Kind = row.Kind,
                ReversesId = row.ReversesId,
                CreatedAt = row.CreatedAt,
            });
    }
}
