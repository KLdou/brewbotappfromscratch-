using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class BrewPlanFixtureCoreTests
{
    // Independently transcribed physical column order; includes every persisted optional fact.
    private static readonly Dictionary<string, string[]> columns = new()
    {
        [nameof(BrewPlanRow)] =
            "Id UserId SourceRecipeVersionId SourceRecipeName Name Status ScheduledOn ScheduledAt ScheduleTimeZone SchedulePrecision FrozenAt CurrentCalculationId Notes CreatedAt UpdatedAt ConcurrencyVersion ArchivedAt CurrentRevisionId FrozenRevisionId".Split(
                ' '
            ),
        [nameof(BrewPlanRevisionRow)] =
            "Id UserId BrewPlanId SourceRecipeVersionId RevisionNumber NameSnapshot TargetVolumeMl TargetVolumeBasis TargetOgBrix TargetFgBrix TargetAbvPercent TargetIbu TargetColorEbc EfficiencyPercent EfficiencyBasis BeerStyleId CalculationPolicyId OperationId CreatedAt".Split(
                ' '
            ),
        [nameof(BrewPlanIngredientRow)] =
            "Id UserId BrewPlanId SourceRecipeVersionId SourceIngredientId CanonicalIngredientId UnmappedPackageId OriginalName Amount Unit IngredientKind ManufacturerName CountryOfOrigin Form CropYear AlphaAcidPercent ColorEbc ExtractPercent ExtractBasis MoisturePercent ConcentrationPercent ConcentrationBasis DensityGPerMl GrainState IngredientReferenceId PropertyBasis StockMode Position Stage CreatedAt PlanRevisionId".Split(
                ' '
            ),
        [nameof(BrewPlanStepRow)] =
            "Id UserId BrewPlanId SourceRecipeVersionId SourceStepId ParentStepId IngredientId Kind Position Name Description DurationSeconds RelativeOffsetSeconds TemperatureMinC TemperatureMaxC PhMin PhMax ExpectedMeasurement CreatedAt PlanRevisionId".Split(
                ' '
            ),
        [nameof(BrewSessionRow)] =
            "Id UserId BrewPlanId Name Status StartedAt CompletedAt CancelledAt RemindersEnabled CurrentCalculationId InternalNotes PublicNotes CreatedAt UpdatedAt ConcurrencyVersion ArchivedAt PlanRevisionId".Split(
                ' '
            ),
    };

    public static IEnumerable<object[]> RowKinds() =>
        columns.Keys.Select(name => new object[] { name });

    public static IEnumerable<object[]> ScalarCases() =>
        columns.SelectMany(entry => entry.Value.Select(name => new object[] { entry.Key, name }));

    public static IEnumerable<object[]> NullableCases()
    {
        var nullability = new NullabilityInfoContext();
        foreach (var entry in columns)
        {
            var type = RowType(entry.Key);
            foreach (var name in entry.Value)
            {
                var property = type.GetProperty(name)!;
                if (
                    Nullable.GetUnderlyingType(property.PropertyType) is not null
                    || nullability.Create(property).ReadState == NullabilityState.Nullable
                )
                {
                    yield return new object[] { entry.Key, name };
                }
            }
        }
    }

    [Fact]
    public void Additional_counts_ids_and_owner_distribution_are_fixed()
    {
        var plans = BrewPlanReadFixtureData.CreateBrewPlans();
        Assert.Equal(8, plans.Count);
        Assert.Equal(
            Enumerable.Range(1, 8).Select(n => Id("0f", n)),
            plans.Select(row => row.Id).Order()
        );
        Assert.Equal(7, plans.Count(row => row.UserId == ReadFixtureIds.OwnerA));
        Assert.Equal(
            ReadFixtureIds.OwnerB,
            Assert.Single(plans, row => row.Id == Id("0f", 8)).UserId
        );
        Assert.Equal(10, BrewPlanReadFixtureData.CreateBrewPlanRevisions().Count);
        Assert.Equal(10, BrewPlanReadFixtureData.CreateBrewPlanIngredients().Count);
        Assert.Equal(10, BrewPlanReadFixtureData.CreateBrewPlanSteps().Count);
        Assert.Equal(5, BrewPlanReadFixtureData.CreateBrewSessions().Count);
        var all = columns
            .Keys.SelectMany(Rows)
            .Select(row => (Guid)row.GetType().GetProperty("Id")!.GetValue(row)!)
            .ToArray();
        Assert.Equal(43, all.Distinct().Count());
    }

    [Fact]
    public void Plans_preserve_all_statuses_same_name_owners_and_paging_ties()
    {
        var plans = BrewPlanReadFixtureData.CreateBrewPlans();
        Assert.Equal(8, plans.Count);
        Assert.Equal(
            new[] { "Cancelled", "Completed", "Draft", "Planned", "Started" },
            plans.Select(row => row.Status).Distinct().Order(StringComparer.Ordinal)
        );
        var one = plans.Single(row => row.Id == Id("0f", 1));
        var two = plans.Single(row => row.Id == Id("0f", 2));
        var other = plans.Single(row => row.Id == Id("0f", 8));
        Assert.Equal("Fixture BrewPlan %_!\\ literal", one.Name);
        Assert.Equal("Fixture BrewPlan Same Name", two.Name);
        Assert.Equal(two.Name, other.Name);
        Assert.NotEqual(two.UserId, other.UserId);
        Assert.Equal(one.UpdatedAt, two.UpdatedAt);
        Assert.Equal(Time().AddMinutes(20), one.UpdatedAt);
        Assert.Equal("Saved Owner A Source", one.SourceRecipeName);
        Assert.Equal("Saved Owner B Source", other.SourceRecipeName);
        Assert.All(plans, row => Assert.Equal(1, row.ConcurrencyVersion));
        var archived = Assert.Single(plans, row => row.ArchivedAt is not null);
        Assert.Equal(Id("0f", 7), archived.Id);
        Assert.Equal(Time().AddDays(1), archived.ArchivedAt);
        Assert.Equal(
            Id("0f", 7),
            plans
                .Where(row => row.UserId == ReadFixtureIds.OwnerA)
                .OrderByDescending(row => row.UpdatedAt)
                .First()
                .Id
        );
    }

    [Fact]
    public void Schedules_retain_date_precision_utc_instants_and_saved_zone()
    {
        var plans = BrewPlanReadFixtureData.CreateBrewPlans();
        Assert.Equal(8, plans.Count);
        foreach (var row in plans)
        {
            if (row.SchedulePrecision == "Unscheduled")
            {
                Assert.Null(row.ScheduledOn);
                Assert.Null(row.ScheduledAt);
                Assert.Null(row.ScheduleTimeZone);
            }
            else
            {
                Assert.Equal("Europe/Minsk", row.ScheduleTimeZone);
                Assert.NotNull(row.ScheduledOn);
                if (row.SchedulePrecision == "Date")
                {
                    Assert.Null(row.ScheduledAt);
                }
                else
                {
                    Assert.Equal(TimeSpan.Zero, row.ScheduledAt!.Value.Offset);
                    Assert.Equal(
                        DateTimeOffset.Parse("2026-10-13T08:00:00Z", CultureInfo.InvariantCulture),
                        row.ScheduledAt
                    );
                }
            }
        }
        Assert.Equal(
            new DateOnly(2026, 10, 20),
            plans.Single(row => row.Id == Id("0f", 2)).ScheduledOn
        );
        Assert.Equal(
            new DateOnly(2026, 10, 13),
            plans.Single(row => row.Id == Id("0f", 3)).ScheduledOn
        );
    }

    [Fact]
    public void Revision_and_session_graph_respects_owner_source_and_frozen_context()
    {
        var plans = BrewPlanReadFixtureData.CreateBrewPlans();
        var revisions = BrewPlanReadFixtureData.CreateBrewPlanRevisions();
        var sessions = BrewPlanReadFixtureData.CreateBrewSessions();
        Assert.Equal(8, plans.Count);
        Assert.Equal(10, revisions.Count);
        Assert.Equal(5, sessions.Count);
        var sources = ReadFixtureData.CreateRecipeVersions().ToDictionary(row => row.Id);
        foreach (var row in plans)
        {
            Assert.Equal(row.UserId, sources[row.SourceRecipeVersionId].UserId);
            var current = revisions.Single(item => item.Id == row.CurrentRevisionId);
            Assert.Equal(row.Id, current.BrewPlanId);
            Assert.Equal(row.UserId, current.UserId);
            Assert.Equal(row.SourceRecipeVersionId, current.SourceRecipeVersionId);
            Assert.Equal(row.FrozenAt is null, row.FrozenRevisionId is null);
            if (row.FrozenRevisionId.HasValue)
            {
                Assert.Equal(row.CurrentRevisionId, row.FrozenRevisionId.Value);
                Assert.Equal(Time().AddMinutes(5), row.FrozenAt);
            }
        }
        Assert.Equal(
            new[] { 1, 2 },
            revisions
                .Where(row => row.BrewPlanId == Id("0f", 2))
                .Select(row => row.RevisionNumber)
                .Order()
        );
        Assert.Equal(
            new[] { 1, 2 },
            revisions
                .Where(row => row.BrewPlanId == Id("0f", 3))
                .Select(row => row.RevisionNumber)
                .Order()
        );
        Assert.Equal(
            new[] { "Brewing", "Cancelled", "Completed", "Fermenting", "Packaging" },
            sessions.Select(row => row.Status).Order(StringComparer.Ordinal)
        );
        foreach (var row in sessions)
        {
            var root = plans.Single(plan => plan.Id == row.BrewPlanId);
            Assert.Equal(root.UserId, row.UserId);
            Assert.Equal(root.FrozenRevisionId, row.PlanRevisionId);
            Assert.Equal(root.CurrentRevisionId, row.PlanRevisionId);
            Assert.Equal(row.Status == "Completed", row.CompletedAt.HasValue);
            Assert.Equal(row.Status == "Cancelled", row.CancelledAt.HasValue);
            Assert.Equal(Time().AddMinutes(5), row.StartedAt);
        }
        var historical = sessions.Single(row => row.BrewPlanId == Id("0f", 3));
        Assert.Equal(Id("10", 5), historical.PlanRevisionId);
        Assert.NotEqual(Id("10", 4), historical.PlanRevisionId);
        Assert.NotNull(sessions.Single(row => row.Status == "Completed").ArchivedAt);
        Assert.Null(plans.Single(row => row.Status == "Completed").ArchivedAt);
        Assert.False(sessions.Single(row => row.Status == "Cancelled").RemindersEnabled);
    }

    [Fact]
    public void Targets_preserve_unknowns_fractional_units_and_legal_zero_boundary()
    {
        var rows = BrewPlanReadFixtureData.CreateBrewPlanRevisions();
        Assert.Equal(10, rows.Count);
        var unknown = rows.Single(row => row.Id == Id("10", 2));
        Assert.Null(unknown.TargetVolumeMl);
        Assert.Null(unknown.TargetVolumeBasis);
        Assert.Null(unknown.TargetOgBrix);
        Assert.Null(unknown.TargetFgBrix);
        Assert.Null(unknown.TargetAbvPercent);
        Assert.Null(unknown.TargetIbu);
        Assert.Null(unknown.TargetColorEbc);
        Assert.Null(unknown.EfficiencyPercent);
        Assert.Null(unknown.EfficiencyBasis);
        var known = rows.Single(row => row.Id == Id("10", 3));
        Assert.Equal(25000.5m, known.TargetVolumeMl);
        Assert.Equal("Packaged", known.TargetVolumeBasis);
        Assert.Equal(12.5m, known.TargetOgBrix);
        Assert.Equal(3.125m, known.TargetFgBrix);
        Assert.Equal(4.75m, known.TargetAbvPercent);
        Assert.Equal(38.125m, known.TargetIbu);
        Assert.Equal(8.5m, known.TargetColorEbc);
        Assert.Equal(75.25m, known.EfficiencyPercent);
        Assert.Equal("MashExtraction", known.EfficiencyBasis);
        Assert.Equal(ReadFixtureIds.BohemianPilsnerStyle, known.BeerStyleId);
        var zero = rows.Single(row => row.Id == Id("10", 5));
        Assert.Equal(0m, zero.TargetVolumeMl);
        Assert.Equal("IntoFermenter", zero.TargetVolumeBasis);
        Assert.Equal(0m, zero.TargetOgBrix);
        Assert.Equal(0m, zero.TargetFgBrix);
        Assert.Equal(0m, zero.TargetAbvPercent);
        Assert.Equal(0m, zero.TargetIbu);
        Assert.Equal(0m, zero.TargetColorEbc);
        Assert.Equal(0m, zero.EfficiencyPercent);
        Assert.Equal("IntoFermenter", zero.EfficiencyBasis);
        Assert.All(
            rows,
            row =>
            {
                Assert.Equal(row.TargetVolumeMl is null, row.TargetVolumeBasis is null);
                Assert.Equal(row.EfficiencyPercent is null, row.EfficiencyBasis is null);
                Assert.Null(row.CalculationPolicyId);
                Assert.NotEqual("Fixture BrewPlan Same Name", row.NameSnapshot);
            }
        );
    }

    [Fact]
    public void Ingredient_snapshots_preserve_revision_context_saved_properties_and_null_mapping()
    {
        var rows = BrewPlanReadFixtureData.CreateBrewPlanIngredients();
        var revisions = BrewPlanReadFixtureData
            .CreateBrewPlanRevisions()
            .ToDictionary(row => row.Id);
        var packages = ReadFixtureData.CreateInventoryItems().ToDictionary(row => row.Id);
        Assert.Equal(10, rows.Count);
        foreach (var row in rows)
        {
            var revision = revisions[row.PlanRevisionId];
            Assert.Equal(revision.UserId, row.UserId);
            Assert.Equal(revision.BrewPlanId, row.BrewPlanId);
            Assert.Equal(revision.SourceRecipeVersionId, row.SourceRecipeVersionId);
            Assert.Equal(1, row.Position);
            Assert.Equal("g", row.Unit);
            if (row.UnmappedPackageId.HasValue)
            {
                Assert.Equal(row.UserId, packages[row.UnmappedPackageId.Value].UserId);
                Assert.Null(row.CanonicalIngredientId);
            }
        }
        var malt = rows.Single(row => row.Id == Id("11", 3));
        Assert.Equal(ReadFixtureIds.PilsnerMalt, malt.CanonicalIngredientId);
        Assert.Equal("Adjunct", malt.IngredientKind);
        Assert.Equal(4500.123456m, malt.Amount);
        Assert.Equal("Saved Plan Malt", malt.ManufacturerName);
        Assert.Equal("Synthetic Origin", malt.CountryOfOrigin);
        Assert.Equal("Grain", malt.Form);
        Assert.Equal(2025, malt.CropYear);
        Assert.Equal(3.125m, malt.ColorEbc);
        Assert.Equal(79.125m, malt.ExtractPercent);
        Assert.Equal("DryBasis", malt.ExtractBasis);
        Assert.Equal(4.25m, malt.MoisturePercent);
        Assert.Equal("Milled", malt.GrainState);
        Assert.Equal(0m, rows.Single(row => row.Id == Id("11", 8)).AlphaAcidPercent);
        var unknown = rows.Single(row => row.Id == Id("11", 10));
        Assert.Equal(0.125m, unknown.Amount);
        Assert.Null(unknown.IngredientKind);
        Assert.Null(unknown.CanonicalIngredientId);
        Assert.Equal(ReadFixtureIds.OwnerBPackage, unknown.UnmappedPackageId);
        Assert.Equal("Unknown", unknown.PropertyBasis);
        Assert.Equal("AssumedAvailable", unknown.StockMode);
        var addition = rows.Single(row => row.Id == Id("11", 4));
        Assert.Equal(125.125m, addition.Amount);
        Assert.Equal(50m, addition.ConcentrationPercent);
        Assert.Equal("MassFraction", addition.ConcentrationBasis);
        Assert.Equal(0.812345m, addition.DensityGPerMl);
    }

    [Fact]
    public void Ingredient_quantities_are_positive_as_required_by_the_physical_check()
    {
        Assert.All(
            BrewPlanReadFixtureData.CreateBrewPlanIngredients(),
            row => Assert.True(row.Amount > 0m, $"Ingredient {row.Id} must have positive quantity")
        );
    }

    [Fact]
    public void Steps_are_flat_ordered_snapshot_children_and_match_actual_check_vocabularies()
    {
        var steps = BrewPlanReadFixtureData.CreateBrewPlanSteps();
        var ingredients = BrewPlanReadFixtureData
            .CreateBrewPlanIngredients()
            .ToDictionary(row => row.Id);
        Assert.Equal(10, steps.Count);
        foreach (var row in steps)
        {
            Assert.Contains(
                row.Kind,
                new[] { "Action", "Timed", "Wait", "Measurement", "Heating", "Fermentation" }
            );
            Assert.Equal(1, row.Position);
            if (row.ParentStepId.HasValue)
            {
                var parent = steps.Single(item => item.Id == row.ParentStepId);
                Assert.NotEqual(row.Id, parent.Id);
                Assert.Equal(
                    (row.UserId, row.BrewPlanId, row.PlanRevisionId),
                    (parent.UserId, parent.BrewPlanId, parent.PlanRevisionId)
                );
            }
            var ingredient = ingredients[row.IngredientId!.Value];
            Assert.Equal(
                (row.UserId, row.BrewPlanId, row.PlanRevisionId),
                (ingredient.UserId, ingredient.BrewPlanId, ingredient.PlanRevisionId)
            );
            Assert.True(row.RelativeOffsetSeconds is null or >= 0);
        }
        var current = steps.Single(row => row.Id == Id("12", 3));
        Assert.Equal(3600, current.DurationSeconds);
        Assert.Equal(0, current.RelativeOffsetSeconds);
        Assert.Equal(65m, current.TemperatureMinC);
        Assert.Equal(65m, current.TemperatureMaxC);
        Assert.Equal(5.2m, current.PhMin);
        Assert.Equal(5.4m, current.PhMax);
        Assert.Equal("Density", current.ExpectedMeasurement);
        Assert.Equal(0, steps.Single(row => row.Id == Id("12", 4)).DurationSeconds);
        Assert.Null(steps.Single(row => row.Id == Id("12", 2)).DurationSeconds);
        Assert.Equal(0m, steps.Single(row => row.Id == Id("12", 7)).TemperatureMinC);
        Assert.Equal("Temperature", steps.Single(row => row.Id == Id("12", 8)).ExpectedMeasurement);
    }

    [Theory]
    [MemberData(nameof(RowKinds))]
    public void Every_factory_call_returns_fresh_rows(string kind)
    {
        var first = Rows(kind);
        var second = Rows(kind);
        Assert.NotEmpty(first);
        Assert.Equal(first.Count, second.Count);
        for (var i = 0; i < first.Count; i++)
        {
            Assert.NotSame(first[i], second[i]);
        }
        var name =
            kind == nameof(BrewPlanIngredientRow) ? "OriginalName"
            : kind == nameof(BrewPlanRevisionRow) ? "NameSnapshot"
            : "Name";
        var property = first[0].GetType().GetProperty(name)!;
        var saved = property.GetValue(second[0]);
        property.SetValue(first[0], "Changed by a caller");
        Assert.Equal(saved, property.GetValue(second[0]));
    }

    [Theory]
    [MemberData(nameof(RowKinds))]
    public void Encoding_contract_covers_exact_mapped_scalar_columns(string kind)
    {
        using var context = new BrewBotDbContext(
            new DbContextOptionsBuilder<BrewBotDbContext>()
                .UseNpgsql("Host=localhost;Database=unused;Username=unused;Password=synthetic")
                .Options
        );
        var mapped = context
            .Model.FindEntityType(RowType(kind))!
            .GetProperties()
            .Select(property => property.Name)
            .Order(StringComparer.Ordinal);
        Assert.Equal(mapped, columns[kind].Order(StringComparer.Ordinal));
    }

    [Theory]
    [MemberData(nameof(RowKinds))]
    public void Full_field_encoding_uses_schema_order_and_accepted_primitive_encoder(string kind)
    {
        var row = EncodingRow(kind);
        Assert.Equal(IndependentEncode(row), Encode(row));
    }

    [Theory]
    [MemberData(nameof(ScalarCases))]
    public void Changing_each_persisted_fact_changes_its_encoding(string kind, string name)
    {
        var row = EncodingRow(kind);
        var before = Encode(row);
        var property = row.GetType().GetProperty(name)!;
        property.SetValue(row, Value(property.PropertyType, true));
        Assert.NotEqual(before, Encode(row));
    }

    [Theory]
    [MemberData(nameof(NullableCases))]
    public void Each_unknown_nullable_fact_differs_from_a_saved_value(string kind, string name)
    {
        var row = EncodingRow(kind);
        var before = Encode(row);
        row.GetType().GetProperty(name)!.SetValue(row, null);
        Assert.NotEqual(before, Encode(row));
    }

    [Theory]
    [MemberData(nameof(RowKinds))]
    public void Null_row_is_rejected(string kind) =>
        Assert.Throws<ArgumentNullException>(() => EncodeNull(kind));

    [Fact]
    public void Additional_manifests_match_independent_full_field_hashes()
    {
        var actual = BrewPlanReadFixtureData.ComputeAdditionalTableManifests();
        Assert.Equal(5, actual.Count);
        foreach (
            var (kind, table) in new[]
            {
                (nameof(BrewPlanRow), "brew_plan"),
                (nameof(BrewPlanRevisionRow), "brew_plan_revision"),
                (nameof(BrewPlanIngredientRow), "brew_plan_ingredient"),
                (nameof(BrewPlanStepRow), "brew_plan_step"),
                (nameof(BrewSessionRow), "brew_session"),
            }
        )
        {
            var rows = Rows(kind);
            var manifest = actual.Single(item => item.TableName == table);
            var encoded = rows.Select(IndependentEncode).Order(StringComparer.Ordinal);
            var expected = Convert
                .ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", encoded))))
                .ToLowerInvariant();
            Assert.Equal(rows.Count, manifest.RowCount);
            Assert.Equal(expected, manifest.ContentSha256);
            Assert.Matches("^[0-9a-f]{64}$", manifest.ContentSha256);
        }
    }

    [Theory]
    [InlineData(1, "Fixture BrewPlan %_!\\ literal", "Draft", 1, 20)]
    [InlineData(2, "Fixture BrewPlan Same Name", "Planned", 3, 20)]
    [InlineData(3, "Fixture BrewPlan Historical", "Started", 5, 40)]
    [InlineData(4, "Fixture BrewPlan Fermenting", "Started", 6, 50)]
    [InlineData(5, "Fixture BrewPlan Packaging", "Started", 7, 60)]
    [InlineData(6, "Fixture BrewPlan Completed", "Completed", 8, 70)]
    [InlineData(7, "Fixture BrewPlan Cancelled", "Cancelled", 9, 80)]
    [InlineData(8, "Fixture BrewPlan Same Name", "Planned", 10, 90)]
    public void Each_plan_has_its_exact_saved_case(
        int number,
        string name,
        string status,
        int revision,
        int minutes
    )
    {
        var rows = BrewPlanReadFixtureData.CreateBrewPlans();
        Assert.Equal(8, rows.Count);
        var row = rows.Single(item => item.Id == Id("0f", number));
        Assert.Equal(name, row.Name);
        Assert.Equal(status, row.Status);
        Assert.Equal(Id("10", revision), row.CurrentRevisionId);
        Assert.Equal(Time(), row.CreatedAt);
        Assert.Equal(Time().AddMinutes(minutes), row.UpdatedAt);
        Assert.Equal(number == 8 ? ReadFixtureIds.OwnerB : ReadFixtureIds.OwnerA, row.UserId);
        Assert.Null(row.CurrentCalculationId);
        Assert.Equal(number == 3 ? "Saved historical plan notes" : null, row.Notes);
    }

    [Theory]
    [InlineData(1, 1, 1)]
    [InlineData(2, 2, 1)]
    [InlineData(3, 2, 2)]
    [InlineData(4, 3, 1)]
    [InlineData(5, 3, 2)]
    [InlineData(6, 4, 1)]
    [InlineData(7, 5, 1)]
    [InlineData(8, 6, 1)]
    [InlineData(9, 7, 1)]
    [InlineData(10, 8, 1)]
    public void Each_revision_has_exact_identity_provenance_and_unknown_defaults(
        int number,
        int plan,
        int revision
    )
    {
        var rows = BrewPlanReadFixtureData.CreateBrewPlanRevisions();
        Assert.Equal(10, rows.Count);
        var row = rows.Single(item => item.Id == Id("10", number));
        Assert.Equal(Id("0f", plan), row.BrewPlanId);
        Assert.Equal(revision, row.RevisionNumber);
        Assert.Equal(
            "Saved Revision " + number.ToString(CultureInfo.InvariantCulture),
            row.NameSnapshot
        );
        Assert.Equal(Time(), row.CreatedAt);
        Assert.Equal(number == 10 ? ReadFixtureIds.OwnerB : ReadFixtureIds.OwnerA, row.UserId);
        Assert.Equal(
            number == 10 ? ReadFixtureIds.OwnerBRecipeVersion : ReadFixtureIds.OwnerARecipeVersion,
            row.SourceRecipeVersionId
        );
        Assert.Equal(
            number == 10 ? ReadFixtureData.OwnerBOperationId : ReadFixtureData.OwnerAOperationId,
            row.OperationId
        );
        Assert.Null(row.CalculationPolicyId);
        if (number is not (3 or 5))
        {
            Assert.Null(row.TargetVolumeMl);
            Assert.Null(row.TargetVolumeBasis);
            Assert.Null(row.TargetOgBrix);
            Assert.Null(row.TargetFgBrix);
            Assert.Null(row.TargetAbvPercent);
            Assert.Null(row.TargetIbu);
            Assert.Null(row.TargetColorEbc);
            Assert.Null(row.EfficiencyPercent);
            Assert.Null(row.EfficiencyBasis);
            Assert.Null(row.BeerStyleId);
        }
    }

    [Theory]
    [InlineData(1, 2, 2, "5000")]
    [InlineData(2, 2, 2, "50")]
    [InlineData(3, 2, 3, "4500.123456")]
    [InlineData(4, 2, 3, "125.125")]
    [InlineData(5, 3, 4, "4000")]
    [InlineData(6, 3, 4, "55")]
    [InlineData(7, 3, 5, "4800.25")]
    [InlineData(8, 3, 5, "60.5")]
    [InlineData(9, 8, 10, "3000")]
    [InlineData(10, 8, 10, "0.125")]
    public void Each_ingredient_has_exact_context_amount_and_snapshot_identity(
        int number,
        int plan,
        int revision,
        string amount
    )
    {
        var rows = BrewPlanReadFixtureData.CreateBrewPlanIngredients();
        Assert.Equal(10, rows.Count);
        var row = rows.Single(item => item.Id == Id("11", number));
        Assert.Equal(Id("0f", plan), row.BrewPlanId);
        Assert.Equal(Id("10", revision), row.PlanRevisionId);
        Assert.Equal(decimal.Parse(amount, CultureInfo.InvariantCulture), row.Amount);
        Assert.Equal(number % 2 == 1 ? "Mash" : "Boil", row.Stage);
        Assert.Equal(Time(), row.CreatedAt);
        Assert.Null(row.SourceIngredientId);
        Assert.Null(row.IngredientReferenceId);
        var suffix = number.ToString(CultureInfo.InvariantCulture);
        Assert.Equal(
            number == 4 ? "Saved Unmapped Addition"
                : number == 10 ? "Saved Unknown Addition"
                : (number % 2 == 1 ? "Saved Malt " : "Saved Hop ") + suffix,
            row.OriginalName
        );
        if (number is not (4 or 10))
        {
            Assert.Equal(
                number % 2 == 1 ? ReadFixtureIds.PilsnerMalt : ReadFixtureIds.SaazHop,
                row.CanonicalIngredientId
            );
            Assert.Null(row.UnmappedPackageId);
            Assert.Equal("Explicit", row.PropertyBasis);
            Assert.Equal("Tracked", row.StockMode);
        }
    }

    [Theory]
    [InlineData(1, 2, 2)]
    [InlineData(2, 2, 2)]
    [InlineData(3, 2, 3)]
    [InlineData(4, 2, 3)]
    [InlineData(5, 3, 4)]
    [InlineData(6, 3, 4)]
    [InlineData(7, 3, 5)]
    [InlineData(8, 3, 5)]
    [InlineData(9, 8, 10)]
    [InlineData(10, 8, 10)]
    public void Each_step_has_exact_parent_and_ingredient_context(
        int number,
        int plan,
        int revision
    )
    {
        var rows = BrewPlanReadFixtureData.CreateBrewPlanSteps();
        Assert.Equal(10, rows.Count);
        var row = rows.Single(item => item.Id == Id("12", number));
        Assert.Equal(Id("0f", plan), row.BrewPlanId);
        Assert.Equal(Id("10", revision), row.PlanRevisionId);
        Assert.Equal(Id("11", number), row.IngredientId);
        Assert.Null(row.SourceStepId);
        Assert.Equal(number % 2 == 0 ? Id("12", number - 1) : (Guid?)null, row.ParentStepId);
        Assert.Equal(number % 2 == 1 ? "Timed" : "Action", row.Kind);
        Assert.Equal("Saved Step " + number.ToString(CultureInfo.InvariantCulture), row.Name);
        Assert.Equal(Time(), row.CreatedAt);
    }

    [Theory]
    [InlineData(1, 3, 5, "Brewing")]
    [InlineData(2, 4, 6, "Fermenting")]
    [InlineData(3, 5, 7, "Packaging")]
    [InlineData(4, 6, 8, "Completed")]
    [InlineData(5, 7, 9, "Cancelled")]
    public void Each_session_preserves_exact_terminal_times_and_historical_reference(
        int number,
        int plan,
        int revision,
        string status
    )
    {
        var rows = BrewPlanReadFixtureData.CreateBrewSessions();
        Assert.Equal(5, rows.Count);
        var row = rows.Single(item => item.Id == Id("13", number));
        Assert.Equal(Id("0f", plan), row.BrewPlanId);
        Assert.Equal(Id("10", revision), row.PlanRevisionId);
        Assert.Equal(status, row.Status);
        Assert.Equal(ReadFixtureIds.OwnerA, row.UserId);
        Assert.Equal(Time().AddMinutes(5), row.CreatedAt);
        Assert.Equal(Time().AddMinutes(90), row.UpdatedAt);
        Assert.Equal(number != 5, row.RemindersEnabled);
        Assert.Equal(1, row.ConcurrencyVersion);
        Assert.Equal(number == 4 ? Time().AddMinutes(60) : (DateTimeOffset?)null, row.CompletedAt);
        Assert.Equal(number == 5 ? Time().AddMinutes(75) : (DateTimeOffset?)null, row.CancelledAt);
        Assert.Equal(number == 4 ? Time().AddDays(2) : (DateTimeOffset?)null, row.ArchivedAt);
        Assert.Null(row.Name);
        Assert.Null(row.InternalNotes);
        Assert.Null(row.PublicNotes);
        Assert.Null(row.CurrentCalculationId);
    }

    private static Guid Id(string prefix, int number) =>
        Guid.Parse(
            $"000000{prefix}-0000-0000-0000-{number.ToString("D12", CultureInfo.InvariantCulture)}"
        );

    private static DateTimeOffset Time() =>
        DateTimeOffset.Parse("2026-10-13T09:00:00Z", CultureInfo.InvariantCulture);

    private static Type RowType(string kind) =>
        kind switch
        {
            nameof(BrewPlanRow) => typeof(BrewPlanRow),
            nameof(BrewPlanRevisionRow) => typeof(BrewPlanRevisionRow),
            nameof(BrewPlanIngredientRow) => typeof(BrewPlanIngredientRow),
            nameof(BrewPlanStepRow) => typeof(BrewPlanStepRow),
            nameof(BrewSessionRow) => typeof(BrewSessionRow),
            _ => throw new ArgumentException(nameof(kind)),
        };

    private static IReadOnlyList<object> Rows(string kind) =>
        kind switch
        {
            nameof(BrewPlanRow) => BrewPlanReadFixtureData
                .CreateBrewPlans()
                .Cast<object>()
                .ToArray(),
            nameof(BrewPlanRevisionRow) => BrewPlanReadFixtureData
                .CreateBrewPlanRevisions()
                .Cast<object>()
                .ToArray(),
            nameof(BrewPlanIngredientRow) => BrewPlanReadFixtureData
                .CreateBrewPlanIngredients()
                .Cast<object>()
                .ToArray(),
            nameof(BrewPlanStepRow) => BrewPlanReadFixtureData
                .CreateBrewPlanSteps()
                .Cast<object>()
                .ToArray(),
            nameof(BrewSessionRow) => BrewPlanReadFixtureData
                .CreateBrewSessions()
                .Cast<object>()
                .ToArray(),
            _ => throw new ArgumentException(nameof(kind)),
        };

    private static string Encode(object row) =>
        row switch
        {
            BrewPlanRow value => BrewPlanReadFixtureData.EncodeBrewPlan(value),
            BrewPlanRevisionRow value => BrewPlanReadFixtureData.EncodeBrewPlanRevision(value),
            BrewPlanIngredientRow value => BrewPlanReadFixtureData.EncodeBrewPlanIngredient(value),
            BrewPlanStepRow value => BrewPlanReadFixtureData.EncodeBrewPlanStep(value),
            BrewSessionRow value => BrewPlanReadFixtureData.EncodeBrewSession(value),
            _ => throw new ArgumentException(nameof(row)),
        };

    private static string EncodeNull(string kind) =>
        kind switch
        {
            nameof(BrewPlanRow) => BrewPlanReadFixtureData.EncodeBrewPlan(null!),
            nameof(BrewPlanRevisionRow) => BrewPlanReadFixtureData.EncodeBrewPlanRevision(null!),
            nameof(BrewPlanIngredientRow) => BrewPlanReadFixtureData.EncodeBrewPlanIngredient(
                null!
            ),
            nameof(BrewPlanStepRow) => BrewPlanReadFixtureData.EncodeBrewPlanStep(null!),
            nameof(BrewSessionRow) => BrewPlanReadFixtureData.EncodeBrewSession(null!),
            _ => throw new ArgumentException(nameof(kind)),
        };

    private static object EncodingRow(string kind)
    {
        var row = Activator.CreateInstance(RowType(kind))!;
        var ordinal = 1;
        foreach (var name in columns[kind])
        {
            var property = row.GetType().GetProperty(name)!;
            property.SetValue(row, Value(property.PropertyType, false, ordinal++));
        }
        return row;
    }

    private static object Value(Type type, bool changed, int ordinal = 0)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type == typeof(string))
        {
            return changed
                ? "changed:\u001evalue"
                : "saved:\u001evalue:" + ordinal.ToString(CultureInfo.InvariantCulture);
        }
        if (type == typeof(Guid))
        {
            return Guid.Parse(
                changed
                    ? "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"
                    : "aaaaaaaa-aaaa-aaaa-aaaa-"
                        + ordinal.ToString("D12", CultureInfo.InvariantCulture)
            );
        }
        if (type == typeof(int))
        {
            return changed ? 1000 : ordinal + 7;
        }
        if (type == typeof(long))
        {
            return changed ? 1000L : ordinal + 2L;
        }
        if (type == typeof(decimal))
        {
            return changed ? 1000.125m : ordinal + 3.125m;
        }
        if (type == typeof(bool))
        {
            return !changed;
        }
        if (type == typeof(DateOnly))
        {
            return new DateOnly(2026, 10, 13).AddDays(changed ? 100 : ordinal);
        }
        if (type == typeof(DateTimeOffset))
        {
            return changed ? Time().AddDays(100) : Time().AddMinutes(ordinal);
        }
        throw new ArgumentException(type.Name);
    }

    private static string IndependentEncode(object row) =>
        DeterministicRowEncoder.EncodeRow(
            columns[row.GetType().Name]
                .Select(name => row.GetType().GetProperty(name)!.GetValue(row))
                .ToArray()
        );
}
