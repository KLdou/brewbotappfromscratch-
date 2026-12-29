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

    [Fact]
    public async Task Actual_result_provenance_round_trips_and_remains_immutable_after_step_selection_and_role_changes()
    {
        await using var database = await OwnedRoundTripDatabase.CreateAsync();
        var graph = BrewingGraph.Create();
        var inventory = graph.InventoryGraph;
        var plan = inventory.PlanGraph;
        var startAt = new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
        var originalEndAt = new DateTimeOffset(2026, 12, 15, 11, 30, 0, TimeSpan.Zero);
        var updatedEndAt = new DateTimeOffset(2026, 12, 15, 11, 40, 0, TimeSpan.Zero);

        var secondStepId = Guid.NewGuid();
        var forecastCalcId = Guid.NewGuid();
        var historicalCalcId = Guid.NewGuid();
        var incompleteCalcId = Guid.NewGuid();
        var preBoilSelectionId = Guid.NewGuid();
        var historicalInputId = Guid.NewGuid();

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
                    plan.Plan.FrozenAt = startAt;
                    await scope.FlushAsync(token);

                    graph.Session.BoilStepId = null;
                    graph.SessionStep.ActualStartAt = startAt;
                    graph.SessionStep.ActualEndAt = originalEndAt;
                    graph.SessionStep.Status = "Completed";
                    graph.SessionStep.ConcurrencyVersion = 1;

                    write.Set<BrewSessionRow>().Add(graph.Session);
                    await scope.FlushAsync(token);

                    var secondStep = new BrewSessionStepRow
                    {
                        Id = secondStepId,
                        UserId = graph.Session.UserId,
                        BrewSessionId = graph.Session.Id,
                        BrewPlanId = graph.Session.BrewPlanId,
                        PlanRevisionId = graph.Session.PlanRevisionId,
                        Kind = "Timed",
                        NameSnapshot = "Alternate boil step",
                        Position = 2,
                        Status = "Completed",
                        ActualStartAt = startAt.AddMinutes(5),
                        ActualEndAt = originalEndAt.AddMinutes(5),
                        CreatedAt = startAt,
                        UpdatedAt = startAt,
                        ConcurrencyVersion = 1,
                    };

                    write.Set<BrewSessionStepRow>().Add(graph.SessionStep);
                    write.Set<BrewSessionStepRow>().Add(secondStep);
                    write.Set<BrewMeasurementRow>().Add(graph.Measurement);
                    write.Set<BrewMeasurementRow>().Add(graph.OriginalExtractMeasurement);
                    await scope.FlushAsync(token);

                    graph.Session.BoilStepId = graph.SessionStep.Id;
                    write.Set<MeasurementRevisionRow>().Add(graph.MeasurementRevision);
                    write.Set<MeasurementRevisionRow>().Add(graph.OriginalExtractRevision);
                    write.Set<MeasurementCorrectionRow>().Add(graph.Correction);
                    write
                        .Set<BrewMeasurementSelectionRow>()
                        .Add(
                            new BrewMeasurementSelectionRow
                            {
                                Id = preBoilSelectionId,
                                UserId = graph.Session.UserId,
                                BrewSessionId = graph.Session.Id,
                                Role = "PreBoilGravity",
                                MeasurementId = graph.Measurement.Id,
                                OperationId = inventory.Operation.Id,
                                CreatedAt = startAt,
                                UpdatedAt = startAt,
                                ConcurrencyVersion = 1,
                            }
                        );

                    write
                        .Set<BrewCalculationRow>()
                        .AddRange(
                            new BrewCalculationRow
                            {
                                Id = forecastCalcId,
                                UserId = graph.Session.UserId,
                                BrewPlanId = graph.Session.BrewPlanId,
                                PlanRevisionId = graph.Session.PlanRevisionId,
                                BrewSessionId = graph.Session.Id,
                                Scope = "ActualForecast",
                                PlanVersion = 1,
                                SessionVersion = 1,
                                EngineVersion = "1.0.0",
                                EfficiencySource = "Unknown",
                                MissingInputCodes = [],
                                CreatedAt = startAt,
                            },
                            new BrewCalculationRow
                            {
                                Id = historicalCalcId,
                                UserId = graph.Session.UserId,
                                BrewPlanId = graph.Session.BrewPlanId,
                                PlanRevisionId = graph.Session.PlanRevisionId,
                                BrewSessionId = graph.Session.Id,
                                Scope = "ActualResult",
                                PlanVersion = 1,
                                SessionVersion = 1,
                                EngineVersion = "1.0.0",
                                EfficiencySource = "Unknown",
                                MissingInputCodes = [],
                                CreatedAt = originalEndAt,
                                BoilStepId = graph.SessionStep.Id,
                                BoilStepVersion = 1,
                                BoilStepStatus = "Completed",
                                BoilStartedAt = startAt,
                                BoilEndedAt = originalEndAt,
                            },
                            new BrewCalculationRow
                            {
                                Id = incompleteCalcId,
                                UserId = graph.Session.UserId,
                                BrewPlanId = graph.Session.BrewPlanId,
                                PlanRevisionId = graph.Session.PlanRevisionId,
                                BrewSessionId = graph.Session.Id,
                                Scope = "ActualResult",
                                PlanVersion = 1,
                                SessionVersion = 1,
                                EngineVersion = "1.0.0",
                                EfficiencySource = "Unknown",
                                MissingInputCodes = ["BOIL_END_MISSING"],
                                CreatedAt = originalEndAt.AddSeconds(1),
                                BoilStepId = graph.SessionStep.Id,
                                BoilStepVersion = 1,
                                BoilStepStatus = "Active",
                                BoilStartedAt = startAt,
                                BoilEndedAt = null,
                            }
                        );

                    write
                        .Set<CalculationMeasurementInputRow>()
                        .Add(
                            new CalculationMeasurementInputRow
                            {
                                Id = historicalInputId,
                                UserId = graph.Session.UserId,
                                CalculationId = historicalCalcId,
                                BrewSessionId = graph.Session.Id,
                                MeasurementRevisionId = graph.MeasurementRevision.Id,
                                CorrectionId = graph.Correction.Id,
                                Role = "PreBoilGravity",
                                CreatedAt = originalEndAt,
                            }
                        );

                    graph.Measurement.CurrentRevisionId = graph.MeasurementRevision.Id;
                    graph.OriginalExtractMeasurement.CurrentRevisionId = graph
                        .OriginalExtractRevision
                        .Id;
                    await scope.FlushAsync(token);
                    return null;
                }
            );
        }

        await using (var mutate = database.CreateContext())
        {
            await new EfUnitOfWork(mutate, TimeProvider.System).ExecuteAsync<object?>(
                async (scope, token) =>
                {
                    var step = await mutate
                        .Set<BrewSessionStepRow>()
                        .SingleAsync(row => row.Id == graph.SessionStep.Id, token);
                    step.ActualEndAt = updatedEndAt;
                    step.UpdatedAt = updatedEndAt;
                    step.ConcurrencyVersion = 2;

                    var session = await mutate
                        .Set<BrewSessionRow>()
                        .SingleAsync(row => row.Id == graph.Session.Id, token);
                    session.BoilStepId = secondStepId;
                    session.UpdatedAt = updatedEndAt;
                    await scope.FlushAsync(token);

                    session.BoilStepId = null;
                    session.UpdatedAt = updatedEndAt.AddSeconds(1);

                    var selection = await mutate
                        .Set<BrewMeasurementSelectionRow>()
                        .SingleAsync(row => row.Id == preBoilSelectionId, token);
                    selection.MeasurementId = graph.OriginalExtractMeasurement.Id;
                    selection.UpdatedAt = updatedEndAt;
                    await scope.FlushAsync(token);
                    return null;
                }
            );
        }

        await using var read = database.CreateContext();
        await database.AssertRuntimeIdentityAsync(read);

        var historical = await read.Set<BrewCalculationRow>()
            .AsNoTrackingWithIdentityResolution()
            .Include(row => row.BrewSessionStep)
            .Include(row => row.CalculationMeasurementInputItems)
            .SingleAsync(row => row.Id == historicalCalcId);
        Assert.Equal(graph.SessionStep.Id, historical.BoilStepId);
        Assert.Equal(1L, historical.BoilStepVersion);
        Assert.Equal("Completed", historical.BoilStepStatus);
        Assert.Equal(startAt, historical.BoilStartedAt);
        Assert.Equal(originalEndAt, historical.BoilEndedAt);
        Assert.Equal(updatedEndAt, historical.BrewSessionStep!.ActualEndAt);

        var input = Assert.Single(historical.CalculationMeasurementInputItems);
        Assert.Equal(historicalInputId, input.Id);
        Assert.Equal("PreBoilGravity", input.Role);
        Assert.Equal(graph.MeasurementRevision.Id, input.MeasurementRevisionId);
        Assert.Equal(graph.Correction.Id, input.CorrectionId);

        var forecast = await read.Set<BrewCalculationRow>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == forecastCalcId);
        Assert.Equal("ActualForecast", forecast.Scope);
        Assert.Null(forecast.BoilStepId);
        Assert.Null(forecast.BoilStepVersion);
        Assert.Null(forecast.BoilStepStatus);
        Assert.Null(forecast.BoilStartedAt);
        Assert.Null(forecast.BoilEndedAt);

        var incomplete = await read.Set<BrewCalculationRow>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == incompleteCalcId);
        Assert.Equal("Active", incomplete.BoilStepStatus);
        Assert.Equal(startAt, incomplete.BoilStartedAt);
        Assert.Null(incomplete.BoilEndedAt);

        var updatedSession = await read.Set<BrewSessionRow>()
            .AsNoTrackingWithIdentityResolution()
            .Include(row => row.BrewSessionStepByUserIdIdBoilStepId)
            .SingleAsync(row => row.Id == graph.Session.Id);
        Assert.Null(updatedSession.BoilStepId);
        Assert.Null(updatedSession.BrewSessionStepByUserIdIdBoilStepId);

        var stepWithCalculations = await read.Set<BrewSessionStepRow>()
            .AsNoTrackingWithIdentityResolution()
            .Include(row => row.BrewCalculationItems)
            .SingleAsync(row => row.Id == graph.SessionStep.Id);
        Assert.Equal(2, stepWithCalculations.BrewCalculationItems.Count);
        Assert.Contains(
            stepWithCalculations.BrewCalculationItems,
            row => row.Id == historicalCalcId
        );
        Assert.Contains(
            stepWithCalculations.BrewCalculationItems,
            row => row.Id == incompleteCalcId
        );
    }

    [Fact]
    public async Task Boil_step_snapshot_preserves_microsecond_timestamp_precision_and_session_navigation()
    {
        await using var database = await OwnedRoundTripDatabase.CreateAsync();
        var graph = BrewingGraph.Create();
        var inventory = graph.InventoryGraph;
        var plan = inventory.PlanGraph;
        var preciseStart = new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero).AddTicks(
            123_456 * 10
        );
        var preciseEnd = new DateTimeOffset(2026, 12, 15, 11, 30, 0, TimeSpan.Zero).AddTicks(
            654_321 * 10
        );
        var calcId = Guid.NewGuid();

        await using (var write = database.CreateContext())
        {
            await new EfUnitOfWork(write, TimeProvider.System).ExecuteAsync<object?>(
                async (scope, token) =>
                {
                    write.AppUsers.Add(inventory.User);
                    write.Set<DomainOperationRow>().Add(inventory.Operation);
                    write.Set<RecipeRow>().Add(plan.Recipe);
                    write.Set<RecipeVersionRow>().Add(plan.RecipeVersion);
                    write.BrewPlans.Add(plan.Plan);
                    await scope.FlushAsync(token);

                    plan.Recipe.CurrentVersionId = plan.RecipeVersion.Id;
                    plan.Revision.BrewPlan = plan.Plan;
                    write.Set<BrewPlanRevisionRow>().Add(plan.Revision);
                    plan.Plan.FrozenRevisionId = plan.Revision.Id;
                    plan.Plan.FrozenAt = preciseStart;
                    await scope.FlushAsync(token);

                    graph.Session.BoilStepId = null;
                    graph.SessionStep.PlanStepId = null;
                    graph.SessionStep.ActualStartAt = preciseStart;
                    graph.SessionStep.ActualEndAt = preciseEnd;
                    write.Set<BrewSessionRow>().Add(graph.Session);
                    await scope.FlushAsync(token);

                    write.Set<BrewSessionStepRow>().Add(graph.SessionStep);
                    await scope.FlushAsync(token);

                    graph.Session.BoilStepId = graph.SessionStep.Id;
                    write
                        .Set<BrewCalculationRow>()
                        .Add(
                            new BrewCalculationRow
                            {
                                Id = calcId,
                                UserId = graph.Session.UserId,
                                BrewPlanId = graph.Session.BrewPlanId,
                                PlanRevisionId = graph.Session.PlanRevisionId,
                                BrewSessionId = graph.Session.Id,
                                Scope = "ActualResult",
                                PlanVersion = 1,
                                SessionVersion = 1,
                                EngineVersion = "1.0.0",
                                EfficiencySource = "Unknown",
                                MissingInputCodes = [],
                                CreatedAt = preciseEnd,
                                BoilStepId = graph.SessionStep.Id,
                                BoilStepVersion = 1,
                                BoilStepStatus = "Completed",
                                BoilStartedAt = preciseStart,
                                BoilEndedAt = preciseEnd,
                            }
                        );
                    await scope.FlushAsync(token);
                    return null;
                }
            );
        }

        await using var read = database.CreateContext();
        var calc = await read.Set<BrewCalculationRow>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == calcId);
        Assert.Equal(preciseStart, calc.BoilStartedAt);
        Assert.Equal(preciseEnd, calc.BoilEndedAt);

        var session = await read.Set<BrewSessionRow>()
            .AsNoTrackingWithIdentityResolution()
            .Include(row => row.BrewSessionStepByUserIdIdBoilStepId)
            .SingleAsync(row => row.Id == graph.Session.Id);
        Assert.Equal(graph.SessionStep.Id, session.BoilStepId);
        Assert.Equal(graph.SessionStep.Id, session.BrewSessionStepByUserIdIdBoilStepId!.Id);

        var step = await read.Set<BrewSessionStepRow>()
            .AsNoTrackingWithIdentityResolution()
            .Include(row => row.BrewSessionByUserIdIdBoilStepIdItems)
            .SingleAsync(row => row.Id == graph.SessionStep.Id);
        Assert.Equal(graph.Session.Id, Assert.Single(step.BrewSessionByUserIdIdBoilStepIdItems).Id);
    }

    [Fact]
    public async Task Session_reminder_checkpoint_step_pointers_round_trip_with_distinct_navigations()
    {
        await using var database = await OwnedRoundTripDatabase.CreateAsync();
        var graph = BrewingGraph.Create();
        var inventory = graph.InventoryGraph;
        var plan = inventory.PlanGraph;
        var now = new DateTimeOffset(2026, 12, 29, 10, 0, 0, TimeSpan.Zero);

        var mashInStepId = Guid.NewGuid();
        var mashOutStepId = Guid.NewGuid();
        var gravityCheckStepId = Guid.NewGuid();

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
                    write.BrewPlans.Add(plan.Plan);
                    await scope.FlushAsync(token);

                    plan.Recipe.CurrentVersionId = plan.RecipeVersion.Id;
                    plan.Revision.BrewPlan = plan.Plan;
                    write.Set<BrewPlanRevisionRow>().Add(plan.Revision);
                    plan.Plan.FrozenRevisionId = plan.Revision.Id;
                    plan.Plan.FrozenAt = now;
                    await scope.FlushAsync(token);

                    graph.Session.BoilStepId = null;
                    graph.SessionStep.PlanStepId = null;
                    write.Set<BrewSessionRow>().Add(graph.Session);
                    await scope.FlushAsync(token);

                    write.Set<BrewSessionStepRow>().Add(graph.SessionStep);
                    write
                        .Set<BrewSessionStepRow>()
                        .AddRange(
                            new BrewSessionStepRow
                            {
                                Id = mashInStepId,
                                UserId = graph.Session.UserId,
                                BrewSessionId = graph.Session.Id,
                                BrewPlanId = graph.Session.BrewPlanId,
                                PlanRevisionId = graph.Session.PlanRevisionId,
                                Kind = "Timed",
                                NameSnapshot = "Mash In",
                                Position = 2,
                                Status = "Active",
                                CreatedAt = now,
                                UpdatedAt = now,
                                ConcurrencyVersion = 1,
                            },
                            new BrewSessionStepRow
                            {
                                Id = mashOutStepId,
                                UserId = graph.Session.UserId,
                                BrewSessionId = graph.Session.Id,
                                BrewPlanId = graph.Session.BrewPlanId,
                                PlanRevisionId = graph.Session.PlanRevisionId,
                                Kind = "Timed",
                                NameSnapshot = "Mash Out 78C",
                                Position = 3,
                                Status = "Pending",
                                CreatedAt = now,
                                UpdatedAt = now,
                                ConcurrencyVersion = 1,
                            },
                            new BrewSessionStepRow
                            {
                                Id = gravityCheckStepId,
                                UserId = graph.Session.UserId,
                                BrewSessionId = graph.Session.Id,
                                BrewPlanId = graph.Session.BrewPlanId,
                                PlanRevisionId = graph.Session.PlanRevisionId,
                                Kind = "Action",
                                NameSnapshot = "Chill End",
                                Position = 4,
                                Status = "Completed",
                                ActualStartAt = now,
                                ActualEndAt = now.AddMinutes(15),
                                CreatedAt = now,
                                UpdatedAt = now,
                                ConcurrencyVersion = 1,
                            }
                        );
                    await scope.FlushAsync(token);

                    graph.Session.BoilStepId = graph.SessionStep.Id;
                    graph.Session.MashInStepId = mashInStepId;
                    graph.Session.MashOutStepId = mashOutStepId;
                    graph.Session.GravityCheckStepId = gravityCheckStepId;
                    await scope.FlushAsync(token);
                    return null;
                }
            );
        }

        await using var read = database.CreateContext();
        await database.AssertRuntimeIdentityAsync(read);

        var session = await read.Set<BrewSessionRow>()
            .AsNoTrackingWithIdentityResolution()
            .Include(row => row.BrewSessionStepByUserIdIdBoilStepId)
            .Include(row => row.BrewSessionStepByUserIdIdMashInStepId)
            .Include(row => row.BrewSessionStepByUserIdIdMashOutStepId)
            .Include(row => row.BrewSessionStepByUserIdIdGravityCheckStepId)
            .SingleAsync(row => row.Id == graph.Session.Id);

        Assert.Equal(graph.SessionStep.Id, session.BoilStepId);
        Assert.Equal(mashInStepId, session.MashInStepId);
        Assert.Equal(mashOutStepId, session.MashOutStepId);
        Assert.Equal(gravityCheckStepId, session.GravityCheckStepId);
        Assert.Equal(graph.SessionStep.Id, session.BrewSessionStepByUserIdIdBoilStepId!.Id);
        Assert.Equal(mashInStepId, session.BrewSessionStepByUserIdIdMashInStepId!.Id);
        Assert.Equal(mashOutStepId, session.BrewSessionStepByUserIdIdMashOutStepId!.Id);
        Assert.Equal(gravityCheckStepId, session.BrewSessionStepByUserIdIdGravityCheckStepId!.Id);

        var mashInStep = await read.Set<BrewSessionStepRow>()
            .AsNoTrackingWithIdentityResolution()
            .Include(row => row.BrewSessionByUserIdIdMashInStepIdItems)
            .SingleAsync(row => row.Id == mashInStepId);
        Assert.Equal(
            graph.Session.Id,
            Assert.Single(mashInStep.BrewSessionByUserIdIdMashInStepIdItems).Id
        );

        var mashOutStep = await read.Set<BrewSessionStepRow>()
            .AsNoTrackingWithIdentityResolution()
            .Include(row => row.BrewSessionByUserIdIdMashOutStepIdItems)
            .SingleAsync(row => row.Id == mashOutStepId);
        Assert.Equal(
            graph.Session.Id,
            Assert.Single(mashOutStep.BrewSessionByUserIdIdMashOutStepIdItems).Id
        );

        var gravityStep = await read.Set<BrewSessionStepRow>()
            .AsNoTrackingWithIdentityResolution()
            .Include(row => row.BrewSessionByUserIdIdGravityCheckStepIdItems)
            .SingleAsync(row => row.Id == gravityCheckStepId);
        Assert.Equal(
            graph.Session.Id,
            Assert.Single(gravityStep.BrewSessionByUserIdIdGravityCheckStepIdItems).Id
        );
    }
}
