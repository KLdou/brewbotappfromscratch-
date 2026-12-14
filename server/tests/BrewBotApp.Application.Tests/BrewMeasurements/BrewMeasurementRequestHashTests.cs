using BrewBotApp.Application.BrewMeasurements.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Commands;

namespace BrewBotApp.Application.Tests.BrewMeasurements;

public sealed class BrewMeasurementRequestHashTests
{
    private static readonly Guid sessionId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid measurementId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid revisionId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid deviceId = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly Guid stepId = Guid.Parse("66666666-6666-6666-6666-666666666666");

    [Fact]
    public void ComputeRecordHash_normalizes_decimal_scale_and_equivalent_utc_instants()
    {
        var obsA = new BrewObservationInput(
            "Density",
            1.0200m,
            new DateOnly(2026, 12, 14),
            "SG",
            "Hydrometer",
            deviceId,
            "Europe/Minsk",
            new DateTimeOffset(2026, 12, 13, 22, 30, 0, TimeSpan.Zero).AddMicroseconds(123456),
            "Fermentation",
            stepId,
            "AlcoholPresent",
            20.00m,
            "Note"
        );
        var obsB = obsA with
        {
            RawValue = 1.02m,
            TemperatureC = 20m,
            ObservedAt = new DateTimeOffset(
                2026,
                12,
                14,
                1,
                30,
                0,
                TimeSpan.FromHours(3)
            ).AddMicroseconds(123456),
        };

        var hashA = BrewMeasurementRequestHash.ComputeRecordHash(
            new RecordBrewMeasurementCommand("key-a", sessionId, 4, obsA)
        );
        var hashB = BrewMeasurementRequestHash.ComputeRecordHash(
            new RecordBrewMeasurementCommand("key-b", sessionId, 4, obsB)
        );

        Assert.Equal(64, hashA.Length);
        Assert.Matches("^[0-9a-f]{64}$", hashA);
        Assert.Equal(hashA, hashB);
    }

    [Fact]
    public void ComputeRecordHash_and_ComputeReviseHash_distinguish_every_intent_field()
    {
        var baseObs = new BrewObservationInput(
            "Density",
            1.020m,
            new DateOnly(2026, 12, 13),
            "SG",
            "Hydrometer",
            deviceId,
            "Europe/Minsk",
            null,
            "Fermentation",
            stepId,
            "AlcoholPresent",
            20m,
            "Note"
        );
        var baseRecord = new RecordBrewMeasurementCommand("k", sessionId, 4, baseObs);
        var baseHash = BrewMeasurementRequestHash.ComputeRecordHash(baseRecord);

        Assert.NotEqual(
            baseHash,
            BrewMeasurementRequestHash.ComputeRecordHash(
                baseRecord with
                {
                    ExpectedSessionConcurrencyVersion = 5,
                }
            )
        );
        Assert.NotEqual(
            baseHash,
            BrewMeasurementRequestHash.ComputeRecordHash(
                baseRecord with
                {
                    Observation = baseObs with { ObservedOn = new DateOnly(2026, 12, 14) },
                }
            )
        );
        Assert.NotEqual(
            baseHash,
            BrewMeasurementRequestHash.ComputeRecordHash(
                baseRecord with
                {
                    Observation = baseObs with { ObservedTimeZone = "UTC" },
                }
            )
        );
        Assert.NotEqual(
            baseHash,
            BrewMeasurementRequestHash.ComputeRecordHash(
                baseRecord with
                {
                    Observation = baseObs with { Method = "Refractometer" },
                }
            )
        );
        Assert.NotEqual(
            baseHash,
            BrewMeasurementRequestHash.ComputeRecordHash(
                baseRecord with
                {
                    Observation = baseObs with { RawUnit = "Brix" },
                }
            )
        );
        Assert.NotEqual(
            baseHash,
            BrewMeasurementRequestHash.ComputeRecordHash(
                baseRecord with
                {
                    Observation = baseObs with { FermentationContext = "BeforeAlcohol" },
                }
            )
        );
        Assert.NotEqual(
            baseHash,
            BrewMeasurementRequestHash.ComputeRecordHash(
                baseRecord with
                {
                    Observation = baseObs with { StepId = null },
                }
            )
        );
        Assert.NotEqual(
            baseHash,
            BrewMeasurementRequestHash.ComputeRecordHash(
                baseRecord with
                {
                    Observation = baseObs with { DeviceId = null },
                }
            )
        );

        var baseReplacement = new BrewObservationReplacement(
            baseObs.Kind,
            baseObs.RawValue,
            baseObs.ObservedOn,
            baseObs.RawUnit!,
            baseObs.Method!,
            baseObs.DeviceId,
            baseObs.ObservedTimeZone!,
            baseObs.ObservedAt,
            baseObs.Stage,
            baseObs.StepId,
            baseObs.FermentationContext,
            baseObs.TemperatureC,
            baseObs.Notes
        );
        var reviseBase = new ReviseBrewMeasurementCommand(
            "k",
            sessionId,
            4,
            measurementId,
            revisionId,
            baseReplacement
        );
        var reviseHash = BrewMeasurementRequestHash.ComputeReviseHash(reviseBase);
        Assert.NotEqual(baseHash, reviseHash);
        Assert.NotEqual(
            reviseHash,
            BrewMeasurementRequestHash.ComputeReviseHash(
                reviseBase with
                {
                    ConfirmedPreviewHash = new string('f', 64),
                }
            )
        );
    }
}
