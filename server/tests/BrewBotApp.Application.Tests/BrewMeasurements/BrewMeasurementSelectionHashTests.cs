using BrewBotApp.Application.BrewMeasurements.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Results;

namespace BrewBotApp.Application.Tests.BrewMeasurements;

public sealed class BrewMeasurementSelectionHashTests
{
    private static readonly Guid ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid sessionId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid measurementId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid otherMeasurementId = Guid.Parse(
        "33333333-3333-3333-3333-333333333334"
    );
    private static readonly Guid revisionId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid otherRevisionId = Guid.Parse(
        "44444444-4444-4444-4444-444444444445"
    );
    private static readonly DateTimeOffset issuedAt = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Request_hashes_ignore_idempotency_key_use_distinct_prefixes_and_distinguish_every_field()
    {
        var selA = new ChangeBrewMeasurementSelectionCommand(
            "key-a",
            sessionId,
            4,
            "OG",
            "Set",
            measurementId,
            revisionId
        );
        var selB = selA with { IdempotencyKey = "key-b" };

        var hA = BrewMeasurementSelectionHash.ComputeChangeSelectionHash(selA);
        var hB = BrewMeasurementSelectionHash.ComputeChangeSelectionHash(selB);

        Assert.Matches("^[0-9a-f]{64}$", hA);
        Assert.Equal(hA, hB);
        Assert.NotEqual(
            hA,
            BrewMeasurementSelectionHash.ComputeChangeSelectionHash(
                selA with
                {
                    ExpectedSessionConcurrencyVersion = 5,
                }
            )
        );
        Assert.NotEqual(
            hA,
            BrewMeasurementSelectionHash.ComputeChangeSelectionHash(selA with { Role = "FG" })
        );
        Assert.NotEqual(
            hA,
            BrewMeasurementSelectionHash.ComputeChangeSelectionHash(selA with { Action = "Clear" })
        );
        Assert.NotEqual(
            hA,
            BrewMeasurementSelectionHash.ComputeChangeSelectionHash(
                selA with
                {
                    MeasurementId = otherMeasurementId,
                }
            )
        );
        Assert.NotEqual(
            hA,
            BrewMeasurementSelectionHash.ComputeChangeSelectionHash(
                selA with
                {
                    ExpectedCurrentRevisionId = otherRevisionId,
                }
            )
        );
        Assert.NotEqual(
            hA,
            BrewMeasurementSelectionHash.ComputeChangeSelectionHash(
                selA with
                {
                    ConfirmedPreviewHash = new string('f', 64),
                }
            )
        );

        var corA = new CorrectBrewMeasurementCommand(
            "key-a",
            sessionId,
            4,
            measurementId,
            revisionId
        );
        var corB = corA with { IdempotencyKey = "key-b" };
        var hcA = BrewMeasurementSelectionHash.ComputeCorrectHash(corA);
        var hcB = BrewMeasurementSelectionHash.ComputeCorrectHash(corB);

        Assert.Matches("^[0-9a-f]{64}$", hcA);
        Assert.Equal(hcA, hcB);
        Assert.NotEqual(hA, hcA);
        Assert.NotEqual(
            hcA,
            BrewMeasurementSelectionHash.ComputeCorrectHash(
                corA with
                {
                    ExpectedCurrentRevisionId = otherRevisionId,
                }
            )
        );
    }

    [Fact]
    public void Preview_hash_binds_owner_key_intent_snapshots_versions_consequences_and_timestamps()
    {
        var cmd = new ChangeBrewMeasurementSelectionCommand(
            "sel-preview",
            sessionId,
            5,
            "OG",
            "Set",
            otherMeasurementId,
            otherRevisionId
        );
        var current = new BrewMeasurementSelectionSnapshot(
            measurementId,
            revisionId,
            1,
            "Density",
            1.052m,
            "SG",
            "Hydrometer",
            "PostBoil",
            "BeforeAlcohol"
        );
        var proposed = new BrewMeasurementSelectionSnapshot(
            otherMeasurementId,
            otherRevisionId,
            1,
            "Density",
            1.054m,
            "SG",
            "Hydrometer",
            "PostBoil",
            "BeforeAlcohol"
        );
        var expiresAt = issuedAt.AddMinutes(30);
        IReadOnlyList<string> codes = ["SelectionReplaced", "RoleOgRecomputesDependentFg"];

        var selId = Guid.Parse("55555555-5555-5555-5555-555555555501");
        var depSelId = Guid.Parse("55555555-5555-5555-5555-555555555502");
        var depMeasId = Guid.Parse("55555555-5555-5555-5555-555555555503");
        var depRevId = Guid.Parse("55555555-5555-5555-5555-555555555504");

        var baseHash = BrewMeasurementSelectionHash.ComputeSelectionPreviewHash(
            ownerId,
            cmd,
            5,
            selId,
            1,
            1,
            current,
            1,
            proposed,
            depSelId,
            1,
            depMeasId,
            1,
            depRevId,
            1,
            null,
            codes,
            issuedAt,
            expiresAt
        );
        Assert.Matches("^[0-9a-f]{64}$", baseHash);

        // Changing key, selection version, proposed snapshot, dependent revision, or expiry changes preview hash
        Assert.NotEqual(
            baseHash,
            BrewMeasurementSelectionHash.ComputeSelectionPreviewHash(
                ownerId,
                cmd with
                {
                    IdempotencyKey = "other-key",
                },
                5,
                selId,
                1,
                1,
                current,
                1,
                proposed,
                depSelId,
                1,
                depMeasId,
                1,
                depRevId,
                1,
                null,
                codes,
                issuedAt,
                expiresAt
            )
        );
        Assert.NotEqual(
            baseHash,
            BrewMeasurementSelectionHash.ComputeSelectionPreviewHash(
                ownerId,
                cmd,
                5,
                selId,
                2,
                1,
                current,
                1,
                proposed,
                depSelId,
                1,
                depMeasId,
                1,
                depRevId,
                1,
                null,
                codes,
                issuedAt,
                expiresAt
            )
        );
        Assert.NotEqual(
            baseHash,
            BrewMeasurementSelectionHash.ComputeSelectionPreviewHash(
                ownerId,
                cmd,
                5,
                selId,
                1,
                1,
                current,
                1,
                proposed with
                {
                    RawValue = 1.055m,
                },
                depSelId,
                1,
                depMeasId,
                1,
                depRevId,
                1,
                null,
                codes,
                issuedAt,
                expiresAt
            )
        );
        Assert.NotEqual(
            baseHash,
            BrewMeasurementSelectionHash.ComputeSelectionPreviewHash(
                ownerId,
                cmd,
                5,
                selId,
                1,
                1,
                current,
                1,
                proposed,
                depSelId,
                1,
                depMeasId,
                1,
                Guid.NewGuid(),
                2,
                null,
                codes,
                issuedAt,
                expiresAt
            )
        );
        Assert.NotEqual(
            baseHash,
            BrewMeasurementSelectionHash.ComputeSelectionPreviewHash(
                ownerId,
                cmd,
                5,
                selId,
                1,
                1,
                current,
                1,
                proposed,
                depSelId,
                1,
                depMeasId,
                1,
                depRevId,
                1,
                null,
                codes,
                issuedAt.AddSeconds(1),
                expiresAt.AddSeconds(1)
            )
        );
    }
}
