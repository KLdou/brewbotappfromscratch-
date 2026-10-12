using System.Security.Cryptography;
using System.Text;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.TestSupport.Postgres.Reads;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BrewBotApp.TestSupport.Fixtures.Reads;

public static class ReadFixtureData
{
    private static readonly DateTimeOffset fixedTime = new(2026, 10, 11, 12, 0, 0, TimeSpan.Zero);

    public static readonly Guid OwnerAOperationId = new("00000006-0000-0000-0000-000000000001");
    public static readonly Guid OwnerBOperationId = new("00000006-0000-0000-0000-000000000002");

    public static IReadOnlyList<AppUserRow> CreateUsers() =>
        [
            new()
            {
                Id = ReadFixtureIds.OwnerA,
                DisplayName = "Owner A",
                CreatedAt = fixedTime,
                UpdatedAt = fixedTime,
                ConcurrencyVersion = 1,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerB,
                DisplayName = "Owner B",
                CreatedAt = fixedTime,
                UpdatedAt = fixedTime,
                ConcurrencyVersion = 1,
            },
        ];

    public static IReadOnlyList<DomainOperationRow> CreateOperations() =>
        [
            new()
            {
                Id = OwnerAOperationId,
                UserId = ReadFixtureIds.OwnerA,
                Kind = "FixtureInit",
                IdempotencyKey = "read-fixture-init-a",
                RequestHash = new string('0', 64),
                Status = "Committed",
                CommittedAt = fixedTime,
                CreatedAt = fixedTime,
                UpdatedAt = fixedTime,
                ConcurrencyVersion = 1,
            },
            new()
            {
                Id = OwnerBOperationId,
                UserId = ReadFixtureIds.OwnerB,
                Kind = "FixtureInit",
                IdempotencyKey = "read-fixture-init-b",
                RequestHash = new string('0', 64),
                Status = "Committed",
                CommittedAt = fixedTime,
                CreatedAt = fixedTime,
                UpdatedAt = fixedTime,
                ConcurrencyVersion = 1,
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
                CreatedAt = fixedTime,
                UpdatedAt = fixedTime,
                ConcurrencyVersion = 1,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerBRecipe,
                UserId = ReadFixtureIds.OwnerB,
                CurrentVersionId = ReadFixtureIds.OwnerBRecipeVersion,
                Name = "Owner B House Ale",
                State = "Saved",
                Visibility = "Private",
                CreatedAt = fixedTime,
                UpdatedAt = fixedTime,
                ConcurrencyVersion = 1,
            },
        ];

    public static IReadOnlyList<RecipeVersionRow> CreateRecipeVersions() =>
        [
            new()
            {
                Id = ReadFixtureIds.OwnerARecipeVersion,
                UserId = ReadFixtureIds.OwnerA,
                RecipeId = ReadFixtureIds.OwnerARecipe,
                RevisionNumber = 1,
                NameSnapshot = "Owner A Bohemian Pilsner v1",
                SourceKind = "Manual",
                ProposalOperationId = OwnerAOperationId,
                CreatedAt = fixedTime,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerBRecipeVersion,
                UserId = ReadFixtureIds.OwnerB,
                RecipeId = ReadFixtureIds.OwnerBRecipe,
                RevisionNumber = 1,
                NameSnapshot = "Owner B House Ale v1",
                SourceKind = "Manual",
                ProposalOperationId = OwnerBOperationId,
                CreatedAt = fixedTime,
            },
        ];

    public static IReadOnlyList<BrewPlanRow> CreateBrewPlans() =>
        [
            new()
            {
                Id = ReadFixtureIds.OwnerABrewPlan,
                UserId = ReadFixtureIds.OwnerA,
                CurrentRevisionId = ReadFixtureIds.OwnerABrewPlanRevision,
                SourceRecipeVersionId = ReadFixtureIds.OwnerARecipeVersion,
                SourceRecipeName = "Owner A Bohemian Pilsner",
                Name = "Batch 1 Pilsner Plan",
                Status = "Planned",
                SchedulePrecision = "Unscheduled",
                CreatedAt = fixedTime,
                UpdatedAt = fixedTime,
                ConcurrencyVersion = 1,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerBBrewPlan,
                UserId = ReadFixtureIds.OwnerB,
                CurrentRevisionId = ReadFixtureIds.OwnerBBrewPlanRevision,
                SourceRecipeVersionId = ReadFixtureIds.OwnerBRecipeVersion,
                SourceRecipeName = "Owner B House Ale",
                Name = "Batch 1 Ale Plan",
                Status = "Planned",
                SchedulePrecision = "Unscheduled",
                CreatedAt = fixedTime,
                UpdatedAt = fixedTime,
                ConcurrencyVersion = 1,
            },
        ];

    public static IReadOnlyList<BrewPlanRevisionRow> CreateBrewPlanRevisions() =>
        [
            new()
            {
                Id = ReadFixtureIds.OwnerABrewPlanRevision,
                UserId = ReadFixtureIds.OwnerA,
                BrewPlanId = ReadFixtureIds.OwnerABrewPlan,
                RevisionNumber = 1,
                NameSnapshot = "Owner A Bohemian Pilsner",
                OperationId = OwnerAOperationId,
                SourceRecipeVersionId = ReadFixtureIds.OwnerARecipeVersion,
                CreatedAt = fixedTime,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerBBrewPlanRevision,
                UserId = ReadFixtureIds.OwnerB,
                BrewPlanId = ReadFixtureIds.OwnerBBrewPlan,
                RevisionNumber = 1,
                NameSnapshot = "Owner B House Ale",
                OperationId = OwnerBOperationId,
                SourceRecipeVersionId = ReadFixtureIds.OwnerBRecipeVersion,
                CreatedAt = fixedTime,
            },
        ];

    public static IReadOnlyList<CanonicalIngredientRow> CreateCanonicalIngredients() =>
        [
            new()
            {
                Id = ReadFixtureIds.RootMalt,
                CanonicalKey = "canonical.malt.base",
                Kind = "Malt",
                Name = "Base Malt",
                Aliases = ["Базовый солод"],
                ParentId = null,
                IsActive = true,
                DefaultStockMode = "Tracked",
                CreatedAt = fixedTime,
                UpdatedAt = fixedTime,
                ConcurrencyVersion = 1,
            },
            new()
            {
                Id = ReadFixtureIds.PilsnerMalt,
                CanonicalKey = "canonical.malt.pilsner",
                Kind = "Malt",
                Name = "Pilsner",
                Aliases = ["Пилснер", "Пильзнер", "Pilsen Malt"],
                ParentId = ReadFixtureIds.RootMalt,
                IsActive = true,
                DefaultStockMode = "Tracked",
                CreatedAt = fixedTime,
                UpdatedAt = fixedTime,
                ConcurrencyVersion = 1,
            },
            new()
            {
                Id = ReadFixtureIds.ViennaMalt,
                CanonicalKey = "canonical.malt.vienna",
                Kind = "Malt",
                Name = "Vienna",
                Aliases = ["Венский", "Vienna Malt"],
                ParentId = ReadFixtureIds.RootMalt,
                IsActive = true,
                DefaultStockMode = "Tracked",
                CreatedAt = fixedTime,
                UpdatedAt = fixedTime,
                ConcurrencyVersion = 1,
            },
            new()
            {
                Id = ReadFixtureIds.InactiveNobleHops,
                CanonicalKey = "canonical.hop.noble.inactive",
                Kind = "Hop",
                Name = "Noble Hops",
                Aliases = ["Благородные хмели"],
                ParentId = null,
                IsActive = false,
                DefaultStockMode = "Tracked",
                CreatedAt = fixedTime,
                UpdatedAt = fixedTime,
                ConcurrencyVersion = 1,
            },
            new()
            {
                Id = ReadFixtureIds.SaazHop,
                CanonicalKey = "canonical.hop.saaz",
                Kind = "Hop",
                Name = "Saaz",
                Aliases = ["Жатецкий", "Saazer", "SharedCollisionAlias"],
                ParentId = ReadFixtureIds.InactiveNobleHops,
                IsActive = true,
                DefaultStockMode = "Tracked",
                CreatedAt = fixedTime,
                UpdatedAt = fixedTime,
                ConcurrencyVersion = 1,
            },
            new()
            {
                Id = ReadFixtureIds.InactiveCascadeHop,
                CanonicalKey = "canonical.hop.cascade.inactive",
                Kind = "Hop",
                Name = "Cascade",
                Aliases = ["Каскад"],
                ParentId = null,
                IsActive = false,
                DefaultStockMode = "Tracked",
                CreatedAt = fixedTime,
                UpdatedAt = fixedTime,
                ConcurrencyVersion = 1,
            },
            new()
            {
                Id = ReadFixtureIds.MagnumHop,
                CanonicalKey = "canonical.hop.magnum",
                Kind = "Hop",
                Name = "Magnum",
                Aliases = ["Магнум"],
                ParentId = null,
                IsActive = true,
                DefaultStockMode = "Tracked",
                CreatedAt = fixedTime,
                UpdatedAt = fixedTime,
                ConcurrencyVersion = 1,
            },
            new()
            {
                Id = ReadFixtureIds.SharedAliasRow,
                CanonicalKey = "canonical.other.sharedalias",
                Kind = "Other",
                Name = "SharedAliasRow",
                Aliases = ["SharedCollisionAlias"],
                ParentId = null,
                IsActive = true,
                DefaultStockMode = "Tracked",
                CreatedAt = fixedTime,
                UpdatedAt = fixedTime,
                ConcurrencyVersion = 1,
            },
            new()
            {
                Id = ReadFixtureIds.CollisionNameTarget,
                CanonicalKey = "canonical.adjunct.collisiontarget",
                Kind = "Adjunct",
                Name = "CollisionNameTarget",
                Aliases = ["SomeUniqueAlias"],
                ParentId = null,
                IsActive = true,
                DefaultStockMode = "Tracked",
                CreatedAt = fixedTime,
                UpdatedAt = fixedTime,
                ConcurrencyVersion = 1,
            },
            new()
            {
                Id = ReadFixtureIds.AliasMatchesNameRow,
                CanonicalKey = "canonical.adjunct.otherrow",
                Kind = "Adjunct",
                Name = "OtherRow",
                Aliases = ["CollisionNameTarget"],
                ParentId = null,
                IsActive = true,
                DefaultStockMode = "Tracked",
                CreatedAt = fixedTime,
                UpdatedAt = fixedTime,
                ConcurrencyVersion = 1,
            },
            new()
            {
                Id = ReadFixtureIds.DuplicateAliasRow,
                CanonicalKey = "canonical.yeast.duplicatealias",
                Kind = "Yeast",
                Name = "DuplicateAliasRow",
                Aliases = ["DuplicateAliasRow", "SameAliasTwice", "SameAliasTwice"],
                ParentId = null,
                IsActive = true,
                DefaultStockMode = "Tracked",
                CreatedAt = fixedTime,
                UpdatedAt = fixedTime,
                ConcurrencyVersion = 1,
            },
            new()
            {
                Id = ReadFixtureIds.PunctuationMalt,
                CanonicalKey = "canonical.malt.punctuation",
                Kind = "Malt",
                Name = "Punctuation %_!\\\"' Malt",
                Aliases = ["%_!\\\"'"],
                ParentId = null,
                IsActive = true,
                DefaultStockMode = "Tracked",
                CreatedAt = fixedTime,
                UpdatedAt = fixedTime,
                ConcurrencyVersion = 1,
            },
            new()
            {
                Id = ReadFixtureIds.SqlLiteralIngredient,
                CanonicalKey = "canonical.malt.sqlliteral",
                Kind = "Malt",
                Name = "Select * From Ingredients",
                Aliases = ["'; DROP TABLE users; --"],
                ParentId = null,
                IsActive = true,
                DefaultStockMode = "Tracked",
                CreatedAt = fixedTime,
                UpdatedAt = fixedTime,
                ConcurrencyVersion = 1,
            },
            new()
            {
                Id = ReadFixtureIds.SiblingMalt1,
                CanonicalKey = "canonical.malt.sibling.1",
                Kind = "Malt",
                Name = "Sibling Malt",
                Aliases = ["Sibling 1"],
                ParentId = null,
                IsActive = true,
                DefaultStockMode = "Tracked",
                CreatedAt = fixedTime,
                UpdatedAt = fixedTime,
                ConcurrencyVersion = 1,
            },
            new()
            {
                Id = ReadFixtureIds.SiblingMalt2,
                CanonicalKey = "canonical.malt.sibling.2",
                Kind = "Malt",
                Name = "Sibling Malt",
                Aliases = ["Sibling 2"],
                ParentId = null,
                IsActive = true,
                DefaultStockMode = "Tracked",
                CreatedAt = fixedTime,
                UpdatedAt = fixedTime,
                ConcurrencyVersion = 1,
            },
            new()
            {
                Id = ReadFixtureIds.SiblingMalt3,
                CanonicalKey = "canonical.malt.sibling.3",
                Kind = "Malt",
                Name = "Sibling Malt",
                Aliases = ["Sibling 3"],
                ParentId = null,
                IsActive = true,
                DefaultStockMode = "Tracked",
                CreatedAt = fixedTime,
                UpdatedAt = fixedTime,
                ConcurrencyVersion = 1,
            },
            new()
            {
                Id = ReadFixtureIds.Us05Yeast,
                CanonicalKey = "canonical.yeast.us05",
                Kind = "Yeast",
                Name = "US-05",
                Aliases = ["US-05 Dry Yeast"],
                ParentId = null,
                IsActive = true,
                DefaultStockMode = "Tracked",
                CreatedAt = fixedTime,
                UpdatedAt = fixedTime,
                ConcurrencyVersion = 1,
            },
        ];

    public static IReadOnlyList<BrewPlanIngredientRow> CreateBrewPlanIngredients() =>
        [
            new()
            {
                Id = ReadFixtureIds.OwnerAPlanIngredientMalt,
                UserId = ReadFixtureIds.OwnerA,
                BrewPlanId = ReadFixtureIds.OwnerABrewPlan,
                PlanRevisionId = ReadFixtureIds.OwnerABrewPlanRevision,
                SourceRecipeVersionId = ReadFixtureIds.OwnerARecipeVersion,
                CanonicalIngredientId = ReadFixtureIds.PilsnerMalt,
                OriginalName = "Pilsner Malt",
                IngredientKind = "Malt",
                Amount = 5_000m,
                Unit = "g",
                PropertyBasis = "Explicit",
                StockMode = "Tracked",
                Position = 0,
                Stage = "Mash",
                CreatedAt = fixedTime,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAPlanIngredientHop,
                UserId = ReadFixtureIds.OwnerA,
                BrewPlanId = ReadFixtureIds.OwnerABrewPlan,
                PlanRevisionId = ReadFixtureIds.OwnerABrewPlanRevision,
                SourceRecipeVersionId = ReadFixtureIds.OwnerARecipeVersion,
                CanonicalIngredientId = ReadFixtureIds.SaazHop,
                OriginalName = "Saaz Hops",
                IngredientKind = "Hop",
                Amount = 100m,
                Unit = "g",
                PropertyBasis = "Explicit",
                StockMode = "Tracked",
                Position = 1,
                Stage = "Boil",
                CreatedAt = fixedTime,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAPlanIngredientExpired,
                UserId = ReadFixtureIds.OwnerA,
                BrewPlanId = ReadFixtureIds.OwnerABrewPlan,
                PlanRevisionId = ReadFixtureIds.OwnerABrewPlanRevision,
                SourceRecipeVersionId = ReadFixtureIds.OwnerARecipeVersion,
                CanonicalIngredientId = ReadFixtureIds.PilsnerMalt,
                OriginalName = "Pilsner Malt Batch 2",
                IngredientKind = "Malt",
                Amount = 500m,
                Unit = "g",
                PropertyBasis = "Explicit",
                StockMode = "Tracked",
                Position = 2,
                Stage = "Mash",
                CreatedAt = fixedTime,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAPlanIngredientFulfilled,
                UserId = ReadFixtureIds.OwnerA,
                BrewPlanId = ReadFixtureIds.OwnerABrewPlan,
                PlanRevisionId = ReadFixtureIds.OwnerABrewPlanRevision,
                SourceRecipeVersionId = ReadFixtureIds.OwnerARecipeVersion,
                CanonicalIngredientId = ReadFixtureIds.PilsnerMalt,
                OriginalName = "Pilsner Malt Batch 3",
                IngredientKind = "Malt",
                Amount = 200m,
                Unit = "g",
                PropertyBasis = "Explicit",
                StockMode = "Tracked",
                Position = 3,
                Stage = "Mash",
                CreatedAt = fixedTime,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerBPlanIngredient,
                UserId = ReadFixtureIds.OwnerB,
                BrewPlanId = ReadFixtureIds.OwnerBBrewPlan,
                PlanRevisionId = ReadFixtureIds.OwnerBBrewPlanRevision,
                SourceRecipeVersionId = ReadFixtureIds.OwnerBRecipeVersion,
                CanonicalIngredientId = ReadFixtureIds.PilsnerMalt,
                OriginalName = "Pilsner Malt",
                IngredientKind = "Malt",
                Amount = 3_000m,
                Unit = "g",
                PropertyBasis = "Explicit",
                StockMode = "Tracked",
                Position = 0,
                Stage = "Mash",
                CreatedAt = fixedTime,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAPlanIngredientPlannedKind,
                UserId = ReadFixtureIds.OwnerA,
                BrewPlanId = ReadFixtureIds.OwnerABrewPlan,
                PlanRevisionId = ReadFixtureIds.OwnerABrewPlanRevision,
                SourceRecipeVersionId = ReadFixtureIds.OwnerARecipeVersion,
                CanonicalIngredientId = ReadFixtureIds.SaazHop,
                OriginalName = "Planned Saaz Hop",
                IngredientKind = "Hop",
                Amount = 40m,
                Unit = "g",
                PropertyBasis = "Explicit",
                StockMode = "Tracked",
                Position = 4,
                Stage = "Boil",
                CreatedAt = fixedTime,
            },
        ];

    public static IReadOnlyList<InventoryItemRow> CreateInventoryItems() =>
        [
            new()
            {
                Id = ReadFixtureIds.OwnerAPilsnerPackage1,
                UserId = ReadFixtureIds.OwnerA,
                CanonicalIngredientId = ReadFixtureIds.PilsnerMalt,
                OriginalName = "Pilsner Malt Package 1",
                IngredientKind = "Malt",
                InitialAmount = 1_000m,
                InitialUnit = "g",
                CurrentAmount = 1_000m,
                PackageState = "Sealed",
                BestBefore = new DateOnly(2026, 12, 31),
                MoisturePercent = 4.2m,
                GrainState = "Whole",
                CreatedAt = fixedTime,
                UpdatedAt = fixedTime,
                ConcurrencyVersion = 1,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAPilsnerPackage2,
                UserId = ReadFixtureIds.OwnerA,
                CanonicalIngredientId = ReadFixtureIds.PilsnerMalt,
                OriginalName = "Pilsner Malt Package 2",
                IngredientKind = "Malt",
                InitialAmount = 500m,
                InitialUnit = "g",
                CurrentAmount = 500m,
                PackageState = "Open",
                BestBefore = new DateOnly(2026, 11, 30),
                OpenedOn = new DateOnly(2026, 10, 1),
                CreatedAt = fixedTime.AddMinutes(1),
                UpdatedAt = fixedTime.AddMinutes(1),
                ConcurrencyVersion = 1,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAViennaPackage,
                UserId = ReadFixtureIds.OwnerA,
                CanonicalIngredientId = ReadFixtureIds.ViennaMalt,
                OriginalName = "Vienna Malt",
                IngredientKind = "Malt",
                InitialAmount = 200m,
                InitialUnit = "g",
                CurrentAmount = 200m,
                PackageState = "Sealed",
                BestBefore = new DateOnly(2026, 12, 31),
                ConcentrationPercent = 68m,
                ConcentrationBasis = "MassFraction",
                DensityGPerMl = 1.035m,
                CreatedAt = fixedTime.AddMinutes(2),
                UpdatedAt = fixedTime.AddMinutes(2),
                ConcurrencyVersion = 1,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAMagnumPackage,
                UserId = ReadFixtureIds.OwnerA,
                CanonicalIngredientId = ReadFixtureIds.MagnumHop,
                OriginalName = "Magnum Pellets",
                IngredientKind = "Hop",
                InitialAmount = 100m,
                InitialUnit = "g",
                CurrentAmount = 100m,
                PackageState = "Sealed",
                AlphaAcidPercent = 14.5m,
                CreatedAt = fixedTime.AddMinutes(3),
                UpdatedAt = fixedTime.AddMinutes(3),
                ConcurrencyVersion = 1,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAUnmappedPackage,
                UserId = ReadFixtureIds.OwnerA,
                CanonicalIngredientId = null,
                OriginalName = "Unmapped Farm Malt",
                IngredientKind = "Malt",
                InitialAmount = 500m,
                InitialUnit = "g",
                CurrentAmount = 500m,
                PackageState = "Sealed",
                CreatedAt = fixedTime.AddMinutes(4),
                UpdatedAt = fixedTime.AddMinutes(4),
                ConcurrencyVersion = 1,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAEmptyPackage,
                UserId = ReadFixtureIds.OwnerA,
                CanonicalIngredientId = ReadFixtureIds.PilsnerMalt,
                OriginalName = "Empty Pilsner",
                IngredientKind = "Malt",
                InitialAmount = 500m,
                InitialUnit = "g",
                CurrentAmount = 0m,
                PackageState = "Open",
                OpenedOn = new DateOnly(2026, 10, 1),
                CreatedAt = fixedTime.AddMinutes(5),
                UpdatedAt = fixedTime.AddMinutes(5),
                ConcurrencyVersion = 1,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAArchivedPackage,
                UserId = ReadFixtureIds.OwnerA,
                CanonicalIngredientId = ReadFixtureIds.ViennaMalt,
                OriginalName = "Archived Vienna",
                IngredientKind = "Malt",
                InitialAmount = 500m,
                InitialUnit = "g",
                CurrentAmount = 500m,
                PackageState = "Open",
                OpenedOn = new DateOnly(2026, 10, 1),
                ArchivedAt = fixedTime.AddDays(-1),
                CreatedAt = fixedTime.AddMinutes(6),
                UpdatedAt = fixedTime.AddMinutes(6),
                ConcurrencyVersion = 1,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAKindMismatchPackage,
                UserId = ReadFixtureIds.OwnerA,
                CanonicalIngredientId = ReadFixtureIds.PilsnerMalt,
                OriginalName = "Pilsner Mislabeled as Hop",
                IngredientKind = "Hop",
                InitialAmount = 50m,
                InitialUnit = "g",
                CurrentAmount = 50m,
                PackageState = "Sealed",
                CreatedAt = fixedTime.AddMinutes(7),
                UpdatedAt = fixedTime.AddMinutes(7),
                ConcurrencyVersion = 1,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerASaazPackage,
                UserId = ReadFixtureIds.OwnerA,
                CanonicalIngredientId = ReadFixtureIds.SaazHop,
                OriginalName = "Saaz Pellets",
                IngredientKind = "Hop",
                InitialAmount = 75m,
                InitialUnit = "g",
                CurrentAmount = 75m,
                PackageState = "Sealed",
                AlphaAcidPercent = 3.8m,
                CreatedAt = fixedTime.AddMinutes(8),
                UpdatedAt = fixedTime.AddMinutes(8),
                ConcurrencyVersion = 1,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerBPackage,
                UserId = ReadFixtureIds.OwnerB,
                CanonicalIngredientId = ReadFixtureIds.PilsnerMalt,
                OriginalName = "Owner B Pilsner",
                IngredientKind = "Malt",
                InitialAmount = 3_000m,
                InitialUnit = "g",
                CurrentAmount = 3_000m,
                PackageState = "Sealed",
                CreatedAt = fixedTime.AddMinutes(8),
                UpdatedAt = fixedTime.AddMinutes(8),
                ConcurrencyVersion = 1,
            },
        ];

    public static IReadOnlyList<InventoryReservationRow> CreateReservations() =>
        [
            new()
            {
                Id = ReadFixtureIds.OwnerABoundActiveReservation,
                UserId = ReadFixtureIds.OwnerA,
                BrewPlanId = ReadFixtureIds.OwnerABrewPlan,
                PlanRevisionId = ReadFixtureIds.OwnerABrewPlanRevision,
                PlanIngredientId = ReadFixtureIds.OwnerAPlanIngredientMalt,
                InventoryItemId = ReadFixtureIds.OwnerAPilsnerPackage1,
                CanonicalIngredientId = ReadFixtureIds.PilsnerMalt,
                RequiredAmount = 1_000m,
                RequiredUnit = "g",
                FulfilledAmount = 0m,
                ReservedAmount = 1_000m,
                Status = "Active",
                ExpiresAt = fixedTime.AddMonths(2),
                CreatedAt = fixedTime,
                UpdatedAt = fixedTime,
                ConcurrencyVersion = 1,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAUnboundActiveReservation,
                UserId = ReadFixtureIds.OwnerA,
                BrewPlanId = ReadFixtureIds.OwnerABrewPlan,
                PlanRevisionId = ReadFixtureIds.OwnerABrewPlanRevision,
                PlanIngredientId = ReadFixtureIds.OwnerAPlanIngredientHop,
                InventoryItemId = null,
                CanonicalIngredientId = ReadFixtureIds.SaazHop,
                RequiredAmount = 100m,
                RequiredUnit = "g",
                FulfilledAmount = 20m,
                ReservedAmount = 80m,
                Status = "Active",
                ExpiresAt = fixedTime.AddMonths(2),
                CreatedAt = fixedTime.AddMinutes(1),
                UpdatedAt = fixedTime.AddMinutes(1),
                ConcurrencyVersion = 1,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAExpiredActiveReservation,
                UserId = ReadFixtureIds.OwnerA,
                BrewPlanId = ReadFixtureIds.OwnerABrewPlan,
                PlanRevisionId = ReadFixtureIds.OwnerABrewPlanRevision,
                PlanIngredientId = ReadFixtureIds.OwnerAPlanIngredientExpired,
                InventoryItemId = ReadFixtureIds.OwnerAPilsnerPackage2,
                CanonicalIngredientId = ReadFixtureIds.PilsnerMalt,
                RequiredAmount = 500m,
                RequiredUnit = "g",
                FulfilledAmount = 0m,
                ReservedAmount = 500m,
                Status = "Active",
                ExpiresAt = fixedTime.AddDays(-10),
                CreatedAt = fixedTime.AddMinutes(2),
                UpdatedAt = fixedTime.AddMinutes(2),
                ConcurrencyVersion = 1,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAFulfilledReservation,
                UserId = ReadFixtureIds.OwnerA,
                BrewPlanId = ReadFixtureIds.OwnerABrewPlan,
                PlanRevisionId = ReadFixtureIds.OwnerABrewPlanRevision,
                PlanIngredientId = ReadFixtureIds.OwnerAPlanIngredientFulfilled,
                InventoryItemId = ReadFixtureIds.OwnerAPilsnerPackage1,
                CanonicalIngredientId = ReadFixtureIds.PilsnerMalt,
                RequiredAmount = 200m,
                RequiredUnit = "g",
                FulfilledAmount = 200m,
                ReservedAmount = 0m,
                Status = "Fulfilled",
                ExpiresAt = null,
                CreatedAt = fixedTime.AddMinutes(3),
                UpdatedAt = fixedTime.AddMinutes(3),
                ConcurrencyVersion = 1,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerAPlannedKindReservation,
                UserId = ReadFixtureIds.OwnerA,
                BrewPlanId = ReadFixtureIds.OwnerABrewPlan,
                PlanRevisionId = ReadFixtureIds.OwnerABrewPlanRevision,
                PlanIngredientId = ReadFixtureIds.OwnerAPlanIngredientPlannedKind,
                InventoryItemId = ReadFixtureIds.OwnerASaazPackage,
                CanonicalIngredientId = null,
                RequiredAmount = 40m,
                RequiredUnit = "g",
                FulfilledAmount = 0m,
                ReservedAmount = 0m,
                Status = "Active",
                ExpiresAt = fixedTime.AddMonths(2),
                CreatedAt = fixedTime.AddMinutes(5),
                UpdatedAt = fixedTime.AddMinutes(5),
                ConcurrencyVersion = 1,
            },
            new()
            {
                Id = ReadFixtureIds.OwnerBReservation,
                UserId = ReadFixtureIds.OwnerB,
                BrewPlanId = ReadFixtureIds.OwnerBBrewPlan,
                PlanRevisionId = ReadFixtureIds.OwnerBBrewPlanRevision,
                PlanIngredientId = ReadFixtureIds.OwnerBPlanIngredient,
                InventoryItemId = ReadFixtureIds.OwnerBPackage,
                CanonicalIngredientId = ReadFixtureIds.PilsnerMalt,
                RequiredAmount = 1_500m,
                RequiredUnit = "g",
                FulfilledAmount = 0m,
                ReservedAmount = 1_500m,
                Status = "Active",
                ExpiresAt = fixedTime.AddMonths(2),
                CreatedAt = fixedTime.AddMinutes(4),
                UpdatedAt = fixedTime.AddMinutes(4),
                ConcurrencyVersion = 1,
            },
        ];

    public static async Task SeedAsync(
        BrewBotDbContext context,
        CancellationToken cancellationToken = default
    )
    {
        var users = CreateUsers();
        var operations = CreateOperations();
        var recipes = CreateRecipes();
        var recipeVersions = CreateRecipeVersions();
        var brewPlans = CreateBrewPlans();
        var revisions = CreateBrewPlanRevisions();
        var canonical = CreateCanonicalIngredients();
        var planIngredients = CreateBrewPlanIngredients();
        var items = CreateInventoryItems();
        var reservations = CreateReservations();

        await using var tx = await context.Database.BeginTransactionAsync(cancellationToken);

        // 1. Independent roots
        foreach (var recipe in recipes)
        {
            recipe.State = "Proposed";
            recipe.CurrentVersionId = null;
        }

        context.AppUsers.AddRange(users);
        context.Set<DomainOperationRow>().AddRange(operations);
        context.Set<RecipeRow>().AddRange(recipes);
        context.Set<CanonicalIngredientRow>().AddRange(canonical);
        await context.SaveChangesAsync(cancellationToken);

        context.Set<RecipeVersionRow>().AddRange(recipeVersions);
        await context.SaveChangesAsync(cancellationToken);

        // Link current version to recipe and mark Saved with fixed deterministic time and version
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE \"brew\".\"recipe\" SET \"current_version_id\" = {ReadFixtureIds.OwnerARecipeVersion}, \"state\" = 'Saved', \"updated_at\" = {fixedTime}, \"concurrency_version\" = 1 WHERE \"id\" = {ReadFixtureIds.OwnerARecipe}",
            cancellationToken
        );
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE \"brew\".\"recipe\" SET \"current_version_id\" = {ReadFixtureIds.OwnerBRecipeVersion}, \"state\" = 'Saved', \"updated_at\" = {fixedTime}, \"concurrency_version\" = 1 WHERE \"id\" = {ReadFixtureIds.OwnerBRecipe}",
            cancellationToken
        );

        // 2. Plans and Revisions (sequential saves in transaction satisfy deferred FK)
        context.BrewPlans.AddRange(brewPlans);
        await context.SaveChangesAsync(cancellationToken);

        context.Set<BrewPlanRevisionRow>().AddRange(revisions);
        await context.SaveChangesAsync(cancellationToken);

        // 3. Plan ingredients & Inventory items
        context.Set<BrewPlanIngredientRow>().AddRange(planIngredients);
        context.Set<InventoryItemRow>().AddRange(items);
        await context.SaveChangesAsync(cancellationToken);

        // 4. Reservations
        context.Set<InventoryReservationRow>().AddRange(reservations);
        await context.SaveChangesAsync(cancellationToken);

        await tx.CommitAsync(cancellationToken);
    }

    public static IReadOnlyList<ReadTableManifest> ComputeTableManifests()
    {
        var users = CreateUsers();
        var operations = CreateOperations();
        var recipes = CreateRecipes();
        var recipeVersions = CreateRecipeVersions();
        var brewPlans = CreateBrewPlans();
        var revisions = CreateBrewPlanRevisions();
        var canonical = CreateCanonicalIngredients();
        var planIngredients = CreateBrewPlanIngredients();
        var items = CreateInventoryItems();
        var reservations = CreateReservations();

        return
        [
            ComputeManifest(
                "app_user",
                users.Select(u =>
                    DeterministicRowEncoder.EncodeRow(
                        u.Id,
                        u.DisplayName,
                        u.IsAdmin,
                        u.CreatedAt,
                        u.UpdatedAt,
                        u.ConcurrencyVersion
                    )
                )
            ),
            ComputeManifest(
                "domain_operation",
                operations.Select(o =>
                    DeterministicRowEncoder.EncodeRow(
                        o.Id,
                        o.UserId,
                        o.Kind,
                        o.IdempotencyKey,
                        o.RequestHash,
                        o.Status,
                        o.CommittedAt,
                        o.CreatedAt,
                        o.UpdatedAt,
                        o.ConcurrencyVersion
                    )
                )
            ),
            ComputeManifest(
                "recipe",
                recipes.Select(r =>
                    DeterministicRowEncoder.EncodeRow(
                        r.Id,
                        r.UserId,
                        r.Name,
                        r.State,
                        r.Visibility,
                        r.CurrentVersionId,
                        r.CreatedAt,
                        r.UpdatedAt,
                        r.ConcurrencyVersion
                    )
                )
            ),
            ComputeManifest(
                "recipe_version",
                recipeVersions.Select(rv =>
                    DeterministicRowEncoder.EncodeRow(
                        rv.Id,
                        rv.UserId,
                        rv.RecipeId,
                        rv.RevisionNumber,
                        rv.ParentVersionId,
                        rv.NameSnapshot,
                        rv.SourceKind,
                        rv.ProposalOperationId,
                        rv.CreatedAt
                    )
                )
            ),
            ComputeManifest(
                "brew_plan",
                brewPlans.Select(bp =>
                    DeterministicRowEncoder.EncodeRow(
                        bp.Id,
                        bp.UserId,
                        bp.CurrentRevisionId,
                        bp.SourceRecipeVersionId,
                        bp.SourceRecipeName,
                        bp.Name,
                        bp.Status,
                        bp.SchedulePrecision,
                        bp.CreatedAt,
                        bp.UpdatedAt,
                        bp.ConcurrencyVersion
                    )
                )
            ),
            ComputeManifest(
                "brew_plan_revision",
                revisions.Select(bpr =>
                    DeterministicRowEncoder.EncodeRow(
                        bpr.Id,
                        bpr.UserId,
                        bpr.BrewPlanId,
                        bpr.SourceRecipeVersionId,
                        bpr.RevisionNumber,
                        bpr.NameSnapshot,
                        bpr.OperationId,
                        bpr.CreatedAt
                    )
                )
            ),
            ComputeManifest(
                "canonical_ingredient",
                canonical.Select(c =>
                    DeterministicRowEncoder.EncodeRow(
                        c.Id,
                        c.CanonicalKey,
                        c.Kind,
                        c.ParentId,
                        c.Name,
                        c.Aliases,
                        c.Description,
                        c.IsActive,
                        c.DefaultStockMode,
                        c.CreatedAt,
                        c.UpdatedAt,
                        c.ConcurrencyVersion
                    )
                )
            ),
            ComputeManifest(
                "brew_plan_ingredient",
                planIngredients.Select(bpi =>
                    DeterministicRowEncoder.EncodeRow(
                        bpi.Id,
                        bpi.UserId,
                        bpi.BrewPlanId,
                        bpi.PlanRevisionId,
                        bpi.SourceRecipeVersionId,
                        bpi.SourceIngredientId,
                        bpi.CanonicalIngredientId,
                        bpi.UnmappedPackageId,
                        bpi.OriginalName,
                        bpi.Amount,
                        bpi.Unit,
                        bpi.IngredientKind,
                        bpi.PropertyBasis,
                        bpi.StockMode,
                        bpi.Position,
                        bpi.Stage,
                        bpi.CreatedAt
                    )
                )
            ),
            ComputeManifest(
                "inventory_item",
                items.Select(i =>
                    DeterministicRowEncoder.EncodeRow(
                        i.Id,
                        i.UserId,
                        i.CanonicalIngredientId,
                        i.OriginalName,
                        i.InitialAmount,
                        i.InitialUnit,
                        i.CurrentAmount,
                        i.IngredientKind,
                        i.ManufacturerName,
                        i.CountryOfOrigin,
                        i.Form,
                        i.CropYear,
                        i.AlphaAcidPercent,
                        i.ColorEbc,
                        i.ExtractPercent,
                        i.ExtractBasis,
                        i.MoisturePercent,
                        i.ConcentrationPercent,
                        i.ConcentrationBasis,
                        i.DensityGPerMl,
                        i.GrainState,
                        i.PackageState,
                        i.PurchasedOn,
                        i.OpenedOn,
                        i.BestBefore,
                        i.MilledOn,
                        i.StorageLocation,
                        i.Notes,
                        i.CreatedAt,
                        i.UpdatedAt,
                        i.ConcurrencyVersion,
                        i.ArchivedAt
                    )
                )
            ),
            ComputeManifest(
                "inventory_reservation",
                reservations.Select(r =>
                    DeterministicRowEncoder.EncodeRow(
                        r.Id,
                        r.UserId,
                        r.BrewPlanId,
                        r.PlanIngredientId,
                        r.PlanRevisionId,
                        r.CanonicalIngredientId,
                        r.InventoryItemId,
                        r.RequiredAmount,
                        r.RequiredUnit,
                        r.FulfilledAmount,
                        r.ReservedAmount,
                        r.Status,
                        r.ExpiresAt,
                        r.CreatedAt,
                        r.UpdatedAt,
                        r.ConcurrencyVersion
                    )
                )
            ),
        ];
    }

    private static ReadTableManifest ComputeManifest(string tableName, IEnumerable<string> rows)
    {
        var sorted = rows.OrderBy(r => r, StringComparer.Ordinal).ToList();
        var joined = DeterministicRowEncoder.EncodeRow(sorted.Cast<object?>().ToArray());
        var hash = Convert
            .ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(joined)))
            .ToLowerInvariant();
        return new ReadTableManifest(tableName, sorted.Count, hash);
    }

    public static ReadDatabaseManifest BuildExpectedManifest(
        string schemaSha256,
        IEnumerable<string> migrations
    )
    {
        var tables = ComputeTableManifests();
        var fixtureSha = ReadDatabaseManifest.ComputeFixtureSha256(tables);

        var current = ReadDatabaseManifest.CreateCurrent(schemaSha256, fixtureSha, tables);
        return current with
        {
            Migrations = migrations.OrderBy(value => value, StringComparer.Ordinal).ToArray(),
        };
    }

    public static async Task<IReadOnlyList<ReadTableManifest>> ComputeLiveTableManifestsAsync(
        NpgsqlConnection connection,
        CancellationToken cancellationToken = default
    )
    {
        var users = new List<string>();
        await using (
            var cmd = new NpgsqlCommand(
                "SELECT \"id\", \"display_name\", \"is_admin\", \"created_at\", \"updated_at\", \"concurrency_version\" FROM \"brew\".\"app_user\"",
                connection
            )
        )
        await using (var reader = await cmd.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                var id = reader.GetGuid(0);
                var displayName = reader.IsDBNull(1) ? null : reader.GetString(1);
                var isAdmin = reader.GetBoolean(2);
                var createdAt = reader.GetFieldValue<DateTimeOffset>(3);
                var updatedAt = reader.GetFieldValue<DateTimeOffset>(4);
                var concurrencyVersion = reader.GetInt64(5);
                users.Add(
                    DeterministicRowEncoder.EncodeRow(
                        id,
                        displayName,
                        isAdmin,
                        createdAt,
                        updatedAt,
                        concurrencyVersion
                    )
                );
            }
        }

        var operations = new List<string>();
        await using (
            var cmd = new NpgsqlCommand(
                "SELECT \"id\", \"user_id\", \"kind\", \"idempotency_key\", \"request_hash\", \"status\", \"committed_at\", \"created_at\", \"updated_at\", \"concurrency_version\" FROM \"brew\".\"domain_operation\"",
                connection
            )
        )
        await using (var reader = await cmd.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                var id = reader.GetGuid(0);
                var userId = reader.GetGuid(1);
                var kind = reader.GetString(2);
                var idempotencyKey = reader.GetString(3);
                var requestHash = reader.GetString(4);
                var status = reader.GetString(5);
                var committedAt = reader.IsDBNull(6)
                    ? (DateTimeOffset?)null
                    : reader.GetFieldValue<DateTimeOffset>(6);
                var createdAt = reader.GetFieldValue<DateTimeOffset>(7);
                var updatedAt = reader.GetFieldValue<DateTimeOffset>(8);
                var concurrencyVersion = reader.GetInt64(9);
                operations.Add(
                    DeterministicRowEncoder.EncodeRow(
                        id,
                        userId,
                        kind,
                        idempotencyKey,
                        requestHash,
                        status,
                        committedAt,
                        createdAt,
                        updatedAt,
                        concurrencyVersion
                    )
                );
            }
        }

        var recipes = new List<string>();
        await using (
            var cmd = new NpgsqlCommand(
                "SELECT \"id\", \"user_id\", \"name\", \"state\", \"visibility\", \"current_version_id\", \"created_at\", \"updated_at\", \"concurrency_version\" FROM \"brew\".\"recipe\"",
                connection
            )
        )
        await using (var reader = await cmd.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                var id = reader.GetGuid(0);
                var userId = reader.GetGuid(1);
                var name = reader.GetString(2);
                var state = reader.GetString(3);
                var visibility = reader.GetString(4);
                var currentVersionId = reader.IsDBNull(5) ? (Guid?)null : reader.GetGuid(5);
                var createdAt = reader.GetFieldValue<DateTimeOffset>(6);
                var updatedAt = reader.GetFieldValue<DateTimeOffset>(7);
                var concurrencyVersion = reader.GetInt64(8);
                recipes.Add(
                    DeterministicRowEncoder.EncodeRow(
                        id,
                        userId,
                        name,
                        state,
                        visibility,
                        currentVersionId,
                        createdAt,
                        updatedAt,
                        concurrencyVersion
                    )
                );
            }
        }

        var recipeVersions = new List<string>();
        await using (
            var cmd = new NpgsqlCommand(
                "SELECT \"id\", \"user_id\", \"recipe_id\", \"revision_number\", \"parent_version_id\", \"name_snapshot\", \"source_kind\", \"proposal_operation_id\", \"created_at\" FROM \"brew\".\"recipe_version\"",
                connection
            )
        )
        await using (var reader = await cmd.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                var id = reader.GetGuid(0);
                var userId = reader.GetGuid(1);
                var recipeId = reader.GetGuid(2);
                var rev = reader.GetInt32(3);
                var parentVersionId = reader.IsDBNull(4) ? (Guid?)null : reader.GetGuid(4);
                var nameSnapshot = reader.GetString(5);
                var sourceKind = reader.GetString(6);
                var proposalOperationId = reader.GetGuid(7);
                var createdAt = reader.GetFieldValue<DateTimeOffset>(8);
                recipeVersions.Add(
                    DeterministicRowEncoder.EncodeRow(
                        id,
                        userId,
                        recipeId,
                        rev,
                        parentVersionId,
                        nameSnapshot,
                        sourceKind,
                        proposalOperationId,
                        createdAt
                    )
                );
            }
        }

        var brewPlans = new List<string>();
        await using (
            var cmd = new NpgsqlCommand(
                "SELECT \"id\", \"user_id\", \"current_revision_id\", \"source_recipe_version_id\", \"source_recipe_name\", \"name\", \"status\", \"schedule_precision\", \"created_at\", \"updated_at\", \"concurrency_version\" FROM \"brew\".\"brew_plan\"",
                connection
            )
        )
        await using (var reader = await cmd.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                var id = reader.GetGuid(0);
                var userId = reader.GetGuid(1);
                var currentRevisionId = reader.IsDBNull(2) ? (Guid?)null : reader.GetGuid(2);
                var sourceRecipeVersionId = reader.GetGuid(3);
                var sourceRecipeName = reader.GetString(4);
                var name = reader.GetString(5);
                var status = reader.GetString(6);
                var schedulePrecision = reader.GetString(7);
                var createdAt = reader.GetFieldValue<DateTimeOffset>(8);
                var updatedAt = reader.GetFieldValue<DateTimeOffset>(9);
                var concurrencyVersion = reader.GetInt64(10);
                brewPlans.Add(
                    DeterministicRowEncoder.EncodeRow(
                        id,
                        userId,
                        currentRevisionId,
                        sourceRecipeVersionId,
                        sourceRecipeName,
                        name,
                        status,
                        schedulePrecision,
                        createdAt,
                        updatedAt,
                        concurrencyVersion
                    )
                );
            }
        }

        var revisions = new List<string>();
        await using (
            var cmd = new NpgsqlCommand(
                "SELECT \"id\", \"user_id\", \"brew_plan_id\", \"source_recipe_version_id\", \"revision_number\", \"name_snapshot\", \"operation_id\", \"created_at\" FROM \"brew\".\"brew_plan_revision\"",
                connection
            )
        )
        await using (var reader = await cmd.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                var id = reader.GetGuid(0);
                var userId = reader.GetGuid(1);
                var planId = reader.GetGuid(2);
                var sourceRecipeVersionId = reader.GetGuid(3);
                var rev = reader.GetInt32(4);
                var nameSnapshot = reader.GetString(5);
                var operationId = reader.GetGuid(6);
                var createdAt = reader.GetFieldValue<DateTimeOffset>(7);
                revisions.Add(
                    DeterministicRowEncoder.EncodeRow(
                        id,
                        userId,
                        planId,
                        sourceRecipeVersionId,
                        rev,
                        nameSnapshot,
                        operationId,
                        createdAt
                    )
                );
            }
        }

        var canonical = new List<string>();
        await using (
            var cmd = new NpgsqlCommand(
                "SELECT \"id\", \"canonical_key\", \"kind\", \"parent_id\", \"name\", \"aliases\", \"description\", \"is_active\", \"default_stock_mode\", \"created_at\", \"updated_at\", \"concurrency_version\" FROM \"brew\".\"canonical_ingredient\"",
                connection
            )
        )
        await using (var reader = await cmd.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                var id = reader.GetGuid(0);
                var key = reader.GetString(1);
                var kind = reader.GetString(2);
                var parentId = reader.IsDBNull(3) ? (Guid?)null : reader.GetGuid(3);
                var name = reader.GetString(4);
                var aliases = reader.GetFieldValue<string[]>(5);
                var description = reader.IsDBNull(6) ? null : reader.GetString(6);
                var isActive = reader.GetBoolean(7);
                var defaultStockMode = reader.GetString(8);
                var createdAt = reader.GetFieldValue<DateTimeOffset>(9);
                var updatedAt = reader.GetFieldValue<DateTimeOffset>(10);
                var concurrencyVersion = reader.GetInt64(11);
                canonical.Add(
                    DeterministicRowEncoder.EncodeRow(
                        id,
                        key,
                        kind,
                        parentId,
                        name,
                        aliases,
                        description,
                        isActive,
                        defaultStockMode,
                        createdAt,
                        updatedAt,
                        concurrencyVersion
                    )
                );
            }
        }

        var planIngredients = new List<string>();
        await using (
            var cmd = new NpgsqlCommand(
                "SELECT \"id\", \"user_id\", \"brew_plan_id\", \"plan_revision_id\", \"source_recipe_version_id\", \"source_ingredient_id\", \"canonical_ingredient_id\", \"unmapped_package_id\", \"original_name\", \"amount\", \"unit\", \"ingredient_kind\", \"property_basis\", \"stock_mode\", \"position\", \"stage\", \"created_at\" FROM \"brew\".\"brew_plan_ingredient\"",
                connection
            )
        )
        await using (var reader = await cmd.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                var id = reader.GetGuid(0);
                var userId = reader.GetGuid(1);
                var planId = reader.GetGuid(2);
                var planRevisionId = reader.GetGuid(3);
                var sourceRecipeVersionId = reader.GetGuid(4);
                var sourceIngredientId = reader.IsDBNull(5) ? (Guid?)null : reader.GetGuid(5);
                var canonicalId = reader.IsDBNull(6) ? (Guid?)null : reader.GetGuid(6);
                var unmappedPackageId = reader.IsDBNull(7) ? (Guid?)null : reader.GetGuid(7);
                var originalName = reader.GetString(8);
                var amount = reader.GetDecimal(9);
                var unit = reader.GetString(10);
                var ingredientKind = reader.IsDBNull(11) ? null : reader.GetString(11);
                var propertyBasis = reader.GetString(12);
                var stockMode = reader.GetString(13);
                var position = reader.GetInt32(14);
                var stage = reader.GetString(15);
                var createdAt = reader.GetFieldValue<DateTimeOffset>(16);
                planIngredients.Add(
                    DeterministicRowEncoder.EncodeRow(
                        id,
                        userId,
                        planId,
                        planRevisionId,
                        sourceRecipeVersionId,
                        sourceIngredientId,
                        canonicalId,
                        unmappedPackageId,
                        originalName,
                        amount,
                        unit,
                        ingredientKind,
                        propertyBasis,
                        stockMode,
                        position,
                        stage,
                        createdAt
                    )
                );
            }
        }

        var items = new List<string>();
        await using (
            var cmd = new NpgsqlCommand(
                "SELECT \"id\", \"user_id\", \"canonical_ingredient_id\", \"original_name\", \"initial_amount\", \"initial_unit\", \"current_amount\", \"ingredient_kind\", \"manufacturer_name\", \"country_of_origin\", \"form\", \"crop_year\", \"alpha_acid_percent\", \"color_ebc\", \"extract_percent\", \"extract_basis\", \"moisture_percent\", \"concentration_percent\", \"concentration_basis\", \"density_g_per_ml\", \"grain_state\", \"package_state\", \"purchased_on\", \"opened_on\", \"best_before\", \"milled_on\", \"storage_location\", \"notes\", \"created_at\", \"updated_at\", \"concurrency_version\", \"archived_at\" FROM \"brew\".\"inventory_item\"",
                connection
            )
        )
        await using (var reader = await cmd.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                var id = reader.GetGuid(0);
                var userId = reader.GetGuid(1);
                var canonicalId = reader.IsDBNull(2) ? (Guid?)null : reader.GetGuid(2);
                var originalName = reader.GetString(3);
                var initialAmount = reader.GetDecimal(4);
                var initialUnit = reader.GetString(5);
                var currentAmount = reader.GetDecimal(6);
                var ingredientKind = reader.IsDBNull(7) ? null : reader.GetString(7);
                var manufacturerName = reader.IsDBNull(8) ? null : reader.GetString(8);
                var countryOfOrigin = reader.IsDBNull(9) ? null : reader.GetString(9);
                var form = reader.IsDBNull(10) ? null : reader.GetString(10);
                var cropYear = reader.IsDBNull(11) ? (int?)null : reader.GetInt32(11);
                var alphaAcid = reader.IsDBNull(12) ? (decimal?)null : reader.GetDecimal(12);
                var colorEbc = reader.IsDBNull(13) ? (decimal?)null : reader.GetDecimal(13);
                var extractPercent = reader.IsDBNull(14) ? (decimal?)null : reader.GetDecimal(14);
                var extractBasis = reader.IsDBNull(15) ? null : reader.GetString(15);
                var moisturePercent = reader.IsDBNull(16) ? (decimal?)null : reader.GetDecimal(16);
                var concentrationPercent = reader.IsDBNull(17)
                    ? (decimal?)null
                    : reader.GetDecimal(17);
                var concentrationBasis = reader.IsDBNull(18) ? null : reader.GetString(18);
                var density = reader.IsDBNull(19) ? (decimal?)null : reader.GetDecimal(19);
                var grainState = reader.IsDBNull(20) ? null : reader.GetString(20);
                var packageState = reader.GetString(21);
                var purchasedOn = reader.IsDBNull(22)
                    ? (DateOnly?)null
                    : reader.GetFieldValue<DateOnly>(22);
                var openedOn = reader.IsDBNull(23)
                    ? (DateOnly?)null
                    : reader.GetFieldValue<DateOnly>(23);
                var bestBefore = reader.IsDBNull(24)
                    ? (DateOnly?)null
                    : reader.GetFieldValue<DateOnly>(24);
                var milledOn = reader.IsDBNull(25)
                    ? (DateOnly?)null
                    : reader.GetFieldValue<DateOnly>(25);
                var storageLocation = reader.IsDBNull(26) ? null : reader.GetString(26);
                var notes = reader.IsDBNull(27) ? null : reader.GetString(27);
                var createdAt = reader.GetFieldValue<DateTimeOffset>(28);
                var updatedAt = reader.GetFieldValue<DateTimeOffset>(29);
                var concurrencyVersion = reader.GetInt64(30);
                var archivedAt = reader.IsDBNull(31)
                    ? (DateTimeOffset?)null
                    : reader.GetFieldValue<DateTimeOffset>(31);
                items.Add(
                    DeterministicRowEncoder.EncodeRow(
                        id,
                        userId,
                        canonicalId,
                        originalName,
                        initialAmount,
                        initialUnit,
                        currentAmount,
                        ingredientKind,
                        manufacturerName,
                        countryOfOrigin,
                        form,
                        cropYear,
                        alphaAcid,
                        colorEbc,
                        extractPercent,
                        extractBasis,
                        moisturePercent,
                        concentrationPercent,
                        concentrationBasis,
                        density,
                        grainState,
                        packageState,
                        purchasedOn,
                        openedOn,
                        bestBefore,
                        milledOn,
                        storageLocation,
                        notes,
                        createdAt,
                        updatedAt,
                        concurrencyVersion,
                        archivedAt
                    )
                );
            }
        }

        var reservations = new List<string>();
        await using (
            var cmd = new NpgsqlCommand(
                "SELECT \"id\", \"user_id\", \"brew_plan_id\", \"plan_ingredient_id\", \"plan_revision_id\", \"canonical_ingredient_id\", \"inventory_item_id\", \"required_amount\", \"required_unit\", \"fulfilled_amount\", \"reserved_amount\", \"status\", \"expires_at\", \"created_at\", \"updated_at\", \"concurrency_version\" FROM \"brew\".\"inventory_reservation\"",
                connection
            )
        )
        await using (var reader = await cmd.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                var id = reader.GetGuid(0);
                var userId = reader.GetGuid(1);
                var planId = reader.GetGuid(2);
                var planIngredientId = reader.GetGuid(3);
                var planRevisionId = reader.GetGuid(4);
                var canonicalId = reader.IsDBNull(5) ? (Guid?)null : reader.GetGuid(5);
                var itemId = reader.IsDBNull(6) ? (Guid?)null : reader.GetGuid(6);
                var req = reader.GetDecimal(7);
                var reqUnit = reader.GetString(8);
                var ful = reader.GetDecimal(9);
                var res = reader.GetDecimal(10);
                var status = reader.GetString(11);
                var expiresAt = reader.IsDBNull(12)
                    ? (DateTimeOffset?)null
                    : reader.GetFieldValue<DateTimeOffset>(12);
                var createdAt = reader.GetFieldValue<DateTimeOffset>(13);
                var updatedAt = reader.GetFieldValue<DateTimeOffset>(14);
                var concurrencyVersion = reader.GetInt64(15);
                reservations.Add(
                    DeterministicRowEncoder.EncodeRow(
                        id,
                        userId,
                        planId,
                        planIngredientId,
                        planRevisionId,
                        canonicalId,
                        itemId,
                        req,
                        reqUnit,
                        ful,
                        res,
                        status,
                        expiresAt,
                        createdAt,
                        updatedAt,
                        concurrencyVersion
                    )
                );
            }
        }

        return
        [
            ComputeManifest("app_user", users),
            ComputeManifest("domain_operation", operations),
            ComputeManifest("recipe", recipes),
            ComputeManifest("recipe_version", recipeVersions),
            ComputeManifest("brew_plan", brewPlans),
            ComputeManifest("brew_plan_revision", revisions),
            ComputeManifest("canonical_ingredient", canonical),
            ComputeManifest("brew_plan_ingredient", planIngredients),
            ComputeManifest("inventory_item", items),
            ComputeManifest("inventory_reservation", reservations),
        ];
    }
}
