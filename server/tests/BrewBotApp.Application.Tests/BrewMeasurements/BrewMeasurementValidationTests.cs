using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.Common.Commands;

namespace BrewBotApp.Application.Tests.BrewMeasurements;

public sealed class BrewMeasurementValidationTests
{
    private static readonly Guid sessionId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid measurementId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid revisionId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly DateOnly sampleDate = new(2026, 12, 13);

    [Theory]
    [InlineData("Density", 1.052, "SG", "Hydrometer", "PostBoil", "BeforeAlcohol")]
    [InlineData("Density", -1.25, "Brix", "Hydrometer", "Fermentation", "AlcoholPresent")]
    [InlineData(
        "Density",
        6.234567891234,
        "Brix",
        "Refractometer",
        "Fermentation",
        "AlcoholPresent"
    )]
    [InlineData("Density", 1.020, null, null, "Unknown", "Unknown")]
    [InlineData("PH", 5.31, "pH", "PhMeter", "Mash", "Unknown")]
    [InlineData("PH", 0, "pH", "Other", "Mash", "Unknown")]
    [InlineData("PH", 14, "pH", "Unknown", "Mash", "Unknown")]
    [InlineData("Temperature", 32, "F", "Thermometer", "Mash", "Unknown")]
    [InlineData("Temperature", -273.15, "C", "Thermometer", "Boil", "Unknown")]
    [InlineData("Temperature", -459.67, "F", "Other", "Boil", "Unknown")]
    [InlineData("Volume", 0, "ml", "Volumetric", "PreBoil", "Unknown")]
    [InlineData("Volume", 21.45, "L", "Volumetric", "PostBoil", "Unknown")]
    [InlineData("Volume", 5.5, "US_gal", "Other", "IntoFermenter", "Unknown")]
    [InlineData("Volume", 16, "US_fl_oz", "Unknown", "Packaging", "Unknown")]
    [InlineData("Volume", 20, "US_qt", null, "PreBoil", "Unknown")]
    public void TryValidateRecord_accepts_spec_kind_unit_method_and_stage_matrix(
        string kind,
        double rawValueDouble,
        string? rawUnit,
        string? method,
        string stage,
        string context
    )
    {
        var rawValue = Convert.ToDecimal(rawValueDouble);
        var cmd = new RecordBrewMeasurementCommand(
            "k1",
            sessionId,
            1,
            new BrewObservationInput(
                kind,
                rawValue,
                sampleDate,
                rawUnit,
                method,
                Stage: stage,
                FermentationContext: context
            )
        );

        var ok = BrewMeasurementWriteValidation.TryValidateRecord(
            cmd,
            out var normalized,
            out var err
        );

        Assert.True(ok, $"Expected valid but got {err}");
        Assert.NotNull(normalized);
        Assert.Null(err);
    }

    [Fact]
    public void TryValidateRecord_accepts_ph_with_sample_temperature_20C_and_with_unknown_temperature()
    {
        var withTemp = new RecordBrewMeasurementCommand(
            "ph-1",
            sessionId,
            1,
            new BrewObservationInput(
                "PH",
                5.31m,
                sampleDate,
                "pH",
                "PhMeter",
                Stage: "Mash",
                TemperatureC: 20m
            )
        );
        var withoutTemp = withTemp with
        {
            Observation = withTemp.Observation with { TemperatureC = null },
        };

        Assert.True(BrewMeasurementWriteValidation.TryValidateRecord(withTemp, out _, out _));
        Assert.True(BrewMeasurementWriteValidation.TryValidateRecord(withoutTemp, out _, out _));
    }

    [Fact]
    public void TryValidateRecord_rejects_excessive_fractional_precision_without_rounding()
    {
        var exact12 = new RecordBrewMeasurementCommand(
            "p-12",
            sessionId,
            1,
            new BrewObservationInput(
                "Density",
                6.234567891234m,
                sampleDate,
                "Brix",
                "Refractometer"
            )
        );
        var excess13 = exact12 with
        {
            Observation = exact12.Observation with { RawValue = 6.2345678912345m },
        };
        var tempExcess7 = exact12 with
        {
            Observation = exact12.Observation with { TemperatureC = 20.1234567m },
        };

        Assert.True(BrewMeasurementWriteValidation.TryValidateRecord(exact12, out _, out _));

        Assert.False(
            BrewMeasurementWriteValidation.TryValidateRecord(excess13, out _, out var err13)
        );
        Assert.Equal("RawValue", err13?.Field);

        Assert.False(
            BrewMeasurementWriteValidation.TryValidateRecord(tempExcess7, out _, out var errTemp)
        );
        Assert.Equal("TemperatureC", errTemp?.Field);
    }

    [Theory]
    [InlineData("Density", 0, "SG", "Hydrometer", "RawValue")]
    [InlineData("Density", -1.01, "SG", "Hydrometer", "RawValue")]
    [InlineData("Density", 1.05, "Plato", "Hydrometer", "RawUnit")]
    [InlineData("Density", 1.05, "SG", "Unknown", "Method")]
    [InlineData("Density", 1.05, "SG", "Other", "Method")]
    [InlineData("PH", -0.01, "pH", "PhMeter", "RawValue")]
    [InlineData("PH", 14.01, "pH", "PhMeter", "RawValue")]
    [InlineData("PH", 5.3, null, "PhMeter", "RawUnit")]
    [InlineData("Temperature", -273.16, "C", "Thermometer", "RawValue")]
    [InlineData("Temperature", -459.68, "F", "Thermometer", "RawValue")]
    [InlineData("Temperature", 20, "K", "Thermometer", "RawUnit")]
    [InlineData("Volume", -1, "ml", "Volumetric", "RawValue")]
    [InlineData("Volume", 5, "gal", "Volumetric", "RawUnit")]
    [InlineData("Other", 1, "unit", "Other", "Kind")]
    public void TryValidateRecord_rejects_out_of_range_and_invalid_dictionary_values(
        string kind,
        double rawValueDouble,
        string? rawUnit,
        string? method,
        string expectedField
    )
    {
        var cmd = new RecordBrewMeasurementCommand(
            "k1",
            sessionId,
            1,
            new BrewObservationInput(
                kind,
                Convert.ToDecimal(rawValueDouble),
                sampleDate,
                rawUnit,
                method
            )
        );

        var ok = BrewMeasurementWriteValidation.TryValidateRecord(cmd, out _, out var err);

        Assert.False(ok);
        Assert.Equal(CommandFailureKind.InvalidRequest, err?.Kind);
        Assert.Equal(expectedField, err?.Field);
    }

    [Fact]
    public void TryValidateRecord_validates_observed_at_calendar_date_in_iana_timezone_and_rejects_unknown_zone_or_submicroseconds()
    {
        // 2026-12-13T22:30:00.123456Z is 2026-12-14T01:30:00.123456+03:00 in Europe/Minsk
        var instantUtc = new DateTimeOffset(2026, 12, 13, 22, 30, 0, TimeSpan.Zero).AddMicroseconds(
            123456
        );
        var instantMinsk = new DateTimeOffset(
            2026,
            12,
            14,
            1,
            30,
            0,
            TimeSpan.FromHours(3)
        ).AddMicroseconds(123456);

        var matchingDate = new RecordBrewMeasurementCommand(
            "tz-ok",
            sessionId,
            1,
            new BrewObservationInput(
                "Density",
                1.020m,
                new DateOnly(2026, 12, 14),
                "SG",
                "Hydrometer",
                ObservedTimeZone: "Europe/Minsk",
                ObservedAt: instantUtc
            )
        );
        Assert.True(
            BrewMeasurementWriteValidation.TryValidateRecord(matchingDate, out var normUtc, out _)
        );

        var matchingMinskOffset = matchingDate with
        {
            Observation = matchingDate.Observation with { ObservedAt = instantMinsk },
        };
        Assert.True(
            BrewMeasurementWriteValidation.TryValidateRecord(
                matchingMinskOffset,
                out var normMinsk,
                out _
            )
        );
        Assert.Equal(normUtc!.Observation.ObservedAt, normMinsk!.Observation.ObservedAt);

        var mismatchingDate = matchingDate with
        {
            Observation = matchingDate.Observation with { ObservedOn = new DateOnly(2026, 12, 13) },
        };
        Assert.False(
            BrewMeasurementWriteValidation.TryValidateRecord(
                mismatchingDate,
                out _,
                out var dateErr
            )
        );
        Assert.Equal("ObservedOn", dateErr?.Field);

        var unknownZone = matchingDate with
        {
            Observation = matchingDate.Observation with { ObservedTimeZone = "Mars/Olympus" },
        };
        Assert.False(
            BrewMeasurementWriteValidation.TryValidateRecord(unknownZone, out _, out var tzErr)
        );
        Assert.Equal("ObservedTimeZone", tzErr?.Field);

        var subMicrosecond = matchingDate with
        {
            Observation = matchingDate.Observation with { ObservedAt = instantUtc.AddTicks(1) },
        };
        Assert.False(
            BrewMeasurementWriteValidation.TryValidateRecord(subMicrosecond, out _, out var atErr)
        );
        Assert.Equal("ObservedAt", atErr?.Field);
    }

    [Fact]
    public void TryValidateRecord_checks_numeric_28_12_volume_and_18_6_temperature_bounds()
    {
        var maxVolume = new RecordBrewMeasurementCommand(
            "vol-max",
            sessionId,
            1,
            new BrewObservationInput(
                "Volume",
                9999999999999999.999999999999m,
                sampleDate,
                "ml",
                "Volumetric",
                ObservedTimeZone: "Europe/Minsk"
            )
        );
        Assert.True(BrewMeasurementWriteValidation.TryValidateRecord(maxVolume, out _, out _));

        var overflowVolume = maxVolume with
        {
            Observation = maxVolume.Observation with { RawValue = 10000000000000000m },
        };
        Assert.False(
            BrewMeasurementWriteValidation.TryValidateRecord(overflowVolume, out _, out var volErr)
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, volErr?.Kind);
        Assert.Equal("RawValue", volErr?.Field);

        var maxTemp = new RecordBrewMeasurementCommand(
            "temp-max",
            sessionId,
            1,
            new BrewObservationInput(
                "Density",
                1.050m,
                sampleDate,
                "SG",
                "Hydrometer",
                ObservedTimeZone: "Europe/Minsk",
                TemperatureC: 999999999999.999999m
            )
        );
        Assert.True(BrewMeasurementWriteValidation.TryValidateRecord(maxTemp, out _, out _));

        var overflowTemp = maxTemp with
        {
            Observation = maxTemp.Observation with { TemperatureC = 1000000000000m },
        };
        Assert.False(
            BrewMeasurementWriteValidation.TryValidateRecord(overflowTemp, out _, out var tempErr)
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, tempErr?.Kind);
        Assert.Equal("TemperatureC", tempErr?.Field);
    }

    [Fact]
    public void TryValidateRevise_requires_explicit_unit_method_and_timezone()
    {
        var baseObs = new BrewObservationReplacement(
            "Density",
            1.018m,
            sampleDate,
            "SG",
            "Hydrometer",
            null,
            "Europe/Minsk",
            null,
            "Unknown",
            null,
            "Unknown",
            null,
            null
        );
        var valid = new ReviseBrewMeasurementCommand(
            "rev-1",
            sessionId,
            5,
            measurementId,
            revisionId,
            baseObs
        );
        Assert.True(BrewMeasurementWriteValidation.TryValidateRevise(valid, out _, out _));

        var missingUnit = valid with { Observation = baseObs with { RawUnit = null! } };
        Assert.False(
            BrewMeasurementWriteValidation.TryValidateRevise(missingUnit, out _, out var unitErr)
        );
        Assert.Equal("RawUnit", unitErr?.Field);

        var missingMethod = valid with { Observation = baseObs with { Method = null! } };
        Assert.False(
            BrewMeasurementWriteValidation.TryValidateRevise(
                missingMethod,
                out _,
                out var methodErr
            )
        );
        Assert.Equal("Method", methodErr?.Field);

        var missingZone = valid with { Observation = baseObs with { ObservedTimeZone = null! } };
        Assert.False(
            BrewMeasurementWriteValidation.TryValidateRevise(missingZone, out _, out var tzErr)
        );
        Assert.Equal("ObservedTimeZone", tzErr?.Field);
    }

    [Fact]
    public void TryValidateRecord_checks_envelope_default_date_nul_key_length_and_notes_length()
    {
        var validObs = new BrewObservationInput("Density", 1.020m, sampleDate, "SG", "Hydrometer");

        Assert.False(
            BrewMeasurementWriteValidation.TryValidateRecord(null, out _, out var nullErr)
        );
        Assert.Equal("command", nullErr?.Field);

        Assert.False(
            BrewMeasurementWriteValidation.TryValidateRecord(
                new RecordBrewMeasurementCommand("k", Guid.Empty, 1, validObs),
                out _,
                out var sessErr
            )
        );
        Assert.Equal("BrewSessionId", sessErr?.Field);

        Assert.False(
            BrewMeasurementWriteValidation.TryValidateRecord(
                new RecordBrewMeasurementCommand("k", sessionId, 0, validObs),
                out _,
                out var verErr
            )
        );
        Assert.Equal("ExpectedSessionConcurrencyVersion", verErr?.Field);

        Assert.False(
            BrewMeasurementWriteValidation.TryValidateRecord(
                new RecordBrewMeasurementCommand(new string('x', 257), sessionId, 1, validObs),
                out _,
                out var keyErr
            )
        );
        Assert.Equal("IdempotencyKey", keyErr?.Field);

        Assert.False(
            BrewMeasurementWriteValidation.TryValidateRecord(
                new RecordBrewMeasurementCommand(
                    "k",
                    sessionId,
                    1,
                    validObs with
                    {
                        ObservedOn = default,
                    }
                ),
                out _,
                out var defaultDateErr
            )
        );
        Assert.Equal("ObservedOn", defaultDateErr?.Field);

        Assert.False(
            BrewMeasurementWriteValidation.TryValidateRecord(
                new RecordBrewMeasurementCommand(
                    "k",
                    sessionId,
                    1,
                    validObs with
                    {
                        Notes = new string('n', 4001),
                    }
                ),
                out _,
                out var notesErr
            )
        );
        Assert.Equal("Notes", notesErr?.Field);

        Assert.False(
            BrewMeasurementWriteValidation.TryValidateRecord(
                new RecordBrewMeasurementCommand(
                    "k",
                    sessionId,
                    1,
                    validObs with
                    {
                        Notes = "abc\0def",
                    }
                ),
                out _,
                out var nulErr
            )
        );
        Assert.Equal("Notes", nulErr?.Field);
    }

    [Theory]
    [InlineData("Packaging")]
    [InlineData("Unknown")]
    [InlineData("Fermentation")]
    public void TryValidateRecord_and_TryValidateRevise_reject_non_mash_stage_for_ph(string stage)
    {
        var obs = new BrewObservationInput(
            "PH",
            5.31m,
            sampleDate,
            "pH",
            "PhMeter",
            ObservedTimeZone: "Europe/Minsk",
            Stage: stage
        );
        var replacement = new BrewObservationReplacement(
            "PH",
            5.31m,
            sampleDate,
            "pH",
            "PhMeter",
            null,
            "Europe/Minsk",
            null,
            stage,
            null,
            "Unknown",
            null,
            null
        );

        Assert.False(
            BrewMeasurementWriteValidation.TryValidateRecord(
                new RecordBrewMeasurementCommand("ph-bad", sessionId, 1, obs),
                out _,
                out var recErr
            )
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, recErr?.Kind);
        Assert.Equal("Stage", recErr?.Field);

        Assert.False(
            BrewMeasurementWriteValidation.TryValidateRevise(
                new ReviseBrewMeasurementCommand(
                    "ph-rev-bad",
                    sessionId,
                    2,
                    measurementId,
                    revisionId,
                    replacement
                ),
                out _,
                out var revErr
            )
        );
        Assert.Equal(CommandFailureKind.InvalidRequest, revErr?.Kind);
        Assert.Equal("Stage", revErr?.Field);
    }

    [Theory]
    [InlineData("OG", "Density", "PostBoil", "BeforeAlcohol", true)]
    [InlineData("OG", "Density", "IntoFermenter", "BeforeAlcohol", true)]
    [InlineData("OG", "Density", "Fermentation", "BeforeAlcohol", false)]
    [InlineData("OG", "Density", "PostBoil", "AlcoholPresent", false)]
    [InlineData("OG", "Density", "PostBoil", "Unknown", false)]
    [InlineData("OG", "PH", "PostBoil", "BeforeAlcohol", false)]
    [InlineData("FG", "Density", "Fermentation", "AlcoholPresent", true)]
    [InlineData("FG", "Density", "Packaging", "AlcoholPresent", true)]
    [InlineData("FG", "Density", "Fermentation", "BeforeAlcohol", true)]
    [InlineData("FG", "Density", "Packaging", "BeforeAlcohol", true)]
    [InlineData("FG", "Density", "Fermentation", "Unknown", false)]
    [InlineData("FG", "Density", "Packaging", "Unknown", false)]
    [InlineData("FG", "Density", "PostBoil", "AlcoholPresent", false)]
    [InlineData("PreBoilVolume", "Volume", "PreBoil", "Unknown", true)]
    [InlineData("PostBoilVolume", "Volume", "PostBoil", "BeforeAlcohol", true)]
    [InlineData("IntoFermenterVolume", "Volume", "IntoFermenter", "BeforeAlcohol", true)]
    [InlineData("PackagedVolume", "Volume", "Packaging", "AlcoholPresent", true)]
    [InlineData("PackagedVolume", "Volume", "PreBoil", "Unknown", false)]
    [InlineData("UnknownRole", "Density", "PostBoil", "BeforeAlcohol", false)]
    public void BrewMeasurementRoleRules_checks_all_role_kind_stage_and_context_pairs(
        string role,
        string kind,
        string stage,
        string context,
        bool expected
    )
    {
        Assert.Equal(expected, BrewMeasurementRoleRules.IsCompatible(role, kind, stage, context));
    }
}
