using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Repositories;
using static BrewBotApp.Infrastructure.Tests.Repositories.BrewActualResultWriterTestData;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewActualResultWriterCorrectionsTests
{
    [Fact]
    public async Task Reuses_exact_matching_correction_by_priority_previous_then_operation_then_smallest_guid_ignoring_equal_created_at()
    {
        var og = MakeHydrometerMeasurement("OG", 1.050m, "PostBoil");
        var idLow = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var idMid = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var idHigh = Guid.Parse("00000000-0000-0000-0000-000000000003");
        var prevCalcId = DeterministicGuid("prev-calc-prio");

        MeasurementCorrectionRow MakeCorr(Guid id) =>
            new()
            {
                Id = id,
                UserId = OwnerId,
                BrewSessionId = SessionId,
                MeasurementRevisionId = og.Revision.Id,
                FormulaKey = "hydrometer_temp_lyons",
                FormulaVersion = "1.0.0",
                State = "Calculated",
                CorrectedValue = 1.05000m,
                CorrectedUnit = "SG",
                CreatedAt = OperationAtUtc,
            };

        // 1. Previous ActualResult wins over OperationCreated and smallest Guid
        var uowPrev = CreateBaseUnitOfWork(
            session: MakeSession(boilStepId: null, currentCalculationId: prevCalcId)
        );
        uowPrev.RegisterTable([og.Selection]);
        uowPrev.RegisterTable([og.Measurement]);
        uowPrev.RegisterTable([og.Revision]);
        uowPrev.RegisterTable([MakeCorr(idLow), MakeCorr(idMid), MakeCorr(idHigh)]);
        uowPrev.RegisterTable([
            new BrewCalculationRow
            {
                Id = prevCalcId,
                UserId = OwnerId,
                BrewPlanId = PlanId,
                PlanRevisionId = PlanRevisionId,
                BrewSessionId = SessionId,
                Scope = "ActualResult",
                PlanVersion = PlanConcurrencyVersion,
                SessionVersion = 5,
                EngineVersion = "1.0.0",
                EfficiencySource = "Unknown",
                MissingInputCodes = [],
                CreatedAt = BoilStartUtc,
            },
        ]);
        uowPrev.RegisterTable([
            new CalculationMeasurementInputRow
            {
                Id = DeterministicGuid("prev-mi-og"),
                UserId = OwnerId,
                CalculationId = prevCalcId,
                BrewSessionId = SessionId,
                Role = "OG",
                MeasurementRevisionId = og.Revision.Id,
                CorrectionId = idHigh,
                CreatedAt = BoilStartUtc,
            },
        ]);

        var resPrev = await new BrewActualResultWriter(uowPrev, CreateRealCalculator()).StageAsync(
            DefaultContext(opCorrectionIds: new Dictionary<Guid, Guid> { [og.Revision.Id] = idMid })
        );
        Assert.True(resPrev.IsSuccess);
        Assert.Empty(resPrev.Value!.CreatedCorrectionIds);
        Assert.Empty(uowPrev.AddedEntities.OfType<MeasurementCorrectionRow>());
        var prevMi = Assert.Single(resPrev.Value.MeasurementInputs);
        Assert.Equal(idHigh, prevMi.CorrectionId);
        Assert.False(prevMi.CorrectionWasCreated);

        // 2. OperationCreated wins over smallest Guid when no previous ActualResult preference
        var uowOp = CreateBaseUnitOfWork(session: MakeSession(boilStepId: null));
        uowOp.RegisterTable([og.Selection]);
        uowOp.RegisterTable([og.Measurement]);
        uowOp.RegisterTable([og.Revision]);
        uowOp.RegisterTable([MakeCorr(idLow), MakeCorr(idMid), MakeCorr(idHigh)]);

        var resOp = await new BrewActualResultWriter(uowOp, CreateRealCalculator()).StageAsync(
            DefaultContext(opCorrectionIds: new Dictionary<Guid, Guid> { [og.Revision.Id] = idMid })
        );
        Assert.True(resOp.IsSuccess);
        Assert.Empty(resOp.Value!.CreatedCorrectionIds);
        var opMi = Assert.Single(resOp.Value.MeasurementInputs);
        Assert.Equal(idMid, opMi.CorrectionId);
        Assert.False(opMi.CorrectionWasCreated);

        // 3. Without hints, smallest Guid wins regardless of candidate permutation with equal CreatedAt
        foreach (
            var perm in new[]
            {
                new[] { MakeCorr(idHigh), MakeCorr(idMid), MakeCorr(idLow) },
                new[] { MakeCorr(idMid), MakeCorr(idLow), MakeCorr(idHigh) },
            }
        )
        {
            var uowSmallest = CreateBaseUnitOfWork(session: MakeSession(boilStepId: null));
            uowSmallest.RegisterTable([og.Selection]);
            uowSmallest.RegisterTable([og.Measurement]);
            uowSmallest.RegisterTable([og.Revision]);
            uowSmallest.RegisterTable(perm);

            var resSmallest = await new BrewActualResultWriter(
                uowSmallest,
                CreateRealCalculator()
            ).StageAsync(DefaultContext());
            Assert.True(resSmallest.IsSuccess);
            Assert.Empty(resSmallest.Value!.CreatedCorrectionIds);
            var smMi = Assert.Single(resSmallest.Value.MeasurementInputs);
            Assert.Equal(idLow, smMi.CorrectionId);
            Assert.False(smMi.CorrectionWasCreated);
        }
    }

    [Fact]
    public async Task Operation_created_correction_hint_missing_or_for_different_revision_returns_InvalidData()
    {
        var og = MakeHydrometerMeasurement("OG", 1.050m, "PostBoil");
        var uow = CreateBaseUnitOfWork(session: MakeSession(boilStepId: null));
        uow.RegisterTable([og.Selection]);
        uow.RegisterTable([og.Measurement]);
        uow.RegisterTable([og.Revision]);

        var missingHintRes = await new BrewActualResultWriter(
            uow,
            CreateRealCalculator()
        ).StageAsync(
            DefaultContext(
                opCorrectionIds: new Dictionary<Guid, Guid>
                {
                    [og.Revision.Id] = DeterministicGuid("missing-corr"),
                }
            )
        );
        Assert.False(missingHintRes.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, missingHintRes.Error!.Kind);
        Assert.Empty(uow.AddedEntities);
    }

    [Fact]
    public async Task Inputs_regression_incompatible_offset_unit_with_null_offset_stages_Unavailable_and_never_links_previous_Calculated()
    {
        var ogRevId = DeterministicGuid("inputs-reg-og-rev");
        var fgRevId = DeterministicGuid("inputs-reg-fg-rev");
        var prevOgCorrId = DeterministicGuid("inputs-reg-prev-og-corr");
        var prevFgCorrId = DeterministicGuid("inputs-reg-prev-fg-corr");
        var prevCalcId = DeterministicGuid("inputs-reg-prev-calc");

        var og = MakeRefractometerMeasurement(
            "OG",
            13.00m,
            "PostBoil",
            "BeforeAlcohol",
            wcf: 1.04m,
            offset: null,
            offsetUnit: "SG",
            revisionId: ogRevId
        );
        var fg = MakeRefractometerMeasurement(
            "FG",
            6.24m,
            "Fermentation",
            "AlcoholPresent",
            wcf: 1.04m,
            revisionId: fgRevId
        );

        var uow = CreateBaseUnitOfWork(
            session: MakeSession(boilStepId: null, currentCalculationId: prevCalcId)
        );
        uow.RegisterTable([og.Selection, fg.Selection]);
        uow.RegisterTable([og.Measurement, fg.Measurement]);
        uow.RegisterTable([og.Revision, fg.Revision]);
        uow.RegisterTable([
            new BrewCalculationRow
            {
                Id = prevCalcId,
                UserId = OwnerId,
                BrewPlanId = PlanId,
                PlanRevisionId = PlanRevisionId,
                BrewSessionId = SessionId,
                Scope = "ActualResult",
                PlanVersion = PlanConcurrencyVersion,
                SessionVersion = 5,
                EngineVersion = "1.0.0",
                EfficiencySource = "Unknown",
                MissingInputCodes = [],
                CreatedAt = BoilStartUtc,
            },
        ]);
        uow.RegisterTable([
            new CalculationMeasurementInputRow
            {
                Id = DeterministicGuid("prev-mi-1"),
                UserId = OwnerId,
                CalculationId = prevCalcId,
                BrewSessionId = SessionId,
                Role = "OG",
                MeasurementRevisionId = ogRevId,
                CorrectionId = prevOgCorrId,
                CreatedAt = BoilStartUtc,
            },
            new CalculationMeasurementInputRow
            {
                Id = DeterministicGuid("prev-mi-2"),
                UserId = OwnerId,
                CalculationId = prevCalcId,
                BrewSessionId = SessionId,
                Role = "FG",
                MeasurementRevisionId = fgRevId,
                CorrectionId = prevFgCorrId,
                CreatedAt = BoilStartUtc,
            },
        ]);
        uow.RegisterTable([
            new MeasurementCorrectionRow
            {
                Id = prevOgCorrId,
                UserId = OwnerId,
                BrewSessionId = SessionId,
                MeasurementRevisionId = ogRevId,
                FormulaKey = "refractometer_wcf",
                FormulaVersion = "1.0.0",
                State = "Calculated",
                CorrectedValue = 12.500m,
                CorrectedUnit = "Brix",
                CreatedAt = BoilStartUtc,
            },
            new MeasurementCorrectionRow
            {
                Id = prevFgCorrId,
                UserId = OwnerId,
                BrewSessionId = SessionId,
                MeasurementRevisionId = fgRevId,
                FormulaKey = "refractometer_terrill_cubic",
                FormulaVersion = "1.0.0",
                State = "Calculated",
                CorrectedValue = 1.01117m,
                CorrectedUnit = "SG",
                OriginalExtractRevisionId = ogRevId,
                OriginalExtractBrix = 12.500m,
                CreatedAt = BoilStartUtc,
            },
        ]);

        var res = await new BrewActualResultWriter(uow, CreateRealCalculator()).StageAsync(
            DefaultContext()
        );

        Assert.True(res.IsSuccess);
        var calcRow = Assert.Single(uow.AddedEntities.OfType<BrewCalculationRow>());
        Assert.Null(calcRow.OgBrix);
        Assert.Null(calcRow.FgBrix);
        Assert.Null(calcRow.AbvPercent);
        Assert.Contains("OG_CORRECTION_UNAVAILABLE", calcRow.MissingInputCodes);
        Assert.Contains("FG_CORRECTION_UNAVAILABLE", calcRow.MissingInputCodes);

        var stagedCorrs = uow.AddedEntities.OfType<MeasurementCorrectionRow>().ToList();
        Assert.Equal(2, stagedCorrs.Count);

        var ogCorr = stagedCorrs.Single(c => c.MeasurementRevisionId == ogRevId);
        Assert.NotEqual(prevOgCorrId, ogCorr.Id);
        Assert.Equal(OwnerId, ogCorr.UserId);
        Assert.Equal(SessionId, ogCorr.BrewSessionId);
        Assert.Equal("Unavailable", ogCorr.State);
        Assert.Equal("refractometer_wcf", ogCorr.FormulaKey);
        Assert.Equal("1.0.0", ogCorr.FormulaVersion);
        Assert.Equal("UnsupportedInstrumentOffsetUnit", ogCorr.UnavailableReason);
        Assert.Null(ogCorr.CorrectedValue);
        Assert.Null(ogCorr.CorrectedUnit);
        Assert.Null(ogCorr.OriginalExtractRevisionId);
        Assert.Null(ogCorr.OriginalExtractBrix);
        Assert.Equal(OperationAtUtc, ogCorr.CreatedAt);

        var fgCorr = stagedCorrs.Single(c => c.MeasurementRevisionId == fgRevId);
        Assert.NotEqual(prevFgCorrId, fgCorr.Id);
        Assert.Equal(OwnerId, fgCorr.UserId);
        Assert.Equal(SessionId, fgCorr.BrewSessionId);
        Assert.Equal("Unavailable", fgCorr.State);
        Assert.Equal("refractometer_terrill_cubic", fgCorr.FormulaKey);
        Assert.Equal("1.0.0", fgCorr.FormulaVersion);
        Assert.Equal("UnavailableOriginalGravity", fgCorr.UnavailableReason);
        Assert.Equal(ogRevId, fgCorr.OriginalExtractRevisionId);
        Assert.Null(fgCorr.OriginalExtractBrix);
        Assert.Null(fgCorr.CorrectedValue);
        Assert.Null(fgCorr.CorrectedUnit);
        Assert.Equal(OperationAtUtc, fgCorr.CreatedAt);

        var stagedInputs = uow.AddedEntities.OfType<CalculationMeasurementInputRow>().ToList();
        Assert.Equal(ogCorr.Id, stagedInputs.Single(i => i.Role == "OG").CorrectionId);
        Assert.Equal(fgCorr.Id, stagedInputs.Single(i => i.Role == "FG").CorrectionId);
    }

    [Fact]
    public async Task Og_revision_change_with_same_numeric_value_stages_new_fg_correction_for_new_og_revision()
    {
        var ogRev1 = DeterministicGuid("og-r1");
        var ogRev2 = DeterministicGuid("og-r2");
        var fgRev = DeterministicGuid("fg-r1");
        var corrForR1 = DeterministicGuid("corr-fg-for-r1");

        var og2 = MakeRefractometerMeasurement(
            "OG",
            13.00m,
            "PostBoil",
            "BeforeAlcohol",
            wcf: 1.04m,
            revisionId: ogRev2
        );
        var fg = MakeRefractometerMeasurement(
            "FG",
            6.24m,
            "Fermentation",
            "AlcoholPresent",
            wcf: 1.04m,
            revisionId: fgRev
        );

        var uow = CreateBaseUnitOfWork(session: MakeSession(boilStepId: null));
        uow.RegisterTable([og2.Selection, fg.Selection]);
        uow.RegisterTable([og2.Measurement, fg.Measurement]);
        uow.RegisterTable([og2.Revision, fg.Revision]);
        uow.RegisterTable([
            new MeasurementCorrectionRow
            {
                Id = corrForR1,
                UserId = OwnerId,
                BrewSessionId = SessionId,
                MeasurementRevisionId = fgRev,
                FormulaKey = "refractometer_terrill_cubic",
                FormulaVersion = "1.0.0",
                State = "Calculated",
                CorrectedValue = 1.01117m,
                CorrectedUnit = "SG",
                OriginalExtractRevisionId = ogRev1,
                OriginalExtractBrix = 12.500m,
                CreatedAt = BoilStartUtc,
            },
        ]);

        var res = await new BrewActualResultWriter(uow, CreateRealCalculator()).StageAsync(
            DefaultContext()
        );

        Assert.True(res.IsSuccess);
        var fgInput = res.Value!.MeasurementInputs.Single(i => i.Role == "FG");
        Assert.NotEqual(corrForR1, fgInput.CorrectionId);
        Assert.True(fgInput.CorrectionWasCreated);
        var newFgCorr = uow
            .AddedEntities.OfType<MeasurementCorrectionRow>()
            .Single(c => c.MeasurementRevisionId == fgRev);
        Assert.Equal(fgInput.CorrectionId, newFgCorr.Id);
        Assert.Equal(OwnerId, newFgCorr.UserId);
        Assert.Equal(SessionId, newFgCorr.BrewSessionId);
        Assert.Equal("refractometer_terrill_cubic", newFgCorr.FormulaKey);
        Assert.Equal("1.0.0", newFgCorr.FormulaVersion);
        Assert.Equal("Calculated", newFgCorr.State);
        Assert.Equal(1.01117m, newFgCorr.CorrectedValue);
        Assert.Equal("SG", newFgCorr.CorrectedUnit);
        Assert.Equal(ogRev2, newFgCorr.OriginalExtractRevisionId);
        Assert.Equal(12.500m, newFgCorr.OriginalExtractBrix);
        Assert.Null(newFgCorr.UnavailableReason);
        Assert.Equal(OperationAtUtc, newFgCorr.CreatedAt);
    }
}
