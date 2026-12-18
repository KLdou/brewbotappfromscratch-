using BrewBotApp.Application.BrewPlans;
using BrewBotApp.Application.BrewPlans.Models.Queries;
using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.BrewPlans.Queries;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Postgres.Reads;
using Xunit;
using static BrewBotApp.Get.IntegrationTests.Queries.BrewPlanReadTestSupport;

namespace BrewBotApp.Get.IntegrationTests.Queries;

public sealed class BrewPlanDetailReadTests(PersistentGetFixture fixture)
    : IClassFixture<PersistentGetFixture>
{
    private const string resourcesFixtureSha =
        "a3911c7e96d325e781cc95c1e277951673c25c45ebd4b1cc238497bc0d7f5367";
    private const string sessionDetailFixtureSha =
        "60d0ce8119aa3a02241e1a0522ab97671d063191c421dd72cbe7aee451c42b6c";
    private const string measurementFixtureSha =
        "ea1ea896af7f25f9d47515c43242a37ed977830c007d7d662713ed9ab89ee53a";
    private const string inventoryHistoryFixtureSha =
        "164d7721ea8c6dd623640c89492f5d7eac2ede49a95a8b9121c967f52a7d63df";
    private readonly PersistentGetFixture fixture = fixture;

    private bool HasResourcesFixture =>
        ActualResultFixtureIdentity.IsVerifiedActualResultsProfile(this.fixture.Identity)
            ? true
            : this.fixture.Identity?.FixtureSha256 switch
            {
                BrewPlanFixtureUpdateGuard.CandidateHash => false,
                resourcesFixtureSha
                or sessionDetailFixtureSha
                or measurementFixtureSha
                or inventoryHistoryFixtureSha => true,
                _ => throw new InvalidOperationException(
                    "A verified BrewPlan fixture profile is required."
                ),
            };

    [Fact, Trait("GetScenario", "plans.detail")]
    public async Task Current_and_explicit_old_revision_have_exact_separate_snapshots()
    {
        var current = await DetailAsync(this.fixture, 2);
        var explicitCurrent = await DetailAsync(this.fixture, 2, 3);
        var old = await DetailAsync(this.fixture, 2, 2);
        Assert.Equal(R(3), current.Revision.RevisionId);
        Assert.Equal(2, current.Revision.RevisionNumber);
        Assert.Equal(current.Metadata, explicitCurrent.Metadata);
        Assert.Equal(current.Revision, explicitCurrent.Revision);
        Assert.True(current.IsCurrent);
        Assert.False(current.IsFrozen);
        Assert.Equal(R(2), old.Revision.RevisionId);
        Assert.Equal(1, old.Revision.RevisionNumber);
        Assert.False(old.IsCurrent);
        Assert.False(old.IsFrozen);
        Assert.Equal(R(3), old.Metadata.CurrentRevisionId);
        Assert.Equal("Fixture BrewPlan Same Name", current.Metadata.Name);
        Assert.Equal("Saved Revision 3", current.Revision.NameSnapshot);
        Assert.Equal("Saved Revision 2", old.Revision.NameSnapshot);
        Assert.Equal("Saved Owner A Source", current.Metadata.SourceRecipeName);
        Assert.Equal(ReadFixtureIds.OwnerARecipeVersion, current.Metadata.SourceRecipeVersionId);
        Assert.Equal(ReadFixtureIds.OwnerARecipeVersion, old.Revision.SourceRecipeVersionId);
        Guid[] currentIngredients = this.HasResourcesFixture
            ?
            [
                I(3),
                I(4),
                BrewPlanResourcesFixtureIds.Ingredient2,
                BrewPlanResourcesFixtureIds.Ingredient3,
            ]
            : [I(3), I(4)];
        Guid[] oldIngredients = this.HasResourcesFixture
            ? [I(1), I(2), BrewPlanResourcesFixtureIds.Ingredient1]
            : [I(1), I(2)];
        Assert.Equal(currentIngredients, current.Ingredients.Select(x => x.IngredientId));
        Assert.Equal(oldIngredients, old.Ingredients.Select(x => x.IngredientId));
        Assert.Equal(new[] { S(3), S(4) }, current.Steps.Select(x => x.StepId));
        Assert.Equal(new[] { S(1), S(2) }, old.Steps.Select(x => x.StepId));
        Assert.Equal(
            new BrewPlanTargets(
                25000.5m,
                "Packaged",
                12.5m,
                3.125m,
                4.75m,
                38.125m,
                8.5m,
                75.25m,
                "MashExtraction"
            ),
            current.Revision.Targets
        );
        var style = Assert.IsType<BrewPlanBeerStyle>(current.Revision.BeerStyle);
        Assert.Equal(ReadFixtureIds.BohemianPilsnerStyle, style.BeerStyleId);
        Assert.False(string.IsNullOrWhiteSpace(style.Standard));
        Assert.False(string.IsNullOrWhiteSpace(style.StandardVersion));
        Assert.False(string.IsNullOrWhiteSpace(style.DatasetRevision));
        Assert.False(string.IsNullOrWhiteSpace(style.Code));
        Assert.False(string.IsNullOrWhiteSpace(style.Name));
        Assert.Equal(1L, current.Metadata.ConcurrencyVersion);
        Assert.Null(current.Metadata.CurrentCalculationId);
        Assert.Null(current.SessionReference);
        Assert.Null(old.SessionReference);
    }

    [Fact, Trait("GetScenario", "plans.detail")]
    public async Task Unknown_targets_and_known_zero_targets_are_distinct()
    {
        var unknown = await DetailAsync(this.fixture, 1);
        Assert.Equal(
            new BrewPlanTargets(null, null, null, null, null, null, null, null, null),
            unknown.Revision.Targets
        );
        Assert.Null(unknown.Revision.BeerStyle);
        Assert.Null(unknown.Revision.CalculationPolicyId);
        Assert.Null(unknown.SessionReference);
        Assert.Empty(unknown.Ingredients);
        Assert.Empty(unknown.Steps);
        Assert.Null(unknown.Metadata.Notes);
        Assert.Null(unknown.Metadata.FrozenAt);
        Assert.Null(unknown.Metadata.FrozenRevisionId);
        var known = await DetailAsync(this.fixture, 3);
        Assert.Equal(
            new BrewPlanTargets(0m, "IntoFermenter", 0m, 0m, 0m, 0m, 0m, 0m, "IntoFermenter"),
            known.Revision.Targets
        );
        Assert.Equal("Saved historical plan notes", known.Metadata.Notes);
        Assert.Equal(0m, known.Ingredients.Single(x => x.IngredientId == I(8)).AlphaAcidPercent);
        Assert.Equal(0m, known.Steps.Single(x => x.StepId == S(7)).TemperatureMinC);
        Assert.Equal(0m, known.Steps.Single(x => x.StepId == S(7)).TemperatureMaxC);
    }

    [Fact, Trait("GetScenario", "plans.detail")]
    public async Task Saved_ingredient_properties_and_declared_kind_are_not_replaced_from_stock()
    {
        var detail = await DetailAsync(this.fixture, 2);
        var malt = detail.Ingredients[0];
        Assert.Equal(4500.123456m, malt.Amount);
        Assert.Equal("g", malt.Unit);
        Assert.Equal("Adjunct", malt.DeclaredIngredientKind);
        Assert.Equal("Malt", malt.Identity.IngredientKind);
        Assert.Equal(ReadFixtureIds.PilsnerMalt, malt.Identity.CanonicalIngredientId);
        Assert.False(string.IsNullOrWhiteSpace(malt.CanonicalName));
        Assert.Equal("Saved Malt 3", malt.OriginalName);
        Assert.Equal("Saved Plan Malt", malt.ManufacturerName);
        Assert.Equal("Synthetic Origin", malt.CountryOfOrigin);
        Assert.Equal("Grain", malt.Form);
        Assert.Equal(2025, malt.CropYear);
        Assert.Equal(3.125m, malt.ColorEbc);
        Assert.Equal(79.125m, malt.ExtractPercent);
        Assert.Equal("DryBasis", malt.ExtractBasis);
        Assert.Equal(4.25m, malt.MoisturePercent);
        Assert.Equal("Milled", malt.GrainState);
        Assert.Null(malt.AlphaAcidPercent);
        Assert.Null(malt.ConcentrationPercent);
        Assert.Null(malt.ConcentrationBasis);
        Assert.Null(malt.DensityGPerMl);
        Assert.Equal("Explicit", malt.PropertyBasis);
        Assert.Equal("Tracked", malt.StockMode);
        Assert.Equal("Mash", malt.Stage);
        Assert.Equal(ReadFixtureIds.OwnerARecipeVersion, malt.SourceRecipeVersionId);
        Assert.Null(malt.SourceIngredientId);
        Assert.Null(malt.IngredientReferenceId);
        var unmapped = detail.Ingredients[1];
        Assert.Equal(125.125m, unmapped.Amount);
        Assert.Equal("g", unmapped.Unit);
        Assert.Equal(ReadFixtureIds.OwnerAUnmappedPackage, unmapped.UnmappedPackageId);
        Assert.Null(unmapped.Identity.CanonicalIngredientId);
        Assert.Null(unmapped.Identity.IngredientKind);
        Assert.Null(unmapped.DeclaredIngredientKind);
        Assert.Null(unmapped.CanonicalName);
        Assert.Equal(50m, unmapped.ConcentrationPercent);
        Assert.Equal("MassFraction", unmapped.ConcentrationBasis);
        Assert.Equal(0.812345m, unmapped.DensityGPerMl);
        Assert.Equal("Package", unmapped.PropertyBasis);
        Assert.Null(unmapped.ManufacturerName);
        Assert.Null(unmapped.Form);
        Assert.Null(unmapped.AlphaAcidPercent);
    }

    [Fact, Trait("GetScenario", "plans.detail")]
    public async Task Ordered_flat_steps_preserve_links_units_and_null_vs_zero_timing()
    {
        var detail = await DetailAsync(this.fixture, 2);
        var parent = detail.Steps[0];
        var child = detail.Steps[1];
        Assert.Equal(S(3), parent.StepId);
        Assert.Equal("Timed", parent.Kind);
        Assert.Equal("Saved Step 3", parent.Name);
        Assert.Equal("Saved current mash", parent.Description);
        Assert.Null(child.Description);
        Assert.Null(parent.ParentStepId);
        Assert.Equal(I(3), parent.IngredientId);
        Assert.Null(parent.SourceStepId);
        Assert.Equal(ReadFixtureIds.OwnerARecipeVersion, parent.SourceRecipeVersionId);
        Assert.Equal(3600, parent.DurationSeconds);
        Assert.Equal(0, parent.RelativeOffsetSeconds);
        Assert.Equal(65m, parent.TemperatureMinC);
        Assert.Equal(65m, parent.TemperatureMaxC);
        Assert.Equal(5.2m, parent.PhMin);
        Assert.Equal(5.4m, parent.PhMax);
        Assert.Equal("Density", parent.ExpectedMeasurement);
        Assert.Equal(S(3), child.ParentStepId);
        Assert.Equal(I(4), child.IngredientId);
        Assert.Equal("Action", child.Kind);
        Assert.Equal(0, child.DurationSeconds);
        Assert.Equal(0, child.RelativeOffsetSeconds);
        Assert.Null(child.TemperatureMinC);
        Assert.Null(child.PhMin);
        var old = await DetailAsync(this.fixture, 2, 2);
        Assert.Equal(1800, old.Steps[0].DurationSeconds);
        Assert.Null(old.Steps[1].DurationSeconds);
        Assert.Null(old.Steps[1].RelativeOffsetSeconds);
        Assert.Equal(S(1), old.Steps[1].ParentStepId);
        Assert.Equal(I(2), old.Steps[1].IngredientId);
    }

    [Fact, Trait("GetScenario", "plans.detail")]
    public async Task Old_revision_keeps_root_session_link_anchored_to_exact_frozen_revision()
    {
        var current = await DetailAsync(this.fixture, 3);
        var old = await DetailAsync(this.fixture, 3, 4);
        Assert.Equal(R(5), current.Metadata.CurrentRevisionId);
        Assert.Equal(R(5), current.Metadata.FrozenRevisionId);
        Assert.Equal(DateTimeOffset.Parse("2026-10-13T09:05:00Z"), current.Metadata.FrozenAt);
        Assert.True(current.IsCurrent);
        Assert.True(current.IsFrozen);
        Assert.False(old.IsCurrent);
        Assert.False(old.IsFrozen);
        Guid[] currentIngredients = this.HasResourcesFixture
            ? [I(7), I(8), BrewPlanResourcesFixtureIds.Ingredient4]
            : [I(7), I(8)];
        Assert.Equal(currentIngredients, current.Ingredients.Select(x => x.IngredientId));
        Assert.Equal(new[] { I(5), I(6) }, old.Ingredients.Select(x => x.IngredientId));
        Assert.Equal(new[] { S(5), S(6) }, old.Steps.Select(x => x.StepId));
        Assert.Equal(R(4), old.Revision.RevisionId);
        Assert.Equal(
            new BrewPlanSessionReference(BrewPlanFixtureIds.Session1, "Brewing", R(5), null),
            current.SessionReference
        );
        Assert.Equal(current.SessionReference, old.SessionReference);
    }

    [Fact, Trait("GetScenario", "plans.detail")]
    public async Task Session_status_and_archive_are_independent_of_root_status_and_archive()
    {
        foreach (
            var (plan, status, session) in new[]
            {
                (4, "Fermenting", BrewPlanFixtureIds.Session2),
                (5, "Packaging", BrewPlanFixtureIds.Session3),
                (6, "Completed", BrewPlanFixtureIds.Session4),
                (7, "Cancelled", BrewPlanFixtureIds.Session5),
            }
        )
        {
            var detail = await DetailAsync(this.fixture, plan, archived: plan == 7);
            Assert.Equal(session, detail.SessionReference!.SessionId);
            Assert.Equal(status, detail.SessionReference.Status);
            Assert.Equal(detail.Metadata.FrozenRevisionId, detail.SessionReference.PlanRevisionId);
            if (plan == 6)
            {
                Assert.Null(detail.Metadata.ArchivedAt);
                Assert.Equal(
                    DateTimeOffset.Parse("2026-10-15T09:00:00Z"),
                    detail.SessionReference.ArchivedAt
                );
            }
            if (plan == 7)
            {
                Assert.NotNull(detail.Metadata.ArchivedAt);
                Assert.Null(detail.SessionReference.ArchivedAt);
            }
        }
    }

    [Fact, Trait("GetScenario", "plans.detail")]
    public async Task Schedule_precision_preserves_date_instant_and_saved_zone()
    {
        Assert.Equal(
            new BrewPlanSchedule("Unscheduled", null, null, null),
            (await DetailAsync(this.fixture, 1)).Metadata.Schedule
        );
        Assert.Equal(
            new BrewPlanSchedule("Date", new DateOnly(2026, 10, 20), null, "Europe/Minsk"),
            (await DetailAsync(this.fixture, 2)).Metadata.Schedule
        );
        Assert.Equal(
            new BrewPlanSchedule(
                "Instant",
                new DateOnly(2026, 10, 13),
                DateTimeOffset.Parse("2026-10-13T08:00:00Z"),
                "Europe/Minsk"
            ),
            (await DetailAsync(this.fixture, 3)).Metadata.Schedule
        );
    }

    [Fact, Trait("GetScenario", "plans.detail")]
    public async Task Other_owner_unknown_properties_and_small_positive_amount_remain_unknown()
    {
        var detail = await DetailAsync(this.fixture, 8, owner: ReadFixtureIds.OwnerB);
        Guid[] ingredients = this.HasResourcesFixture
            ? [I(9), I(10), BrewPlanResourcesFixtureIds.Ingredient5]
            : [I(9), I(10)];
        Assert.Equal(ingredients, detail.Ingredients.Select(x => x.IngredientId));
        var unknown = detail.Ingredients[1];
        Assert.Equal(0.125m, unknown.Amount);
        Assert.Equal("g", unknown.Unit);
        Assert.Null(unknown.Identity.CanonicalIngredientId);
        Assert.Null(unknown.Identity.IngredientKind);
        Assert.Null(unknown.DeclaredIngredientKind);
        Assert.Null(unknown.CanonicalName);
        Assert.Null(unknown.ManufacturerName);
        Assert.Null(unknown.CountryOfOrigin);
        Assert.Null(unknown.Form);
        Assert.Null(unknown.CropYear);
        Assert.Null(unknown.AlphaAcidPercent);
        Assert.Null(unknown.ColorEbc);
        Assert.Null(unknown.ExtractPercent);
        Assert.Null(unknown.ExtractBasis);
        Assert.Null(unknown.MoisturePercent);
        Assert.Null(unknown.ConcentrationPercent);
        Assert.Null(unknown.ConcentrationBasis);
        Assert.Null(unknown.DensityGPerMl);
        Assert.Null(unknown.GrainState);
        Assert.Equal("Unknown", unknown.PropertyBasis);
        Assert.Equal("AssumedAvailable", unknown.StockMode);
        Assert.Null(detail.SessionReference);
    }

    [Fact, Trait("GetScenario", "plans.detail")]
    public async Task Missing_foreign_archived_and_wrong_revision_selectors_are_indistinguishable()
    {
        foreach (
            var query in new[]
            {
                new BrewPlanDetailsQuery(P(8)),
                new(P(99)),
                new(P(7)),
                new(P(2), R(99)),
                new(P(2), R(10)),
                new(P(2), R(5)),
            }
        )
        {
            var session = this.fixture.CreateSession(new TestActor(ReadFixtureIds.OwnerA));
            var result = await session.GetRequiredService<IBrewPlanQueries>().GetPlanAsync(query);
            Assert.Equal(new QueryError(QueryFailureKind.NotFound), result.Error);
            Assert.InRange(session.Recorder.SelectCount, 1, 4);
            VerifyRead(session);
        }
    }

    [Fact, Trait("GetScenario", "plans.detail")]
    public async Task Invalid_ids_auth_owner_guard_and_cancellation_execute_no_sql()
    {
        var session = this.fixture.CreateSession(new TestActor(ReadFixtureIds.OwnerA));
        var queries = session.GetRequiredService<IBrewPlanQueries>();
        foreach (
            var (query, field) in new[]
            {
                ((BrewPlanDetailsQuery?)null, "query"),
                (new BrewPlanDetailsQuery(Guid.Empty), "BrewPlanId"),
                (new BrewPlanDetailsQuery(P(2), Guid.Empty), "RevisionId"),
            }
        )
        {
            Assert.Equal(
                new QueryError(QueryFailureKind.InvalidRequest, field),
                (await queries.GetPlanAsync(query!)).Error
            );
        }
        var anonymous = this.fixture.CreateSession(new TestActor(Guid.Empty));
        Assert.Equal(
            QueryFailureKind.AuthenticationRequired,
            (await anonymous.GetRequiredService<IBrewPlanQueries>().GetPlanAsync(null!)).Error!.Kind
        );
        Assert.Equal(0, anonymous.Recorder.SelectCount);
        VerifyRead(anonymous);
        var repository = session.GetRequiredService<IBrewPlanRepository>();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repository.GetPlanAsync(Guid.Empty, new BrewPlanDetailsQuery(P(2)))
        );
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            queries.GetPlanAsync(null!, cancelled.Token)
        );
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            repository.GetPlanAsync(
                ReadFixtureIds.OwnerA,
                new BrewPlanDetailsQuery(P(2)),
                cancelled.Token
            )
        );
        Assert.Equal(0, session.Recorder.SelectCount);
        VerifyRead(session);
    }
}
