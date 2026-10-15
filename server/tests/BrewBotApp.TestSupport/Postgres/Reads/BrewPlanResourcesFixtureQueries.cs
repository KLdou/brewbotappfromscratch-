using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.TestSupport.Postgres.Reads;

public static class BrewPlanResourcesFixtureQueries
{
    public static IQueryable<BrewPlanEquipmentRow> Equipment(BrewBotDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context
            .Set<BrewPlanEquipmentRow>()
            .AsNoTracking()
            .Select(row => new BrewPlanEquipmentRow
            {
                Id = row.Id,
                UserId = row.UserId,
                BrewPlanId = row.BrewPlanId,
                EquipmentId = row.EquipmentId,
                PowerId = row.PowerId,
                Role = row.Role,
                NameSnapshot = row.NameSnapshot,
                CapacityMl = row.CapacityMl,
                WorkingMinMl = row.WorkingMinMl,
                WorkingMaxMl = row.WorkingMaxMl,
                FermentationMaxMl = row.FermentationMaxMl,
                Watts = row.Watts,
                HeatingCPerSecond = row.HeatingCPerSecond,
                BoilOffMlPerHour = row.BoilOffMlPerHour,
                CreatedAt = row.CreatedAt,
                PlanRevisionId = row.PlanRevisionId,
            });
    }

    public static IQueryable<WaterProfileRow> WaterProfiles(BrewBotDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context
            .Set<WaterProfileRow>()
            .AsNoTracking()
            .Select(row => new WaterProfileRow
            {
                Id = row.Id,
                UserId = row.UserId,
                Name = row.Name,
                CaPpm = row.CaPpm,
                MgPpm = row.MgPpm,
                NaPpm = row.NaPpm,
                ClPpm = row.ClPpm,
                So4Ppm = row.So4Ppm,
                Hco3Ppm = row.Hco3Ppm,
                Ph = row.Ph,
                SourceDocumentVersionId = row.SourceDocumentVersionId,
                Notes = row.Notes,
                CreatedAt = row.CreatedAt,
                UpdatedAt = row.UpdatedAt,
                ConcurrencyVersion = row.ConcurrencyVersion,
                ArchivedAt = row.ArchivedAt,
            });
    }

    public static IQueryable<BrewPlanWaterRow> WaterGroups(BrewBotDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context
            .Set<BrewPlanWaterRow>()
            .AsNoTracking()
            .Select(row => new BrewPlanWaterRow
            {
                Id = row.Id,
                UserId = row.UserId,
                BrewPlanId = row.BrewPlanId,
                Kind = row.Kind,
                WaterProfileId = row.WaterProfileId,
                SourceName = row.SourceName,
                VolumeMl = row.VolumeMl,
                SourceCaPpm = row.SourceCaPpm,
                SourceMgPpm = row.SourceMgPpm,
                SourceNaPpm = row.SourceNaPpm,
                SourceClPpm = row.SourceClPpm,
                SourceSo4Ppm = row.SourceSo4Ppm,
                SourceHco3Ppm = row.SourceHco3Ppm,
                SourcePh = row.SourcePh,
                TargetCaMinPpm = row.TargetCaMinPpm,
                TargetCaMaxPpm = row.TargetCaMaxPpm,
                TargetMgMinPpm = row.TargetMgMinPpm,
                TargetMgMaxPpm = row.TargetMgMaxPpm,
                TargetNaMinPpm = row.TargetNaMinPpm,
                TargetNaMaxPpm = row.TargetNaMaxPpm,
                TargetClMinPpm = row.TargetClMinPpm,
                TargetClMaxPpm = row.TargetClMaxPpm,
                TargetSo4MinPpm = row.TargetSo4MinPpm,
                TargetSo4MaxPpm = row.TargetSo4MaxPpm,
                TargetHco3MinPpm = row.TargetHco3MinPpm,
                TargetHco3MaxPpm = row.TargetHco3MaxPpm,
                PredictedCaPpm = row.PredictedCaPpm,
                PredictedMgPpm = row.PredictedMgPpm,
                PredictedNaPpm = row.PredictedNaPpm,
                PredictedClPpm = row.PredictedClPpm,
                PredictedSo4Ppm = row.PredictedSo4Ppm,
                PredictedHco3Ppm = row.PredictedHco3Ppm,
                TreatmentState = row.TreatmentState,
                CalculationMethod = row.CalculationMethod,
                Notes = row.Notes,
                CreatedAt = row.CreatedAt,
                PlanRevisionId = row.PlanRevisionId,
            });
    }

    public static IQueryable<BrewPlanWaterAdditionRow> WaterAdditions(BrewBotDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context
            .Set<BrewPlanWaterAdditionRow>()
            .AsNoTracking()
            .Select(row => new BrewPlanWaterAdditionRow
            {
                Id = row.Id,
                UserId = row.UserId,
                BrewPlanId = row.BrewPlanId,
                WaterGroupId = row.WaterGroupId,
                IngredientId = row.IngredientId,
                CreatedAt = row.CreatedAt,
                PlanRevisionId = row.PlanRevisionId,
            });
    }
}
