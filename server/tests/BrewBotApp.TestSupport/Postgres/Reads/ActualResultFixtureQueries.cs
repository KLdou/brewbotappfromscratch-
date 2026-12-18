using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.TestSupport.Postgres.Reads;

/// <summary>Untracked scalar projections for actual-results-v1 calculation tables.</summary>
public static class ActualResultFixtureQueries
{
    public static IQueryable<AppUserRow> Users(BrewBotDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context
            .Set<AppUserRow>()
            .AsNoTracking()
            .Select(row => new AppUserRow
            {
                Id = row.Id,
                DisplayName = row.DisplayName,
                IsAdmin = row.IsAdmin,
                CreatedAt = row.CreatedAt,
                UpdatedAt = row.UpdatedAt,
                ConcurrencyVersion = row.ConcurrencyVersion,
                ArchivedAt = row.ArchivedAt,
            });
    }

    public static IQueryable<BrewCalculationRow> Calculations(BrewBotDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context
            .Set<BrewCalculationRow>()
            .AsNoTracking()
            .Select(row => new BrewCalculationRow
            {
                Id = row.Id,
                UserId = row.UserId,
                BrewPlanId = row.BrewPlanId,
                BrewSessionId = row.BrewSessionId,
                Scope = row.Scope,
                PlanVersion = row.PlanVersion,
                SessionVersion = row.SessionVersion,
                CalculationPolicyId = row.CalculationPolicyId,
                EngineVersion = row.EngineVersion,
                IbuMethod = row.IbuMethod,
                IbuFormulaVersion = row.IbuFormulaVersion,
                AbvMethod = row.AbvMethod,
                AbvFormulaVersion = row.AbvFormulaVersion,
                EffectiveEfficiencyPercent = row.EffectiveEfficiencyPercent,
                EffectiveEfficiencyBasis = row.EffectiveEfficiencyBasis,
                EfficiencySource = row.EfficiencySource,
                PreBoilMl = row.PreBoilMl,
                PostBoilMl = row.PostBoilMl,
                IntoFermenterMl = row.IntoFermenterMl,
                PackagedMl = row.PackagedMl,
                PredictedIntoFermenterMl = row.PredictedIntoFermenterMl,
                Ibu = row.Ibu,
                ColorEbc = row.ColorEbc,
                OgBrix = row.OgBrix,
                FgBrix = row.FgBrix,
                AbvPercent = row.AbvPercent,
                MissingInputCodes = row.MissingInputCodes,
                CreatedAt = row.CreatedAt,
                PlanRevisionId = row.PlanRevisionId,
                BoilStepId = row.BoilStepId,
                BoilStepVersion = row.BoilStepVersion,
                BoilStepStatus = row.BoilStepStatus,
                BoilStartedAt = row.BoilStartedAt,
                BoilEndedAt = row.BoilEndedAt,
            });
    }

    public static IQueryable<CalculationMeasurementInputRow> MeasurementInputs(
        BrewBotDbContext context
    )
    {
        ArgumentNullException.ThrowIfNull(context);
        return context
            .Set<CalculationMeasurementInputRow>()
            .AsNoTracking()
            .Select(row => new CalculationMeasurementInputRow
            {
                Id = row.Id,
                UserId = row.UserId,
                CalculationId = row.CalculationId,
                BrewSessionId = row.BrewSessionId,
                MeasurementRevisionId = row.MeasurementRevisionId,
                CorrectionId = row.CorrectionId,
                CreatedAt = row.CreatedAt,
                Role = row.Role,
            });
    }

    public static IQueryable<CalculationUsageInputRow> UsageInputs(BrewBotDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context
            .Set<CalculationUsageInputRow>()
            .AsNoTracking()
            .Select(row => new CalculationUsageInputRow
            {
                Id = row.Id,
                UserId = row.UserId,
                CalculationId = row.CalculationId,
                BrewSessionId = row.BrewSessionId,
                UsageRevisionId = row.UsageRevisionId,
                CreatedAt = row.CreatedAt,
                CanonicalAtCalculationId = row.CanonicalAtCalculationId,
                IngredientReferenceId = row.IngredientReferenceId,
                EffectiveExtractAsIsPercent = row.EffectiveExtractAsIsPercent,
                EffectiveExtractAsIsPercentSource = row.EffectiveExtractAsIsPercentSource,
                EffectiveAlphaAcidPercent = row.EffectiveAlphaAcidPercent,
                EffectiveAlphaAcidPercentSource = row.EffectiveAlphaAcidPercentSource,
                EffectiveColorEbc = row.EffectiveColorEbc,
                EffectiveColorEbcSource = row.EffectiveColorEbcSource,
            });
    }
}
