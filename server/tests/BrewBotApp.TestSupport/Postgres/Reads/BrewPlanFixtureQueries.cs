using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.TestSupport.Postgres.Reads;

/// <summary>Untracked scalar projections used by BrewPlan fixture preflight.</summary>
public static class BrewPlanFixtureQueries
{
    public static IQueryable<BrewPlanRow> Plans(BrewBotDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context
            .Set<BrewPlanRow>()
            .AsNoTracking()
            .Select(row => new BrewPlanRow
            {
                Id = row.Id,
                UserId = row.UserId,
                SourceRecipeVersionId = row.SourceRecipeVersionId,
                SourceRecipeName = row.SourceRecipeName,
                Name = row.Name,
                Status = row.Status,
                ScheduledOn = row.ScheduledOn,
                ScheduledAt = row.ScheduledAt,
                ScheduleTimeZone = row.ScheduleTimeZone,
                SchedulePrecision = row.SchedulePrecision,
                FrozenAt = row.FrozenAt,
                CurrentCalculationId = row.CurrentCalculationId,
                Notes = row.Notes,
                CreatedAt = row.CreatedAt,
                UpdatedAt = row.UpdatedAt,
                ConcurrencyVersion = row.ConcurrencyVersion,
                ArchivedAt = row.ArchivedAt,
                CurrentRevisionId = row.CurrentRevisionId,
                FrozenRevisionId = row.FrozenRevisionId,
            });
    }

    public static IQueryable<BrewPlanRevisionRow> Revisions(BrewBotDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context
            .Set<BrewPlanRevisionRow>()
            .AsNoTracking()
            .Select(row => new BrewPlanRevisionRow
            {
                Id = row.Id,
                UserId = row.UserId,
                BrewPlanId = row.BrewPlanId,
                SourceRecipeVersionId = row.SourceRecipeVersionId,
                RevisionNumber = row.RevisionNumber,
                NameSnapshot = row.NameSnapshot,
                TargetVolumeMl = row.TargetVolumeMl,
                TargetVolumeBasis = row.TargetVolumeBasis,
                TargetOgBrix = row.TargetOgBrix,
                TargetFgBrix = row.TargetFgBrix,
                TargetAbvPercent = row.TargetAbvPercent,
                TargetIbu = row.TargetIbu,
                TargetColorEbc = row.TargetColorEbc,
                EfficiencyPercent = row.EfficiencyPercent,
                EfficiencyBasis = row.EfficiencyBasis,
                BeerStyleId = row.BeerStyleId,
                CalculationPolicyId = row.CalculationPolicyId,
                OperationId = row.OperationId,
                CreatedAt = row.CreatedAt,
            });
    }

    public static IQueryable<BrewPlanIngredientRow> Ingredients(BrewBotDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context
            .Set<BrewPlanIngredientRow>()
            .AsNoTracking()
            .Select(row => new BrewPlanIngredientRow
            {
                Id = row.Id,
                UserId = row.UserId,
                BrewPlanId = row.BrewPlanId,
                SourceRecipeVersionId = row.SourceRecipeVersionId,
                SourceIngredientId = row.SourceIngredientId,
                CanonicalIngredientId = row.CanonicalIngredientId,
                UnmappedPackageId = row.UnmappedPackageId,
                OriginalName = row.OriginalName,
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
                IngredientReferenceId = row.IngredientReferenceId,
                PropertyBasis = row.PropertyBasis,
                StockMode = row.StockMode,
                Position = row.Position,
                Stage = row.Stage,
                CreatedAt = row.CreatedAt,
                PlanRevisionId = row.PlanRevisionId,
            });
    }

    public static IQueryable<BrewPlanStepRow> Steps(BrewBotDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context
            .Set<BrewPlanStepRow>()
            .AsNoTracking()
            .Select(row => new BrewPlanStepRow
            {
                Id = row.Id,
                UserId = row.UserId,
                BrewPlanId = row.BrewPlanId,
                SourceRecipeVersionId = row.SourceRecipeVersionId,
                SourceStepId = row.SourceStepId,
                ParentStepId = row.ParentStepId,
                IngredientId = row.IngredientId,
                Kind = row.Kind,
                Position = row.Position,
                Name = row.Name,
                Description = row.Description,
                DurationSeconds = row.DurationSeconds,
                RelativeOffsetSeconds = row.RelativeOffsetSeconds,
                TemperatureMinC = row.TemperatureMinC,
                TemperatureMaxC = row.TemperatureMaxC,
                PhMin = row.PhMin,
                PhMax = row.PhMax,
                ExpectedMeasurement = row.ExpectedMeasurement,
                CreatedAt = row.CreatedAt,
                PlanRevisionId = row.PlanRevisionId,
            });
    }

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
            });
    }
}
