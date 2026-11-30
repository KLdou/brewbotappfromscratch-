using BrewBotApp.Application.BrewPlans;
using BrewBotApp.Application.BrewPlans.Models.Queries;
using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.BrewPlans.Queries;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Xunit;
using static BrewBotApp.Get.IntegrationTests.Queries.BrewPlanReadTestSupport;

namespace BrewBotApp.Get.IntegrationTests.Queries;

public sealed class BrewPlanResourcesReadTests(PersistentGetFixture fixture)
    : IClassFixture<PersistentGetFixture>
{
    private static readonly DateTimeOffset capturedAt = new(2026, 10, 13, 9, 0, 0, TimeSpan.Zero);
    private readonly PersistentGetFixture fixture = fixture;

    [Fact, Trait("GetScenario", "plans.resources")]
    public async Task Current_and_explicit_old_revision_have_exact_context_and_equipment_snapshots()
    {
        var current = await this.GetAsync(new BrewPlanResourcesQuery(P(2)));
        var old = await this.GetAsync(new BrewPlanResourcesQuery(P(2), R(2)));
        var recipe = ReadFixtureIds.OwnerARecipeVersion;
        Assert.Equal(
            new BrewPlanResourceContext(P(2), R(3), 2, recipe, recipe, true, false),
            current.Context
        );
        Assert.Equal(
            new BrewPlanResourceContext(P(2), R(2), 1, recipe, recipe, false, false),
            old.Context
        );
        Assert.Equal(
            new[]
            {
                new BrewPlanEquipmentSnapshot(
                    BrewPlanResourcesFixtureIds.Equipment2,
                    ReadFixtureIds.OwnerAEquipmentKettleA,
                    ReadFixtureIds.OwnerAEquipmentPower1,
                    "Boil",
                    "Current saved kettle",
                    30000.5m,
                    0m,
                    25000.5m,
                    null,
                    1500,
                    0.025m,
                    1250.125m,
                    capturedAt
                ),
                new BrewPlanEquipmentSnapshot(
                    BrewPlanResourcesFixtureIds.Equipment8,
                    ReadFixtureIds.OwnerAEquipmentKettleUnknown,
                    null,
                    "Boil",
                    "Saved unknown kettle",
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    capturedAt
                ),
                new BrewPlanEquipmentSnapshot(
                    BrewPlanResourcesFixtureIds.Equipment3,
                    ReadFixtureIds.OwnerAEquipmentKettleA,
                    null,
                    "Mash",
                    "Saved mash role",
                    30000.5m,
                    null,
                    null,
                    null,
                    null,
                    0m,
                    0m,
                    capturedAt
                ),
            },
            current.Equipment
        );
        Assert.Equal(
            new BrewPlanEquipmentSnapshot(
                BrewPlanResourcesFixtureIds.Equipment1,
                ReadFixtureIds.OwnerAEquipmentKettleA,
                null,
                "Boil",
                "Old saved kettle",
                28000m,
                10000m,
                24000m,
                null,
                1200,
                0.0125m,
                1800m,
                capturedAt
            ),
            Assert.Single(old.Equipment)
        );
    }

    [Fact, Trait("GetScenario", "plans.resources")]
    public async Task Sources_targets_and_predictions_preserve_saved_ions_partial_ranges_and_nulls()
    {
        var result = await this.GetAsync(new BrewPlanResourcesQuery(P(2)));
        Assert.Equal(
            new[]
            {
                BrewPlanResourcesFixtureIds.WaterGroup2,
                BrewPlanResourcesFixtureIds.WaterGroup3,
            },
            result.WaterGroups.Select(group => group.WaterGroupId)
        );
        var mash = result.WaterGroups[0];
        Assert.Equal("Mash", mash.Kind);
        Assert.Equal(BrewPlanResourcesFixtureIds.WaterProfile1, mash.WaterProfileId);
        Assert.Equal("Saved current mash source", mash.SourceName);
        Assert.Equal(18000.125m, mash.VolumeMl);
        Assert.Equal(
            new BrewPlanWaterSource(
                new BrewPlanWaterIons(12.345678m, 0m, 3.25m, 4.5m, null, 15.75m),
                6.75m
            ),
            mash.Source
        );
        Assert.Equal(
            new BrewPlanWaterTarget(
                new(40.125m, 60.875m),
                new(5m, 15m),
                new(null, null),
                new(25m, 45m),
                new(null, 100m),
                new(null, null)
            ),
            mash.Target
        );
        Assert.Equal(new BrewPlanWaterIons(50.5m, 10m, 3.25m, 35m, 70.75m, 15.75m), mash.Predicted);
        Assert.Equal("Calculated", mash.TreatmentState);
        Assert.Equal("saved-fixture-v1", mash.CalculationMethod);
        Assert.Equal("Saved treatment only", mash.Notes);
        Assert.Equal(capturedAt, mash.CreatedAt);

        var sparge = result.WaterGroups[1];
        var unknownIons = new BrewPlanWaterIons(null, null, null, null, null, null);
        Assert.Equal("Sparge", sparge.Kind);
        Assert.Null(sparge.WaterProfileId);
        Assert.Null(sparge.SourceName);
        Assert.Equal(9000m, sparge.VolumeMl);
        Assert.Equal(new BrewPlanWaterSource(unknownIons, null), sparge.Source);
        Assert.Equal(new BrewPlanWaterIonRange(0m, 0m), sparge.Target.Ca);
        Assert.Equal(unknownIons, sparge.Predicted);
        Assert.Equal("UnknownSource", sparge.TreatmentState);
        Assert.Null(sparge.CalculationMethod);
        Assert.Null(sparge.Notes);
    }

    [Fact, Trait("GetScenario", "plans.resources")]
    public async Task Additions_preserve_the_exact_linked_ingredient_for_each_group_and_revision()
    {
        var current = await this.GetAsync(new BrewPlanResourcesQuery(P(2)));
        var old = await this.GetAsync(new BrewPlanResourcesQuery(P(2), R(2)));
        var mash = Assert.Single(current.WaterGroups[0].Additions);
        var sparge = Assert.Single(current.WaterGroups[1].Additions);
        var oldAddition = Assert.Single(Assert.Single(old.WaterGroups).Additions);

        Assert.Equal(BrewPlanResourcesFixtureIds.Addition2, mash.AdditionId);
        Assert.Equal(capturedAt, mash.CreatedAt);
        Assert.Equal(BrewPlanResourcesFixtureIds.Ingredient2, mash.Ingredient.IngredientId);
        Assert.Equal("Saved calcium chloride solution", mash.Ingredient.OriginalName);
        Assert.Equal(3.125m, mash.Ingredient.Amount);
        Assert.Equal("g", mash.Ingredient.Unit);
        Assert.Equal("WaterAddition", mash.Ingredient.Identity.IngredientKind);
        Assert.Null(mash.Ingredient.Identity.CanonicalIngredientId);
        Assert.Equal(ReadFixtureIds.OwnerARecipeVersion, mash.Ingredient.SourceRecipeVersionId);
        Assert.Equal(20m, mash.Ingredient.ConcentrationPercent);
        Assert.Equal("MassFraction", mash.Ingredient.ConcentrationBasis);
        Assert.Equal(1.125m, mash.Ingredient.DensityGPerMl);
        Assert.Equal("Explicit", mash.Ingredient.PropertyBasis);
        Assert.Equal("AssumedAvailable", mash.Ingredient.StockMode);

        Assert.Equal(BrewPlanResourcesFixtureIds.Addition3, sparge.AdditionId);
        Assert.Equal(BrewPlanResourcesFixtureIds.Ingredient3, sparge.Ingredient.IngredientId);
        Assert.Equal(1.234567m, sparge.Ingredient.Amount);
        Assert.Equal("ml", sparge.Ingredient.Unit);
        Assert.Equal(80m, sparge.Ingredient.ConcentrationPercent);
        Assert.Equal("WaterTreatment", sparge.Ingredient.Stage);

        Assert.Equal(BrewPlanResourcesFixtureIds.Addition1, oldAddition.AdditionId);
        Assert.Equal(BrewPlanResourcesFixtureIds.Ingredient1, oldAddition.Ingredient.IngredientId);
        Assert.Equal(2.25m, oldAddition.Ingredient.Amount);
        Assert.Null(oldAddition.Ingredient.ConcentrationPercent);
    }

    [Fact, Trait("GetScenario", "plans.resources")]
    public async Task Frozen_current_and_unfrozen_old_resources_keep_archived_source_snapshots_and_known_zero()
    {
        var current = await this.GetAsync(new BrewPlanResourcesQuery(P(3), R(5)));
        var old = await this.GetAsync(new BrewPlanResourcesQuery(P(3), R(4)));
        Assert.True(current.Context.IsCurrent);
        Assert.True(current.Context.IsFrozen);
        Assert.False(old.Context.IsCurrent);
        Assert.False(old.Context.IsFrozen);
        var archivedKettle = Assert.Single(current.Equipment);
        Assert.Equal(BrewPlanResourcesFixtureIds.Equipment5, archivedKettle.LinkId);
        Assert.Equal("Saved archived-source kettle", archivedKettle.NameSnapshot);
        Assert.Equal(0m, archivedKettle.CapacityMl);
        Assert.Null(archivedKettle.Watts);
        Assert.Equal(30000m, Assert.Single(old.Equipment).FermentationMaxMl);
        Assert.Equal(
            new[]
            {
                BrewPlanResourcesFixtureIds.WaterGroup5,
                BrewPlanResourcesFixtureIds.WaterGroup8,
            },
            current.WaterGroups.Select(group => group.WaterGroupId)
        );
        Assert.Equal("Saved frozen source", current.WaterGroups[0].SourceName);
        Assert.Equal(
            new BrewPlanWaterIons(0m, 0m, 0m, 0m, 0m, 0m),
            current.WaterGroups[0].Predicted
        );
        Assert.Equal(0m, current.WaterGroups[1].VolumeMl);
        Assert.Empty(current.WaterGroups[1].Additions);
        Assert.Equal("Saved old frozen source", Assert.Single(old.WaterGroups).SourceName);
    }

    [Fact, Trait("GetScenario", "plans.resources")]
    public async Task Revision_with_no_resources_returns_known_empty_collections()
    {
        var result = await this.GetAsync(new BrewPlanResourcesQuery(P(1)));
        Assert.Equal(R(1), result.Context.RevisionId);
        Assert.Empty(result.Equipment);
        Assert.Empty(result.WaterGroups);
    }

    [Fact, Trait("GetScenario", "plans.resources")]
    public async Task Archived_plan_visibility_and_other_owner_follow_the_trusted_context()
    {
        var archived = await this.GetAsync(new BrewPlanResourcesQuery(P(7), IncludeArchived: true));
        Assert.Equal(R(9), archived.Context.RevisionId);
        Assert.Equal(
            BrewPlanResourcesFixtureIds.Equipment6,
            Assert.Single(archived.Equipment).LinkId
        );
        var archivedWater = Assert.Single(archived.WaterGroups);
        Assert.Equal(new BrewPlanWaterIonRange(10m, null), archivedWater.Target.Ca);
        Assert.Null(archivedWater.VolumeMl);

        var owned = await this.GetAsync(new BrewPlanResourcesQuery(P(8)), ReadFixtureIds.OwnerB);
        Assert.Equal(R(10), owned.Context.RevisionId);
        Assert.Equal(BrewPlanResourcesFixtureIds.Equipment7, Assert.Single(owned.Equipment).LinkId);
        Assert.Equal(
            0.625m,
            Assert.Single(Assert.Single(owned.WaterGroups).Additions).Ingredient.Amount
        );
    }

    [Fact, Trait("GetScenario", "plans.resources")]
    public async Task Missing_foreign_hidden_and_wrong_revision_selectors_are_the_same_not_found()
    {
        foreach (
            var query in new[]
            {
                new BrewPlanResourcesQuery(Guid.NewGuid()),
                new BrewPlanResourcesQuery(P(8), IncludeArchived: true),
                new BrewPlanResourcesQuery(P(7)),
                new BrewPlanResourcesQuery(P(2), Guid.NewGuid()),
                new BrewPlanResourcesQuery(P(2), R(4)),
                new BrewPlanResourcesQuery(P(2), R(10)),
            }
        )
        {
            var session = this.fixture.CreateSession(new TestActor(ReadFixtureIds.OwnerA));
            var result = await session
                .GetRequiredService<IBrewPlanResourcesQueries>()
                .GetResourcesAsync(query);
            Assert.Equal(new QueryError(QueryFailureKind.NotFound), result.Error);
            Assert.InRange(session.Recorder.SelectCount, 1, 2);
            Assert.DoesNotContain(
                session.Recorder.Commands,
                sql => sql.Contains("brew_plan_equipment", StringComparison.OrdinalIgnoreCase)
            );
            VerifyRead(session);
        }
    }

    [Fact, Trait("GetScenario", "plans.resources")]
    public async Task Invalid_auth_and_cancelled_calls_execute_no_sql()
    {
        var session = this.fixture.CreateSession(new TestActor(ReadFixtureIds.OwnerA));
        var query = session.GetRequiredService<IBrewPlanResourcesQueries>();
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "query"),
            (await query.GetResourcesAsync(null!)).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "BrewPlanId"),
            (
                await query.GetResourcesAsync(new BrewPlanResourcesQuery(Guid.Empty, Guid.Empty))
            ).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "RevisionId"),
            (await query.GetResourcesAsync(new BrewPlanResourcesQuery(P(2), Guid.Empty))).Error
        );
        var anonymous = this.fixture.CreateSession(new TestActor(Guid.Empty));
        Assert.Equal(
            new QueryError(QueryFailureKind.AuthenticationRequired),
            (
                await anonymous
                    .GetRequiredService<IBrewPlanResourcesQueries>()
                    .GetResourcesAsync(null!)
            ).Error
        );
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            query.GetResourcesAsync(null!, cancelled.Token)
        );
        var repository = session.GetRequiredService<IBrewPlanResourcesRepository>();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repository.GetResourcesAsync(Guid.Empty, new BrewPlanResourcesQuery(P(2)))
        );
        Assert.Equal(0, session.Recorder.SelectCount);
        Assert.Equal(0, anonymous.Recorder.SelectCount);
        VerifyRead(session);
        VerifyRead(anonymous);
    }

    private async Task<BrewPlanResources> GetAsync(BrewPlanResourcesQuery query, Guid? owner = null)
    {
        var session = this.fixture.CreateSession(new TestActor(owner ?? ReadFixtureIds.OwnerA));
        var result = await session
            .GetRequiredService<IBrewPlanResourcesQueries>()
            .GetResourcesAsync(query);
        Assert.True(result.IsSuccess, $"Unexpected resource query error: {result.Error}");
        Assert.InRange(session.Recorder.SelectCount, 1, 5);
        Assert.Contains(
            session.Recorder.Commands,
            sql => sql.Contains("brew_plan_equipment", StringComparison.OrdinalIgnoreCase)
        );
        Assert.Contains(
            session.Recorder.Commands,
            sql => sql.Contains("brew_plan_water_addition", StringComparison.OrdinalIgnoreCase)
        );
        VerifyRead(session);
        return Assert.IsType<BrewPlanResources>(result.Value);
    }

    private static void VerifyRead(QuerySession session)
    {
        session.Recorder.AssertZeroMutations();
        Assert.Empty(session.Context.ChangeTracker.Entries());
        foreach (var sql in session.Recorder.Commands)
        {
            Assert.DoesNotMatch(
                "(?i)\\b(?:JOIN|FROM)\\s+(?:\"?brew\"?\\.)?\"?(?:equipment|equipment_power|water_profile|inventory_item|brew_session|brew_plan_step)\"?(?=\\s|$)",
                sql
            );
        }
    }
}
