using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.RoundTrip.IntegrationTests.Postgres;
using BrewBotApp.TestSupport.Fixtures;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BrewBotApp.RoundTrip.IntegrationTests.Modules;

public sealed class RecipePlanRoundTripTests
{
    [Fact]
    public async Task Recipe_and_plan_graph_round_trips()
    {
        await using var database = await OwnedRoundTripDatabase.CreateAsync();
        var graph = RecipePlanGraph.Create();
        await using (var context = database.CreateContext())
        {
            await database.AssertRuntimeIdentityAsync(context);
            var unitOfWork = new EfUnitOfWork(context, TimeProvider.System);
            await unitOfWork.ExecuteAsync<object?>(
                async (scope, cancellationToken) =>
                {
                    context.AppUsers.Add(graph.User);
                    context
                        .Set<Infrastructure.Persistence.Models.Identity.DomainOperationRow>()
                        .Add(graph.Operation);
                    context
                        .Set<Infrastructure.Persistence.Models.RecipesPlans.RecipeRow>()
                        .Add(graph.Recipe);
                    context.Set<RecipeVersionRow>().Add(graph.RecipeVersion);
                    context.BrewPlans.Add(graph.Plan);

                    await scope.FlushAsync(cancellationToken);

                    graph.Recipe.CurrentVersionId = graph.RecipeVersion.Id;
                    graph.Revision.BrewPlan = graph.Plan;
                    context.Set<BrewPlanRevisionRow>().Add(graph.Revision);
                    context.Set<RecipeIngredientRow>().Add(graph.RecipeIngredient);
                    context.Set<RecipeStepRow>().Add(graph.RecipeStep);
                    context.Set<BrewPlanIngredientRow>().Add(graph.PlanIngredient);
                    context.Set<BrewPlanStepRow>().Add(graph.PlanStep);
                    context.Set<BrewPlanEquipmentRow>().Add(graph.PlanEquipment);
                    context.Set<BrewPlanWaterRow>().Add(graph.PlanWater);
                    context.Set<BrewPlanWaterAdditionRow>().Add(graph.WaterAddition);
                    context.Set<EquipmentRow>().Add(graph.Equipment);
                    await scope.FlushAsync(cancellationToken);
                    return null;
                }
            );
        }

        await using (var draftRead = database.CreateContext())
        {
            await database.AssertRuntimeIdentityAsync(draftRead);
            var draft = await draftRead
                .BrewPlans.AsNoTrackingWithIdentityResolution()
                .Include(plan => plan.BrewPlanRevisionByUserIdIdFrozenRevisionId)
                .SingleAsync(plan => plan.Id == graph.Plan.Id);
            Assert.Equal("Draft", draft.Status);
            Assert.Null(draft.FrozenAt);
            Assert.Null(draft.FrozenRevisionId);
            Assert.Null(draft.BrewPlanRevisionByUserIdIdFrozenRevisionId);
        }

        var frozenAt = new DateTimeOffset(2026, 10, 8, 13, 0, 0, TimeSpan.Zero);
        await using (var freeze = database.CreateContext())
        {
            await database.AssertRuntimeIdentityAsync(freeze);
            var plan = await freeze.BrewPlans.SingleAsync(row => row.Id == graph.Plan.Id);
            plan.FrozenAt = frozenAt;
            plan.FrozenRevisionId = plan.CurrentRevisionId;
            await new EfUnitOfWork(freeze, TimeProvider.System).ExecuteAsync<object?>(
                (_, _) => Task.FromResult<object?>(null)
            );
        }

        await using var read = database.CreateContext();
        await database.AssertRuntimeIdentityAsync(read);
        var storedPlan = await read
            .BrewPlans.AsNoTrackingWithIdentityResolution()
            .Include(plan => plan.BrewPlanRevisionByUserIdIdCurrentRevisionId)
                .ThenInclude(revision => revision.BrewPlan)
            .Include(plan => plan.BrewPlanRevisionByUserIdIdFrozenRevisionId)
            .SingleAsync(plan => plan.Id == graph.Plan.Id);
        Assert.Equal(graph.Plan.Id, storedPlan.Id);
        Assert.Equal(graph.RecipeVersion.Id, storedPlan.SourceRecipeVersionId);
        Assert.Equal(new DateOnly(2026, 10, 20), storedPlan.ScheduledOn);
        Assert.Equal(frozenAt, storedPlan.FrozenAt);
        Assert.Equal(graph.Revision.Id, storedPlan.BrewPlanRevisionByUserIdIdCurrentRevisionId.Id);
        Assert.Equal(graph.Revision.Id, storedPlan.BrewPlanRevisionByUserIdIdFrozenRevisionId!.Id);
        Assert.Same(
            storedPlan.BrewPlanRevisionByUserIdIdCurrentRevisionId,
            storedPlan.BrewPlanRevisionByUserIdIdFrozenRevisionId
        );
        Assert.Same(storedPlan, storedPlan.BrewPlanRevisionByUserIdIdCurrentRevisionId.BrewPlan);

        var revision = await read.Set<BrewPlanRevisionRow>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == graph.Revision.Id);
        Assert.Equal(graph.Plan.Id, revision.BrewPlanId);
        Assert.Equal(graph.RecipeVersion.Id, revision.SourceRecipeVersionId);
        Assert.Equal(20_000.000001m, revision.TargetVolumeMl);
        var recipe = await read.Set<RecipeRow>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == graph.Recipe.Id);
        Assert.Equal(graph.RecipeVersion.Id, recipe.CurrentVersionId);
        var recipeVersion = await read.Set<RecipeVersionRow>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == graph.RecipeVersion.Id);
        Assert.Equal(12.500001m, recipeVersion.TargetOgBrix);
        var recipeIngredient = await read.Set<RecipeIngredientRow>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == graph.RecipeIngredient.Id);
        Assert.Equal("Pilsner malt", recipeIngredient.OriginalName);
        Assert.Equal(5_000m, recipeIngredient.Amount);
        var recipeStep = await read.Set<RecipeStepRow>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == graph.RecipeStep.Id);
        Assert.Equal(3_600, recipeStep.DurationSeconds);
        Assert.Equal(graph.RecipeIngredient.Id, recipeStep.IngredientId);
        var planIngredient = await read.Set<BrewPlanIngredientRow>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == graph.PlanIngredient.Id);
        Assert.Equal("Pilsner malt", planIngredient.OriginalName);
        Assert.Null(planIngredient.CanonicalIngredientId);
        Assert.Equal("AssumedAvailable", planIngredient.StockMode);
        Assert.Equal(graph.RecipeIngredient.Id, planIngredient.SourceIngredientId);
        var planStep = await read.Set<BrewPlanStepRow>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == graph.PlanStep.Id);
        Assert.Equal(graph.RecipeStep.Id, planStep.SourceStepId);
        Assert.Equal(65m, planStep.TemperatureMinC);
        var planEquipment = await read.Set<BrewPlanEquipmentRow>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == graph.PlanEquipment.Id);
        Assert.Equal("Plan kettle, frozen choice", planEquipment.NameSnapshot);
        Assert.Equal(40_000m, planEquipment.CapacityMl);
        var planWater = await read.Set<BrewPlanWaterRow>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == graph.PlanWater.Id);
        Assert.Equal("UnknownSource", planWater.TreatmentState);
        Assert.Null(planWater.SourceCaPpm);
        var waterAddition = await read.Set<BrewPlanWaterAdditionRow>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == graph.WaterAddition.Id);
        Assert.Equal(graph.PlanWater.Id, waterAddition.WaterGroupId);
        Assert.Equal(graph.PlanIngredient.Id, waterAddition.IngredientId);
    }
}
