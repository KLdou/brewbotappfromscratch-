using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;

namespace BrewBotApp.TestSupport.Fixtures;

public sealed class RecipePlanGraph
{
    private RecipePlanGraph(
        AppUserRow user,
        DomainOperationRow operation,
        RecipeRow recipe,
        RecipeVersionRow recipeVersion,
        RecipeIngredientRow recipeIngredient,
        RecipeStepRow recipeStep,
        BrewPlanRow plan,
        BrewPlanRevisionRow revision,
        BrewPlanIngredientRow planIngredient,
        BrewPlanStepRow planStep,
        EquipmentRow equipment,
        BrewPlanEquipmentRow planEquipment,
        BrewPlanWaterRow planWater,
        BrewPlanWaterAdditionRow waterAddition
    )
    {
        User = user;
        Operation = operation;
        Recipe = recipe;
        RecipeVersion = recipeVersion;
        RecipeIngredient = recipeIngredient;
        RecipeStep = recipeStep;
        Plan = plan;
        Revision = revision;
        PlanIngredient = planIngredient;
        PlanStep = planStep;
        Equipment = equipment;
        PlanEquipment = planEquipment;
        PlanWater = planWater;
        WaterAddition = waterAddition;
    }

    public AppUserRow User { get; }
    public DomainOperationRow Operation { get; }
    public RecipeRow Recipe { get; }
    public RecipeVersionRow RecipeVersion { get; }
    public RecipeIngredientRow RecipeIngredient { get; }
    public RecipeStepRow RecipeStep { get; }
    public BrewPlanRow Plan { get; }
    public BrewPlanRevisionRow Revision { get; }
    public BrewPlanIngredientRow PlanIngredient { get; }
    public BrewPlanStepRow PlanStep { get; }
    public EquipmentRow Equipment { get; }
    public BrewPlanEquipmentRow PlanEquipment { get; }
    public BrewPlanWaterRow PlanWater { get; }
    public BrewPlanWaterAdditionRow WaterAddition { get; }

    public static RecipePlanGraph Create()
    {
        var userId = Guid.NewGuid();
        var operationId = Guid.NewGuid();
        var recipeId = Guid.NewGuid();
        var recipeVersionId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        var revisionId = Guid.NewGuid();
        var recipeIngredientId = Guid.NewGuid();
        var recipeStepId = Guid.NewGuid();
        var planIngredientId = Guid.NewGuid();
        var equipmentId = Guid.NewGuid();
        var planWaterId = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 10, 8, 12, 0, 0, TimeSpan.Zero);
        var user = new AppUserRow
        {
            Id = userId,
            DisplayName = "Recipe plan fixture",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var operation = new DomainOperationRow
        {
            Id = operationId,
            UserId = userId,
            Kind = "CreateRecipeAndPlanFixture",
            IdempotencyKey = $"roundtrip-{Guid.NewGuid():N}",
            RequestHash = new string('a', 64),
            Status = "Committed",
            CommittedAt = now,
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var recipe = new RecipeRow
        {
            Id = recipeId,
            UserId = userId,
            Name = "Deferred revision pale ale",
            State = "Proposed",
            Visibility = "Private",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var recipeVersion = new RecipeVersionRow
        {
            Id = recipeVersionId,
            UserId = userId,
            RecipeId = recipeId,
            RevisionNumber = 1,
            NameSnapshot = "Deferred revision pale ale v1",
            TargetVolumeMl = 20_000.000001m,
            TargetVolumeBasis = "IntoFermenter",
            TargetOgBrix = 12.500001m,
            SourceKind = "Manual",
            ProposalOperationId = operationId,
            AcceptedAt = now,
            CreatedAt = now,
        };
        var recipeIngredient = new RecipeIngredientRow
        {
            Id = recipeIngredientId,
            UserId = userId,
            RecipeVersionId = recipeVersionId,
            OriginalName = "Pilsner malt",
            Amount = 5_000m,
            Unit = "g",
            IngredientKind = "Malt",
            Position = 0,
            Stage = "Mash",
            CreatedAt = now,
        };
        var recipeStep = new RecipeStepRow
        {
            Id = recipeStepId,
            UserId = userId,
            RecipeVersionId = recipeVersionId,
            IngredientId = recipeIngredientId,
            Kind = "Timed",
            Position = 0,
            Name = "Mash rest",
            Description = "Hold temperature",
            DurationSeconds = 3_600,
            TemperatureMinC = 65m,
            TemperatureMaxC = 66m,
            CreatedAt = now,
        };
        var plan = new BrewPlanRow
        {
            Id = planId,
            UserId = userId,
            SourceRecipeVersionId = recipeVersionId,
            SourceRecipeName = recipe.Name,
            Name = "October brew",
            Status = "Draft",
            ScheduledOn = new DateOnly(2026, 10, 20),
            ScheduleTimeZone = "Europe/Minsk",
            SchedulePrecision = "Date",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
            CurrentRevisionId = revisionId,
            FrozenRevisionId = null,
            FrozenAt = null,
        };
        var revision = new BrewPlanRevisionRow
        {
            Id = revisionId,
            UserId = userId,
            BrewPlanId = planId,
            SourceRecipeVersionId = recipeVersionId,
            RevisionNumber = 1,
            NameSnapshot = "October brew v1",
            TargetVolumeMl = 20_000.000001m,
            TargetVolumeBasis = "IntoFermenter",
            TargetOgBrix = 12.500001m,
            OperationId = operationId,
            CreatedAt = now,
        };
        var planIngredient = new BrewPlanIngredientRow
        {
            Id = planIngredientId,
            UserId = userId,
            BrewPlanId = planId,
            SourceRecipeVersionId = recipeVersionId,
            SourceIngredientId = recipeIngredientId,
            OriginalName = "Pilsner malt",
            Amount = 5_000m,
            Unit = "g",
            IngredientKind = "Malt",
            PropertyBasis = "Recipe",
            StockMode = "AssumedAvailable",
            Position = 0,
            Stage = "Mash",
            CreatedAt = now,
            PlanRevisionId = revisionId,
        };
        var planStep = new BrewPlanStepRow
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            BrewPlanId = planId,
            SourceRecipeVersionId = recipeVersionId,
            SourceStepId = recipeStepId,
            IngredientId = planIngredientId,
            Kind = "Timed",
            Position = 0,
            Name = "Mash rest",
            Description = "Adapted from recipe revision",
            DurationSeconds = 3_600,
            TemperatureMinC = 65m,
            TemperatureMaxC = 66m,
            CreatedAt = now,
            PlanRevisionId = revisionId,
        };
        var equipment = new EquipmentRow
        {
            Id = equipmentId,
            UserId = userId,
            Kind = "Kettle",
            Name = "Plan kettle",
            OperationalStatus = "Serviceable",
            CapacityMl = 40_000m,
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var planEquipment = new BrewPlanEquipmentRow
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            BrewPlanId = planId,
            EquipmentId = equipmentId,
            Role = "Boil kettle",
            NameSnapshot = "Plan kettle, frozen choice",
            CapacityMl = 40_000m,
            CreatedAt = now,
            PlanRevisionId = revisionId,
        };
        var planWater = new BrewPlanWaterRow
        {
            Id = planWaterId,
            UserId = userId,
            BrewPlanId = planId,
            Kind = "Mash",
            SourceName = "Unknown well source",
            VolumeMl = 18_500m,
            SourceCaPpm = null,
            TreatmentState = "UnknownSource",
            CreatedAt = now,
            PlanRevisionId = revisionId,
        };
        var waterAddition = new BrewPlanWaterAdditionRow
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            BrewPlanId = planId,
            WaterGroupId = planWaterId,
            IngredientId = planIngredientId,
            CreatedAt = now,
            PlanRevisionId = revisionId,
        };

        return new RecipePlanGraph(
            user,
            operation,
            recipe,
            recipeVersion,
            recipeIngredient,
            recipeStep,
            plan,
            revision,
            planIngredient,
            planStep,
            equipment,
            planEquipment,
            planWater,
            waterAddition
        );
    }
}
