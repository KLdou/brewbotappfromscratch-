using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Repositories;
using static BrewBotApp.Infrastructure.Tests.Repositories.BrewActualResultWriterTestData;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewActualResultWriterInputsTests
{
    [Fact]
    public async Task Inputs_regression_two_simultaneous_whole_leaf_hops_yield_48_44_ibu_and_two_distinct_usage_input_rows()
    {
        var uow = CreateBaseUnitOfWork(session: MakeSession(boilStepId: BoilStepId));
        RegisterStandardGravityAndVolume(uow);

        var hopA = MakeUsage(
            "HopA",
            30m,
            "g",
            "WholeLeaf",
            12m,
            BoilStartUtc.AddMinutes(30),
            usageId: DeterministicGuid("hop-a"),
            revisionId: DeterministicGuid("hop-a-rev")
        );
        var hopB = MakeUsage(
            "HopB",
            10m,
            "g",
            "WholeLeaf",
            6m,
            BoilStartUtc.AddMinutes(30),
            usageId: DeterministicGuid("hop-b"),
            revisionId: DeterministicGuid("hop-b-rev")
        );
        uow.RegisterTable([hopA.Usage, hopB.Usage]);
        uow.RegisterTable([hopA.Revision, hopB.Revision]);

        var res = await new BrewActualResultWriter(uow, CreateRealCalculator()).StageAsync(
            DefaultContext()
        );

        Assert.True(res.IsSuccess);
        var calcRow = Assert.Single(uow.AddedEntities.OfType<BrewCalculationRow>());
        Assert.Equal(48.44m, calcRow.Ibu);
        Assert.Equal("tinseth_ibu", calcRow.IbuMethod);
        Assert.Equal("1.0.0", calcRow.IbuFormulaVersion);
        Assert.Equal(5.32m, calcRow.AbvPercent);

        var usageInputs = uow.AddedEntities.OfType<CalculationUsageInputRow>().ToList();
        Assert.Equal(2, usageInputs.Count);

        var inA = usageInputs.Single(u => u.UsageRevisionId == hopA.Revision.Id);
        Assert.Equal(12m, inA.EffectiveAlphaAcidPercent);
        Assert.Equal("Snapshot", inA.EffectiveAlphaAcidPercentSource);
        Assert.Equal(OperationAtUtc, inA.CreatedAt);

        var inB = usageInputs.Single(u => u.UsageRevisionId == hopB.Revision.Id);
        Assert.Equal(6m, inB.EffectiveAlphaAcidPercent);
        Assert.Equal("Snapshot", inB.EffectiveAlphaAcidPercentSource);
        Assert.Equal(OperationAtUtc, inB.CreatedAt);
    }

    [Fact]
    public async Task Inputs_regression_unknown_active_ingredient_kind_1us_after_boil_end_blocks_ibu_keeps_both_refs_and_preserves_abv()
    {
        var uow = CreateBaseUnitOfWork(session: MakeSession(boilStepId: BoilStepId));
        RegisterStandardGravityAndVolume(uow);

        var hop = MakeUsage("Magnum", 30m, "g", "WholeLeaf", 12m, BoilStartUtc.AddMinutes(30));
        var unknownActive = MakeUsage(
            "Mystery",
            15m,
            "g",
            null,
            null,
            BoilEndUtc.AddTicks(10),
            usageId: DeterministicGuid("unknown-after-end"),
            revisionId: DeterministicGuid("unknown-after-end-rev"),
            ingredientKind: null
        );
        var voidUsage = MakeUsage(
            "Voided",
            20m,
            "g",
            "WholeLeaf",
            10m,
            BoilStartUtc.AddMinutes(30),
            usageId: DeterministicGuid("void-usage"),
            revisionId: DeterministicGuid("void-usage-rev"),
            isVoid: true
        );
        uow.RegisterTable([hop.Usage, unknownActive.Usage, voidUsage.Usage]);
        uow.RegisterTable([hop.Revision, unknownActive.Revision, voidUsage.Revision]);

        var res = await new BrewActualResultWriter(uow, CreateRealCalculator()).StageAsync(
            DefaultContext()
        );

        Assert.True(res.IsSuccess);
        var calcRow = Assert.Single(uow.AddedEntities.OfType<BrewCalculationRow>());
        Assert.Equal(5.32m, calcRow.AbvPercent);
        Assert.Null(calcRow.Ibu);
        Assert.Null(calcRow.IbuMethod);
        Assert.Null(calcRow.IbuFormulaVersion);
        Assert.Contains(
            $"USAGE_INGREDIENT_KIND_UNKNOWN:{unknownActive.Usage.Id:D}",
            calcRow.MissingInputCodes
        );

        var usageInputs = uow.AddedEntities.OfType<CalculationUsageInputRow>().ToList();
        Assert.Equal(2, usageInputs.Count);
        Assert.Contains(usageInputs, u => u.UsageRevisionId == hop.Revision.Id);
        Assert.Contains(usageInputs, u => u.UsageRevisionId == unknownActive.Revision.Id);
        Assert.DoesNotContain(usageInputs, u => u.UsageRevisionId == voidUsage.Revision.Id);
    }

    [Fact]
    public async Task Event_matching_uses_exact_usage_and_operation_id_deduplicates_identical_step_links_and_uses_revision_occurred_at()
    {
        var uow = CreateBaseUnitOfWork(session: MakeSession(boilStepId: BoilStepId));
        RegisterStandardGravityAndVolume(uow);

        var sharedOpId = DeterministicGuid("shared-op");
        var oldOpId = DeterministicGuid("old-rev-op");
        var laterOpId = DeterministicGuid("later-op");

        // Hop 1: in boil window by revision OccurredAt (60 min), even though event OccurredAt is outside;
        // has two identical BoilStepId events (should not duplicate) + old revision event with OtherStepId (should ignore)
        var hop1 = MakeUsage(
            "Magnum",
            30m,
            "g",
            "WholeLeaf",
            12m,
            BoilStartUtc.AddMinutes(30),
            usageId: DeterministicGuid("evt-hop-1"),
            revisionId: DeterministicGuid("evt-hop-1-rev"),
            operationId: sharedOpId
        );
        // Hop 2: external time (+1 us) without conflict -> excluded cleanly
        var hop2 = MakeUsage(
            "DryHop",
            30m,
            "g",
            "WholeLeaf",
            12m,
            BoilEndUtc.AddTicks(10),
            usageId: DeterministicGuid("evt-hop-2"),
            revisionId: DeterministicGuid("evt-hop-2-rev"),
            operationId: sharedOpId
        );

        uow.RegisterTable([hop1.Usage, hop2.Usage]);
        uow.RegisterTable([hop1.Revision, hop2.Revision]);
        uow.RegisterTable([
            // Two identical events for hop1 current revision -> deduplicated to single BoilStepId
            MakeUsageEvent(
                hop1.Usage.Id,
                sharedOpId,
                BoilStepId,
                eventOccurredAt: BoilEndUtc.AddHours(5),
                eventId: DeterministicGuid("e-dup-1")
            ),
            MakeUsageEvent(
                hop1.Usage.Id,
                sharedOpId,
                BoilStepId,
                eventOccurredAt: BoilEndUtc.AddHours(6),
                eventId: DeterministicGuid("e-dup-2")
            ),
            // Old revision event for hop1 with OtherStepId -> must be ignored
            MakeUsageEvent(
                hop1.Usage.Id,
                oldOpId,
                OtherStepId,
                eventId: DeterministicGuid("e-old")
            ),
            // Later operation event for hop1 with OtherStepId -> must be ignored
            MakeUsageEvent(
                hop1.Usage.Id,
                laterOpId,
                OtherStepId,
                eventId: DeterministicGuid("e-later")
            ),
            // Neighboring usage hop2 in SAME operation with OtherStepId -> applies only to hop2, not hop1
            MakeUsageEvent(
                hop2.Usage.Id,
                sharedOpId,
                OtherStepId,
                eventId: DeterministicGuid("e-hop2")
            ),
        ]);

        var res = await new BrewActualResultWriter(uow, CreateRealCalculator()).StageAsync(
            DefaultContext()
        );

        Assert.True(res.IsSuccess);
        var calcRow = Assert.Single(uow.AddedEntities.OfType<BrewCalculationRow>());
        Assert.Equal(41.52m, calcRow.Ibu);
        var onlyUsage = Assert.Single(uow.AddedEntities.OfType<CalculationUsageInputRow>());
        Assert.Equal(hop1.Revision.Id, onlyUsage.UsageRevisionId);
    }

    [Fact]
    public async Task Missing_occurred_at_with_other_step_id_blocks_ibu_and_keeps_both_usage_inputs()
    {
        var uow = CreateBaseUnitOfWork(session: MakeSession(boilStepId: BoilStepId));
        RegisterStandardGravityAndVolume(uow);

        var hop1 = MakeUsage("Magnum1", 30m, "g", "WholeLeaf", 12m, BoilStartUtc.AddMinutes(30));
        var hop2 = MakeUsage(
            "Magnum2",
            30m,
            "g",
            "WholeLeaf",
            12m,
            occurredAt: null,
            usageId: DeterministicGuid("c1-no-time"),
            revisionId: DeterministicGuid("c1-no-time-rev")
        );
        uow.RegisterTable([hop1.Usage, hop2.Usage]);
        uow.RegisterTable([hop1.Revision, hop2.Revision]);
        uow.RegisterTable([MakeUsageEvent(hop2.Usage.Id, hop2.Revision.OperationId, OtherStepId)]);

        var res = await new BrewActualResultWriter(uow, CreateRealCalculator()).StageAsync(
            DefaultContext()
        );

        Assert.True(res.IsSuccess);
        var calcRow = Assert.Single(uow.AddedEntities.OfType<BrewCalculationRow>());
        Assert.Equal(5.32m, calcRow.AbvPercent);
        Assert.Null(calcRow.Ibu);
        Assert.Contains($"USAGE_OCCURRED_AT_MISSING:{hop2.Usage.Id:D}", calcRow.MissingInputCodes);
        Assert.Equal(2, uow.AddedEntities.OfType<CalculationUsageInputRow>().Count());
    }

    [Fact]
    public async Task Event_matching_ignores_historical_cross_pair_events_even_with_empty_ids_and_computes_cleanly()
    {
        var uow = CreateBaseUnitOfWork(session: MakeSession(boilStepId: BoilStepId));
        RegisterStandardGravityAndVolume(uow);

        var opA = DeterministicGuid("cross-pair-op-a");
        var opB = DeterministicGuid("cross-pair-op-b");

        var hop1 = MakeUsage(
            "Magnum",
            30m,
            "g",
            "WholeLeaf",
            12m,
            BoilStartUtc.AddMinutes(30),
            usageId: DeterministicGuid("cross-u1"),
            revisionId: DeterministicGuid("cross-u1-rev"),
            operationId: opA
        );
        var hop2 = MakeUsage(
            "DryHop",
            30m,
            "g",
            "WholeLeaf",
            12m,
            BoilEndUtc.AddTicks(10),
            usageId: DeterministicGuid("cross-u2"),
            revisionId: DeterministicGuid("cross-u2-rev"),
            operationId: opB
        );

        uow.RegisterTable([hop1.Usage, hop2.Usage]);
        uow.RegisterTable([hop1.Revision, hop2.Revision]);
        uow.RegisterTable([
            MakeUsageEvent(
                hop1.Usage.Id,
                opA,
                BoilStepId,
                eventId: DeterministicGuid("cross-evt-u1-opa")
            ),
            MakeUsageEvent(
                hop2.Usage.Id,
                opB,
                OtherStepId,
                eventId: DeterministicGuid("cross-evt-u2-opb")
            ),
            // Corrupted historical cross-pair events: (U1, opB) and (U2, opA) with empty Id and StepId
            MakeUsageEvent(hop1.Usage.Id, opB, Guid.Empty, eventId: Guid.Empty),
            MakeUsageEvent(hop2.Usage.Id, opA, Guid.Empty, eventId: Guid.Empty),
        ]);

        var res = await new BrewActualResultWriter(uow, CreateRealCalculator()).StageAsync(
            DefaultContext()
        );

        Assert.True(res.IsSuccess);
        var calcRow = Assert.Single(uow.AddedEntities.OfType<BrewCalculationRow>());
        Assert.Equal(41.52m, calcRow.Ibu);
        var onlyUsage = Assert.Single(uow.AddedEntities.OfType<CalculationUsageInputRow>());
        Assert.Equal(hop1.Revision.Id, onlyUsage.UsageRevisionId);

        // Active pair with corrupted empty Id or StepId must still fail with InvalidData
        var uowBadActiveId = CreateBaseUnitOfWork(session: MakeSession(boilStepId: BoilStepId));
        RegisterStandardGravityAndVolume(uowBadActiveId);
        uowBadActiveId.RegisterTable([hop1.Usage]);
        uowBadActiveId.RegisterTable([hop1.Revision]);
        uowBadActiveId.RegisterTable([
            MakeUsageEvent(hop1.Usage.Id, opA, BoilStepId, eventId: Guid.Empty),
        ]);
        var badIdRes = await new BrewActualResultWriter(
            uowBadActiveId,
            CreateRealCalculator()
        ).StageAsync(DefaultContext());
        Assert.False(badIdRes.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, badIdRes.Error!.Kind);
        Assert.Empty(uowBadActiveId.AddedEntities);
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
