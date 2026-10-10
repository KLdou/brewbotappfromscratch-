using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.KnowledgeSharing;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.RoundTrip.IntegrationTests.Postgres;
using BrewBotApp.TestSupport.Fixtures;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BrewBotApp.RoundTrip.IntegrationTests.Modules;

public sealed class BrewingRoundTripTests
{
    [Fact]
    public async Task Actual_brew_graph_round_trips()
    {
        await using var database = await OwnedRoundTripDatabase.CreateAsync();
        var graph = BrewingGraph.Create();
        var inventory = graph.InventoryGraph;
        var plan = inventory.PlanGraph;
        await using (var write = database.CreateContext())
        {
            await database.AssertRuntimeIdentityAsync(write);
            await new EfUnitOfWork(write, TimeProvider.System).ExecuteAsync<object?>(
                async (scope, token) =>
                {
                    write.AppUsers.Add(inventory.User);
                    write.Set<DomainOperationRow>().Add(inventory.Operation);
                    write.Set<RecipeRow>().Add(plan.Recipe);
                    write.Set<RecipeVersionRow>().Add(plan.RecipeVersion);
                    write.Set<CanonicalIngredientRow>().Add(inventory.Canonical);
                    write.BrewPlans.Add(plan.Plan);
                    write.Set<EquipmentRow>().Add(plan.Equipment);
                    await scope.FlushAsync(token);

                    plan.Recipe.CurrentVersionId = plan.RecipeVersion.Id;
                    plan.Revision.BrewPlan = plan.Plan;
                    write.Set<BrewPlanRevisionRow>().Add(plan.Revision);
                    write.Set<RecipeIngredientRow>().Add(plan.RecipeIngredient);
                    write.Set<RecipeStepRow>().Add(plan.RecipeStep);
                    write.Set<BrewPlanIngredientRow>().Add(plan.PlanIngredient);
                    write.Set<BrewPlanIngredientRow>().Add(inventory.PlanIngredient);
                    write.Set<BrewPlanStepRow>().Add(plan.PlanStep);
                    write.Set<BrewPlanEquipmentRow>().Add(plan.PlanEquipment);
                    write.Set<BrewPlanWaterRow>().Add(plan.PlanWater);
                    write.Set<BrewPlanWaterAdditionRow>().Add(plan.WaterAddition);
                    plan.Plan.FrozenRevisionId = plan.Revision.Id;
                    plan.Plan.FrozenAt = new DateTimeOffset(2026, 10, 8, 13, 0, 0, TimeSpan.Zero);
                    await scope.FlushAsync(token);

                    write.Set<InventoryItemRow>().Add(inventory.Item);
                    write.Set<InventoryValuationRow>().Add(inventory.Valuation);
                    write.Set<InventoryTransactionRow>().Add(inventory.Transaction);
                    write.Set<InventoryReservationRow>().Add(inventory.Reservation);
                    write.Set<ReservationEventRow>().Add(inventory.ReservationEvent);
                    write.Set<InventoryMappingEventRow>().Add(inventory.Mapping);
                    write.Set<IngredientStockPolicyRow>().Add(inventory.StockPolicy);
                    write.Set<OperationStockLineRow>().Add(inventory.OperationLine);
                    write.Set<OperationStockLineRow>().Add(graph.OperationUsageLine);
                    write.Set<OperationPlanImpactRow>().Add(inventory.PlanImpact);
                    write.Set<DomainAuditRow>().Add(inventory.Audit);
                    write.Set<OperationExpectationRow>().Add(inventory.Expectation);
                    write.Set<BrewSessionRow>().Add(graph.Session);
                    write.Set<BrewSessionStepRow>().Add(graph.SessionStep);
                    write.Set<BrewIngredientUsageRow>().Add(graph.Usage);
                    write.Set<BrewIngredientUsageRow>().Add(graph.UnknownStockUsage);
                    write.Set<BrewMeasurementRow>().Add(graph.Measurement);
                    write.Set<BrewMeasurementRow>().Add(graph.OriginalExtractMeasurement);
                    await scope.FlushAsync(token);

                    write.Set<BrewUsageRevisionRow>().Add(graph.UsageRevision);
                    write.Set<UsageLedgerAllocationRow>().Add(graph.Allocation);
                    write.Set<MeasurementRevisionRow>().Add(graph.MeasurementRevision);
                    write.Set<MeasurementRevisionRow>().Add(graph.OriginalExtractRevision);
                    write.Set<MeasurementCorrectionRow>().Add(graph.Correction);
                    write.Set<BrewMeasurementSelectionRow>().Add(graph.Selection);
                    write.Set<BrewCalculationRow>().Add(graph.PlanCalculation);
                    write.Set<BrewCalculationRow>().Add(graph.ActualCalculation);
                    write.Set<CalculationUsageInputRow>().Add(graph.UsageInput);
                    write.Set<CalculationMeasurementInputRow>().Add(graph.MeasurementInput);
                    write.Set<BrewEventRow>().Add(graph.BrewEvent);
                    write.Set<BrewEquipmentUseRow>().Add(graph.EquipmentUse);
                    write.Set<PackagingEntryRow>().Add(graph.Packaging);
                    graph.Session.CurrentCalculationId = graph.ActualCalculation.Id;
                    graph.Usage.CurrentRevisionId = graph.UsageRevision.Id;
                    graph.Measurement.CurrentRevisionId = graph.MeasurementRevision.Id;
                    graph.OriginalExtractMeasurement.CurrentRevisionId = graph
                        .OriginalExtractRevision
                        .Id;
                    await scope.FlushAsync(token);

                    inventory.Item.CurrentValuationId = inventory.Valuation.Id;
                    await scope.FlushAsync(token);
                    return null;
                }
            );
        }

        await using var read = database.CreateContext();
        await database.AssertRuntimeIdentityAsync(read);
        var session = await read.Set<BrewSessionRow>()
            .AsNoTrackingWithIdentityResolution()
            .Include(row => row.BrewPlan)
            .Include(row => row.BrewCalculation)
            .SingleAsync(row => row.Id == graph.Session.Id);
        Assert.Equal(plan.Plan.Id, session.BrewPlanId);
        Assert.Equal(plan.Revision.Id, session.PlanRevisionId);
        Assert.Equal("October brew", session.BrewPlan.Name);
        Assert.Equal(graph.ActualCalculation.Id, session.BrewCalculation!.Id);
        Assert.Same(session, session.BrewPlan.BrewSessionItem);

        var sessionStep = await read.Set<BrewSessionStepRow>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == graph.SessionStep.Id);
        Assert.Equal(plan.PlanStep.Id, sessionStep.PlanStepId);
        Assert.Equal(session.Id, sessionStep.BrewSessionId);
        Assert.Equal("Completed", sessionStep.Status);

        var usage = await read.Set<BrewIngredientUsageRow>()
            .AsNoTrackingWithIdentityResolution()
            .Include(row => row.BrewUsageRevision)
            .Include(row => row.BrewUsageRevisionItems)
            .Include(row => row.UsageLedgerAllocationItems)
            .SingleAsync(row => row.Id == graph.Usage.Id);
        Assert.Equal(inventory.Item.Id, usage.InventoryItemId);
        Assert.Equal(graph.UsageRevision.Id, usage.CurrentRevisionId);
        Assert.Equal("Pilsner malt", usage.BrewUsageRevision!.OriginalName);
        Assert.Equal(100m, usage.BrewUsageRevision.Amount);
        Assert.Equal(-100m, usage.UsageLedgerAllocationItems.Single().ConsumedDelta);
        Assert.Equal(graph.UsageRevision.Id, usage.BrewUsageRevisionItems.Single().Id);
        var unknownStockUsage = await read.Set<BrewIngredientUsageRow>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == graph.UnknownStockUsage.Id);
        Assert.Equal("AssumedAvailable", unknownStockUsage.StockMode);
        Assert.Null(unknownStockUsage.InventoryItemId);
        Assert.Null(unknownStockUsage.CanonicalIngredientId);

        var allocation = await read.Set<UsageLedgerAllocationRow>()
            .AsNoTrackingWithIdentityResolution()
            .Include(row => row.BrewIngredientUsage)
            .SingleAsync(row => row.Id == graph.Allocation.Id);
        Assert.Equal(graph.Usage.Id, allocation.UsageId);
        Assert.Equal(graph.Usage.Id, allocation.BrewIngredientUsage.Id);

        var measurement = await read.Set<BrewMeasurementRow>()
            .AsNoTrackingWithIdentityResolution()
            .Include(row => row.MeasurementRevision)
            .Include(row => row.MeasurementRevisionItems)
            .Include(row => row.BrewMeasurementSelectionItems)
            .SingleAsync(row => row.Id == graph.Measurement.Id);
        Assert.Equal(graph.MeasurementRevision.Id, measurement.CurrentRevisionId);
        Assert.Equal(7.125123456789m, measurement.MeasurementRevision!.RawValue);
        Assert.Equal(new DateOnly(2026, 10, 8), measurement.MeasurementRevision.ObservedOn);
        Assert.Null(measurement.MeasurementRevision.ObservedAt);
        Assert.Equal("Brix", measurement.MeasurementRevision.RawUnit);
        Assert.Equal(graph.Selection.Id, measurement.BrewMeasurementSelectionItems.Single().Id);
        var originalExtract = await read.Set<BrewMeasurementRow>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == graph.OriginalExtractMeasurement.Id);
        Assert.Equal(graph.OriginalExtractRevision.Id, originalExtract.CurrentRevisionId);

        var correction = await read.Set<MeasurementCorrectionRow>()
            .AsNoTrackingWithIdentityResolution()
            .Include(row => row.MeasurementRevisionByUserIdBrewSessionIdMeasurementRevisionId)
            .Include(row => row.MeasurementRevisionByUserIdBrewSessionIdOriginalExtractRevisionId)
            .SingleAsync(row => row.Id == graph.Correction.Id);
        Assert.Equal(1.025m, correction.CorrectedValue);
        Assert.Equal(
            graph.MeasurementRevision.Id,
            correction.MeasurementRevisionByUserIdBrewSessionIdMeasurementRevisionId.Id
        );
        Assert.Equal(
            graph.OriginalExtractRevision.Id,
            correction.MeasurementRevisionByUserIdBrewSessionIdOriginalExtractRevisionId!.Id
        );

        var actualCalculation = await read.Set<BrewCalculationRow>()
            .AsNoTrackingWithIdentityResolution()
            .Include(row => row.BrewSession)
            .Include(row => row.CalculationUsageInputItems)
                .ThenInclude(input => input.BrewUsageRevision)
            .Include(row => row.CalculationMeasurementInputItems)
                .ThenInclude(input => input.MeasurementRevision)
            .SingleAsync(row => row.Id == graph.ActualCalculation.Id);
        Assert.Equal(graph.Session.Id, actualCalculation.BrewSessionId);
        Assert.Equal(graph.Session.Id, actualCalculation.BrewSession!.Id);
        Assert.Equal(
            graph.UsageRevision.Id,
            actualCalculation.CalculationUsageInputItems.Single().BrewUsageRevision.Id
        );
        Assert.Equal(
            graph.MeasurementRevision.Id,
            actualCalculation.CalculationMeasurementInputItems.Single().MeasurementRevision.Id
        );
        Assert.Equal(
            "Unknown",
            actualCalculation.CalculationUsageInputItems.Single().EffectiveAlphaAcidPercentSource
        );
        var planCalculation = await read.Set<BrewCalculationRow>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == graph.PlanCalculation.Id);
        Assert.Null(planCalculation.BrewSessionId);
        Assert.Equal("Plan", planCalculation.Scope);
        var usageInput = await read.Set<CalculationUsageInputRow>()
            .AsNoTrackingWithIdentityResolution()
            .Include(row => row.BrewCalculation)
            .SingleAsync(row => row.Id == graph.UsageInput.Id);
        Assert.Equal(graph.ActualCalculation.Id, usageInput.BrewCalculation.Id);
        Assert.Equal(80.123456m, usageInput.EffectiveExtractAsIsPercent);
        var measurementInput = await read.Set<CalculationMeasurementInputRow>()
            .AsNoTrackingWithIdentityResolution()
            .Include(row => row.BrewCalculation)
            .SingleAsync(row => row.Id == graph.MeasurementInput.Id);
        Assert.Equal(graph.ActualCalculation.Id, measurementInput.BrewCalculation.Id);
        Assert.Equal(graph.Correction.Id, measurementInput.CorrectionId);

        var brewEvent = await read.Set<BrewEventRow>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == graph.BrewEvent.Id);
        Assert.Equal(graph.Usage.Id, brewEvent.UsageId);
        Assert.Equal("IngredientRecorded", brewEvent.Kind);
        var equipmentUse = await read.Set<BrewEquipmentUseRow>()
            .AsNoTrackingWithIdentityResolution()
            .Include(row => row.Equipment)
            .Include(row => row.BrewPlanEquipment)
            .SingleAsync(row => row.Id == graph.EquipmentUse.Id);
        Assert.Equal("Plan kettle, frozen choice", equipmentUse.NameSnapshot);
        Assert.Equal(graph.InventoryGraph.PlanGraph.Equipment.Id, equipmentUse.Equipment.Id);
        Assert.Equal(
            graph.InventoryGraph.PlanGraph.PlanEquipment.Id,
            equipmentUse.BrewPlanEquipment!.Id
        );
        var packaging = await read.Set<PackagingEntryRow>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == graph.Packaging.Id);
        Assert.Equal(new DateOnly(2026, 10, 15), packaging.PackagedOn);
        Assert.Equal(40, packaging.FilledCount);
        var operationLine = await read.Set<OperationStockLineRow>()
            .AsNoTrackingWithIdentityResolution()
            .Include(row => row.BrewIngredientUsage)
            .SingleAsync(row => row.Id == graph.OperationUsageLine.Id);
        Assert.Equal(graph.Usage.Id, operationLine.BrewIngredientUsage!.Id);
    }
}
