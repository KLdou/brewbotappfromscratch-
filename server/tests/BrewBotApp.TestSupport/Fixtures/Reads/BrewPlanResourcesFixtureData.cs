using System.Security.Cryptography;
using System.Text;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.TestSupport.Fixtures.Reads;

public static class BrewPlanResourcesFixtureData
{
    private static readonly DateTimeOffset baseTime = new(2026, 10, 13, 9, 0, 0, TimeSpan.Zero);

    public static IReadOnlyList<BrewPlanEquipmentRow> CreateEquipment() =>
        [
            new()
            {
                Id = BrewPlanResourcesFixtureIds.Equipment1,
                UserId = ReadFixtureIds.OwnerA,
                BrewPlanId = BrewPlanFixtureIds.Plan2,
                EquipmentId = ReadFixtureIds.OwnerAEquipmentKettleA,
                Role = "Boil",
                NameSnapshot = "Old saved kettle",
                CapacityMl = 28000m,
                WorkingMinMl = 10000m,
                WorkingMaxMl = 24000m,
                Watts = 1200,
                HeatingCPerSecond = 0.0125m,
                BoilOffMlPerHour = 1800m,
                CreatedAt = baseTime,
                PlanRevisionId = BrewPlanFixtureIds.Revision2,
            },
            new()
            {
                Id = BrewPlanResourcesFixtureIds.Equipment2,
                UserId = ReadFixtureIds.OwnerA,
                BrewPlanId = BrewPlanFixtureIds.Plan2,
                EquipmentId = ReadFixtureIds.OwnerAEquipmentKettleA,
                PowerId = ReadFixtureIds.OwnerAEquipmentPower1,
                Role = "Boil",
                NameSnapshot = "Current saved kettle",
                CapacityMl = 30000.5m,
                WorkingMinMl = 0m,
                WorkingMaxMl = 25000.5m,
                Watts = 1500,
                HeatingCPerSecond = 0.025m,
                BoilOffMlPerHour = 1250.125m,
                CreatedAt = baseTime,
                PlanRevisionId = BrewPlanFixtureIds.Revision3,
            },
            new()
            {
                Id = BrewPlanResourcesFixtureIds.Equipment3,
                UserId = ReadFixtureIds.OwnerA,
                BrewPlanId = BrewPlanFixtureIds.Plan2,
                EquipmentId = ReadFixtureIds.OwnerAEquipmentKettleA,
                Role = "Mash",
                NameSnapshot = "Saved mash role",
                CapacityMl = 30000.5m,
                WorkingMinMl = null,
                WorkingMaxMl = null,
                Watts = null,
                HeatingCPerSecond = 0m,
                BoilOffMlPerHour = 0m,
                CreatedAt = baseTime,
                PlanRevisionId = BrewPlanFixtureIds.Revision3,
            },
            new()
            {
                Id = BrewPlanResourcesFixtureIds.Equipment4,
                UserId = ReadFixtureIds.OwnerA,
                BrewPlanId = BrewPlanFixtureIds.Plan3,
                EquipmentId = ReadFixtureIds.OwnerAEquipmentFermenter,
                Role = "Ferment",
                NameSnapshot = "Old saved fermenter",
                CapacityMl = 40000m,
                FermentationMaxMl = 30000m,
                CreatedAt = baseTime,
                PlanRevisionId = BrewPlanFixtureIds.Revision4,
            },
            new()
            {
                Id = BrewPlanResourcesFixtureIds.Equipment5,
                UserId = ReadFixtureIds.OwnerA,
                BrewPlanId = BrewPlanFixtureIds.Plan3,
                EquipmentId = ReadFixtureIds.OwnerAEquipmentArchivedKettle,
                Role = "Boil",
                NameSnapshot = "Saved archived-source kettle",
                CapacityMl = 0m,
                WorkingMinMl = 0m,
                WorkingMaxMl = 0m,
                Watts = null,
                HeatingCPerSecond = 0m,
                BoilOffMlPerHour = 0m,
                CreatedAt = baseTime,
                PlanRevisionId = BrewPlanFixtureIds.Revision5,
            },
            new()
            {
                Id = BrewPlanResourcesFixtureIds.Equipment6,
                UserId = ReadFixtureIds.OwnerA,
                BrewPlanId = BrewPlanFixtureIds.Plan7,
                EquipmentId = ReadFixtureIds.OwnerAEquipmentKettleUnknown,
                Role = "Boil",
                NameSnapshot = "Saved archived-plan kettle",
                CreatedAt = baseTime,
                PlanRevisionId = BrewPlanFixtureIds.Revision9,
            },
            new()
            {
                Id = BrewPlanResourcesFixtureIds.Equipment7,
                UserId = ReadFixtureIds.OwnerB,
                BrewPlanId = BrewPlanFixtureIds.Plan8,
                EquipmentId = ReadFixtureIds.OwnerBEquipmentKettleA,
                Role = "Boil",
                NameSnapshot = "Saved Owner B kettle",
                CapacityMl = 22000m,
                Watts = 1800,
                CreatedAt = baseTime,
                PlanRevisionId = BrewPlanFixtureIds.Revision10,
            },
            new()
            {
                Id = BrewPlanResourcesFixtureIds.Equipment8,
                UserId = ReadFixtureIds.OwnerA,
                BrewPlanId = BrewPlanFixtureIds.Plan2,
                EquipmentId = ReadFixtureIds.OwnerAEquipmentKettleUnknown,
                Role = "Boil",
                NameSnapshot = "Saved unknown kettle",
                CreatedAt = baseTime,
                PlanRevisionId = BrewPlanFixtureIds.Revision3,
            },
        ];

    public static IReadOnlyList<WaterProfileRow> CreateWaterProfiles() =>
        [
            new()
            {
                Id = BrewPlanResourcesFixtureIds.WaterProfile1,
                UserId = ReadFixtureIds.OwnerA,
                Name = "Current archived source",
                CaPpm = 90m,
                MgPpm = 9m,
                NaPpm = 11m,
                ClPpm = 12m,
                So4Ppm = 13m,
                Hco3Ppm = 14m,
                Ph = 7.8m,
                SourceDocumentVersionId = null,
                Notes = "Current profile differs from saved water",
                CreatedAt = new(2026, 10, 12, 7, 0, 0, TimeSpan.Zero),
                UpdatedAt = new(2026, 10, 14, 7, 0, 0, TimeSpan.Zero),
                ConcurrencyVersion = 1,
                ArchivedAt = new(2026, 10, 15, 8, 0, 0, TimeSpan.Zero),
            },
            new()
            {
                Id = BrewPlanResourcesFixtureIds.WaterProfile2,
                UserId = ReadFixtureIds.OwnerB,
                Name = "Current Owner B source",
                CaPpm = 88m,
                MgPpm = 8m,
                NaPpm = 10m,
                ClPpm = 11m,
                So4Ppm = 12m,
                Hco3Ppm = 13m,
                Ph = 7.6m,
                SourceDocumentVersionId = null,
                Notes = null,
                CreatedAt = new(2026, 10, 12, 7, 0, 0, TimeSpan.Zero),
                UpdatedAt = new(2026, 10, 14, 7, 0, 0, TimeSpan.Zero),
                ConcurrencyVersion = 1,
                ArchivedAt = null,
            },
        ];

    public static IReadOnlyList<BrewPlanWaterRow> CreateWaterGroups() =>
        [
            new()
            {
                Id = BrewPlanResourcesFixtureIds.WaterGroup1,
                UserId = ReadFixtureIds.OwnerA,
                BrewPlanId = BrewPlanFixtureIds.Plan2,
                PlanRevisionId = BrewPlanFixtureIds.Revision2,
                Kind = "Mash",
                WaterProfileId = BrewPlanResourcesFixtureIds.WaterProfile1,
                SourceName = "Saved old mash water",
                VolumeMl = 10000m,
                SourceCaPpm = 11.111111m,
                SourcePh = 7.1m,
                TreatmentState = "NotCalculated",
                CreatedAt = baseTime,
            },
            new()
            {
                Id = BrewPlanResourcesFixtureIds.WaterGroup2,
                UserId = ReadFixtureIds.OwnerA,
                BrewPlanId = BrewPlanFixtureIds.Plan2,
                PlanRevisionId = BrewPlanFixtureIds.Revision3,
                Kind = "Mash",
                WaterProfileId = BrewPlanResourcesFixtureIds.WaterProfile1,
                SourceName = "Saved current mash source",
                VolumeMl = 18000.125m,
                SourceCaPpm = 12.345678m,
                SourceMgPpm = 0m,
                SourceNaPpm = 3.25m,
                SourceClPpm = 4.5m,
                SourceSo4Ppm = null,
                SourceHco3Ppm = 15.75m,
                SourcePh = 6.75m,
                TargetCaMinPpm = 40.125m,
                TargetCaMaxPpm = 60.875m,
                TargetMgMinPpm = 5m,
                TargetMgMaxPpm = 15m,
                TargetNaMinPpm = null,
                TargetNaMaxPpm = null,
                TargetClMinPpm = 25m,
                TargetClMaxPpm = 45m,
                TargetSo4MinPpm = null,
                TargetSo4MaxPpm = 100m,
                TargetHco3MinPpm = null,
                TargetHco3MaxPpm = null,
                PredictedCaPpm = 50.5m,
                PredictedMgPpm = 10m,
                PredictedNaPpm = 3.25m,
                PredictedClPpm = 35m,
                PredictedSo4Ppm = 70.75m,
                PredictedHco3Ppm = 15.75m,
                TreatmentState = "Calculated",
                CalculationMethod = "saved-fixture-v1",
                Notes = "Saved treatment only",
                CreatedAt = baseTime,
            },
            new()
            {
                Id = BrewPlanResourcesFixtureIds.WaterGroup3,
                UserId = ReadFixtureIds.OwnerA,
                BrewPlanId = BrewPlanFixtureIds.Plan2,
                PlanRevisionId = BrewPlanFixtureIds.Revision3,
                Kind = "Sparge",
                SourceName = null,
                VolumeMl = 9000m,
                TargetCaMinPpm = 0m,
                TargetCaMaxPpm = 0m,
                TreatmentState = "UnknownSource",
                CreatedAt = baseTime,
            },
            new()
            {
                Id = BrewPlanResourcesFixtureIds.WaterGroup4,
                UserId = ReadFixtureIds.OwnerA,
                BrewPlanId = BrewPlanFixtureIds.Plan3,
                PlanRevisionId = BrewPlanFixtureIds.Revision4,
                Kind = "Mash",
                WaterProfileId = BrewPlanResourcesFixtureIds.WaterProfile1,
                SourceName = "Saved old frozen source",
                VolumeMl = 12000m,
                TreatmentState = "NotCalculated",
                CreatedAt = baseTime,
            },
            new()
            {
                Id = BrewPlanResourcesFixtureIds.WaterGroup5,
                UserId = ReadFixtureIds.OwnerA,
                BrewPlanId = BrewPlanFixtureIds.Plan3,
                PlanRevisionId = BrewPlanFixtureIds.Revision5,
                Kind = "Mash",
                WaterProfileId = BrewPlanResourcesFixtureIds.WaterProfile1,
                SourceName = "Saved frozen source",
                VolumeMl = 15000m,
                SourceCaPpm = 0m,
                SourceMgPpm = 0m,
                SourceNaPpm = 0m,
                SourceClPpm = 0m,
                SourceSo4Ppm = 0m,
                SourceHco3Ppm = 0m,
                TargetCaMinPpm = 0m,
                TargetCaMaxPpm = 0m,
                PredictedCaPpm = 0m,
                PredictedMgPpm = 0m,
                PredictedNaPpm = 0m,
                PredictedClPpm = 0m,
                PredictedSo4Ppm = 0m,
                PredictedHco3Ppm = 0m,
                TreatmentState = "Calculated",
                CalculationMethod = "saved-zero-fixture",
                CreatedAt = baseTime,
            },
            new()
            {
                Id = BrewPlanResourcesFixtureIds.WaterGroup6,
                UserId = ReadFixtureIds.OwnerA,
                BrewPlanId = BrewPlanFixtureIds.Plan7,
                PlanRevisionId = BrewPlanFixtureIds.Revision9,
                Kind = "Sparge",
                WaterProfileId = BrewPlanResourcesFixtureIds.WaterProfile1,
                SourceName = "Saved archived plan source",
                VolumeMl = null,
                TargetCaMinPpm = 10m,
                TargetCaMaxPpm = null,
                TreatmentState = "Incomplete",
                CreatedAt = baseTime,
            },
            new()
            {
                Id = BrewPlanResourcesFixtureIds.WaterGroup7,
                UserId = ReadFixtureIds.OwnerB,
                BrewPlanId = BrewPlanFixtureIds.Plan8,
                PlanRevisionId = BrewPlanFixtureIds.Revision10,
                Kind = "Mash",
                WaterProfileId = BrewPlanResourcesFixtureIds.WaterProfile2,
                SourceName = "Saved Owner B source",
                VolumeMl = 7777.777777m,
                SourceCaPpm = 77.777777m,
                TreatmentState = "NotCalculated",
                CreatedAt = baseTime,
            },
            new()
            {
                Id = BrewPlanResourcesFixtureIds.WaterGroup8,
                UserId = ReadFixtureIds.OwnerA,
                BrewPlanId = BrewPlanFixtureIds.Plan3,
                PlanRevisionId = BrewPlanFixtureIds.Revision5,
                Kind = "Sparge",
                VolumeMl = 0m,
                SourceCaPpm = 0m,
                SourceMgPpm = 0m,
                SourceNaPpm = 0m,
                SourceClPpm = 0m,
                SourceSo4Ppm = 0m,
                SourceHco3Ppm = 0m,
                TreatmentState = "NotCalculated",
                CreatedAt = baseTime,
            },
        ];

    public static IReadOnlyList<BrewPlanIngredientRow> CreateIngredients() =>
        [
            new()
            {
                Id = BrewPlanResourcesFixtureIds.Ingredient1,
                UserId = ReadFixtureIds.OwnerA,
                BrewPlanId = BrewPlanFixtureIds.Plan2,
                PlanRevisionId = BrewPlanFixtureIds.Revision2,
                SourceRecipeVersionId = ReadFixtureIds.OwnerARecipeVersion,
                OriginalName = "Saved old calcium chloride",
                Amount = 2.25m,
                Unit = "g",
                IngredientKind = "WaterAddition",
                PropertyBasis = "Explicit",
                StockMode = "AssumedAvailable",
                Position = 10,
                Stage = "Mash",
                CreatedAt = baseTime,
            },
            new()
            {
                Id = BrewPlanResourcesFixtureIds.Ingredient2,
                UserId = ReadFixtureIds.OwnerA,
                BrewPlanId = BrewPlanFixtureIds.Plan2,
                PlanRevisionId = BrewPlanFixtureIds.Revision3,
                SourceRecipeVersionId = ReadFixtureIds.OwnerARecipeVersion,
                OriginalName = "Saved calcium chloride solution",
                Amount = 3.125m,
                Unit = "g",
                IngredientKind = "WaterAddition",
                ManufacturerName = "Saved treatment supplier",
                Form = "Liquid",
                ConcentrationPercent = 20m,
                ConcentrationBasis = "MassFraction",
                DensityGPerMl = 1.125m,
                PropertyBasis = "Explicit",
                StockMode = "AssumedAvailable",
                Position = 10,
                Stage = "Mash",
                CreatedAt = baseTime,
            },
            new()
            {
                Id = BrewPlanResourcesFixtureIds.Ingredient3,
                UserId = ReadFixtureIds.OwnerA,
                BrewPlanId = BrewPlanFixtureIds.Plan2,
                PlanRevisionId = BrewPlanFixtureIds.Revision3,
                SourceRecipeVersionId = ReadFixtureIds.OwnerARecipeVersion,
                OriginalName = "Saved lactic acid",
                Amount = 1.234567m,
                Unit = "ml",
                IngredientKind = "WaterAddition",
                ManufacturerName = "Saved treatment supplier",
                Form = "Liquid",
                ConcentrationPercent = 80m,
                ConcentrationBasis = "MassFraction",
                DensityGPerMl = 1.21m,
                PropertyBasis = "Explicit",
                StockMode = "AssumedAvailable",
                Position = 10,
                Stage = "WaterTreatment",
                CreatedAt = baseTime,
            },
            new()
            {
                Id = BrewPlanResourcesFixtureIds.Ingredient4,
                UserId = ReadFixtureIds.OwnerA,
                BrewPlanId = BrewPlanFixtureIds.Plan3,
                PlanRevisionId = BrewPlanFixtureIds.Revision5,
                SourceRecipeVersionId = ReadFixtureIds.OwnerARecipeVersion,
                OriginalName = "Saved frozen treatment",
                Amount = 0.125m,
                Unit = "g",
                IngredientKind = "WaterAddition",
                PropertyBasis = "Explicit",
                StockMode = "AssumedAvailable",
                Position = 10,
                Stage = "Mash",
                CreatedAt = baseTime,
            },
            new()
            {
                Id = BrewPlanResourcesFixtureIds.Ingredient5,
                UserId = ReadFixtureIds.OwnerB,
                BrewPlanId = BrewPlanFixtureIds.Plan8,
                PlanRevisionId = BrewPlanFixtureIds.Revision10,
                SourceRecipeVersionId = ReadFixtureIds.OwnerBRecipeVersion,
                OriginalName = "Saved Owner B treatment",
                Amount = 0.625m,
                Unit = "g",
                IngredientKind = "WaterAddition",
                PropertyBasis = "Explicit",
                StockMode = "AssumedAvailable",
                Position = 10,
                Stage = "Mash",
                CreatedAt = baseTime,
            },
        ];

    public static IReadOnlyList<BrewPlanWaterAdditionRow> CreateWaterAdditions() =>
        [
            new()
            {
                Id = BrewPlanResourcesFixtureIds.Addition1,
                UserId = ReadFixtureIds.OwnerA,
                BrewPlanId = BrewPlanFixtureIds.Plan2,
                PlanRevisionId = BrewPlanFixtureIds.Revision2,
                WaterGroupId = BrewPlanResourcesFixtureIds.WaterGroup1,
                IngredientId = BrewPlanResourcesFixtureIds.Ingredient1,
                CreatedAt = baseTime,
            },
            new()
            {
                Id = BrewPlanResourcesFixtureIds.Addition2,
                UserId = ReadFixtureIds.OwnerA,
                BrewPlanId = BrewPlanFixtureIds.Plan2,
                PlanRevisionId = BrewPlanFixtureIds.Revision3,
                WaterGroupId = BrewPlanResourcesFixtureIds.WaterGroup2,
                IngredientId = BrewPlanResourcesFixtureIds.Ingredient2,
                CreatedAt = baseTime,
            },
            new()
            {
                Id = BrewPlanResourcesFixtureIds.Addition3,
                UserId = ReadFixtureIds.OwnerA,
                BrewPlanId = BrewPlanFixtureIds.Plan2,
                PlanRevisionId = BrewPlanFixtureIds.Revision3,
                WaterGroupId = BrewPlanResourcesFixtureIds.WaterGroup3,
                IngredientId = BrewPlanResourcesFixtureIds.Ingredient3,
                CreatedAt = baseTime,
            },
            new()
            {
                Id = BrewPlanResourcesFixtureIds.Addition4,
                UserId = ReadFixtureIds.OwnerA,
                BrewPlanId = BrewPlanFixtureIds.Plan3,
                PlanRevisionId = BrewPlanFixtureIds.Revision5,
                WaterGroupId = BrewPlanResourcesFixtureIds.WaterGroup5,
                IngredientId = BrewPlanResourcesFixtureIds.Ingredient4,
                CreatedAt = baseTime,
            },
            new()
            {
                Id = BrewPlanResourcesFixtureIds.Addition5,
                UserId = ReadFixtureIds.OwnerB,
                BrewPlanId = BrewPlanFixtureIds.Plan8,
                PlanRevisionId = BrewPlanFixtureIds.Revision10,
                WaterGroupId = BrewPlanResourcesFixtureIds.WaterGroup7,
                IngredientId = BrewPlanResourcesFixtureIds.Ingredient5,
                CreatedAt = baseTime,
            },
        ];

    public static string EncodeEquipment(BrewPlanEquipmentRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return DeterministicRowEncoder.EncodeRow(
            row.Id,
            row.UserId,
            row.BrewPlanId,
            row.EquipmentId,
            row.PowerId,
            row.Role,
            row.NameSnapshot,
            row.CapacityMl,
            row.WorkingMinMl,
            row.WorkingMaxMl,
            row.FermentationMaxMl,
            row.Watts,
            row.HeatingCPerSecond,
            row.BoilOffMlPerHour,
            row.CreatedAt,
            row.PlanRevisionId
        );
    }

    public static string EncodeWaterProfile(WaterProfileRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return DeterministicRowEncoder.EncodeRow(
            row.Id,
            row.UserId,
            row.Name,
            row.CaPpm,
            row.MgPpm,
            row.NaPpm,
            row.ClPpm,
            row.So4Ppm,
            row.Hco3Ppm,
            row.Ph,
            row.SourceDocumentVersionId,
            row.Notes,
            row.CreatedAt,
            row.UpdatedAt,
            row.ConcurrencyVersion,
            row.ArchivedAt
        );
    }

    public static string EncodeWaterGroup(BrewPlanWaterRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return DeterministicRowEncoder.EncodeRow(
            row.Id,
            row.UserId,
            row.BrewPlanId,
            row.Kind,
            row.WaterProfileId,
            row.SourceName,
            row.VolumeMl,
            row.SourceCaPpm,
            row.SourceMgPpm,
            row.SourceNaPpm,
            row.SourceClPpm,
            row.SourceSo4Ppm,
            row.SourceHco3Ppm,
            row.SourcePh,
            row.TargetCaMinPpm,
            row.TargetCaMaxPpm,
            row.TargetMgMinPpm,
            row.TargetMgMaxPpm,
            row.TargetNaMinPpm,
            row.TargetNaMaxPpm,
            row.TargetClMinPpm,
            row.TargetClMaxPpm,
            row.TargetSo4MinPpm,
            row.TargetSo4MaxPpm,
            row.TargetHco3MinPpm,
            row.TargetHco3MaxPpm,
            row.PredictedCaPpm,
            row.PredictedMgPpm,
            row.PredictedNaPpm,
            row.PredictedClPpm,
            row.PredictedSo4Ppm,
            row.PredictedHco3Ppm,
            row.TreatmentState,
            row.CalculationMethod,
            row.Notes,
            row.CreatedAt,
            row.PlanRevisionId
        );
    }

    public static string EncodeWaterAddition(BrewPlanWaterAdditionRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return DeterministicRowEncoder.EncodeRow(
            row.Id,
            row.UserId,
            row.BrewPlanId,
            row.WaterGroupId,
            row.IngredientId,
            row.CreatedAt,
            row.PlanRevisionId
        );
    }

    public static IReadOnlyList<ReadTableManifest> ComputeAdditionalTableManifests()
    {
        var manifests = new List<ReadTableManifest>
        {
            ComputeManifest("brew_plan_equipment", CreateEquipment(), EncodeEquipment),
            ComputeManifest("water_profile", CreateWaterProfiles(), EncodeWaterProfile),
            ComputeManifest("brew_plan_water", CreateWaterGroups(), EncodeWaterGroup),
            ComputeManifest(
                "brew_plan_ingredient",
                CreateIngredients(),
                BrewPlanReadFixtureData.EncodeBrewPlanIngredient
            ),
            ComputeManifest(
                "brew_plan_water_addition",
                CreateWaterAdditions(),
                EncodeWaterAddition
            ),
        };
        return manifests.OrderBy(item => item.TableName, StringComparer.Ordinal).ToArray();
    }

    private static ReadTableManifest ComputeManifest<TRow>(
        string tableName,
        IReadOnlyList<TRow> rows,
        Func<TRow, string> encode
    )
        where TRow : class
    {
        var payload = string.Join(
            "\n",
            rows.OrderBy(row => GetId(row).ToString("D"), StringComparer.Ordinal).Select(encode)
        );
        var hash = Convert
            .ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload)))
            .ToLowerInvariant();
        return new ReadTableManifest(tableName, rows.Count, hash);
    }

    private static Guid GetId<TRow>(TRow row)
        where TRow : class =>
        row switch
        {
            BrewPlanEquipmentRow equipment => equipment.Id,
            WaterProfileRow profile => profile.Id,
            BrewPlanWaterRow water => water.Id,
            BrewPlanIngredientRow ingredient => ingredient.Id,
            BrewPlanWaterAdditionRow addition => addition.Id,
            _ => throw new ArgumentException("Unsupported resource fixture row", nameof(row)),
        };
}
