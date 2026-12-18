using System.Globalization;
using System.Reflection;
using System.Text;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class ActualResultFixtureEncoderTests
{
    private static readonly Dictionary<string, string[]> columns = new()
    {
        [nameof(AppUserRow)] =
        [
            nameof(AppUserRow.Id),
            nameof(AppUserRow.DisplayName),
            nameof(AppUserRow.IsAdmin),
            nameof(AppUserRow.CreatedAt),
            nameof(AppUserRow.UpdatedAt),
            nameof(AppUserRow.ConcurrencyVersion),
            nameof(AppUserRow.ArchivedAt),
        ],
        [nameof(BrewCalculationRow)] =
        [
            nameof(BrewCalculationRow.Id),
            nameof(BrewCalculationRow.UserId),
            nameof(BrewCalculationRow.BrewPlanId),
            nameof(BrewCalculationRow.BrewSessionId),
            nameof(BrewCalculationRow.Scope),
            nameof(BrewCalculationRow.PlanVersion),
            nameof(BrewCalculationRow.SessionVersion),
            nameof(BrewCalculationRow.CalculationPolicyId),
            nameof(BrewCalculationRow.EngineVersion),
            nameof(BrewCalculationRow.IbuMethod),
            nameof(BrewCalculationRow.IbuFormulaVersion),
            nameof(BrewCalculationRow.AbvMethod),
            nameof(BrewCalculationRow.AbvFormulaVersion),
            nameof(BrewCalculationRow.EffectiveEfficiencyPercent),
            nameof(BrewCalculationRow.EffectiveEfficiencyBasis),
            nameof(BrewCalculationRow.EfficiencySource),
            nameof(BrewCalculationRow.PreBoilMl),
            nameof(BrewCalculationRow.PostBoilMl),
            nameof(BrewCalculationRow.IntoFermenterMl),
            nameof(BrewCalculationRow.PackagedMl),
            nameof(BrewCalculationRow.PredictedIntoFermenterMl),
            nameof(BrewCalculationRow.Ibu),
            nameof(BrewCalculationRow.ColorEbc),
            nameof(BrewCalculationRow.OgBrix),
            nameof(BrewCalculationRow.FgBrix),
            nameof(BrewCalculationRow.AbvPercent),
            nameof(BrewCalculationRow.MissingInputCodes),
            nameof(BrewCalculationRow.CreatedAt),
            nameof(BrewCalculationRow.PlanRevisionId),
            nameof(BrewCalculationRow.BoilStepId),
            nameof(BrewCalculationRow.BoilStepVersion),
            nameof(BrewCalculationRow.BoilStepStatus),
            nameof(BrewCalculationRow.BoilStartedAt),
            nameof(BrewCalculationRow.BoilEndedAt),
        ],
        [nameof(CalculationMeasurementInputRow)] =
        [
            nameof(CalculationMeasurementInputRow.Id),
            nameof(CalculationMeasurementInputRow.UserId),
            nameof(CalculationMeasurementInputRow.CalculationId),
            nameof(CalculationMeasurementInputRow.BrewSessionId),
            nameof(CalculationMeasurementInputRow.MeasurementRevisionId),
            nameof(CalculationMeasurementInputRow.CorrectionId),
            nameof(CalculationMeasurementInputRow.CreatedAt),
            nameof(CalculationMeasurementInputRow.Role),
        ],
        [nameof(CalculationUsageInputRow)] =
        [
            nameof(CalculationUsageInputRow.Id),
            nameof(CalculationUsageInputRow.UserId),
            nameof(CalculationUsageInputRow.CalculationId),
            nameof(CalculationUsageInputRow.BrewSessionId),
            nameof(CalculationUsageInputRow.UsageRevisionId),
            nameof(CalculationUsageInputRow.CreatedAt),
            nameof(CalculationUsageInputRow.CanonicalAtCalculationId),
            nameof(CalculationUsageInputRow.IngredientReferenceId),
            nameof(CalculationUsageInputRow.EffectiveExtractAsIsPercent),
            nameof(CalculationUsageInputRow.EffectiveExtractAsIsPercentSource),
            nameof(CalculationUsageInputRow.EffectiveAlphaAcidPercent),
            nameof(CalculationUsageInputRow.EffectiveAlphaAcidPercentSource),
            nameof(CalculationUsageInputRow.EffectiveColorEbc),
            nameof(CalculationUsageInputRow.EffectiveColorEbcSource),
        ],
    };

    public static IEnumerable<object[]> RowKinds() =>
        columns.Keys.Select(kind => new object[] { kind });

    public static IEnumerable<object[]> ScalarCases() =>
        columns.SelectMany(pair => pair.Value.Select(name => new object[] { pair.Key, name }));

    public static IEnumerable<object[]> NullableCases()
    {
        var nullability = new NullabilityInfoContext();
        foreach (var pair in columns)
        {
            var type = RowType(pair.Key);
            foreach (var name in pair.Value)
            {
                var property = type.GetProperty(name)!;
                if (
                    Nullable.GetUnderlyingType(property.PropertyType) is not null
                    || nullability.Create(property).ReadState == NullabilityState.Nullable
                )
                {
                    yield return new object[] { pair.Key, name };
                }
            }
        }
    }

    [Theory]
    [MemberData(nameof(RowKinds))]
    public void Encoder_schema_order_matches_current_ef_design_model_columns(string kind)
    {
        using var context = new BrewBotDbContext(
            new DbContextOptionsBuilder<BrewBotDbContext>()
                .UseNpgsql("Host=synthetic;Database=synthetic;Username=synthetic")
                .Options
        );
        var model = context.GetService<IDesignTimeModel>().Model;
        var mapped = model
            .FindEntityType(RowType(kind))!
            .GetProperties()
            .OrderBy(property => property.GetColumnOrder() ?? int.MaxValue)
            .Select(property => property.Name)
            .ToArray();
        Assert.Equal(mapped, columns[kind]);
    }

    [Theory]
    [MemberData(nameof(RowKinds))]
    public void Encoder_matches_independent_schema_order_encoding(string kind)
    {
        var row = PopulatedRow(kind);
        Assert.Equal(IndependentEncode(kind, row), Encode(row));
    }

    [Theory]
    [MemberData(nameof(ScalarCases))]
    public void Changing_each_persisted_field_changes_encoding(string kind, string name)
    {
        var row = PopulatedRow(kind);
        var before = Encode(row);
        var property = row.GetType().GetProperty(name)!;
        property.SetValue(row, Value(property.PropertyType, changed: true));
        Assert.NotEqual(before, Encode(row));
    }

    [Theory]
    [MemberData(nameof(NullableCases))]
    public void Setting_each_nullable_field_to_null_changes_encoding(string kind, string name)
    {
        var row = PopulatedRow(kind);
        var before = Encode(row);
        row.GetType().GetProperty(name)!.SetValue(row, null);
        Assert.NotEqual(before, Encode(row));
    }

    [Fact]
    public void Calculation_encoding_preserves_missing_input_codes_order_and_distinguishes_empty_from_non_empty()
    {
        var ab = (BrewCalculationRow)PopulatedRow(nameof(BrewCalculationRow));
        ab.MissingInputCodes = ["CODE_A", "CODE_B"];

        var ba = (BrewCalculationRow)PopulatedRow(nameof(BrewCalculationRow));
        ba.MissingInputCodes = ["CODE_B", "CODE_A"];

        var empty = (BrewCalculationRow)PopulatedRow(nameof(BrewCalculationRow));
        empty.MissingInputCodes = [];

        Assert.NotEqual(
            ActualResultFixtureEncoder.EncodeCalculation(ab),
            ActualResultFixtureEncoder.EncodeCalculation(ba)
        );
        Assert.NotEqual(
            ActualResultFixtureEncoder.EncodeCalculation(ab),
            ActualResultFixtureEncoder.EncodeCalculation(empty)
        );
    }

    [Fact]
    public void Calculation_encoding_distinguishes_null_from_zero_for_numeric_metrics()
    {
        var withNull = (BrewCalculationRow)PopulatedRow(nameof(BrewCalculationRow));
        withNull.Ibu = null;

        var withZero = (BrewCalculationRow)PopulatedRow(nameof(BrewCalculationRow));
        withZero.Ibu = 0m;

        Assert.NotEqual(
            ActualResultFixtureEncoder.EncodeCalculation(withNull),
            ActualResultFixtureEncoder.EncodeCalculation(withZero)
        );
    }

    [Theory]
    [MemberData(nameof(RowKinds))]
    public void Null_row_is_rejected(string kind)
    {
        Assert.Throws<ArgumentNullException>(() => EncodeNull(kind));
    }

    private static Type RowType(string kind) =>
        kind switch
        {
            nameof(AppUserRow) => typeof(AppUserRow),
            nameof(BrewCalculationRow) => typeof(BrewCalculationRow),
            nameof(CalculationMeasurementInputRow) => typeof(CalculationMeasurementInputRow),
            nameof(CalculationUsageInputRow) => typeof(CalculationUsageInputRow),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };

    private static object PopulatedRow(string kind)
    {
        var row = Activator.CreateInstance(RowType(kind))!;
        var ordinal = 1;
        foreach (var name in columns[kind])
        {
            var property = row.GetType().GetProperty(name)!;
            property.SetValue(row, Value(property.PropertyType, changed: false, ordinal++));
        }

        return row;
    }

    private static object Value(Type type, bool changed, int ordinal = 0)
    {
        var baseTime = new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type == typeof(string[]))
        {
            return changed ? new[] { "CHANGED_CODE" } : new[] { "FIRST_CODE", "SECOND_CODE" };
        }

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

        if (type == typeof(bool))
        {
            return changed;
        }

        if (type == typeof(long))
        {
            return changed ? 999L : ordinal + 2L;
        }

        if (type == typeof(decimal))
        {
            return changed ? 99.125m : ordinal + 0.125m;
        }

        if (type == typeof(DateTimeOffset))
        {
            return changed ? baseTime.AddDays(5) : baseTime.AddMinutes(ordinal);
        }

        throw new ArgumentException(type.Name);
    }

    private static string Encode(object row) =>
        row switch
        {
            AppUserRow value => ActualResultFixtureEncoder.EncodeAppUser(value),
            BrewCalculationRow value => ActualResultFixtureEncoder.EncodeCalculation(value),
            CalculationMeasurementInputRow value =>
                ActualResultFixtureEncoder.EncodeMeasurementInput(value),
            CalculationUsageInputRow value => ActualResultFixtureEncoder.EncodeUsageInput(value),
            _ => throw new ArgumentOutOfRangeException(nameof(row)),
        };

    private static string EncodeNull(string kind) =>
        kind switch
        {
            nameof(AppUserRow) => ActualResultFixtureEncoder.EncodeAppUser(null!),
            nameof(BrewCalculationRow) => ActualResultFixtureEncoder.EncodeCalculation(null!),
            nameof(CalculationMeasurementInputRow) =>
                ActualResultFixtureEncoder.EncodeMeasurementInput(null!),
            nameof(CalculationUsageInputRow) => ActualResultFixtureEncoder.EncodeUsageInput(null!),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };

    private static string IndependentEncode(string kind, object row)
    {
        var values = columns[kind]
            .Select(name =>
            {
                var value = row.GetType().GetProperty(name)!.GetValue(row);
                if (value is string[] codes)
                {
                    var sb = new StringBuilder();
                    sb.Append("ORD_ARR:").Append(codes.Length).Append(':');
                    foreach (var code in codes)
                    {
                        sb.Append(code.Length).Append(':').Append(code).Append(';');
                    }

                    return sb.ToString();
                }

                return value;
            })
            .ToArray();
        return DeterministicRowEncoder.EncodeRow(values);
    }
}
