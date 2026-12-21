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

    [Fact]
    public void Role_rules_consequences_for_OG_never_claim_IBU_or_efficiency()
    {
        var revConsequences =
            BrewBotApp.Application.BrewMeasurements.BrewMeasurementRoleRules.BuildRevisionConsequences(
                revisionId,
                ["OG"],
                currentCalculationId: null
            );
        Assert.DoesNotContain(
            revConsequences,
            c =>
                c.Contains("IBU", StringComparison.OrdinalIgnoreCase)
                || c.Contains("efficiency", StringComparison.OrdinalIgnoreCase)
        );

        var selConsequences =
            BrewBotApp.Application.BrewMeasurements.BrewMeasurementRoleRules.BuildSelectionChangeConsequences(
                "OG",
                "Clear",
                currentCalculationId: null
            );
        Assert.DoesNotContain(
            selConsequences,
            c =>
                c.Contains("IBU", StringComparison.OrdinalIgnoreCase)
                || c.Contains("efficiency", StringComparison.OrdinalIgnoreCase)
        );
    }

    [Fact]
    public void ComputeRevisePreviewHash_v3_distinguishes_role_state_and_dependency_fields()
    {
        var ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var selId = Guid.Parse("77777777-7777-7777-7777-777777777701");
        var depSelId = Guid.Parse("77777777-7777-7777-7777-777777777702");
        var depMeasId = Guid.Parse("77777777-7777-7777-7777-777777777703");
        var depRevId = Guid.Parse("77777777-7777-7777-7777-777777777704");
        var now = new DateTimeOffset(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);
        var exp = now.AddMinutes(30);

        var obs = new BrewObservationReplacement(
            "Density",
            13.2m,
            new DateOnly(2026, 12, 20),
            "Brix",
            "Refractometer",
            null,
            "UTC",
            null,
            "PostBoil",
            null,
            "BeforeAlcohol",
            null,
            null
        );
        var cmd = new ReviseBrewMeasurementCommand(
            "k-v3",
            sessionId,
            5,
            measurementId,
            revisionId,
            obs
        );
        var snap =
            new BrewBotApp.Application.BrewMeasurements.Models.Results.BrewObservationSnapshot(
                "Density",
                13.0m,
                "Brix",
                "PostBoil",
                null,
                "Refractometer",
                null,
                null,
                null,
                new DateOnly(2026, 12, 20),
                null,
                "UTC",
                "Date",
                "BeforeAlcohol",
                null,
                null,
                null,
                1.04m,
                null
            );
        var roleStates = new[] { new BrewMeasurementSelectedRoleState("OG", selId, 1L) };
        var depSelected = BrewMeasurementDependencyBinding.Selected(
            "FG",
            depSelId,
            1L,
            depMeasId,
            1L,
            depRevId,
            1,
            "Refractometer",
            "AlcoholPresent"
        );
        var codes = new[] { "RoleOgAffectsAbv" };

        var hSelected = BrewMeasurementRequestHash.ComputeRevisePreviewHash(
            ownerId,
            cmd,
            5,
            1,
            revisionId,
            1,
            snap,
            snap,
            roleStates,
            depSelected,
            null,
            codes,
            now,
            exp
        );
        var hTargetRevNum = BrewMeasurementRequestHash.ComputeRevisePreviewHash(
            ownerId,
            cmd,
            5,
            1,
            revisionId,
            2,
            snap,
            snap,
            roleStates,
            depSelected,
            null,
            codes,
            now,
            exp
        );
        var hMissing = BrewMeasurementRequestHash.ComputeRevisePreviewHash(
            ownerId,
            cmd,
            5,
            1,
            revisionId,
            1,
            snap,
            snap,
            roleStates,
            BrewMeasurementDependencyBinding.Missing("FG"),
            null,
            codes,
            now,
            exp
        );
        var hNone = BrewMeasurementRequestHash.ComputeRevisePreviewHash(
            ownerId,
            cmd,
            5,
            1,
            revisionId,
            1,
            snap,
            snap,
            roleStates,
            BrewMeasurementDependencyBinding.None(),
            null,
            codes,
            now,
            exp
        );
        var hRoleVer = BrewMeasurementRequestHash.ComputeRevisePreviewHash(
            ownerId,
            cmd,
            5,
            1,
            revisionId,
            1,
            snap,
            snap,
            [new BrewMeasurementSelectedRoleState("OG", selId, 2L)],
            depSelected,
            null,
            codes,
            now,
            exp
        );
        var hDepMethod = BrewMeasurementRequestHash.ComputeRevisePreviewHash(
            ownerId,
            cmd,
            5,
            1,
            revisionId,
            1,
            snap,
            snap,
            roleStates,
            depSelected with
            {
                Method = "Hydrometer",
            },
            null,
            codes,
            now,
            exp
        );

        Assert.NotEqual(hSelected, hTargetRevNum);
        Assert.NotEqual(hSelected, hMissing);
        Assert.NotEqual(hMissing, hNone);
        Assert.NotEqual(hSelected, hRoleVer);
        Assert.NotEqual(hSelected, hDepMethod);
    }
}
