using BrewBotApp.Application.BrewPlans.Commands;
using BrewBotApp.Application.BrewPlans.Models.Commands;
using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Equipment.Commands;
using BrewBotApp.Application.Equipment.Models.Commands;
using BrewBotApp.Application.Equipment.Models.Results;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Inventory.Receipts;
using BrewBotApp.Application.Recipes.Commands;
using BrewBotApp.Application.Recipes.Models.Commands;
using BrewBotApp.Application.Recipes.Models.Results;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Postgres.IntegrationTests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Postgres.IntegrationTests.Commands;

public sealed class PlanWorkflowDatabaseTests(OwnedPersistenceFixture fixture)
    : IClassFixture<OwnedPersistenceFixture>
{
    private readonly OwnedPersistenceFixture fixture = fixture;

    [Fact]
    public async Task Draft_commands_persist_recipe_snapshots_updates_equipment_unknown_water_substitution_and_revision_history_on_postgresql()
    {
        await this.AssertOwnedDatabaseIdentityAsync();

        var ownerA = Guid.NewGuid();
        var canonicalPilsnerId = Guid.NewGuid();
        var canonicalMarisOtterId = Guid.NewGuid();
        await this.SeedOwnerAsync(ownerA);
        await this.SeedCanonicalIngredientAsync(
            canonicalPilsnerId,
            $"pilsner.{canonicalPilsnerId:N}",
            "Weyermann Pilsner",
            "Malt"
        );
        await this.SeedCanonicalIngredientAsync(
            canonicalMarisOtterId,
            $"maris.{canonicalMarisOtterId:N}",
            "Maris Otter",
            "Malt"
        );

        var t0 = new DateTimeOffset(2026, 12, 30, 8, 0, 0, TimeSpan.Zero);
        var clock = new ControlledTimeProvider(t0);

        // Seed tracked stock to prove draft commands create no premature reservations.
        await this.RecordStockReceiptAsync(
            ownerA,
            clock,
            "pw-draft-rcpt-1",
            "Weyermann Pilsner",
            10m,
            "kg",
            canonicalPilsnerId
        );

        // Seed real recipe and equipment.
        var recipe = await this.CreateSampleRecipeAsync(
            ownerA,
            clock,
            "pw-draft-rec-1",
            "Czech Pilsner Base",
            canonicalPilsnerId,
            4500m
        );
        var equipment = await this.CreateSampleKettleAsync(
            ownerA,
            clock,
            "pw-draft-eq-1",
            "Plan Kettle 35"
        );
        var powerId = equipment.Equipment.Powers.Single(p => p.Watts == 1800).PowerId;

        // 1. CreateDraftPlanAsync from real recipe version
        clock.SetUtcNow(t0.AddMinutes(5));
        CreateBrewPlanDraftResult created;
        await using (var scope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var res = await scope
                .ServiceProvider.GetRequiredService<IBrewPlanDraftCommands>()
                .CreateDraftPlanAsync(
                    new CreateBrewPlanDraftCommand(
                        IdempotencyKey: "pw-draft-create-1",
                        SourceRecipeVersionId: recipe.Recipe.CurrentVersionId,
                        Name: "Weekend Pilsner Plan",
                        Notes: "Initial draft from recipe",
                        Targets: new BrewPlanTargetsInput(
                            TargetVolumeMl: 20000m,
                            TargetVolumeBasis: "IntoFermenter",
                            TargetOgBrix: 12.1m,
                            TargetFgBrix: 2.5m,
                            TargetAbvPercent: 4.9m,
                            TargetIbu: 38m,
                            TargetColorEbc: 8.5m,
                            EfficiencyPercent: 75m,
                            EfficiencyBasis: "MashExtraction"
                        ),
                        Ingredients:
                        [
                            new BrewPlanIngredientInput(
                                OriginalName: "Weyermann Pilsner",
                                Amount: 4500m,
                                Unit: "g",
                                Position: 0,
                                Stage: "Mash",
                                ClientKey: "malt-1",
                                SourceIngredientId: recipe.Recipe.Ingredients[0].IngredientId,
                                CanonicalIngredientId: canonicalPilsnerId,
                                IngredientKind: "Malt",
                                ExtractPercent: 80m,
                                ExtractBasis: "DryBasis"
                            ),
                            new BrewPlanIngredientInput(
                                OriginalName: "Saaz",
                                Amount: 60m,
                                Unit: "g",
                                Position: 1,
                                Stage: "Boil",
                                StockMode: "AssumedAvailable",
                                ClientKey: "hop-1",
                                SourceIngredientId: recipe.Recipe.Ingredients[1].IngredientId,
                                IngredientKind: "Hop",
                                AlphaAcidPercent: 3.5m
                            ),
                        ],
                        Steps:
                        [
                            new BrewPlanStepInput(
                                Kind: "Timed",
                                Position: 0,
                                Name: "Mash",
                                ClientKey: "step-mash",
                                IngredientClientKey: "malt-1",
                                SourceStepId: recipe.Recipe.Steps[0].StepId,
                                DurationSeconds: 3600,
                                TemperatureMinC: 65m,
                                TemperatureMaxC: 67m
                            ),
                            new BrewPlanStepInput(
                                Kind: "Timed",
                                Position: 1,
                                Name: "Boil",
                                ClientKey: "step-boil",
                                IngredientClientKey: "hop-1",
                                SourceStepId: recipe.Recipe.Steps[1].StepId,
                                DurationSeconds: 3600,
                                RelativeOffsetSeconds: 0
                            ),
                        ]
                    )
                );
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            created = res.Value!;
            Assert.False(created.WasReplayed);
        }

        var planId = created.PlanDetails.Metadata.PlanId;
        var rev1Id = created.PlanDetails.Revision.RevisionId;

        await using (var verify = this.CreateDbContext())
        {
            var plan = await verify
                .Set<BrewPlanRow>()
                .AsNoTracking()
                .SingleAsync(x => x.Id == planId);
            Assert.Equal("Draft", plan.Status);
            Assert.Equal(1L, plan.ConcurrencyVersion);
            Assert.Equal(rev1Id, plan.CurrentRevisionId);
            Assert.Null(plan.FrozenRevisionId);
            Assert.Equal(recipe.Recipe.CurrentVersionId, plan.SourceRecipeVersionId);

            var rev1 = await verify
                .Set<BrewPlanRevisionRow>()
                .AsNoTracking()
                .SingleAsync(x => x.Id == rev1Id);
            Assert.Equal(1, rev1.RevisionNumber);
            Assert.Equal(20000m, rev1.TargetVolumeMl);

            var rev1Ingredients = await verify
                .Set<BrewPlanIngredientRow>()
                .AsNoTracking()
                .Where(x => x.PlanRevisionId == rev1Id)
                .OrderBy(x => x.Position)
                .ToListAsync();
            Assert.Equal(2, rev1Ingredients.Count);
            Assert.Equal("Weyermann Pilsner", rev1Ingredients[0].OriginalName);
            Assert.Equal(4500m, rev1Ingredients[0].Amount);
            Assert.Equal(canonicalPilsnerId, rev1Ingredients[0].CanonicalIngredientId);

            var rev1Steps = await verify
                .Set<BrewPlanStepRow>()
                .AsNoTracking()
                .Where(x => x.PlanRevisionId == rev1Id)
                .ToListAsync();
            Assert.Equal(2, rev1Steps.Count);

            Assert.Equal(
                0,
                await verify
                    .Set<InventoryReservationRow>()
                    .AsNoTracking()
                    .CountAsync(x => x.BrewPlanId == planId)
            );
        }

        // 2. UpdateDraftPlanAsync (v1 -> v2, new revision history)
        clock.SetUtcNow(t0.AddMinutes(10));
        UpdateBrewPlanDraftResult updated;
        await using (var scope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var res = await scope
                .ServiceProvider.GetRequiredService<IBrewPlanDraftCommands>()
                .UpdateDraftPlanAsync(
                    new UpdateBrewPlanDraftCommand(
                        IdempotencyKey: "pw-draft-upd-1",
                        BrewPlanId: planId,
                        ExpectedConcurrencyVersion: 1L,
                        Name: BrewPlanFieldPatch<string>.Set("Weekend Pilsner Scaled"),
                        Notes: BrewPlanFieldPatch<string?>.Set("Adjusted target volume"),
                        RevisionName: BrewPlanFieldPatch<string>.Set("Scaled Rev 2"),
                        Targets: BrewPlanFieldPatch<BrewPlanTargetsInput?>.Set(
                            new BrewPlanTargetsInput(
                                TargetVolumeMl: 21000m,
                                TargetVolumeBasis: "IntoFermenter",
                                TargetOgBrix: 12.2m,
                                TargetFgBrix: 2.5m,
                                TargetAbvPercent: 5.0m,
                                TargetIbu: 38m,
                                TargetColorEbc: 8.5m,
                                EfficiencyPercent: 75m,
                                EfficiencyBasis: "MashExtraction"
                            )
                        )
                    )
                );
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            updated = res.Value!;
            Assert.False(updated.WasReplayed);
        }

        var rev2Id = updated.PlanDetails.Revision.RevisionId;
        Assert.NotEqual(rev1Id, rev2Id);

        // 3. SetDraftEquipmentAsync (v2 -> v3)
        clock.SetUtcNow(t0.AddMinutes(15));
        SetBrewPlanEquipmentResult eqResult;
        await using (var scope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var res = await scope
                .ServiceProvider.GetRequiredService<IBrewPlanDraftCommands>()
                .SetDraftEquipmentAsync(
                    new SetBrewPlanEquipmentCommand(
                        IdempotencyKey: "pw-draft-eq-set-1",
                        BrewPlanId: planId,
                        ExpectedConcurrencyVersion: 2L,
                        Equipment:
                        [
                            new BrewPlanEquipmentSelectionInput(
                                EquipmentId: equipment.Equipment.Equipment.EquipmentId,
                                Role: "Kettle",
                                PowerId: powerId
                            ),
                        ],
                        RevisionName: "With Kettle Rev 3"
                    )
                );
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            eqResult = res.Value!;
            Assert.False(eqResult.WasReplayed);
        }

        var rev3Id = eqResult.RevisionId;

        // 4. SetDraftWaterAsync with unknown chemistry (v3 -> v4)
        clock.SetUtcNow(t0.AddMinutes(20));
        SetBrewPlanWaterResult waterResult;
        await using (var scope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var res = await scope
                .ServiceProvider.GetRequiredService<IBrewPlanDraftCommands>()
                .SetDraftWaterAsync(
                    new SetBrewPlanWaterCommand(
                        IdempotencyKey: "pw-draft-water-1",
                        BrewPlanId: planId,
                        ExpectedConcurrencyVersion: 3L,
                        WaterGroups:
                        [
                            new BrewPlanWaterGroupInput(
                                Kind: "Mash",
                                SourceName: "Municipal Tap",
                                VolumeMl: 18000m,
                                TreatmentState: "UnknownSource",
                                Notes: "Chemistry lab report pending"
                            ),
                        ],
                        RevisionName: "Unknown Water Rev 4"
                    )
                );
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            waterResult = res.Value!;
            Assert.False(waterResult.WasReplayed);
        }

        var rev4Id = waterResult.RevisionId;
        Guid targetMaltIngredientId;
        await using (var lookup = this.CreateDbContext())
        {
            targetMaltIngredientId = await lookup
                .Set<BrewPlanIngredientRow>()
                .AsNoTracking()
                .Where(x => x.PlanRevisionId == rev4Id && x.OriginalName == "Weyermann Pilsner")
                .Select(x => x.Id)
                .SingleAsync();
        }

        // 5. ApplyDraftSubstitutionAsync with revised quantity (v4 -> v5)
        clock.SetUtcNow(t0.AddMinutes(25));
        ApplyBrewPlanSubstitutionResult subResult;
        await using (var scope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var res = await scope
                .ServiceProvider.GetRequiredService<IBrewPlanDraftCommands>()
                .ApplyDraftSubstitutionAsync(
                    new ApplyBrewPlanSubstitutionCommand(
                        IdempotencyKey: "pw-draft-sub-1",
                        BrewPlanId: planId,
                        ExpectedConcurrencyVersion: 4L,
                        TargetPlanIngredientId: targetMaltIngredientId,
                        OriginalName: "Maris Otter",
                        Amount: 4800m,
                        Unit: "g",
                        PropertyBasis: "Explicit",
                        StockMode: "Tracked",
                        CanonicalIngredientId: canonicalMarisOtterId,
                        IngredientKind: "Malt",
                        Stage: "Mash",
                        ExtractPercent: 81m,
                        ExtractBasis: "DryBasis",
                        RevisionName: "Substituted Malt Rev 5"
                    )
                );
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            subResult = res.Value!;
            Assert.False(subResult.WasReplayed);
        }

        var rev5Id = subResult.RevisionId;

        // Verify durable current revision vs history, equipment, unknown water, substitution,
        // no source recipe mutation, and no premature reservations in a fresh DbContext.
        await using (var verify = this.CreateDbContext())
        {
            var plan = await verify
                .Set<BrewPlanRow>()
                .AsNoTracking()
                .SingleAsync(x => x.Id == planId);
            Assert.Equal("Draft", plan.Status);
            Assert.Equal("Weekend Pilsner Scaled", plan.Name);
            Assert.Equal(5L, plan.ConcurrencyVersion);
            Assert.Equal(rev5Id, plan.CurrentRevisionId);
            Assert.Null(plan.FrozenRevisionId);

            var revisions = await verify
                .Set<BrewPlanRevisionRow>()
                .AsNoTracking()
                .Where(x => x.BrewPlanId == planId)
                .OrderBy(x => x.RevisionNumber)
                .ToListAsync();
            Assert.Equal(5, revisions.Count);
            Assert.Equal([1, 2, 3, 4, 5], revisions.Select(r => r.RevisionNumber).ToArray());
            Assert.Equal(20000m, revisions[0].TargetVolumeMl);
            Assert.Equal(21000m, revisions[4].TargetVolumeMl);

            var eqRows = await verify
                .Set<BrewPlanEquipmentRow>()
                .AsNoTracking()
                .Where(x => x.PlanRevisionId == rev5Id)
                .ToListAsync();
            var eqRow = Assert.Single(eqRows);
            Assert.Equal(equipment.Equipment.Equipment.EquipmentId, eqRow.EquipmentId);
            Assert.Equal(powerId, eqRow.PowerId);
            Assert.Equal("Kettle", eqRow.Role);
            Assert.Equal("Plan Kettle 35", eqRow.NameSnapshot);
            Assert.Equal(1800, eqRow.Watts);

            var waterRows = await verify
                .Set<BrewPlanWaterRow>()
                .AsNoTracking()
                .Where(x => x.PlanRevisionId == rev5Id)
                .ToListAsync();
            var waterRow = Assert.Single(waterRows);
            Assert.Equal("Mash", waterRow.Kind);
            Assert.Equal("UnknownSource", waterRow.TreatmentState);
            Assert.Equal("Municipal Tap", waterRow.SourceName);
            Assert.Equal(18000m, waterRow.VolumeMl);
            Assert.Null(waterRow.SourceCaPpm);
            Assert.Null(waterRow.SourceClPpm);

            var rev4Malt = await verify
                .Set<BrewPlanIngredientRow>()
                .AsNoTracking()
                .SingleAsync(x => x.PlanRevisionId == rev4Id && x.Position == 0);
            Assert.Equal("Weyermann Pilsner", rev4Malt.OriginalName);
            Assert.Equal(4500m, rev4Malt.Amount);
            Assert.Equal(canonicalPilsnerId, rev4Malt.CanonicalIngredientId);

            var rev5Malt = await verify
                .Set<BrewPlanIngredientRow>()
                .AsNoTracking()
                .SingleAsync(x => x.PlanRevisionId == rev5Id && x.Position == 0);
            Assert.Equal("Maris Otter", rev5Malt.OriginalName);
            Assert.Equal(4800m, rev5Malt.Amount);
            Assert.Equal(canonicalMarisOtterId, rev5Malt.CanonicalIngredientId);

            // Source recipe must remain completely unmutated.
            var sourceRecipe = await verify
                .Set<RecipeRow>()
                .AsNoTracking()
                .SingleAsync(x => x.Id == recipe.Recipe.Recipe.RecipeId);
            Assert.Equal("Czech Pilsner Base", sourceRecipe.Name);
            Assert.Equal(1L, sourceRecipe.ConcurrencyVersion);

            var sourceMalt = await verify
                .Set<RecipeIngredientRow>()
                .AsNoTracking()
                .SingleAsync(x =>
                    x.RecipeVersionId == recipe.Recipe.CurrentVersionId && x.Position == 0
                );
            Assert.Equal("Weyermann Pilsner", sourceMalt.OriginalName);
            Assert.Equal(4500m, sourceMalt.Amount);
            Assert.Equal(canonicalPilsnerId, sourceMalt.CanonicalIngredientId);

            // No premature reservations during draft editing.
            Assert.Equal(
                0,
                await verify
                    .Set<InventoryReservationRow>()
                    .AsNoTracking()
                    .CountAsync(x => x.BrewPlanId == planId)
            );
        }
    }

    [Fact]
    public async Task Lifecycle_commands_drive_schedule_confirm_cancel_retry_archive_with_reservations_and_replay_on_postgresql()
    {
        await this.AssertOwnedDatabaseIdentityAsync();

        var ownerA = Guid.NewGuid();
        var canonicalPilsnerId = Guid.NewGuid();
        await this.SeedOwnerAsync(ownerA);
        await this.SeedCanonicalIngredientAsync(
            canonicalPilsnerId,
            $"pilsner.lc.{canonicalPilsnerId:N}",
            "Weyermann Pilsner",
            "Malt"
        );

        var t0 = new DateTimeOffset(2026, 12, 30, 9, 0, 0, TimeSpan.Zero);
        var clock = new ControlledTimeProvider(t0);

        var receipt = await this.RecordStockReceiptAsync(
            ownerA,
            clock,
            "pw-lc-rcpt-1",
            "Weyermann Pilsner",
            10m,
            "kg",
            canonicalPilsnerId
        );
        var recipe = await this.CreateSampleRecipeAsync(
            ownerA,
            clock,
            "pw-lc-rec-1",
            "Lifecycle Pilsner",
            canonicalPilsnerId,
            4000m
        );

        CreateBrewPlanDraftResult draft;
        await using (var scope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var res = await scope
                .ServiceProvider.GetRequiredService<IBrewPlanDraftCommands>()
                .CreateDraftPlanAsync(
                    new CreateBrewPlanDraftCommand(
                        IdempotencyKey: "pw-lc-create-1",
                        SourceRecipeVersionId: recipe.Recipe.CurrentVersionId,
                        Name: "Lifecycle Plan 1",
                        Ingredients:
                        [
                            new BrewPlanIngredientInput(
                                OriginalName: "Weyermann Pilsner",
                                Amount: 4000m,
                                Unit: "g",
                                Position: 0,
                                Stage: "Mash",
                                CanonicalIngredientId: canonicalPilsnerId,
                                IngredientKind: "Malt"
                            ),
                        ]
                    )
                );
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            draft = res.Value!;
        }

        var planId = draft.PlanDetails.Metadata.PlanId;

        // 1. SchedulePlanAsync (v1 -> v2) + replay
        clock.SetUtcNow(t0.AddMinutes(5));
        var schedCmd = new ScheduleBrewPlanCommand(
            IdempotencyKey: "pw-lc-sched-1",
            BrewPlanId: planId,
            ExpectedConcurrencyVersion: 1L,
            SchedulePrecision: "Date",
            ScheduledOn: new DateOnly(2027, 1, 15)
        );
        ScheduleBrewPlanResult schedResult;
        await using (var scope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var res = await scope
                .ServiceProvider.GetRequiredService<IBrewPlanLifecycleCommands>()
                .SchedulePlanAsync(schedCmd);
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            schedResult = res.Value!;
            Assert.False(schedResult.WasReplayed);
        }

        await using (var scope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var replay = await scope
                .ServiceProvider.GetRequiredService<IBrewPlanLifecycleCommands>()
                .SchedulePlanAsync(schedCmd);
            Assert.True(replay.IsSuccess, $"Unexpected error: {replay.Error}");
            Assert.True(replay.Value!.WasReplayed);
            Assert.Equal(schedResult.OperationId, replay.Value.OperationId);
        }

        // 2. ConfirmPlanAsync (v2 -> v3): active reservations, stock untouched, replay safe
        clock.SetUtcNow(t0.AddMinutes(10));
        var confirmCmd = new ConfirmBrewPlanCommand(
            IdempotencyKey: "pw-lc-confirm-1",
            BrewPlanId: planId,
            ExpectedConcurrencyVersion: 2L
        );
        ConfirmBrewPlanResult confirmResult;
        await using (var scope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var res = await scope
                .ServiceProvider.GetRequiredService<IBrewPlanLifecycleCommands>()
                .ConfirmPlanAsync(confirmCmd);
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            confirmResult = res.Value!;
            Assert.False(confirmResult.WasReplayed);
        }

        await using (var scope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var replay = await scope
                .ServiceProvider.GetRequiredService<IBrewPlanLifecycleCommands>()
                .ConfirmPlanAsync(confirmCmd);
            Assert.True(replay.IsSuccess, $"Unexpected error: {replay.Error}");
            Assert.True(replay.Value!.WasReplayed);
            Assert.Equal(confirmResult.OperationId, replay.Value.OperationId);
        }

        Guid reservationId;
        await using (var verify = this.CreateDbContext())
        {
            var plan = await verify
                .Set<BrewPlanRow>()
                .AsNoTracking()
                .SingleAsync(x => x.Id == planId);
            Assert.Equal("Planned", plan.Status);
            Assert.Equal(3L, plan.ConcurrencyVersion);
            Assert.Equal("Date", plan.SchedulePrecision);
            Assert.Equal(new DateOnly(2027, 1, 15), plan.ScheduledOn);

            var reservations = await verify
                .Set<InventoryReservationRow>()
                .AsNoTracking()
                .Where(x => x.BrewPlanId == planId)
                .ToListAsync();
            var reservation = Assert.Single(reservations);
            reservationId = reservation.Id;
            Assert.Equal("Active", reservation.Status);
            Assert.Equal(4000m, reservation.RequiredAmount);
            Assert.Equal(4000m, reservation.ReservedAmount);
            Assert.Equal(0m, reservation.FulfilledAmount);

            var events = await verify
                .Set<ReservationEventRow>()
                .AsNoTracking()
                .Where(x => x.ReservationId == reservationId)
                .ToListAsync();
            var reserveEvent = Assert.Single(events);
            Assert.Equal(4000m, reserveEvent.ReservedDelta);

            // Physical stock must remain untouched on confirmation.
            var pkg = await verify
                .Set<InventoryItemRow>()
                .AsNoTracking()
                .SingleAsync(x => x.Id == receipt.InventoryItemId);
            Assert.Equal(10000m, pkg.CurrentAmount);
        }

        // 3. CancelPlanAsync (v3 -> v4): released once, replay safe
        clock.SetUtcNow(t0.AddMinutes(15));
        var cancelCmd = new CancelBrewPlanCommand(
            IdempotencyKey: "pw-lc-cancel-1",
            BrewPlanId: planId,
            ExpectedConcurrencyVersion: 3L,
            Reason: "Brew day postponed"
        );
        CancelBrewPlanResult cancelResult;
        await using (var scope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var res = await scope
                .ServiceProvider.GetRequiredService<IBrewPlanLifecycleCommands>()
                .CancelPlanAsync(cancelCmd);
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            cancelResult = res.Value!;
            Assert.False(cancelResult.WasReplayed);
        }

        await using (var scope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var replay = await scope
                .ServiceProvider.GetRequiredService<IBrewPlanLifecycleCommands>()
                .CancelPlanAsync(cancelCmd);
            Assert.True(replay.IsSuccess, $"Unexpected error: {replay.Error}");
            Assert.True(replay.Value!.WasReplayed);
            Assert.Equal(cancelResult.OperationId, replay.Value.OperationId);
        }

        await using (var verify = this.CreateDbContext())
        {
            var plan = await verify
                .Set<BrewPlanRow>()
                .AsNoTracking()
                .SingleAsync(x => x.Id == planId);
            Assert.Equal("Cancelled", plan.Status);
            Assert.Equal(4L, plan.ConcurrencyVersion);

            var reservation = await verify
                .Set<InventoryReservationRow>()
                .AsNoTracking()
                .SingleAsync(x => x.Id == reservationId);
            Assert.Equal("Cancelled", reservation.Status);
            Assert.Equal(0m, reservation.ReservedAmount);

            var events = await verify
                .Set<ReservationEventRow>()
                .AsNoTracking()
                .Where(x => x.ReservationId == reservationId)
                .OrderBy(x => x.CreatedAt)
                .ToListAsync();
            Assert.Equal(2, events.Count);
            Assert.Equal(4000m, events[0].ReservedDelta);
            Assert.Equal(-4000m, events[1].ReservedDelta);

            var pkg = await verify
                .Set<InventoryItemRow>()
                .AsNoTracking()
                .SingleAsync(x => x.Id == receipt.InventoryItemId);
            Assert.Equal(10000m, pkg.CurrentAmount);
        }

        // 4. RetryPlanAsync from cancelled plan -> distinct draft, source preserved, replay safe
        clock.SetUtcNow(t0.AddMinutes(20));
        var retryCmd = new RetryBrewPlanCommand(
            IdempotencyKey: "pw-lc-retry-1",
            SourceBrewPlanId: planId,
            Name: "Lifecycle Plan Retry",
            Notes: "Retrying after cancellation"
        );
        RetryBrewPlanResult retryResult;
        await using (var scope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var res = await scope
                .ServiceProvider.GetRequiredService<IBrewPlanLifecycleCommands>()
                .RetryPlanAsync(retryCmd);
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            retryResult = res.Value!;
            Assert.False(retryResult.WasReplayed);
        }

        await using (var scope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var replay = await scope
                .ServiceProvider.GetRequiredService<IBrewPlanLifecycleCommands>()
                .RetryPlanAsync(retryCmd);
            Assert.True(replay.IsSuccess, $"Unexpected error: {replay.Error}");
            Assert.True(replay.Value!.WasReplayed);
            Assert.Equal(retryResult.OperationId, replay.Value.OperationId);
            Assert.Equal(
                retryResult.PlanDetails.Metadata.PlanId,
                replay.Value.PlanDetails.Metadata.PlanId
            );
        }

        var retryPlanId = retryResult.PlanDetails.Metadata.PlanId;
        Assert.NotEqual(planId, retryPlanId);

        await using (var verify = this.CreateDbContext())
        {
            var plans = await verify
                .Set<BrewPlanRow>()
                .AsNoTracking()
                .Where(x => x.UserId == ownerA)
                .ToListAsync();
            Assert.Equal(2, plans.Count);

            var source = plans.Single(x => x.Id == planId);
            Assert.Equal("Cancelled", source.Status);
            Assert.Equal(4L, source.ConcurrencyVersion);
            Assert.Null(source.ArchivedAt);

            var retried = plans.Single(x => x.Id == retryPlanId);
            Assert.Equal("Draft", retried.Status);
            Assert.Equal("Lifecycle Plan Retry", retried.Name);
            Assert.Equal(1L, retried.ConcurrencyVersion);
            Assert.Null(retried.FrozenRevisionId);
        }

        // 5. ArchivePlanAsync on cancelled source plan (v4 -> v5) + replay
        clock.SetUtcNow(t0.AddMinutes(25));
        var archiveCmd = new ArchiveBrewPlanCommand(
            IdempotencyKey: "pw-lc-archive-1",
            BrewPlanId: planId,
            ExpectedConcurrencyVersion: 4L
        );
        ArchiveBrewPlanResult archiveResult;
        await using (var scope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var res = await scope
                .ServiceProvider.GetRequiredService<IBrewPlanLifecycleCommands>()
                .ArchivePlanAsync(archiveCmd);
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            archiveResult = res.Value!;
            Assert.False(archiveResult.WasReplayed);
        }

        await using (var scope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var replay = await scope
                .ServiceProvider.GetRequiredService<IBrewPlanLifecycleCommands>()
                .ArchivePlanAsync(archiveCmd);
            Assert.True(replay.IsSuccess, $"Unexpected error: {replay.Error}");
            Assert.True(replay.Value!.WasReplayed);
            Assert.Equal(archiveResult.OperationId, replay.Value.OperationId);
        }

        await using (var verify = this.CreateDbContext())
        {
            var source = await verify
                .Set<BrewPlanRow>()
                .AsNoTracking()
                .SingleAsync(x => x.Id == planId);
            Assert.Equal("Cancelled", source.Status);
            Assert.Equal(5L, source.ConcurrencyVersion);
            Assert.NotNull(source.ArchivedAt);
        }
    }

    [Fact]
    public async Task Plan_commands_enforce_owner_isolation_stale_conflict_and_atomic_rejected_transitions_on_postgresql()
    {
        await this.AssertOwnedDatabaseIdentityAsync();

        var ownerA = Guid.NewGuid();
        var ownerB = Guid.NewGuid();
        var canonicalPilsnerId = Guid.NewGuid();
        await this.SeedOwnerAsync(ownerA);
        await this.SeedOwnerAsync(ownerB);
        await this.SeedCanonicalIngredientAsync(
            canonicalPilsnerId,
            $"pilsner.iso.{canonicalPilsnerId:N}",
            "Weyermann Pilsner",
            "Malt"
        );

        var t0 = new DateTimeOffset(2026, 12, 30, 10, 0, 0, TimeSpan.Zero);
        var clock = new ControlledTimeProvider(t0);

        await this.RecordStockReceiptAsync(
            ownerA,
            clock,
            "pw-iso-rcpt-1",
            "Weyermann Pilsner",
            10m,
            "kg",
            canonicalPilsnerId
        );
        var recipe = await this.CreateSampleRecipeAsync(
            ownerA,
            clock,
            "pw-iso-rec-1",
            "Isolation Pilsner",
            canonicalPilsnerId,
            4000m
        );

        CreateBrewPlanDraftResult draft;
        await using (var scope = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var res = await scope
                .ServiceProvider.GetRequiredService<IBrewPlanDraftCommands>()
                .CreateDraftPlanAsync(
                    new CreateBrewPlanDraftCommand(
                        IdempotencyKey: "pw-iso-create-1",
                        SourceRecipeVersionId: recipe.Recipe.CurrentVersionId,
                        Name: "Owner A Plan",
                        Ingredients:
                        [
                            new BrewPlanIngredientInput(
                                OriginalName: "Weyermann Pilsner",
                                Amount: 4000m,
                                Unit: "g",
                                Position: 0,
                                Stage: "Mash",
                                CanonicalIngredientId: canonicalPilsnerId,
                                IngredientKind: "Malt"
                            ),
                        ]
                    )
                );
            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            draft = res.Value!;
        }

        var planId = draft.PlanDetails.Metadata.PlanId;

        // 1. Owner isolation: ownerB cannot mutate or transition ownerA's plan
        await using (var scopeB = this.fixture.CreateCommandTestSession(ownerB, clock))
        {
            var updB = await scopeB
                .ServiceProvider.GetRequiredService<IBrewPlanDraftCommands>()
                .UpdateDraftPlanAsync(
                    new UpdateBrewPlanDraftCommand(
                        "pw-iso-b-upd",
                        planId,
                        1L,
                        Name: BrewPlanFieldPatch<string>.Set("Hijacked")
                    )
                );
            Assert.False(updB.IsSuccess);
            Assert.Equal(CommandFailureKind.NotFound, updB.Error!.Kind);
        }

        await using (var scopeB = this.fixture.CreateCommandTestSession(ownerB, clock))
        {
            var schedB = await scopeB
                .ServiceProvider.GetRequiredService<IBrewPlanLifecycleCommands>()
                .SchedulePlanAsync(
                    new ScheduleBrewPlanCommand(
                        "pw-iso-b-sched",
                        planId,
                        1L,
                        "Date",
                        new DateOnly(2027, 2, 1)
                    )
                );
            Assert.False(schedB.IsSuccess);
            Assert.Equal(CommandFailureKind.NotFound, schedB.Error!.Kind);
        }

        await using (var scopeB = this.fixture.CreateCommandTestSession(ownerB, clock))
        {
            var confirmB = await scopeB
                .ServiceProvider.GetRequiredService<IBrewPlanLifecycleCommands>()
                .ConfirmPlanAsync(new ConfirmBrewPlanCommand("pw-iso-b-confirm", planId, 1L));
            Assert.False(confirmB.IsSuccess);
            Assert.Equal(CommandFailureKind.NotFound, confirmB.Error!.Kind);
        }

        await using (var scopeB = this.fixture.CreateCommandTestSession(ownerB, clock))
        {
            var cancelB = await scopeB
                .ServiceProvider.GetRequiredService<IBrewPlanLifecycleCommands>()
                .CancelPlanAsync(new CancelBrewPlanCommand("pw-iso-b-cancel", planId, 1L));
            Assert.False(cancelB.IsSuccess);
            Assert.Equal(CommandFailureKind.NotFound, cancelB.Error!.Kind);
        }

        await using (var scopeB = this.fixture.CreateCommandTestSession(ownerB, clock))
        {
            var retryB = await scopeB
                .ServiceProvider.GetRequiredService<IBrewPlanLifecycleCommands>()
                .RetryPlanAsync(new RetryBrewPlanCommand("pw-iso-b-retry", planId));
            Assert.False(retryB.IsSuccess);
            Assert.Equal(CommandFailureKind.NotFound, retryB.Error!.Kind);
        }

        await using (var scopeB = this.fixture.CreateCommandTestSession(ownerB, clock))
        {
            var archB = await scopeB
                .ServiceProvider.GetRequiredService<IBrewPlanLifecycleCommands>()
                .ArchivePlanAsync(new ArchiveBrewPlanCommand("pw-iso-b-arch", planId, 1L));
            Assert.False(archB.IsSuccess);
            Assert.Equal(CommandFailureKind.NotFound, archB.Error!.Kind);
        }

        // 2. Stale conflict: advance v1 -> v2, then reject stale v1 calls
        await using (var scopeA = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var updOk = await scopeA
                .ServiceProvider.GetRequiredService<IBrewPlanDraftCommands>()
                .UpdateDraftPlanAsync(
                    new UpdateBrewPlanDraftCommand(
                        "pw-iso-a-upd-1",
                        planId,
                        1L,
                        Name: BrewPlanFieldPatch<string>.Set("Owner A Plan v2")
                    )
                );
            Assert.True(updOk.IsSuccess, $"Unexpected error: {updOk.Error}");
        }

        await using (var scopeA = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var staleUpd = await scopeA
                .ServiceProvider.GetRequiredService<IBrewPlanDraftCommands>()
                .UpdateDraftPlanAsync(
                    new UpdateBrewPlanDraftCommand(
                        "pw-iso-a-stale-upd",
                        planId,
                        1L,
                        Name: BrewPlanFieldPatch<string>.Set("Stale Name")
                    )
                );
            Assert.False(staleUpd.IsSuccess);
            Assert.Equal(CommandFailureKind.Conflict, staleUpd.Error!.Kind);
        }

        await using (var scopeA = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var staleSched = await scopeA
                .ServiceProvider.GetRequiredService<IBrewPlanLifecycleCommands>()
                .SchedulePlanAsync(
                    new ScheduleBrewPlanCommand(
                        "pw-iso-a-stale-sched",
                        planId,
                        1L,
                        "Date",
                        new DateOnly(2027, 2, 2)
                    )
                );
            Assert.False(staleSched.IsSuccess);
            Assert.Equal(CommandFailureKind.Conflict, staleSched.Error!.Kind);
        }

        // 3. Confirm plan (v2 -> v3), then verify atomicity of rejected transitions on confirmed plan
        await using (var scopeA = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var confirm = await scopeA
                .ServiceProvider.GetRequiredService<IBrewPlanLifecycleCommands>()
                .ConfirmPlanAsync(new ConfirmBrewPlanCommand("pw-iso-a-confirm", planId, 2L));
            Assert.True(confirm.IsSuccess, $"Unexpected error: {confirm.Error}");
        }

        await using (var scopeA = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var invalidDraftEdit = await scopeA
                .ServiceProvider.GetRequiredService<IBrewPlanDraftCommands>()
                .UpdateDraftPlanAsync(
                    new UpdateBrewPlanDraftCommand(
                        "pw-iso-a-edit-confirmed",
                        planId,
                        3L,
                        Name: BrewPlanFieldPatch<string>.Set("Should Not Commit")
                    )
                );
            Assert.False(invalidDraftEdit.IsSuccess);
        }

        await using (var scopeA = this.fixture.CreateCommandTestSession(ownerA, clock))
        {
            var invalidArchive = await scopeA
                .ServiceProvider.GetRequiredService<IBrewPlanLifecycleCommands>()
                .ArchivePlanAsync(
                    new ArchiveBrewPlanCommand("pw-iso-a-arch-confirmed", planId, 3L)
                );
            Assert.False(invalidArchive.IsSuccess);
        }

        // Assert fresh committed state: confirmed plan, revisions, and active reservation completely untouched.
        await using (var verify = this.CreateDbContext())
        {
            var plan = await verify
                .Set<BrewPlanRow>()
                .AsNoTracking()
                .SingleAsync(x => x.Id == planId);
            Assert.Equal("Planned", plan.Status);
            Assert.Equal("Owner A Plan v2", plan.Name);
            Assert.Equal(3L, plan.ConcurrencyVersion);
            Assert.Null(plan.ArchivedAt);
            Assert.Equal("Unscheduled", plan.SchedulePrecision);

            var revisionCount = await verify
                .Set<BrewPlanRevisionRow>()
                .AsNoTracking()
                .CountAsync(x => x.BrewPlanId == planId);
            Assert.Equal(1, revisionCount);

            var reservation = await verify
                .Set<InventoryReservationRow>()
                .AsNoTracking()
                .SingleAsync(x => x.BrewPlanId == planId);
            Assert.Equal("Active", reservation.Status);
            Assert.Equal(4000m, reservation.ReservedAmount);

            var eventCount = await verify
                .Set<ReservationEventRow>()
                .AsNoTracking()
                .CountAsync(x => x.ReservationId == reservation.Id);
            Assert.Equal(1, eventCount);
        }
    }

    private async Task<RecordInventoryReceiptResult> RecordStockReceiptAsync(
        Guid ownerId,
        TimeProvider clock,
        string idempotencyKey,
        string name,
        decimal amount,
        string unit,
        Guid canonicalId
    )
    {
        await using var scope = this.fixture.CreateCommandTestSession(ownerId, clock);
        var res = await scope
            .ServiceProvider.GetRequiredService<IInventoryReceiptCommands>()
            .RecordReceiptAsync(
                new RecordInventoryReceiptCommand(
                    idempotencyKey,
                    name,
                    amount,
                    unit,
                    canonicalId,
                    null,
                    new DateOnly(2026, 12, 1)
                )
            );
        Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
        return res.Value!;
    }

    private async Task<CreateRecipeResult> CreateSampleRecipeAsync(
        Guid ownerId,
        TimeProvider clock,
        string idempotencyKey,
        string recipeName,
        Guid canonicalMaltId,
        decimal maltAmountGrams
    )
    {
        await using var scope = this.fixture.CreateCommandTestSession(ownerId, clock);
        var res = await scope
            .ServiceProvider.GetRequiredService<IRecipeCommands>()
            .CreateRecipeAsync(
                new CreateRecipeCommand(
                    IdempotencyKey: idempotencyKey,
                    Name: recipeName,
                    Visibility: "Private",
                    Targets: new RecipeTargetsInput(
                        TargetVolumeMl: 20000m,
                        TargetVolumeBasis: "IntoFermenter",
                        TargetOgBrix: 12.1m,
                        TargetFgBrix: 2.5m,
                        TargetAbvPercent: 4.9m,
                        TargetIbu: 38m,
                        TargetColorEbc: 8.5m,
                        EfficiencyPercent: 75m,
                        EfficiencyBasis: "MashExtraction"
                    ),
                    Ingredients:
                    [
                        new RecipeIngredientInput(
                            OriginalName: "Weyermann Pilsner",
                            Amount: maltAmountGrams,
                            Unit: "g",
                            Position: 0,
                            Stage: "Mash",
                            ClientKey: "malt-1",
                            CanonicalIngredientId: canonicalMaltId,
                            IngredientKind: "Malt",
                            ExtractPercent: 80m,
                            ExtractBasis: "DryBasis"
                        ),
                        new RecipeIngredientInput(
                            OriginalName: "Saaz",
                            Amount: 60m,
                            Unit: "g",
                            Position: 1,
                            Stage: "Boil",
                            ClientKey: "hop-1",
                            IngredientKind: "Hop",
                            AlphaAcidPercent: 3.5m
                        ),
                    ],
                    Steps:
                    [
                        new RecipeStepInput(
                            Kind: "Timed",
                            Position: 0,
                            Name: "Mash",
                            ClientKey: "step-mash",
                            IngredientClientKey: "malt-1",
                            DurationSeconds: 3600,
                            TemperatureMinC: 65m,
                            TemperatureMaxC: 67m
                        ),
                        new RecipeStepInput(
                            Kind: "Timed",
                            Position: 1,
                            Name: "Boil",
                            ClientKey: "step-boil",
                            IngredientClientKey: "hop-1",
                            DurationSeconds: 3600,
                            RelativeOffsetSeconds: 0
                        ),
                    ]
                )
            );
        Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
        return res.Value!;
    }

    private async Task<CreateEquipmentResult> CreateSampleKettleAsync(
        Guid ownerId,
        TimeProvider clock,
        string idempotencyKey,
        string name
    )
    {
        await using var scope = this.fixture.CreateCommandTestSession(ownerId, clock);
        var res = await scope
            .ServiceProvider.GetRequiredService<IEquipmentCommands>()
            .CreateEquipmentAsync(
                new CreateEquipmentCommand(
                    idempotencyKey,
                    "Kettle",
                    name,
                    "Serviceable",
                    CapacityMl: 40000m,
                    WorkingMinMl: 10000m,
                    WorkingRecommendedMl: 25000m,
                    WorkingMaxMl: 35000m,
                    BoilOffMlPerHour: 2500m,
                    PowerWatts: [1000, 1800]
                )
            );
        Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
        return res.Value!;
    }

    private BrewBotDbContext CreateDbContext() =>
        new(
            new DbContextOptionsBuilder<BrewBotDbContext>()
                .UseNpgsql(this.fixture.Lease.RuntimeDataSource)
                .Options
        );

    private async Task AssertOwnedDatabaseIdentityAsync()
    {
        await using var connection =
            await this.fixture.Lease.RuntimeDataSource.OpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "select current_database()";
        var currentDatabase = (string?)await command.ExecuteScalarAsync();
        Assert.Equal(this.fixture.Lease.DatabaseName, currentDatabase);
    }

    private async Task SeedOwnerAsync(Guid ownerId)
    {
        await using var context = this.CreateDbContext();
        var now = DateTimeOffset.UtcNow;
        context
            .Set<AppUserRow>()
            .Add(
                new AppUserRow
                {
                    Id = ownerId,
                    CreatedAt = now,
                    UpdatedAt = now,
                    ConcurrencyVersion = 1L,
                }
            );
        await context.SaveChangesAsync();
    }

    private async Task SeedCanonicalIngredientAsync(
        Guid canonicalId,
        string canonicalKey,
        string name,
        string kind
    )
    {
        await using var context = this.CreateDbContext();
        var now = DateTimeOffset.UtcNow;
        context
            .Set<CanonicalIngredientRow>()
            .Add(
                new CanonicalIngredientRow
                {
                    Id = canonicalId,
                    CanonicalKey = canonicalKey,
                    Name = name,
                    Kind = kind,
                    Aliases = [],
                    IsActive = true,
                    CreatedAt = now,
                    UpdatedAt = now,
                    ConcurrencyVersion = 1L,
                }
            );
        await context.SaveChangesAsync();
    }

    private sealed class ControlledTimeProvider(DateTimeOffset initialUtcNow) : TimeProvider
    {
        private DateTimeOffset utcNow = initialUtcNow;

        public override DateTimeOffset GetUtcNow() => this.utcNow;

        public void SetUtcNow(DateTimeOffset value) => this.utcNow = value;
    }
}
