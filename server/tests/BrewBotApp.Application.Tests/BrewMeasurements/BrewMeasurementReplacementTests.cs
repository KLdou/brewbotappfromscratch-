using System.Text.Json;
using System.Text.Json.Nodes;
using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.Common.Commands;

namespace BrewBotApp.Application.Tests.BrewMeasurements;

public sealed class BrewMeasurementReplacementTests
{
    private static readonly JsonSerializerOptions webOptions = new(JsonSerializerDefaults.Web);

    private static JsonObject CreateFullObservationJson() =>
        new()
        {
            ["kind"] = "Density",
            ["rawValue"] = 1.052m,
            ["observedOn"] = "2026-12-13",
            ["rawUnit"] = "SG",
            ["method"] = "Hydrometer",
            ["deviceId"] = "66666666-6666-6666-6666-666666666601",
            ["observedTimeZone"] = "Europe/Minsk",
            ["observedAt"] = "2026-12-13T10:15:30.123456Z",
            ["stage"] = "PostBoil",
            ["stepId"] = "77777777-7777-7777-7777-777777777701",
            ["fermentationContext"] = "BeforeAlcohol",
            ["temperatureC"] = 20.5m,
            ["notes"] = "Full observation",
        };

    [Fact]
    public void Revise_observation_type_deserializes_complete_json_and_explicit_nulls_for_nullable_fields()
    {
        var observationType = typeof(ReviseBrewMeasurementCommand)
            .GetProperty(nameof(ReviseBrewMeasurementCommand.Observation))!
            .PropertyType;

        var full = JsonSerializer.Deserialize(
            CreateFullObservationJson().ToJsonString(),
            observationType,
            webOptions
        );
        Assert.NotNull(full);

        var withExplicitNulls = CreateFullObservationJson();
        withExplicitNulls["deviceId"] = null;
        withExplicitNulls["observedAt"] = null;
        withExplicitNulls["stepId"] = null;
        withExplicitNulls["temperatureC"] = null;
        withExplicitNulls["notes"] = null;

        var deserializedNulls = JsonSerializer.Deserialize(
            withExplicitNulls.ToJsonString(),
            observationType,
            webOptions
        );
        Assert.NotNull(deserializedNulls);
    }

    [Theory]
    [InlineData("kind")]
    [InlineData("rawValue")]
    [InlineData("observedOn")]
    [InlineData("rawUnit")]
    [InlineData("method")]
    [InlineData("deviceId")]
    [InlineData("observedTimeZone")]
    [InlineData("observedAt")]
    [InlineData("stage")]
    [InlineData("stepId")]
    [InlineData("fermentationContext")]
    [InlineData("temperatureC")]
    [InlineData("notes")]
    public void Revise_observation_type_throws_JsonException_when_any_of_13_keys_is_omitted(
        string omittedKey
    )
    {
        var observationType = typeof(ReviseBrewMeasurementCommand)
            .GetProperty(nameof(ReviseBrewMeasurementCommand.Observation))!
            .PropertyType;

        var json = CreateFullObservationJson();
        json.Remove(omittedKey);

        Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize(json.ToJsonString(), observationType, webOptions)
        );
    }

    [Theory]
    [InlineData("kind")]
    [InlineData("rawValue")]
    [InlineData("observedOn")]
    public void Record_observation_input_throws_JsonException_when_required_key_is_omitted(
        string omittedKey
    )
    {
        var json = new JsonObject
        {
            ["kind"] = "Volume",
            ["rawValue"] = 0m,
            ["observedOn"] = "2026-12-13",
            ["rawUnit"] = "ml",
        };
        json.Remove(omittedKey);

        Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<BrewObservationInput>(json.ToJsonString(), webOptions)
        );
    }

    [Fact]
    public void Record_observation_input_allows_defaults_and_explicit_zero_volume()
    {
        var json = new JsonObject
        {
            ["kind"] = "Volume",
            ["rawValue"] = 0m,
            ["observedOn"] = "2026-12-13",
            ["rawUnit"] = "ml",
        };

        var parsed = JsonSerializer.Deserialize<BrewObservationInput>(
            json.ToJsonString(),
            webOptions
        );

        Assert.NotNull(parsed);
        Assert.Equal("Volume", parsed!.Kind);
        Assert.Equal(0m, parsed.RawValue);
        Assert.Equal("ml", parsed.RawUnit);
        Assert.Equal("Unknown", parsed.Stage);
        Assert.Equal("Unknown", parsed.FermentationContext);
        Assert.Null(parsed.Method);
        Assert.Null(parsed.DeviceId);
        Assert.Null(parsed.ObservedTimeZone);
        Assert.Null(parsed.ObservedAt);
        Assert.Null(parsed.StepId);
        Assert.Null(parsed.TemperatureC);
        Assert.Null(parsed.Notes);
    }

    [Theory]
    [InlineData("Kind", "")]
    [InlineData("RawUnit", "   ")]
    [InlineData("Method", "")]
    [InlineData("ObservedTimeZone", "")]
    [InlineData("Stage", "   ")]
    [InlineData("FermentationContext", "")]
    public void TryValidateRevise_rejects_empty_required_values_on_replacement(
        string fieldName,
        string emptyValue
    )
    {
        var baseReplacement = new BrewObservationReplacement(
            "Density",
            1.050m,
            new DateOnly(2026, 12, 13),
            "SG",
            "Hydrometer",
            null,
            "Europe/Minsk",
            null,
            "PostBoil",
            null,
            "BeforeAlcohol",
            null,
            null
        );

        var modified = fieldName switch
        {
            "Kind" => baseReplacement with { Kind = emptyValue },
            "RawUnit" => baseReplacement with { RawUnit = emptyValue },
            "Method" => baseReplacement with { Method = emptyValue },
            "ObservedTimeZone" => baseReplacement with { ObservedTimeZone = emptyValue },
            "Stage" => baseReplacement with { Stage = emptyValue },
            "FermentationContext" => baseReplacement with { FermentationContext = emptyValue },
            _ => throw new ArgumentOutOfRangeException(nameof(fieldName)),
        };

        var cmd = new ReviseBrewMeasurementCommand(
            "rev-empty",
            Guid.Parse("22222222-2222-2222-2222-222222222222"),
            5,
            Guid.Parse("33333333-3333-3333-3333-333333333333"),
            Guid.Parse("44444444-4444-4444-4444-444444444444"),
            modified
        );

        var ok = BrewMeasurementWriteValidation.TryValidateRevise(cmd, out _, out var err);
        Assert.False(ok);
        Assert.Equal(CommandFailureKind.InvalidRequest, err?.Kind);
        Assert.Equal(fieldName, err?.Field);
    }
}
