using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Repositories;
using static BrewBotApp.Infrastructure.Tests.Repositories.BrewActualResultWriterTestData;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewActualResultWriterUsageProvenanceTests
{
    [Fact]
    public async Task Remapping_root_canonical_without_new_revision_preserves_historical_canonical_A_across_old_and_recalculated_usage_inputs()
    {
        var canonicalA = DeterministicGuid("canonical-a");
        var canonicalB = DeterministicGuid("canonical-b");

        var uow = CreateBaseUnitOfWork(session: MakeSession(boilStepId: BoilStepId));
        RegisterStandardGravityAndVolume(uow);

        var (usage, revision) = MakeUsage(
            "Magnum",
            30m,
            "g",
            "WholeLeaf",
            12m,
            BoilStartUtc.AddMinutes(30),
            usageId: DeterministicGuid("remap-hop"),
            revisionId: DeterministicGuid("remap-hop-rev"),
            canonicalAtUseId: canonicalA
        );
        usage.CanonicalIngredientId = canonicalA;
        uow.RegisterTable([usage]);
        uow.RegisterTable([revision]);

        var writer = new BrewActualResultWriter(uow, CreateRealCalculator());

        var first = await writer.StageAsync(
            DefaultContext(
                sessionVersion: SessionConcurrencyVersion,
                operationAtUtc: OperationAtUtc
            )
        );
        Assert.True(first.IsSuccess);
        var firstInput = Assert.Single(uow.AddedEntities.OfType<CalculationUsageInputRow>());

        // Simulate inventory remap mutating only root CanonicalIngredientId without creating a new revision.
        usage.CanonicalIngredientId = canonicalB;

        var second = await writer.StageAsync(
            DefaultContext(
                sessionVersion: SessionConcurrencyVersion,
                operationAtUtc: OperationAtUtc.AddMinutes(5)
            )
        );
        Assert.True(second.IsSuccess);

        var allUsageInputs = uow.AddedEntities.OfType<CalculationUsageInputRow>().ToList();
        Assert.Equal(2, allUsageInputs.Count);
        var secondInput = Assert.Single(allUsageInputs, row => row.Id != firstInput.Id);

        foreach (var row in new[] { firstInput, secondInput })
        {
            Assert.Equal(revision.Id, row.UsageRevisionId);
            Assert.Equal(canonicalA, row.CanonicalAtCalculationId);
            Assert.Null(row.IngredientReferenceId);
            Assert.Null(row.EffectiveExtractAsIsPercent);
            Assert.Equal("Unknown", row.EffectiveExtractAsIsPercentSource);
            Assert.Equal(12m, row.EffectiveAlphaAcidPercent);
            Assert.Equal("Snapshot", row.EffectiveAlphaAcidPercentSource);
            Assert.Null(row.EffectiveColorEbc);
            Assert.Equal("Unknown", row.EffectiveColorEbcSource);
        }

        Assert.Equal(canonicalB, usage.CanonicalIngredientId);
        Assert.Equal(canonicalA, revision.CanonicalAtUseId);
    }

    [Fact]
    public async Task Remapping_root_canonical_preserves_null_historical_canonical_across_old_and_recalculated_usage_inputs()
    {
        var canonicalB = DeterministicGuid("canonical-b-null");

        var uow = CreateBaseUnitOfWork(session: MakeSession(boilStepId: BoilStepId));
        RegisterStandardGravityAndVolume(uow);

        var (usage, revision) = MakeUsage(
            "Unmapped Hop",
            30m,
            "g",
            "WholeLeaf",
            12m,
            BoilStartUtc.AddMinutes(30),
            usageId: DeterministicGuid("remap-null-hop"),
            revisionId: DeterministicGuid("remap-null-hop-rev"),
            canonicalAtUseId: null
        );
        usage.CanonicalIngredientId = null;
        uow.RegisterTable([usage]);
        uow.RegisterTable([revision]);

        var writer = new BrewActualResultWriter(uow, CreateRealCalculator());

        var first = await writer.StageAsync(
            DefaultContext(
                sessionVersion: SessionConcurrencyVersion,
                operationAtUtc: OperationAtUtc
            )
        );
        Assert.True(first.IsSuccess);
        var firstInput = Assert.Single(uow.AddedEntities.OfType<CalculationUsageInputRow>());

        usage.CanonicalIngredientId = canonicalB;

        var second = await writer.StageAsync(
            DefaultContext(
                sessionVersion: SessionConcurrencyVersion,
                operationAtUtc: OperationAtUtc.AddMinutes(5)
            )
        );
        Assert.True(second.IsSuccess);

        var allUsageInputs = uow.AddedEntities.OfType<CalculationUsageInputRow>().ToList();
        Assert.Equal(2, allUsageInputs.Count);
        var secondInput = Assert.Single(allUsageInputs, row => row.Id != firstInput.Id);

        foreach (var row in new[] { firstInput, secondInput })
        {
            Assert.Equal(revision.Id, row.UsageRevisionId);
            Assert.Null(row.CanonicalAtCalculationId);
            Assert.Null(row.IngredientReferenceId);
            Assert.Equal(12m, row.EffectiveAlphaAcidPercent);
            Assert.Equal("Snapshot", row.EffectiveAlphaAcidPercentSource);
            Assert.Null(row.EffectiveExtractAsIsPercent);
            Assert.Equal("Unknown", row.EffectiveExtractAsIsPercentSource);
            Assert.Null(row.EffectiveColorEbc);
            Assert.Equal("Unknown", row.EffectiveColorEbcSource);
        }
    }

    [Theory]
    [InlineData("substituted-aa")]
    [InlineData("wrong-aa-source-reference")]
    [InlineData("wrong-aa-source-unknown-with-valid-aa")]
    [InlineData("null-aa-with-valid-revision-aa")]
    [InlineData("invented-extract-value")]
    [InlineData("wrong-extract-source")]
    [InlineData("invented-color-value")]
    [InlineData("wrong-color-source")]
    public async Task Writer_rejects_tampered_usage_provenance_or_effective_fields_with_zero_staged_writes(
        string mutationCase
    )
    {
        var uow = CreateBaseUnitOfWork(session: MakeSession(boilStepId: BoilStepId));
        RegisterStandardGravityAndVolume(uow);

        var (usage, revision) = MakeUsage(
            "Magnum",
            30m,
            "g",
            "WholeLeaf",
            12m,
            BoilStartUtc.AddMinutes(30),
            usageId: DeterministicGuid($"tamper-{mutationCase}"),
            revisionId: DeterministicGuid($"tamper-{mutationCase}-rev")
        );
        uow.RegisterTable([usage]);
        uow.RegisterTable([revision]);

        var realCalc = CreateRealCalculator();
        var recording = new RecordingActualResultCalculator(realCalc)
        {
            Override = facts =>
            {
                var baseRes = realCalc.Calculate(facts);
                var snap = baseRes.Value!;
                var ui = Assert.Single(snap.UsageInputs);
                var tampered = mutationCase switch
                {
                    "substituted-aa" => ui with { EffectiveAlphaAcidPercent = 15.5m },
                    "wrong-aa-source-reference" => ui with
                    {
                        EffectiveAlphaAcidPercentSource = "Reference",
                    },
                    "wrong-aa-source-unknown-with-valid-aa" => ui with
                    {
                        EffectiveAlphaAcidPercentSource = "Unknown",
                    },
                    "null-aa-with-valid-revision-aa" => ui with
                    {
                        EffectiveAlphaAcidPercent = null,
                        EffectiveAlphaAcidPercentSource = "Unknown",
                    },
                    "invented-extract-value" => ui with { EffectiveExtractAsIsPercent = 80m },
                    "wrong-extract-source" => ui with
                    {
                        EffectiveExtractAsIsPercentSource = "Snapshot",
                    },
                    "invented-color-value" => ui with { EffectiveColorEbc = 5m },
                    "wrong-color-source" => ui with { EffectiveColorEbcSource = "Reference" },
                    _ => throw new ArgumentOutOfRangeException(nameof(mutationCase)),
                };

                return CommandResult<BrewActualResultSnapshot>.Success(
                    snap with
                    {
                        UsageInputs = [tampered],
                    }
                );
            },
        };

        var res = await new BrewActualResultWriter(uow, recording).StageAsync(DefaultContext());

        Assert.False(res.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, res.Error!.Kind);
        Assert.Equal("UsageInputs", res.Error.Field);
        Assert.Empty(uow.AddedEntities);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(-0.1)]
    [InlineData(100.1)]
    [InlineData(12.1234567)]
    public async Task Writer_requires_null_Unknown_AA_when_revision_AA_is_null_or_invalid_and_rejects_snapshot_substitution(
        double? rawAa
    )
    {
        decimal? invalidAa = rawAa.HasValue ? (decimal)rawAa.Value : null;

        // 1. Real calculator produces null + Unknown -> writer accepts cleanly.
        var validUow = CreateBaseUnitOfWork(session: MakeSession(boilStepId: BoilStepId));
        RegisterStandardGravityAndVolume(validUow);
        var (validUsage, validRev) = MakeUsage(
            "InvalidAaHop",
            30m,
            "g",
            "WholeLeaf",
            invalidAa,
            BoilStartUtc.AddMinutes(30),
            usageId: DeterministicGuid($"invalid-aa-ok-{rawAa}"),
            revisionId: DeterministicGuid($"invalid-aa-ok-rev-{rawAa}")
        );
        validUow.RegisterTable([validUsage]);
        validUow.RegisterTable([validRev]);

        var okRes = await new BrewActualResultWriter(validUow, CreateRealCalculator()).StageAsync(
            DefaultContext()
        );
        Assert.True(okRes.IsSuccess);
        var okInput = Assert.Single(validUow.AddedEntities.OfType<CalculationUsageInputRow>());
        Assert.Null(okInput.EffectiveAlphaAcidPercent);
        Assert.Equal("Unknown", okInput.EffectiveAlphaAcidPercentSource);

        // 2. Tampered calculator substitutes AA or Snapshot source -> writer rejects with zero staged writes.
        var badUow = CreateBaseUnitOfWork(session: MakeSession(boilStepId: BoilStepId));
        RegisterStandardGravityAndVolume(badUow);
        badUow.RegisterTable([validUsage]);
        badUow.RegisterTable([validRev]);

        var realCalc = CreateRealCalculator();
        var recording = new RecordingActualResultCalculator(realCalc)
        {
            Override = facts =>
            {
                var snap = realCalc.Calculate(facts).Value!;
                var ui = Assert.Single(snap.UsageInputs);
                var tampered = ui with
                {
                    EffectiveAlphaAcidPercent = invalidAa ?? 11m,
                    EffectiveAlphaAcidPercentSource = "Snapshot",
                };
                return CommandResult<BrewActualResultSnapshot>.Success(
                    snap with
                    {
                        UsageInputs = [tampered],
                    }
                );
            },
        };

        var badRes = await new BrewActualResultWriter(badUow, recording).StageAsync(
            DefaultContext()
        );
        Assert.False(badRes.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, badRes.Error!.Kind);
        Assert.Equal("UsageInputs", badRes.Error.Field);
        Assert.Empty(badUow.AddedEntities);
    }

    private static void RegisterStandardGravityAndVolume(RepositoryTestUnitOfWork uow)
    {
        var og = MakeHydrometerMeasurement("OG", 1.050m, "PostBoil", "BeforeAlcohol");
        var fg = MakeHydrometerMeasurement("FG", 1.010m, "Fermentation", "AlcoholPresent");
        var preBoil = MakeHydrometerMeasurement(
            "PreBoilGravity",
            1.050m,
            "PreBoil",
            "BeforeAlcohol"
        );
        var postVol = MakeVolumeMeasurement("PostBoilVolume", 20m, "L", "PostBoil");

        uow.RegisterTable([og.Selection, fg.Selection, preBoil.Selection, postVol.Selection]);
        uow.RegisterTable([
            og.Measurement,
            fg.Measurement,
            preBoil.Measurement,
            postVol.Measurement,
        ]);
        uow.RegisterTable([og.Revision, fg.Revision, preBoil.Revision, postVol.Revision]);
    }
}
