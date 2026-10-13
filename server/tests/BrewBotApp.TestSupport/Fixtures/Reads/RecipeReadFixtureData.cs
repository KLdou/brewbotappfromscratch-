using System.Text.Json;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using Npgsql;

namespace BrewBotApp.TestSupport.Fixtures.Reads;

public static class RecipeReadFixtureData
{
    private static readonly DateTimeOffset baseTime = new(2026, 10, 11, 12, 0, 0, TimeSpan.Zero);

    public static IReadOnlyList<BeerStyleRow> CreateBeerStyles() =>
        [
            new()
            {
                Id = ReadFixtureIds.BohemianPilsnerStyle,
                Standard = "BJCP",
                StandardVersion = "2021",
                DatasetRevision = "2021-v1",
                Code = "3B",
                Name = "Czech Premium Pale Lager",
                Description = "Rich, characterful, pale Czech lager.",
                OgBrixMin = 11.3m,
                OgBrixMax = 14.1m,
                FgBrixMin = 3.2m,
                FgBrixMax = 4.8m,
                AbvPercentMin = 4.2m,
                AbvPercentMax = 5.8m,
                IbuMin = 30m,
                IbuMax = 45m,
                ColorEbcMin = 6.9m,
                ColorEbcMax = 11.8m,
                IsActive = true,
                CreatedAt = baseTime,
            },
            new()
            {
                Id = ReadFixtureIds.AmericanIpaStyle,
                Standard = "BJCP",
                StandardVersion = "2021",
                DatasetRevision = "2021-v1",
                Code = "21A",
                Name = "American IPA",
                Description = "A decidedly hoppy and bitter, moderately strong American pale ale.",
                OgBrixMin = 14.0m,
                OgBrixMax = 17.5m,
                FgBrixMin = 2.5m,
                FgBrixMax = 4.0m,
                AbvPercentMin = 5.5m,
                AbvPercentMax = 7.5m,
                IbuMin = 40m,
                IbuMax = 70m,
                ColorEbcMin = 11.8m,
                ColorEbcMax = 27.6m,
                IsActive = false,
                CreatedAt = baseTime,
            },
        ];

    public static IReadOnlyList<RecipeRow> CreateRecipes() =>
        [
            new()
            {
                Id = ReadFixtureIds.OwnerARecipe,
                UserId = ReadFixtureIds.OwnerA,
                CurrentVersionId = ReadFixtureIds.OwnerARecipeVersion,
                Name = "Owner A Bohemian Pilsner",
                State = "Saved",
                Visibility = "Private",
                InternalNotes = "Owner A secret internal notes",
                PublicNotes = "Classic Bohemian Pilsner",
                CreatedAt = baseTime.AddHours(-10),
                UpdatedAt = baseTime.AddHours(-1),
                ConcurrencyVersion = 1,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAArchivedRecipe,
                UserId = ReadFixtureIds.OwnerA,
                CurrentVersionId = ReadFixtureIds.OwnerAArchivedRecipeVersion,
                Name = "Owner A Archived Recipe",
                State = "Saved",
                Visibility = "Private",
                ArchivedAt = baseTime.AddDays(-2),
                CreatedAt = baseTime.AddDays(-5),
                UpdatedAt = baseTime.AddDays(-2),
                ConcurrencyVersion = 1,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAProposedRecipe,
                UserId = ReadFixtureIds.OwnerA,
                CurrentVersionId = null,
                Name = "Owner A Proposed Recipe",
                State = "Proposed",
                Visibility = "Private",
                CreatedAt = baseTime.AddHours(-5),
                UpdatedAt = baseTime.AddHours(-5),
                ConcurrencyVersion = 1,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerATiedTimeRecipe1,
                UserId = ReadFixtureIds.OwnerA,
                CurrentVersionId = ReadFixtureIds.OwnerATiedTimeVersion1,
                Name = "Owner A Tied Time 1",
                State = "Saved",
                Visibility = "Private",
                CreatedAt = baseTime.AddHours(-3),
                UpdatedAt = baseTime.AddMinutes(-30),
                ConcurrencyVersion = 1,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerATiedTimeRecipe2,
                UserId = ReadFixtureIds.OwnerA,
                CurrentVersionId = ReadFixtureIds.OwnerATiedTimeVersion2,
                Name = "Owner A Tied Time 2",
                State = "Saved",
                Visibility = "Private",
                CreatedAt = baseTime.AddHours(-3),
                UpdatedAt = baseTime.AddMinutes(-30),
                ConcurrencyVersion = 1,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAPunctuationRecipe,
                UserId = ReadFixtureIds.OwnerA,
                CurrentVersionId = ReadFixtureIds.OwnerAPunctuationVersion,
                Name = "100% Brewed! The_Special_Pilsner \\ Edition",
                State = "Saved",
                Visibility = "Private",
                CreatedAt = baseTime.AddHours(-2),
                UpdatedAt = baseTime.AddMinutes(-20),
                ConcurrencyVersion = 1,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAUnknownTargetsRecipe,
                UserId = ReadFixtureIds.OwnerA,
                CurrentVersionId = ReadFixtureIds.OwnerAUnknownTargetsVersion,
                Name = "Owner A Unknown Targets Recipe",
                State = "Saved",
                Visibility = "Private",
                CreatedAt = baseTime.AddHours(-2),
                UpdatedAt = baseTime.AddMinutes(-10),
                ConcurrencyVersion = 1,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerACorruptedCurrentRecipe,
                UserId = ReadFixtureIds.OwnerA,
                CurrentVersionId = ReadFixtureIds.OwnerACorruptedCandidateVersion,
                Name = "Owner A Corrupted Current Recipe",
                State = "Saved",
                Visibility = "Private",
                CreatedAt = baseTime.AddHours(-2),
                UpdatedAt = baseTime.AddMinutes(-5),
                ConcurrencyVersion = 1,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerBRecipe,
                UserId = ReadFixtureIds.OwnerB,
                CurrentVersionId = ReadFixtureIds.OwnerBRecipeVersion,
                Name = "Owner B House Ale",
                State = "Saved",
                Visibility = "Public",
                CreatedAt = baseTime.AddHours(-8),
                UpdatedAt = baseTime.AddHours(-2),
                ConcurrencyVersion = 1,
            },
        ];

    public static IReadOnlyList<RecipeVersionRow> CreateRecipeVersions() =>
        [
            new()
            {
                Id = ReadFixtureIds.OwnerAOlderAcceptedVersion,
                UserId = ReadFixtureIds.OwnerA,
                RecipeId = ReadFixtureIds.OwnerARecipe,
                RevisionNumber = 1,
                NameSnapshot = "Owner A Bohemian Pilsner v1",
                BeerStyleId = ReadFixtureIds.BohemianPilsnerStyle,
                TargetVolumeMl = 20000m,
                TargetVolumeBasis = "Packaged",
                TargetOgBrix = 12.0m,
                TargetFgBrix = 3.0m,
                TargetAbvPercent = 4.8m,
                TargetIbu = 38m,
                TargetColorEbc = 8.5m,
                EfficiencyPercent = 75m,
                EfficiencyBasis = "MashExtraction",
                SourceKind = "Manual",
                SourceName = "Old Notes",
                ProposalOperationId = ReadFixtureData.OwnerAOperationId,
                AcceptedAt = baseTime.AddHours(-8),
                CreatedAt = baseTime.AddHours(-10),
            },
            new()
            {
                Id = ReadFixtureIds.OwnerARecipeVersion,
                UserId = ReadFixtureIds.OwnerA,
                RecipeId = ReadFixtureIds.OwnerARecipe,
                RevisionNumber = 2,
                ParentVersionId = ReadFixtureIds.OwnerAOlderAcceptedVersion,
                NameSnapshot = "Owner A Bohemian Pilsner v2",
                BeerStyleId = ReadFixtureIds.BohemianPilsnerStyle,
                TargetVolumeMl = 20000m,
                TargetVolumeBasis = "Packaged",
                TargetOgBrix = 12.0m,
                TargetFgBrix = 3.0m,
                TargetAbvPercent = 4.8m,
                TargetIbu = 38m,
                TargetColorEbc = 8.5m,
                EfficiencyPercent = 75m,
                EfficiencyBasis = "MashExtraction",
                SourceKind = "Manual",
                SourceName = "Traditional Czech Recipe",
                SourceAuthor = "Brewmaster",
                SourceUrl = "https://example.com/pils",
                SourceFormat = "BeerXML",
                ProposalOperationId = ReadFixtureData.OwnerAOperationId,
                AcceptedAt = baseTime.AddHours(-1),
                CreatedAt = baseTime.AddHours(-4),
            },
            new()
            {
                Id = ReadFixtureIds.OwnerANewerCandidateVersion,
                UserId = ReadFixtureIds.OwnerA,
                RecipeId = ReadFixtureIds.OwnerARecipe,
                RevisionNumber = 3,
                ParentVersionId = ReadFixtureIds.OwnerARecipeVersion,
                NameSnapshot = "Owner A Bohemian Pilsner v3 Candidate",
                BeerStyleId = ReadFixtureIds.BohemianPilsnerStyle,
                SourceKind = "Manual",
                ProposalOperationId = ReadFixtureData.OwnerAOperationId,
                AcceptedAt = null,
                CreatedAt = baseTime.AddMinutes(-10),
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAArchivedRecipeVersion,
                UserId = ReadFixtureIds.OwnerA,
                RecipeId = ReadFixtureIds.OwnerAArchivedRecipe,
                RevisionNumber = 1,
                NameSnapshot = "Owner A Archived Recipe v1",
                SourceKind = "Manual",
                ProposalOperationId = ReadFixtureData.OwnerAOperationId,
                AcceptedAt = baseTime.AddDays(-3),
                CreatedAt = baseTime.AddDays(-5),
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAProposedRecipeVersion,
                UserId = ReadFixtureIds.OwnerA,
                RecipeId = ReadFixtureIds.OwnerAProposedRecipe,
                RevisionNumber = 1,
                NameSnapshot = "Owner A Proposed Recipe v1",
                SourceKind = "Manual",
                ProposalOperationId = ReadFixtureData.OwnerAOperationId,
                AcceptedAt = null,
                CreatedAt = baseTime.AddHours(-5),
            },
            new()
            {
                Id = ReadFixtureIds.OwnerATiedTimeVersion1,
                UserId = ReadFixtureIds.OwnerA,
                RecipeId = ReadFixtureIds.OwnerATiedTimeRecipe1,
                RevisionNumber = 1,
                NameSnapshot = "Owner A Tied Time 1 v1",
                SourceKind = "Manual",
                ProposalOperationId = ReadFixtureData.OwnerAOperationId,
                AcceptedAt = baseTime.AddMinutes(-30),
                CreatedAt = baseTime.AddHours(-3),
            },
            new()
            {
                Id = ReadFixtureIds.OwnerATiedTimeVersion2,
                UserId = ReadFixtureIds.OwnerA,
                RecipeId = ReadFixtureIds.OwnerATiedTimeRecipe2,
                RevisionNumber = 1,
                NameSnapshot = "Owner A Tied Time 2 v1",
                SourceKind = "Manual",
                ProposalOperationId = ReadFixtureData.OwnerAOperationId,
                AcceptedAt = baseTime.AddMinutes(-30),
                CreatedAt = baseTime.AddHours(-3),
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAPunctuationVersion,
                UserId = ReadFixtureIds.OwnerA,
                RecipeId = ReadFixtureIds.OwnerAPunctuationRecipe,
                RevisionNumber = 1,
                NameSnapshot = "100% Brewed! The_Special_Pilsner v1",
                SourceKind = "Manual",
                ProposalOperationId = ReadFixtureData.OwnerAOperationId,
                AcceptedAt = baseTime.AddMinutes(-20),
                CreatedAt = baseTime.AddHours(-2),
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAUnknownTargetsVersion,
                UserId = ReadFixtureIds.OwnerA,
                RecipeId = ReadFixtureIds.OwnerAUnknownTargetsRecipe,
                RevisionNumber = 1,
                NameSnapshot = "Owner A Unknown Targets Recipe v1",
                SourceKind = "Manual",
                ProposalOperationId = ReadFixtureData.OwnerAOperationId,
                AcceptedAt = baseTime.AddMinutes(-10),
                CreatedAt = baseTime.AddHours(-2),
            },
            new()
            {
                Id = ReadFixtureIds.OwnerACorruptedCandidateVersion,
                UserId = ReadFixtureIds.OwnerA,
                RecipeId = ReadFixtureIds.OwnerACorruptedCurrentRecipe,
                RevisionNumber = 1,
                NameSnapshot = "Owner A Corrupted Candidate v1",
                SourceKind = "Manual",
                ProposalOperationId = ReadFixtureData.OwnerAOperationId,
                AcceptedAt = null,
                CreatedAt = baseTime.AddHours(-2),
            },
            new()
            {
                Id = ReadFixtureIds.OwnerBRecipeVersion,
                UserId = ReadFixtureIds.OwnerB,
                RecipeId = ReadFixtureIds.OwnerBRecipe,
                RevisionNumber = 1,
                NameSnapshot = "Owner B House Ale v1",
                BeerStyleId = ReadFixtureIds.AmericanIpaStyle,
                TargetVolumeMl = 25000m,
                TargetVolumeBasis = "IntoFermenter",
                TargetOgBrix = 14.5m,
                TargetFgBrix = 3.5m,
                TargetAbvPercent = 6.2m,
                TargetIbu = 55m,
                TargetColorEbc = 15m,
                EfficiencyPercent = 72m,
                EfficiencyBasis = "IntoFermenter",
                SourceKind = "Manual",
                ProposalOperationId = ReadFixtureData.OwnerBOperationId,
                AcceptedAt = baseTime.AddHours(-2),
                CreatedAt = baseTime.AddHours(-8),
            },
        ];

    public static IReadOnlyList<RecipeIngredientRow> CreateRecipeIngredients() =>
        [
            new()
            {
                Id = ReadFixtureIds.OwnerAIngredient1,
                UserId = ReadFixtureIds.OwnerA,
                RecipeVersionId = ReadFixtureIds.OwnerARecipeVersion,
                CanonicalIngredientId = ReadFixtureIds.PilsnerMalt,
                OriginalName = "Moravian Pilsner Malt",
                Amount = 4500.000000m,
                Unit = "g",
                IngredientKind = "Malt",
                ManufacturerName = "Weyermann",
                CountryOfOrigin = "Czech Republic",
                Form = "Grain",
                CropYear = 2025,
                ExtractPercent = 81.000000m,
                ExtractBasis = "DryBasis",
                MoisturePercent = 4.200000m,
                ColorEbc = 3.123456m,
                GrainState = "Milled",
                Position = 1,
                Stage = "Mash",
                Notes = "Floor malted",
                CreatedAt = baseTime.AddHours(-4),
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAIngredient2,
                UserId = ReadFixtureIds.OwnerA,
                RecipeVersionId = ReadFixtureIds.OwnerARecipeVersion,
                CanonicalIngredientId = ReadFixtureIds.SaazHop,
                OriginalName = "Saaz Hop Pellets",
                Amount = 50.000000m,
                Unit = "g",
                IngredientKind = "Adjunct", // intentional mismatch
                ManufacturerName = "Bohemian Hops",
                CountryOfOrigin = "Czech Republic",
                Form = "Pellet",
                CropYear = 2025,
                AlphaAcidPercent = 3.500000m,
                Position = 2,
                Stage = "Boil",
                Notes = "First wort hop",
                CreatedAt = baseTime.AddHours(-4),
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAIngredient3,
                UserId = ReadFixtureIds.OwnerA,
                RecipeVersionId = ReadFixtureIds.OwnerARecipeVersion,
                CanonicalIngredientId = null, // unmapped
                OriginalName = "Czech Sladek Extract",
                Amount = 150.123456m,
                Unit = "ml",
                IngredientKind = "Hop",
                Position = 2, // tied position with OwnerAIngredient2
                Stage = "Boil",
                DensityGPerMl = 1.035789m,
                ConcentrationPercent = 12.345678m,
                ConcentrationBasis = "MassFraction",
                CreatedAt = baseTime.AddHours(-4),
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAIngredient4,
                UserId = ReadFixtureIds.OwnerA,
                RecipeVersionId = ReadFixtureIds.OwnerARecipeVersion,
                CanonicalIngredientId = ReadFixtureIds.InactiveCascadeHop, // inactive canonical
                OriginalName = "Cascade Aroma Pack",
                Amount = 1.000000m,
                Unit = "each",
                IngredientKind = "Hop",
                Position = 4,
                Stage = "Whirlpool",
                Notes = "Whirlpool addition pack",
                CreatedAt = baseTime.AddHours(-4),
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAOlderIngredient,
                UserId = ReadFixtureIds.OwnerA,
                RecipeVersionId = ReadFixtureIds.OwnerAOlderAcceptedVersion,
                CanonicalIngredientId = ReadFixtureIds.PilsnerMalt,
                OriginalName = "Old Pilsner Malt",
                Amount = 4000.000000m,
                Unit = "g",
                IngredientKind = "Malt",
                Position = 1,
                Stage = "Mash",
                CreatedAt = baseTime.AddHours(-10),
            },
            new()
            {
                Id = ReadFixtureIds.OwnerBIngredient,
                UserId = ReadFixtureIds.OwnerB,
                RecipeVersionId = ReadFixtureIds.OwnerBRecipeVersion,
                CanonicalIngredientId = ReadFixtureIds.MagnumHop,
                OriginalName = "Magnum Bittering Hops",
                Amount = 30.000000m,
                Unit = "g",
                IngredientKind = "Hop",
                Position = 1,
                Stage = "Boil",
                AlphaAcidPercent = null, // null recipe AA to prove not filled from stock
                CreatedAt = baseTime.AddHours(-8),
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAUnknownTargetsIngredient,
                UserId = ReadFixtureIds.OwnerA,
                RecipeVersionId = ReadFixtureIds.OwnerAUnknownTargetsVersion,
                CanonicalIngredientId = null,
                OriginalName = "Unmapped Synthetic Mineral",
                Amount = 10.123456m,
                Unit = "g",
                IngredientKind = null, // null declared kind
                Position = 1,
                Stage = "Other",
                CreatedAt = baseTime.AddHours(-3),
            },
        ];

    public static IReadOnlyList<RecipeStepRow> CreateRecipeSteps() =>
        [
            new()
            {
                Id = ReadFixtureIds.OwnerAStep1,
                UserId = ReadFixtureIds.OwnerA,
                RecipeVersionId = ReadFixtureIds.OwnerARecipeVersion,
                ParentStepId = null,
                IngredientId = null,
                Kind = "Heating",
                Position = 1,
                Name = "Mash In",
                Description = "Single infusion mash heating",
                DurationSeconds = 3600,
                RelativeOffsetSeconds = 0,
                TemperatureMinC = 65.000000m,
                TemperatureMaxC = 67.000000m,
                CreatedAt = baseTime.AddHours(-4),
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAStep2,
                UserId = ReadFixtureIds.OwnerA,
                RecipeVersionId = ReadFixtureIds.OwnerARecipeVersion,
                ParentStepId = ReadFixtureIds.OwnerAStep1,
                IngredientId = null,
                Kind = "Wait",
                Position = 1, // tied sibling position
                Name = "Protein Rest",
                Description = "Protein rest pause",
                DurationSeconds = 900,
                RelativeOffsetSeconds = 0,
                TemperatureMinC = 50.000000m,
                TemperatureMaxC = 52.000000m,
                CreatedAt = baseTime.AddHours(-4),
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAStep3,
                UserId = ReadFixtureIds.OwnerA,
                RecipeVersionId = ReadFixtureIds.OwnerARecipeVersion,
                ParentStepId = ReadFixtureIds.OwnerAStep1,
                IngredientId = null,
                Kind = "Timed",
                Position = 1, // tied sibling position with Step 2!
                Name = "Saccharification Rest",
                Description = "Enzymatic conversion step",
                DurationSeconds = 2700,
                RelativeOffsetSeconds = 900,
                TemperatureMinC = 66.000000m,
                TemperatureMaxC = 68.000000m,
                PhMin = 5.200000m,
                PhMax = 5.400000m,
                ExpectedMeasurement = "PH",
                CreatedAt = baseTime.AddHours(-4),
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAStep4,
                UserId = ReadFixtureIds.OwnerA,
                RecipeVersionId = ReadFixtureIds.OwnerARecipeVersion,
                ParentStepId = null,
                IngredientId = ReadFixtureIds.OwnerAIngredient2,
                Kind = "Heating",
                Position = 2,
                Name = "Boil & Hop Addition",
                Description = "Vigorous boil with kettle hop",
                DurationSeconds = 5400,
                RelativeOffsetSeconds = 0,
                TemperatureMinC = 100.000000m,
                TemperatureMaxC = 100.000000m,
                CreatedAt = baseTime.AddHours(-4),
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAOlderStep,
                UserId = ReadFixtureIds.OwnerA,
                RecipeVersionId = ReadFixtureIds.OwnerAOlderAcceptedVersion,
                ParentStepId = null,
                IngredientId = null,
                Kind = "Heating",
                Position = 1,
                Name = "Old Single Infusion Mash",
                Description = "Single temperature mash infusion",
                DurationSeconds = 3600,
                RelativeOffsetSeconds = 0,
                TemperatureMinC = 67.000000m,
                TemperatureMaxC = 67.000000m,
                CreatedAt = baseTime.AddHours(-10),
            },
            new()
            {
                Id = ReadFixtureIds.OwnerBStep,
                UserId = ReadFixtureIds.OwnerB,
                RecipeVersionId = ReadFixtureIds.OwnerBRecipeVersion,
                ParentStepId = null,
                IngredientId = ReadFixtureIds.OwnerBIngredient,
                Kind = "Heating",
                Position = 1,
                Name = "Bittering Boil",
                Description = "Full boil with Magnum addition",
                DurationSeconds = 3600,
                RelativeOffsetSeconds = 0,
                TemperatureMinC = 100.000000m,
                TemperatureMaxC = 100.000000m,
                CreatedAt = baseTime.AddHours(-8),
            },
        ];

    public static string EncodeRecipe(RecipeRow r) =>
        DeterministicRowEncoder.EncodeRow(
            r.Id,
            r.UserId,
            r.Name,
            r.State,
            r.Visibility,
            r.CurrentVersionId,
            r.CopiedFromRecipeId,
            r.InternalNotes,
            r.PublicNotes,
            r.CreatedAt,
            r.UpdatedAt,
            r.ConcurrencyVersion,
            r.ArchivedAt
        );

    public static string EncodeRecipeVersion(RecipeVersionRow rv) =>
        DeterministicRowEncoder.EncodeRow(
            rv.Id,
            rv.UserId,
            rv.RecipeId,
            rv.RevisionNumber,
            rv.ParentVersionId,
            rv.NameSnapshot,
            rv.BeerStyleId,
            rv.TargetVolumeMl,
            rv.TargetVolumeBasis,
            rv.TargetOgBrix,
            rv.TargetFgBrix,
            rv.TargetAbvPercent,
            rv.TargetIbu,
            rv.TargetColorEbc,
            rv.EfficiencyPercent,
            rv.EfficiencyBasis,
            rv.CalculationPolicyId,
            rv.SourceKind,
            rv.SourceUrl,
            rv.SourceName,
            rv.SourceAuthor,
            rv.SourceFormat,
            rv.SourceRaw == null ? null : rv.SourceRaw.RootElement.GetRawText(),
            rv.ProposalOperationId,
            rv.AcceptedAt,
            rv.CreatedAt
        );

    public static string EncodeRecipeIngredient(RecipeIngredientRow ri) =>
        DeterministicRowEncoder.EncodeRow(
            ri.Id,
            ri.UserId,
            ri.RecipeVersionId,
            ri.CanonicalIngredientId,
            ri.OriginalName,
            ri.Amount,
            ri.Unit,
            ri.IngredientKind,
            ri.ManufacturerName,
            ri.CountryOfOrigin,
            ri.Form,
            ri.CropYear,
            ri.AlphaAcidPercent,
            ri.ColorEbc,
            ri.ExtractPercent,
            ri.ExtractBasis,
            ri.MoisturePercent,
            ri.ConcentrationPercent,
            ri.ConcentrationBasis,
            ri.DensityGPerMl,
            ri.GrainState,
            ri.Position,
            ri.Stage,
            ri.Notes,
            ri.CreatedAt
        );

    public static string EncodeRecipeStep(RecipeStepRow rs) =>
        DeterministicRowEncoder.EncodeRow(
            rs.Id,
            rs.UserId,
            rs.RecipeVersionId,
            rs.ParentStepId,
            rs.IngredientId,
            rs.Kind,
            rs.Position,
            rs.Name,
            rs.Description,
            rs.DurationSeconds,
            rs.RelativeOffsetSeconds,
            rs.TemperatureMinC,
            rs.TemperatureMaxC,
            rs.PhMin,
            rs.PhMax,
            rs.ExpectedMeasurement,
            rs.CreatedAt
        );

    public static string EncodeBeerStyle(BeerStyleRow bs) =>
        DeterministicRowEncoder.EncodeRow(
            bs.Id,
            bs.Standard,
            bs.StandardVersion,
            bs.DatasetRevision,
            bs.Code,
            bs.Name,
            bs.Description,
            bs.OgBrixMin,
            bs.OgBrixMax,
            bs.FgBrixMin,
            bs.FgBrixMax,
            bs.AbvPercentMin,
            bs.AbvPercentMax,
            bs.IbuMin,
            bs.IbuMax,
            bs.ColorEbcMin,
            bs.ColorEbcMax,
            bs.CaMinPpm,
            bs.CaMaxPpm,
            bs.MgMinPpm,
            bs.MgMaxPpm,
            bs.NaMinPpm,
            bs.NaMaxPpm,
            bs.ClMinPpm,
            bs.ClMaxPpm,
            bs.So4MinPpm,
            bs.So4MaxPpm,
            bs.Hco3MinPpm,
            bs.Hco3MaxPpm,
            bs.ChlorideSulfatePreference,
            bs.SourceDocumentVersionId,
            bs.IsActive,
            bs.CreatedAt
        );

    public static async Task<IReadOnlyList<string>> ComputeLiveRecipesAsync(
        NpgsqlConnection connection,
        CancellationToken cancellationToken = default
    )
    {
        var rows = new List<string>();
        await using var cmd = new NpgsqlCommand(
            "SELECT \"id\", \"user_id\", \"name\", \"state\", \"visibility\", \"current_version_id\", \"copied_from_recipe_id\", \"internal_notes\", \"public_notes\", \"created_at\", \"updated_at\", \"concurrency_version\", \"archived_at\" FROM \"brew\".\"recipe\"",
            connection
        );
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var id = reader.GetGuid(0);
            var userId = reader.GetGuid(1);
            var name = reader.GetString(2);
            var state = reader.GetString(3);
            var visibility = reader.GetString(4);
            var currentVersionId = reader.IsDBNull(5) ? (Guid?)null : reader.GetGuid(5);
            var copiedFromRecipeId = reader.IsDBNull(6) ? (Guid?)null : reader.GetGuid(6);
            var internalNotes = reader.IsDBNull(7) ? null : reader.GetString(7);
            var publicNotes = reader.IsDBNull(8) ? null : reader.GetString(8);
            var createdAt = reader.GetFieldValue<DateTimeOffset>(9);
            var updatedAt = reader.GetFieldValue<DateTimeOffset>(10);
            var concurrencyVersion = reader.GetInt64(11);
            var archivedAt = reader.IsDBNull(12)
                ? (DateTimeOffset?)null
                : reader.GetFieldValue<DateTimeOffset>(12);
            rows.Add(
                DeterministicRowEncoder.EncodeRow(
                    id,
                    userId,
                    name,
                    state,
                    visibility,
                    currentVersionId,
                    copiedFromRecipeId,
                    internalNotes,
                    publicNotes,
                    createdAt,
                    updatedAt,
                    concurrencyVersion,
                    archivedAt
                )
            );
        }

        return rows;
    }

    public static async Task<IReadOnlyList<string>> ComputeLiveRecipeVersionsAsync(
        NpgsqlConnection connection,
        CancellationToken cancellationToken = default
    )
    {
        var rows = new List<string>();
        await using var cmd = new NpgsqlCommand(
            "SELECT \"id\", \"user_id\", \"recipe_id\", \"revision_number\", \"parent_version_id\", \"name_snapshot\", \"beer_style_id\", \"target_volume_ml\", \"target_volume_basis\", \"target_og_brix\", \"target_fg_brix\", \"target_abv_percent\", \"target_ibu\", \"target_color_ebc\", \"efficiency_percent\", \"efficiency_basis\", \"calculation_policy_id\", \"source_kind\", \"source_url\", \"source_name\", \"source_author\", \"source_format\", \"source_raw\", \"proposal_operation_id\", \"accepted_at\", \"created_at\" FROM \"brew\".\"recipe_version\"",
            connection
        );
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var id = reader.GetGuid(0);
            var userId = reader.GetGuid(1);
            var recipeId = reader.GetGuid(2);
            var rev = reader.GetInt32(3);
            var parentVersionId = reader.IsDBNull(4) ? (Guid?)null : reader.GetGuid(4);
            var nameSnapshot = reader.GetString(5);
            var beerStyleId = reader.IsDBNull(6) ? (Guid?)null : reader.GetGuid(6);
            var targetVolumeMl = reader.IsDBNull(7) ? (decimal?)null : reader.GetDecimal(7);
            var targetVolumeBasis = reader.IsDBNull(8) ? null : reader.GetString(8);
            var targetOgBrix = reader.IsDBNull(9) ? (decimal?)null : reader.GetDecimal(9);
            var targetFgBrix = reader.IsDBNull(10) ? (decimal?)null : reader.GetDecimal(10);
            var targetAbvPercent = reader.IsDBNull(11) ? (decimal?)null : reader.GetDecimal(11);
            var targetIbu = reader.IsDBNull(12) ? (decimal?)null : reader.GetDecimal(12);
            var targetColorEbc = reader.IsDBNull(13) ? (decimal?)null : reader.GetDecimal(13);
            var efficiencyPercent = reader.IsDBNull(14) ? (decimal?)null : reader.GetDecimal(14);
            var efficiencyBasis = reader.IsDBNull(15) ? null : reader.GetString(15);
            var calculationPolicyId = reader.IsDBNull(16) ? (Guid?)null : reader.GetGuid(16);
            var sourceKind = reader.GetString(17);
            var sourceUrl = reader.IsDBNull(18) ? null : reader.GetString(18);
            var sourceName = reader.IsDBNull(19) ? null : reader.GetString(19);
            var sourceAuthor = reader.IsDBNull(20) ? null : reader.GetString(20);
            var sourceFormat = reader.IsDBNull(21) ? null : reader.GetString(21);
            var sourceRaw = reader.IsDBNull(22) ? null : reader.GetString(22);
            var proposalOperationId = reader.GetGuid(23);
            var acceptedAt = reader.IsDBNull(24)
                ? (DateTimeOffset?)null
                : reader.GetFieldValue<DateTimeOffset>(24);
            var createdAt = reader.GetFieldValue<DateTimeOffset>(25);

            rows.Add(
                DeterministicRowEncoder.EncodeRow(
                    id,
                    userId,
                    recipeId,
                    rev,
                    parentVersionId,
                    nameSnapshot,
                    beerStyleId,
                    targetVolumeMl,
                    targetVolumeBasis,
                    targetOgBrix,
                    targetFgBrix,
                    targetAbvPercent,
                    targetIbu,
                    targetColorEbc,
                    efficiencyPercent,
                    efficiencyBasis,
                    calculationPolicyId,
                    sourceKind,
                    sourceUrl,
                    sourceName,
                    sourceAuthor,
                    sourceFormat,
                    sourceRaw,
                    proposalOperationId,
                    acceptedAt,
                    createdAt
                )
            );
        }

        return rows;
    }

    public static async Task<IReadOnlyList<string>> ComputeLiveRecipeIngredientsAsync(
        NpgsqlConnection connection,
        CancellationToken cancellationToken = default
    )
    {
        var rows = new List<string>();
        await using var cmd = new NpgsqlCommand(
            "SELECT \"id\", \"user_id\", \"recipe_version_id\", \"canonical_ingredient_id\", \"original_name\", \"amount\", \"unit\", \"ingredient_kind\", \"manufacturer_name\", \"country_of_origin\", \"form\", \"crop_year\", \"alpha_acid_percent\", \"color_ebc\", \"extract_percent\", \"extract_basis\", \"moisture_percent\", \"concentration_percent\", \"concentration_basis\", \"density_g_per_ml\", \"grain_state\", \"position\", \"stage\", \"notes\", \"created_at\" FROM \"brew\".\"recipe_ingredient\"",
            connection
        );
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var id = reader.GetGuid(0);
            var userId = reader.GetGuid(1);
            var recipeVersionId = reader.GetGuid(2);
            var canonicalIngredientId = reader.IsDBNull(3) ? (Guid?)null : reader.GetGuid(3);
            var originalName = reader.GetString(4);
            var amount = reader.GetDecimal(5);
            var unit = reader.GetString(6);
            var ingredientKind = reader.IsDBNull(7) ? null : reader.GetString(7);
            var manufacturerName = reader.IsDBNull(8) ? null : reader.GetString(8);
            var countryOfOrigin = reader.IsDBNull(9) ? null : reader.GetString(9);
            var form = reader.IsDBNull(10) ? null : reader.GetString(10);
            var cropYear = reader.IsDBNull(11) ? (int?)null : reader.GetInt32(11);
            var alphaAcidPercent = reader.IsDBNull(12) ? (decimal?)null : reader.GetDecimal(12);
            var colorEbc = reader.IsDBNull(13) ? (decimal?)null : reader.GetDecimal(13);
            var extractPercent = reader.IsDBNull(14) ? (decimal?)null : reader.GetDecimal(14);
            var extractBasis = reader.IsDBNull(15) ? null : reader.GetString(15);
            var moisturePercent = reader.IsDBNull(16) ? (decimal?)null : reader.GetDecimal(16);
            var concentrationPercent = reader.IsDBNull(17) ? (decimal?)null : reader.GetDecimal(17);
            var concentrationBasis = reader.IsDBNull(18) ? null : reader.GetString(18);
            var densityGPerMl = reader.IsDBNull(19) ? (decimal?)null : reader.GetDecimal(19);
            var grainState = reader.IsDBNull(20) ? null : reader.GetString(20);
            var position = reader.GetInt32(21);
            var stage = reader.GetString(22);
            var notes = reader.IsDBNull(23) ? null : reader.GetString(23);
            var createdAt = reader.GetFieldValue<DateTimeOffset>(24);

            rows.Add(
                DeterministicRowEncoder.EncodeRow(
                    id,
                    userId,
                    recipeVersionId,
                    canonicalIngredientId,
                    originalName,
                    amount,
                    unit,
                    ingredientKind,
                    manufacturerName,
                    countryOfOrigin,
                    form,
                    cropYear,
                    alphaAcidPercent,
                    colorEbc,
                    extractPercent,
                    extractBasis,
                    moisturePercent,
                    concentrationPercent,
                    concentrationBasis,
                    densityGPerMl,
                    grainState,
                    position,
                    stage,
                    notes,
                    createdAt
                )
            );
        }

        return rows;
    }

    public static async Task<IReadOnlyList<string>> ComputeLiveRecipeStepsAsync(
        NpgsqlConnection connection,
        CancellationToken cancellationToken = default
    )
    {
        var rows = new List<string>();
        await using var cmd = new NpgsqlCommand(
            "SELECT \"id\", \"user_id\", \"recipe_version_id\", \"parent_step_id\", \"ingredient_id\", \"kind\", \"position\", \"name\", \"description\", \"duration_seconds\", \"relative_offset_seconds\", \"temperature_min_c\", \"temperature_max_c\", \"ph_min\", \"ph_max\", \"expected_measurement\", \"created_at\" FROM \"brew\".\"recipe_step\"",
            connection
        );
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var id = reader.GetGuid(0);
            var userId = reader.GetGuid(1);
            var recipeVersionId = reader.GetGuid(2);
            var parentStepId = reader.IsDBNull(3) ? (Guid?)null : reader.GetGuid(3);
            var ingredientId = reader.IsDBNull(4) ? (Guid?)null : reader.GetGuid(4);
            var kind = reader.GetString(5);
            var position = reader.GetInt32(6);
            var name = reader.GetString(7);
            var description = reader.IsDBNull(8) ? null : reader.GetString(8);
            var durationSeconds = reader.IsDBNull(9) ? (int?)null : reader.GetInt32(9);
            var relativeOffsetSeconds = reader.IsDBNull(10) ? (int?)null : reader.GetInt32(10);
            var tempMinC = reader.IsDBNull(11) ? (decimal?)null : reader.GetDecimal(11);
            var tempMaxC = reader.IsDBNull(12) ? (decimal?)null : reader.GetDecimal(12);
            var phMin = reader.IsDBNull(13) ? (decimal?)null : reader.GetDecimal(13);
            var phMax = reader.IsDBNull(14) ? (decimal?)null : reader.GetDecimal(14);
            var expectedMeasurement = reader.IsDBNull(15) ? null : reader.GetString(15);
            var createdAt = reader.GetFieldValue<DateTimeOffset>(16);

            rows.Add(
                DeterministicRowEncoder.EncodeRow(
                    id,
                    userId,
                    recipeVersionId,
                    parentStepId,
                    ingredientId,
                    kind,
                    position,
                    name,
                    description,
                    durationSeconds,
                    relativeOffsetSeconds,
                    tempMinC,
                    tempMaxC,
                    phMin,
                    phMax,
                    expectedMeasurement,
                    createdAt
                )
            );
        }

        return rows;
    }

    public static async Task<IReadOnlyList<string>> ComputeLiveBeerStylesAsync(
        NpgsqlConnection connection,
        CancellationToken cancellationToken = default
    )
    {
        var rows = new List<string>();
        await using var cmd = new NpgsqlCommand(
            "SELECT \"id\", \"standard\", \"standard_version\", \"dataset_revision\", \"code\", \"name\", \"description\", \"og_brix_min\", \"og_brix_max\", \"fg_brix_min\", \"fg_brix_max\", \"abv_percent_min\", \"abv_percent_max\", \"ibu_min\", \"ibu_max\", \"color_ebc_min\", \"color_ebc_max\", \"ca_min_ppm\", \"ca_max_ppm\", \"mg_min_ppm\", \"mg_max_ppm\", \"na_min_ppm\", \"na_max_ppm\", \"cl_min_ppm\", \"cl_max_ppm\", \"so4_min_ppm\", \"so4_max_ppm\", \"hco3_min_ppm\", \"hco3_max_ppm\", \"chloride_sulfate_preference\", \"source_document_version_id\", \"is_active\", \"created_at\" FROM \"brew\".\"beer_style\"",
            connection
        );
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var id = reader.GetGuid(0);
            var standard = reader.GetString(1);
            var standardVersion = reader.GetString(2);
            var datasetRevision = reader.GetString(3);
            var code = reader.GetString(4);
            var name = reader.GetString(5);
            var description = reader.IsDBNull(6) ? null : reader.GetString(6);
            var ogBrixMin = reader.IsDBNull(7) ? (decimal?)null : reader.GetDecimal(7);
            var ogBrixMax = reader.IsDBNull(8) ? (decimal?)null : reader.GetDecimal(8);
            var fgBrixMin = reader.IsDBNull(9) ? (decimal?)null : reader.GetDecimal(9);
            var fgBrixMax = reader.IsDBNull(10) ? (decimal?)null : reader.GetDecimal(10);
            var abvMin = reader.IsDBNull(11) ? (decimal?)null : reader.GetDecimal(11);
            var abvMax = reader.IsDBNull(12) ? (decimal?)null : reader.GetDecimal(12);
            var ibuMin = reader.IsDBNull(13) ? (decimal?)null : reader.GetDecimal(13);
            var ibuMax = reader.IsDBNull(14) ? (decimal?)null : reader.GetDecimal(14);
            var colorMin = reader.IsDBNull(15) ? (decimal?)null : reader.GetDecimal(15);
            var colorMax = reader.IsDBNull(16) ? (decimal?)null : reader.GetDecimal(16);
            var caMin = reader.IsDBNull(17) ? (decimal?)null : reader.GetDecimal(17);
            var caMax = reader.IsDBNull(18) ? (decimal?)null : reader.GetDecimal(18);
            var mgMin = reader.IsDBNull(19) ? (decimal?)null : reader.GetDecimal(19);
            var mgMax = reader.IsDBNull(20) ? (decimal?)null : reader.GetDecimal(20);
            var naMin = reader.IsDBNull(21) ? (decimal?)null : reader.GetDecimal(21);
            var naMax = reader.IsDBNull(22) ? (decimal?)null : reader.GetDecimal(22);
            var clMin = reader.IsDBNull(23) ? (decimal?)null : reader.GetDecimal(23);
            var clMax = reader.IsDBNull(24) ? (decimal?)null : reader.GetDecimal(24);
            var so4Min = reader.IsDBNull(25) ? (decimal?)null : reader.GetDecimal(25);
            var so4Max = reader.IsDBNull(26) ? (decimal?)null : reader.GetDecimal(26);
            var hco3Min = reader.IsDBNull(27) ? (decimal?)null : reader.GetDecimal(27);
            var hco3Max = reader.IsDBNull(28) ? (decimal?)null : reader.GetDecimal(28);
            var pref = reader.IsDBNull(29) ? null : reader.GetString(29);
            var docId = reader.IsDBNull(30) ? (Guid?)null : reader.GetGuid(30);
            var isActive = reader.GetBoolean(31);
            var createdAt = reader.GetFieldValue<DateTimeOffset>(32);

            rows.Add(
                DeterministicRowEncoder.EncodeRow(
                    id,
                    standard,
                    standardVersion,
                    datasetRevision,
                    code,
                    name,
                    description,
                    ogBrixMin,
                    ogBrixMax,
                    fgBrixMin,
                    fgBrixMax,
                    abvMin,
                    abvMax,
                    ibuMin,
                    ibuMax,
                    colorMin,
                    colorMax,
                    caMin,
                    caMax,
                    mgMin,
                    mgMax,
                    naMin,
                    naMax,
                    clMin,
                    clMax,
                    so4Min,
                    so4Max,
                    hco3Min,
                    hco3Max,
                    pref,
                    docId,
                    isActive,
                    createdAt
                )
            );
        }

        return rows;
    }
}
