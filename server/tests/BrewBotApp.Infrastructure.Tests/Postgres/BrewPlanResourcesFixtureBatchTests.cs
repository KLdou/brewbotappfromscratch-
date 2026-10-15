using System.Reflection;
using System.Text.RegularExpressions;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Postgres.Reads;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class BrewPlanResourcesFixtureBatchTests
{
    // Accepted physical columns, not generated from the batch under test.
    private static readonly Dictionary<string, string[]> properties = new()
    {
        ["water_profile"] =
            "Id UserId Name CaPpm MgPpm NaPpm ClPpm So4Ppm Hco3Ppm Ph SourceDocumentVersionId Notes CreatedAt UpdatedAt ConcurrencyVersion ArchivedAt".Split(
                ' '
            ),
        ["brew_plan_equipment"] =
            "Id UserId BrewPlanId EquipmentId PowerId Role NameSnapshot CapacityMl WorkingMinMl WorkingMaxMl FermentationMaxMl Watts HeatingCPerSecond BoilOffMlPerHour CreatedAt PlanRevisionId".Split(
                ' '
            ),
        ["brew_plan_water"] =
            "Id UserId BrewPlanId Kind WaterProfileId SourceName VolumeMl SourceCaPpm SourceMgPpm SourceNaPpm SourceClPpm SourceSo4Ppm SourceHco3Ppm SourcePh TargetCaMinPpm TargetCaMaxPpm TargetMgMinPpm TargetMgMaxPpm TargetNaMinPpm TargetNaMaxPpm TargetClMinPpm TargetClMaxPpm TargetSo4MinPpm TargetSo4MaxPpm TargetHco3MinPpm TargetHco3MaxPpm PredictedCaPpm PredictedMgPpm PredictedNaPpm PredictedClPpm PredictedSo4Ppm PredictedHco3Ppm TreatmentState CalculationMethod Notes CreatedAt PlanRevisionId".Split(
                ' '
            ),
        ["brew_plan_ingredient"] =
            "Id UserId BrewPlanId SourceRecipeVersionId SourceIngredientId CanonicalIngredientId UnmappedPackageId OriginalName Amount Unit IngredientKind ManufacturerName CountryOfOrigin Form CropYear AlphaAcidPercent ColorEbc ExtractPercent ExtractBasis MoisturePercent ConcentrationPercent ConcentrationBasis DensityGPerMl GrainState IngredientReferenceId PropertyBasis StockMode Position Stage CreatedAt PlanRevisionId".Split(
                ' '
            ),
        ["brew_plan_water_addition"] =
            "Id UserId BrewPlanId WaterGroupId IngredientId CreatedAt PlanRevisionId".Split(' '),
    };

    public static IEnumerable<object[]> RowCases()
    {
        foreach (
            var (table, count, prefix) in new[]
            {
                ("water_profile", 2, "15"),
                ("brew_plan_equipment", 8, "14"),
                ("brew_plan_water", 8, "16"),
                ("brew_plan_ingredient", 5, "17"),
                ("brew_plan_water_addition", 5, "18"),
            }
        )
        {
            foreach (var number in Enumerable.Range(1, count))
            {
                yield return new object[] { table, number, prefix };
            }
        }
    }

    [Fact]
    public void Each_batch_is_disconnected_and_stops_on_first_error()
    {
        IBrewPlanResourcesFixtureBatchFactory factory = new BrewPlanResourcesFixtureBatchFactory();
        using var batch = factory.CreateBatch();
        Assert.Null(batch.Connection);
        Assert.Null(batch.Transaction);
        Assert.False(batch.EnableErrorBarriers);
    }

    [Fact]
    public void Batch_is_disconnected_and_has_only_twenty_eight_inserts_in_dependency_order()
    {
        IBrewPlanResourcesFixtureBatchFactory factory = new BrewPlanResourcesFixtureBatchFactory();
        using var batch = factory.CreateBatch();
        Assert.Null(batch.Connection);
        Assert.Null(batch.Transaction);
        Assert.Equal(28, batch.BatchCommands.Count);
        var expected = RowCases().Select(row => (string)row[0]).ToArray();
        Assert.Equal(
            expected,
            batch.BatchCommands.Cast<NpgsqlBatchCommand>().Select(command => Parse(command).Table)
        );
    }

    [Theory, MemberData(nameof(RowCases))]
    public void Each_command_has_all_exact_typed_scalar_values_and_no_other_statement(
        string table,
        int number,
        string prefix
    )
    {
        using var batch = new BrewPlanResourcesFixtureBatchFactory().CreateBatch();
        Assert.Equal(28, batch.BatchCommands.Count);
        var caseIndex = RowCases()
            .ToList()
            .FindIndex(row => (string)row[0] == table && (int)row[1] == number);
        var command = batch.BatchCommands[caseIndex];
        var parsed = Parse(command);
        Assert.Equal(table, parsed.Table);
        var expectedId = Guid.Parse($"000000{prefix}-0000-0000-0000-{number:D12}");
        var fact = Assert.Single(
            Facts(table),
            row => (Guid)row.GetType().GetProperty("Id")!.GetValue(row)! == expectedId
        );
        var names = properties[table];
        using var context = new BrewBotDbContext(
            new DbContextOptionsBuilder<BrewBotDbContext>()
                .UseNpgsql("Host=synthetic;Database=synthetic;Username=synthetic")
                .Options
        );
        var entityType = context.Model.FindEntityType(fact.GetType())!;
        var columns = names
            .Select(name => entityType.FindProperty(name)!.GetColumnName()!)
            .ToArray();
        Assert.Equal(columns, parsed.Columns);
        Assert.Equal(columns.Select(name => "@" + name), parsed.Placeholders);
        Assert.Equal(names.Length, command.Parameters.Count);
        for (var index = 0; index < names.Length; index++)
        {
            var property = fact.GetType().GetProperty(names[index])!;
            var parameter = command.Parameters[index];
            Assert.Equal(columns[index], parameter.ParameterName.TrimStart('@'));
            Assert.Equal(TypeOf(property), parameter.NpgsqlDbType);
            Assert.Equal(property.GetValue(fact) ?? DBNull.Value, parameter.Value);
        }
    }

    [Fact]
    public void All_mutable_batch_objects_are_fresh_and_cannot_corrupt_subsequent_batches()
    {
        var factory = new BrewPlanResourcesFixtureBatchFactory();
        using var first = factory.CreateBatch();
        using var second = factory.CreateBatch();
        Assert.Equal(28, first.BatchCommands.Count);
        Assert.Equal(28, second.BatchCommands.Count);
        Assert.NotSame(first, second);
        for (var index = 0; index < 28; index++)
        {
            Assert.NotSame(first.BatchCommands[index], second.BatchCommands[index]);
            Assert.NotSame(
                first.BatchCommands[index].Parameters[0],
                second.BatchCommands[index].Parameters[0]
            );
        }
        var saved = second.BatchCommands[0].Parameters[0].Value;
        first.BatchCommands[0].CommandText = "caller mutation";
        first.BatchCommands[0].Parameters[0].Value = Guid.Empty;
        Assert.Equal(saved, second.BatchCommands[0].Parameters[0].Value);
        first.Dispose();
        using var third = factory.CreateBatch();
        Assert.Equal(28, third.BatchCommands.Count);
        Assert.Equal(saved, third.BatchCommands[0].Parameters[0].Value);
        Assert.Equal("water_profile", Parse(third.BatchCommands[0]).Table);
    }

    private static (string Table, string[] Columns, string[] Placeholders) Parse(
        NpgsqlBatchCommand command
    )
    {
        var match = Regex.Match(
            command.CommandText,
            @"\A\s*INSERT\s+INTO\s+brew\.([a-z_]+)\s*\(([^)]+)\)\s+VALUES\s*\(([^)]+)\)\s*;?\s*\z",
            RegexOptions.IgnoreCase
        );
        Assert.True(
            match.Success,
            "Batch must contain only one explicit parameterized INSERT per command"
        );
        return (
            match.Groups[1].Value,
            match.Groups[2].Value.Split(',').Select(value => value.Trim()).ToArray(),
            match.Groups[3].Value.Split(',').Select(value => value.Trim()).ToArray()
        );
    }

    private static IEnumerable<object> Facts(string table) =>
        table switch
        {
            "water_profile" => BrewPlanResourcesFixtureData.CreateWaterProfiles(),
            "brew_plan_equipment" => BrewPlanResourcesFixtureData.CreateEquipment(),
            "brew_plan_water" => BrewPlanResourcesFixtureData.CreateWaterGroups(),
            "brew_plan_ingredient" => BrewPlanResourcesFixtureData.CreateIngredients(),
            "brew_plan_water_addition" => BrewPlanResourcesFixtureData.CreateWaterAdditions(),
            _ => throw new ArgumentOutOfRangeException(nameof(table)),
        };

    private static NpgsqlDbType TypeOf(PropertyInfo property)
    {
        var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        return type == typeof(Guid) ? NpgsqlDbType.Uuid
            : type == typeof(string) ? NpgsqlDbType.Text
            : type == typeof(decimal) ? NpgsqlDbType.Numeric
            : type == typeof(int) ? NpgsqlDbType.Integer
            : type == typeof(long) ? NpgsqlDbType.Bigint
            : type == typeof(DateTimeOffset) ? NpgsqlDbType.TimestampTz
            : throw new InvalidOperationException("Unsupported reviewed scalar type");
    }
}
