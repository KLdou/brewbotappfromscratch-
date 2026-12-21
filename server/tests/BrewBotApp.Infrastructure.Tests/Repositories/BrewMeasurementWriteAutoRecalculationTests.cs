using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.BrewingCalculations.Measurements;
using BrewBotApp.BrewingCalculations.Recipes;
using BrewBotApp.BrewingCalculations.Units;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewMeasurementWriteAutoRecalculationTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid sessionId = Guid.Parse("88888888-8888-8888-8888-888888888801");
    private static readonly Guid planId = Guid.Parse("77777777-7777-7777-7777-777777777701");
    private static readonly Guid planRevisionId = Guid.Parse(
        "66666666-6666-6666-6666-666666666601"
    );
    private static readonly Guid boilStepId = Guid.Parse("77777777-7777-7777-7777-777777777711");
    private static readonly Guid hydroDeviceId = Guid.Parse("66666666-6666-6666-6666-666666666601");
    private static readonly Guid hydroEquipId = Guid.Parse("66666666-6666-6666-6666-666666666611");
    private static readonly DateTimeOffset baseNow = new(2026, 12, 21, 14, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly observedDate = new(2026, 12, 21);

    [Fact]
    public async Task Record_unselected_measurement_does_not_recalculate_while_ChangeSelection_Set_and_Clear_recalculate_ABV_IBU_volumes_and_replay()
    {
        var session = CreateStandardSession(initialCalcId: null);
        var conf = new TestBrewMeasurementConfirmationContext();
        var repo = CreateRealRepo(session, conf);

        var initialCalcId = Guid.NewGuid();
        session.Calculations.Add(MakeForecastCalculation(initialCalcId, sessionVersion: 1L));
        session.Sessions[0].CurrentCalculationId = initialCalcId;

        // 1. RecordAsync does NOT create ActualResult or touch CurrentCalculationId
        var recOg = await repo.RecordAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRecord(
                "auto-rec-og",
                sessionId,
                1L,
                MakeSgInput(1.050m, "PostBoil", "BeforeAlcohol")
            )
        );
        var recFg = await repo.RecordAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRecord(
                "auto-rec-fg",
                sessionId,
                2L,
                MakeSgInput(1.010m, "Fermentation", "AlcoholPresent")
            )
        );
        var recPbg = await repo.RecordAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRecord(
                "auto-rec-pbg",
                sessionId,
                3L,
                MakeSgInput(1.050m, "PreBoil", "BeforeAlcohol")
            )
        );
        var recPbv = await repo.RecordAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRecord(
                "auto-rec-pbv",
                sessionId,
                4L,
                new BrewObservationInput(
                    "Volume",
                    20m,
                    observedDate,
                    "L",
                    "Volumetric",
                    ObservedTimeZone: "UTC",
                    Stage: "PostBoil"
                )
            )
        );
        var recUnselected = await repo.RecordAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRecord(
                "auto-rec-unselected",
                sessionId,
                5L,
                MakeSgInput(1.045m, "Mash", "BeforeAlcohol")
            )
        );

        Assert.True(recOg.IsSuccess && recFg.IsSuccess && recPbg.IsSuccess && recPbv.IsSuccess);
        Assert.True(recUnselected.IsSuccess);
        Assert.Single(session.Calculations);
        Assert.Equal(initialCalcId, session.Sessions[0].CurrentCalculationId);

        // 2. ChangeSelection Set OG, FG, PreBoilGravity, PostBoilVolume -> 5.32% ABV, 41.52 IBU, 20000 ml
        var setOg = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "auto-set-og",
                sessionId,
                6L,
                "OG",
                "Set",
                recOg.Value!.MeasurementId,
                recOg.Value.RevisionId!.Value
            )
        );
        var setFg = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "auto-set-fg",
                sessionId,
                7L,
                "FG",
                "Set",
                recFg.Value!.MeasurementId,
                recFg.Value.RevisionId!.Value
            )
        );
        var setPbg = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "auto-set-pbg",
                sessionId,
                8L,
                "PreBoilGravity",
                "Set",
                recPbg.Value!.MeasurementId,
                recPbg.Value.RevisionId!.Value
            )
        );
        var setPbvCmd = BrewMeasurementWriteSelectionTests.PrepareSelection(
            "auto-set-pbv",
            sessionId,
            9L,
            "PostBoilVolume",
            "Set",
            recPbv.Value!.MeasurementId,
            recPbv.Value.RevisionId!.Value
        );
        var setPbv = await repo.ChangeSelectionAsync(ownerId, setPbvCmd);

        Assert.True(setOg.IsSuccess && setFg.IsSuccess && setPbg.IsSuccess && setPbv.IsSuccess);
        Assert.Equal(10L, setPbv.Value!.SessionConcurrencyVersion);
        Assert.Equal(10L, session.Sessions[0].ConcurrencyVersion);
        Assert.Equal(5, session.Calculations.Count);

        var calcAfterAllSet = session.Calculations.Single(c =>
            c.Id == session.Sessions[0].CurrentCalculationId
        );
        Assert.Equal("ActualResult", calcAfterAllSet.Scope);
        Assert.Equal(10L, calcAfterAllSet.SessionVersion);
        Assert.Equal(5.32m, calcAfterAllSet.AbvPercent);
        Assert.Equal(41.52m, calcAfterAllSet.Ibu);
        Assert.Equal(20_000.00m, calcAfterAllSet.PostBoilMl);

        // Replay of Set PostBoilVolume returns original result with zero new calculations
        var calcsBeforeReplay = session.Calculations.Count;
        var commitsBeforeReplay = session.CommitCount;
        var replaySetPbv = await repo.ChangeSelectionAsync(ownerId, setPbvCmd);
        Assert.True(replaySetPbv.IsSuccess && replaySetPbv.Value!.WasReplayed);
        Assert.Equal(setPbv.Value.OperationId, replaySetPbv.Value.OperationId);
        Assert.Equal(calcsBeforeReplay, session.Calculations.Count);
        Assert.Equal(commitsBeforeReplay, session.CommitCount);

        // 3. Confirmed Clear PreBoilGravity -> new ActualResult with Ibu = null + PRE_BOIL_GRAVITY_MISSING, ABV 5.32% preserved
        var clearPbgPreview = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "auto-clr-pbg",
                sessionId,
                10L,
                "PreBoilGravity",
                "Clear",
                recPbg.Value.MeasurementId,
                recPbg.Value.RevisionId.Value
            )
        );
        Assert.True(clearPbgPreview.IsSuccess && !clearPbgPreview.Value!.Committed);
        conf.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementSelectionChange",
            "auto-clr-pbg",
            sessionId,
            recPbg.Value.MeasurementId,
            clearPbgPreview.Value.Preview!.PreviewHash,
            clearPbgPreview.Value.Preview.IssuedAtUtc,
            clearPbgPreview.Value.Preview.ExpiresAtUtc,
            baseNow,
            null,
            Enumerable.Repeat((byte)0x12, 32).ToArray()
        );
        var clearPbg = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "auto-clr-pbg",
                sessionId,
                10L,
                "PreBoilGravity",
                "Clear",
                recPbg.Value.MeasurementId,
                recPbg.Value.RevisionId.Value,
                clearPbgPreview.Value.Preview.PreviewHash
            )
        );

        Assert.True(clearPbg.IsSuccess && clearPbg.Value!.Committed);
        Assert.Equal(11L, session.Sessions[0].ConcurrencyVersion);
        Assert.Equal(6, session.Calculations.Count);
        Assert.NotEqual(calcAfterAllSet.Id, session.Sessions[0].CurrentCalculationId);

        var calcAfterClear = session.Calculations.Single(c =>
            c.Id == session.Sessions[0].CurrentCalculationId
        );
        Assert.Equal("ActualResult", calcAfterClear.Scope);
        Assert.Null(calcAfterClear.Ibu);
        Assert.Contains("PRE_BOIL_GRAVITY_MISSING", calcAfterClear.MissingInputCodes);
        Assert.Equal(5.32m, calcAfterClear.AbvPercent);
    }

    [Fact]
    public async Task ReviseAsync_recalculates_only_for_selected_measurements_and_leaves_unselected_unchanged()
    {
        var session = CreateStandardSession(initialCalcId: null);
        var conf = new TestBrewMeasurementConfirmationContext();
        var repo = CreateRealRepo(session, conf);

        var recOg = await repo.RecordAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRecord(
                "rev-rec-og",
                sessionId,
                1L,
                MakeSgInput(1.050m, "PostBoil", "BeforeAlcohol")
            )
        );
        var recFg = await repo.RecordAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRecord(
                "rev-rec-fg",
                sessionId,
                2L,
                MakeSgInput(1.010m, "Fermentation", "AlcoholPresent")
            )
        );
        var recUnselected = await repo.RecordAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRecord(
                "rev-rec-unsel",
                sessionId,
                3L,
                MakeSgInput(1.040m, "Mash", "BeforeAlcohol")
            )
        );
        Assert.True(
            (
                await repo.ChangeSelectionAsync(
                    ownerId,
                    BrewMeasurementWriteSelectionTests.PrepareSelection(
                        "rev-set-og",
                        sessionId,
                        4L,
                        "OG",
                        "Set",
                        recOg.Value!.MeasurementId,
                        recOg.Value.RevisionId!.Value
                    )
                )
            ).IsSuccess
        );
        Assert.True(
            (
                await repo.ChangeSelectionAsync(
                    ownerId,
                    BrewMeasurementWriteSelectionTests.PrepareSelection(
                        "rev-set-fg",
                        sessionId,
                        5L,
                        "FG",
                        "Set",
                        recFg.Value!.MeasurementId,
                        recFg.Value.RevisionId!.Value
                    )
                )
            ).IsSuccess
        );

        var calcBefore = session.Sessions[0].CurrentCalculationId!.Value;
        var calcCountBefore = session.Calculations.Count;

        // 1. Revise unselected measurement -> NO new calculation, CurrentCalculationId unchanged
        var unselRev = await repo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "rev-unsel",
                sessionId,
                6L,
                recUnselected.Value!.MeasurementId,
                recUnselected.Value.RevisionId!.Value,
                BrewMeasurementWriteRepositoryTests.ToReplacement(
                    MakeSgInput(1.044m, "Mash", "BeforeAlcohol")
                )
            )
        );
        Assert.True(unselRev.IsSuccess);
        Assert.Equal(calcCountBefore, session.Calculations.Count);
        Assert.Equal(calcBefore, session.Sessions[0].CurrentCalculationId);

        // 2. Confirmed revise selected OG (1.050 -> 1.060 SG) -> new ActualResult referencing newRevisionId
        var ogRevObs = BrewMeasurementWriteRepositoryTests.ToReplacement(
            MakeSgInput(1.060m, "PostBoil", "BeforeAlcohol")
        );
        var ogPreview = await repo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "rev-sel-og",
                sessionId,
                7L,
                recOg.Value.MeasurementId,
                recOg.Value.RevisionId.Value,
                ogRevObs
            )
        );
        Assert.True(ogPreview.IsSuccess && !ogPreview.Value!.Committed);
        conf.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementRevise",
            "rev-sel-og",
            sessionId,
            recOg.Value.MeasurementId,
            ogPreview.Value.Preview!.PreviewHash,
            ogPreview.Value.Preview.IssuedAtUtc,
            ogPreview.Value.Preview.ExpiresAtUtc,
            baseNow,
            null,
            Enumerable.Repeat((byte)0x23, 32).ToArray()
        );
        var ogRevCmd = BrewMeasurementWriteRepositoryTests.PrepareRevise(
            "rev-sel-og",
            sessionId,
            7L,
            recOg.Value.MeasurementId,
            recOg.Value.RevisionId.Value,
            ogRevObs,
            ogPreview.Value.Preview.PreviewHash
        );
        var ogRev = await repo.ReviseAsync(ownerId, ogRevCmd);

        Assert.True(ogRev.IsSuccess && ogRev.Value!.Committed);
        Assert.Equal(8L, session.Sessions[0].ConcurrencyVersion);
        Assert.Equal(calcCountBefore + 1, session.Calculations.Count);
        var newCalcId = session.Sessions[0].CurrentCalculationId!.Value;
        Assert.NotEqual(calcBefore, newCalcId);
        var newCalc = session.Calculations.Single(c => c.Id == newCalcId);
        Assert.Equal(6.68m, newCalc.AbvPercent);
        var ogInput = Assert.Single(
            session.CalculationMeasurementInputs,
            mi => mi.CalculationId == newCalcId && mi.Role == "OG"
        );
        Assert.Equal(ogRev.Value.RevisionId, ogInput.MeasurementRevisionId);

        // Replay of confirmed revise works cleanly
        var replay = await repo.ReviseAsync(ownerId, ogRevCmd);
        Assert.True(replay.IsSuccess && replay.Value!.WasReplayed);
        Assert.Equal(ogRev.Value.RevisionId, replay.Value.RevisionId);
    }

    [Fact]
    public async Task CorrectAsync_skips_when_current_ActualResult_matches_selected_content_and_recalculates_when_null_forecast_or_content_differs()
    {
        var session = CreateStandardSession(initialCalcId: null);
        var repo = CreateRealRepo(session, new UnavailableBrewMeasurementConfirmationContext());

        var recOg = await repo.RecordAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRecord(
                "cor-rec-og",
                sessionId,
                1L,
                MakeSgInput(1.050m, "PostBoil", "BeforeAlcohol")
            )
        );
        var recUnsel = await repo.RecordAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRecord(
                "cor-rec-unsel",
                sessionId,
                2L,
                MakeSgInput(1.042m, "Mash", "BeforeAlcohol")
            )
        );
        Assert.True(
            (
                await repo.ChangeSelectionAsync(
                    ownerId,
                    BrewMeasurementWriteSelectionTests.PrepareSelection(
                        "cor-set-og",
                        sessionId,
                        3L,
                        "OG",
                        "Set",
                        recOg.Value!.MeasurementId,
                        recOg.Value.RevisionId!.Value
                    )
                )
            ).IsSuccess
        );

        var calc1Id = session.Sessions[0].CurrentCalculationId!.Value;
        var calcCount = session.Calculations.Count;

        // 1. Unselected CorrectAsync -> NO recalculation, CurrentCalculationId unchanged
        var corUnsel = await repo.CorrectAsync(
            ownerId,
            BrewMeasurementWriteCorrectionTests.PrepareCorrect(
                "cor-unsel",
                sessionId,
                4L,
                recUnsel.Value!.MeasurementId,
                recUnsel.Value.RevisionId!.Value
            )
        );
        Assert.True(corUnsel.IsSuccess);
        Assert.Equal(calcCount, session.Calculations.Count);
        Assert.Equal(calc1Id, session.Sessions[0].CurrentCalculationId);

        // 2. Selected OG CorrectAsync with equivalent correction content -> adds attempt, preserves CurrentCalculationId (0 new calcs)
        var corEquiv = await repo.CorrectAsync(
            ownerId,
            BrewMeasurementWriteCorrectionTests.PrepareCorrect(
                "cor-equiv",
                sessionId,
                5L,
                recOg.Value.MeasurementId,
                recOg.Value.RevisionId.Value
            )
        );
        Assert.True(corEquiv.IsSuccess);
        Assert.Equal(calcCount, session.Calculations.Count);
        Assert.Equal(calc1Id, session.Sessions[0].CurrentCalculationId);

        // 3. Selected OG CorrectAsync when linked correction content differs (e.g. outdated CorrectedValue in current ActualResult) -> creates new ActualResult
        var linkedCorrId = session
            .CalculationMeasurementInputs.Single(mi =>
                mi.CalculationId == calc1Id && mi.Role == "OG"
            )
            .CorrectionId!.Value;
        session.MeasurementCorrections.Single(c => c.Id == linkedCorrId).CorrectedValue = 1.045m;

        var corDiff = await repo.CorrectAsync(
            ownerId,
            BrewMeasurementWriteCorrectionTests.PrepareCorrect(
                "cor-diff",
                sessionId,
                6L,
                recOg.Value.MeasurementId,
                recOg.Value.RevisionId.Value
            )
        );
        Assert.True(corDiff.IsSuccess);
        Assert.Equal(calcCount + 1, session.Calculations.Count);
        var calc2Id = session.Sessions[0].CurrentCalculationId!.Value;
        Assert.NotEqual(calc1Id, calc2Id);
        var calc2Input = session.CalculationMeasurementInputs.Single(mi =>
            mi.CalculationId == calc2Id && mi.Role == "OG"
        );
        Assert.Equal(corDiff.Value!.Corrections[0].CorrectionId, calc2Input.CorrectionId);

        // 4. Selected OG CorrectAsync when CurrentCalculationId is ActualForecast -> creates new ActualResult
        var forecastId = Guid.NewGuid();
        session.Calculations.Add(MakeForecastCalculation(forecastId, sessionVersion: 7L));
        session.Sessions[0].CurrentCalculationId = forecastId;

        var corForecast = await repo.CorrectAsync(
            ownerId,
            BrewMeasurementWriteCorrectionTests.PrepareCorrect(
                "cor-forecast",
                sessionId,
                7L,
                recOg.Value.MeasurementId,
                recOg.Value.RevisionId.Value
            )
        );
        Assert.True(corForecast.IsSuccess);
        Assert.Equal(calcCount + 3, session.Calculations.Count);
        var calc3Id = session.Sessions[0].CurrentCalculationId!.Value;
        Assert.NotEqual(forecastId, calc3Id);
        Assert.Equal("ActualResult", session.Calculations.Single(c => c.Id == calc3Id).Scope);

        // 5. Selected OG CorrectAsync when CurrentCalculationId is null -> creates new ActualResult
        session.Sessions[0].CurrentCalculationId = null;
        var corNull = await repo.CorrectAsync(
            ownerId,
            BrewMeasurementWriteCorrectionTests.PrepareCorrect(
                "cor-null",
                sessionId,
                8L,
                recOg.Value.MeasurementId,
                recOg.Value.RevisionId.Value
            )
        );
        Assert.True(corNull.IsSuccess);
        Assert.Equal(calcCount + 4, session.Calculations.Count);
        Assert.NotNull(session.Sessions[0].CurrentCalculationId);
    }

    [Fact]
    public async Task StageAsync_failure_inside_ChangeSelection_Revise_and_Correct_rolls_back_entire_transaction()
    {
        var failure = new CommandError(CommandFailureKind.InvalidData, "BrewPlanId");
        var failingRecalculator = CreateFailingRecalculator(failure);

        // 1. ChangeSelection Set failure rolls back (0 commits, 1 rollback, CurrentCalculationId & version unchanged)
        {
            var session = CreateStandardSession(initialCalcId: null);
            var repo = CreateRealRepo(
                session,
                new UnavailableBrewMeasurementConfirmationContext(),
                recalcOverride: failingRecalculator
            );
            var rec = await repo.RecordAsync(
                ownerId,
                BrewMeasurementWriteRepositoryTests.PrepareRecord(
                    "rb-rec-1",
                    sessionId,
                    1L,
                    MakeSgInput(1.050m, "PostBoil", "BeforeAlcohol")
                )
            );
            Assert.True(rec.IsSuccess);
            var commitsBefore = session.CommitCount;
            var rollbacksBefore = session.RollbackCount;

            var failedSel = await repo.ChangeSelectionAsync(
                ownerId,
                BrewMeasurementWriteSelectionTests.PrepareSelection(
                    "rb-sel-fail",
                    sessionId,
                    2L,
                    "OG",
                    "Set",
                    rec.Value!.MeasurementId,
                    rec.Value.RevisionId!.Value
                )
            );
            Assert.False(failedSel.IsSuccess);
            Assert.Equal(failure, failedSel.Error);
            Assert.Equal(commitsBefore, session.CommitCount);
            Assert.Equal(rollbacksBefore + 1, session.RollbackCount);
        }

        // 2. Revise selected failure rolls back
        {
            var session = CreateStandardSession(initialCalcId: null);
            var conf = new TestBrewMeasurementConfirmationContext();
            var workingRepo = CreateRealRepo(session, conf);
            var rec = await workingRepo.RecordAsync(
                ownerId,
                BrewMeasurementWriteRepositoryTests.PrepareRecord(
                    "rb-rec-2",
                    sessionId,
                    1L,
                    MakeSgInput(1.050m, "PostBoil", "BeforeAlcohol")
                )
            );
            await workingRepo.ChangeSelectionAsync(
                ownerId,
                BrewMeasurementWriteSelectionTests.PrepareSelection(
                    "rb-sel-2",
                    sessionId,
                    2L,
                    "OG",
                    "Set",
                    rec.Value!.MeasurementId,
                    rec.Value.RevisionId!.Value
                )
            );
            var revObs = BrewMeasurementWriteRepositoryTests.ToReplacement(
                MakeSgInput(1.055m, "PostBoil", "BeforeAlcohol")
            );
            var preview = await workingRepo.ReviseAsync(
                ownerId,
                BrewMeasurementWriteRepositoryTests.PrepareRevise(
                    "rb-rev-fail",
                    sessionId,
                    3L,
                    rec.Value.MeasurementId,
                    rec.Value.RevisionId.Value,
                    revObs
                )
            );
            conf.Current = new BrewMeasurementConfirmation(
                ownerId,
                "BrewMeasurementRevise",
                "rb-rev-fail",
                sessionId,
                rec.Value.MeasurementId,
                preview.Value!.Preview!.PreviewHash,
                preview.Value.Preview.IssuedAtUtc,
                preview.Value.Preview.ExpiresAtUtc,
                baseNow,
                null,
                Enumerable.Repeat((byte)0x41, 32).ToArray()
            );

            var failingRepo = CreateRealRepo(session, conf, recalcOverride: failingRecalculator);
            var commitsBefore = session.CommitCount;
            var rollbacksBefore = session.RollbackCount;
            var failedRev = await failingRepo.ReviseAsync(
                ownerId,
                BrewMeasurementWriteRepositoryTests.PrepareRevise(
                    "rb-rev-fail",
                    sessionId,
                    3L,
                    rec.Value.MeasurementId,
                    rec.Value.RevisionId.Value,
                    revObs,
                    preview.Value.Preview.PreviewHash
                )
            );
            Assert.False(failedRev.IsSuccess);
            Assert.Equal(failure, failedRev.Error);
            Assert.Equal(commitsBefore, session.CommitCount);
            Assert.Equal(rollbacksBefore + 1, session.RollbackCount);
        }

        // 3. Correct selected (with null CurrentCalculationId so recalc triggers) failure rolls back
        {
            var session = CreateStandardSession(initialCalcId: null);
            var workingRepo = CreateRealRepo(
                session,
                new UnavailableBrewMeasurementConfirmationContext()
            );
            var rec = await workingRepo.RecordAsync(
                ownerId,
                BrewMeasurementWriteRepositoryTests.PrepareRecord(
                    "rb-rec-3",
                    sessionId,
                    1L,
                    MakeSgInput(1.050m, "PostBoil", "BeforeAlcohol")
                )
            );
            await workingRepo.ChangeSelectionAsync(
                ownerId,
                BrewMeasurementWriteSelectionTests.PrepareSelection(
                    "rb-sel-3",
                    sessionId,
                    2L,
                    "OG",
                    "Set",
                    rec.Value!.MeasurementId,
                    rec.Value.RevisionId!.Value
                )
            );
            session.Sessions[0].CurrentCalculationId = null;

            var failingRepo = CreateRealRepo(
                session,
                new UnavailableBrewMeasurementConfirmationContext(),
                recalcOverride: failingRecalculator
            );
            var commitsBefore = session.CommitCount;
            var rollbacksBefore = session.RollbackCount;
            var failedCor = await failingRepo.CorrectAsync(
                ownerId,
                BrewMeasurementWriteCorrectionTests.PrepareCorrect(
                    "rb-cor-fail",
                    sessionId,
                    3L,
                    rec.Value.MeasurementId,
                    rec.Value.RevisionId.Value
                )
            );
            Assert.False(failedCor.IsSuccess);
            Assert.Equal(failure, failedCor.Error);
            Assert.Equal(commitsBefore, session.CommitCount);
            Assert.Equal(rollbacksBefore + 1, session.RollbackCount);
        }
    }

    private static MeasurementAutoRecalcTestSession CreateStandardSession(Guid? initialCalcId)
    {
        var session = new MeasurementAutoRecalcTestSession();
        session.Plans.Add(
            new BrewPlanRow
            {
                Id = planId,
                UserId = ownerId,
                SourceRecipeVersionId = Guid.NewGuid(),
                SourceRecipeName = "Auto Recalc Recipe",
                SchedulePrecision = "Date",
                CurrentRevisionId = planRevisionId,
                FrozenRevisionId = planRevisionId,
                Name = "Auto Recalc Plan",
                Status = "Confirmed",
                CreatedAt = baseNow.AddDays(-5),
                UpdatedAt = baseNow.AddDays(-5),
                ConcurrencyVersion = 2L,
            }
        );
        session.PlanRevisions.Add(
            new BrewPlanRevisionRow
            {
                Id = planRevisionId,
                UserId = ownerId,
                BrewPlanId = planId,
                SourceRecipeVersionId = Guid.NewGuid(),
                RevisionNumber = 1,
                NameSnapshot = "Auto Recalc Plan",
                TargetVolumeMl = 20_000m,
                CreatedAt = baseNow.AddDays(-5),
            }
        );
        session.Equipment.Add(
            new EquipmentRow
            {
                Id = hydroEquipId,
                UserId = ownerId,
                Name = "Precision Hydrometer",
                Kind = "MeasurementTool",
                CreatedAt = baseNow.AddDays(-10),
                UpdatedAt = baseNow.AddDays(-10),
                ConcurrencyVersion = 1L,
            }
        );
        session.Devices.Add(
            new MeasurementDeviceRow
            {
                Id = hydroDeviceId,
                UserId = ownerId,
                EquipmentId = hydroEquipId,
                Kind = "Hydrometer",
                CalibrationTemperatureC = 20m,
                CreatedAt = baseNow.AddDays(-10),
                UpdatedAt = baseNow.AddDays(-10),
                ConcurrencyVersion = 1L,
            }
        );
        session.Sessions.Add(
            new BrewSessionRow
            {
                Id = sessionId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                Status = "Fermenting",
                StartedAt = baseNow.AddHours(-4),
                BoilStepId = boilStepId,
                CurrentCalculationId = initialCalcId,
                CreatedAt = baseNow.AddHours(-4),
                UpdatedAt = baseNow.AddHours(-1),
                ConcurrencyVersion = 1L,
            }
        );
        session.Steps.Add(
            new BrewSessionStepRow
            {
                Id = boilStepId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                Kind = "Timed",
                NameSnapshot = "Boil",
                Position = 1,
                Status = "Completed",
                ActualStartAt = baseNow.AddHours(-3),
                ActualEndAt = baseNow.AddHours(-2),
                CreatedAt = baseNow.AddHours(-4),
                UpdatedAt = baseNow.AddHours(-2),
                ConcurrencyVersion = 1L,
            }
        );

        var usageId = Guid.NewGuid();
        var usageRevId = Guid.NewGuid();
        session.Usages.Add(
            new BrewIngredientUsageRow
            {
                Id = usageId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                CurrentRevisionId = usageRevId,
                CreatedAt = baseNow.AddHours(-3),
                UpdatedAt = baseNow.AddHours(-3),
                ConcurrencyVersion = 1L,
            }
        );
        session.UsageRevisions.Add(
            new BrewUsageRevisionRow
            {
                Id = usageRevId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                UsageId = usageId,
                RevisionNumber = 1,
                OperationId = Guid.NewGuid(),
                IsVoid = false,
                IngredientKind = "Hop",
                OriginalName = "Cascade",
                Amount = 30m,
                Unit = "g",
                Form = "WholeLeaf",
                AlphaAcidPercent = 12m,
                OccurredAt = baseNow.AddHours(-3),
                CreatedAt = baseNow.AddHours(-3),
            }
        );

        return session;
    }

    private static BrewCalculationRow MakeForecastCalculation(Guid id, long sessionVersion) =>
        new()
        {
            Id = id,
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = planRevisionId,
            BrewSessionId = sessionId,
            Scope = "ActualForecast",
            PlanVersion = 2L,
            SessionVersion = sessionVersion,
            EngineVersion = "1.0.0",
            EfficiencySource = "Unknown",
            MissingInputCodes = [],
            CreatedAt = baseNow.AddMinutes(-30),
        };

    private static BrewObservationInput MakeSgInput(
        decimal rawValue,
        string stage,
        string fermentationContext
    ) =>
        new(
            "Density",
            rawValue,
            observedDate,
            "SG",
            "Hydrometer",
            DeviceId: hydroDeviceId,
            ObservedTimeZone: "UTC",
            Stage: stage,
            FermentationContext: fermentationContext,
            TemperatureC: 20m
        );

    private static BrewMeasurementWriteRepository CreateRealRepo(
        MeasurementAutoRecalcTestSession session,
        IBrewMeasurementConfirmationContext conf,
        IBrewActualResultAutoRecalculator? recalcOverride = null
    )
    {
        var clock = new FixedTimeProvider(baseNow);
        var uow = new EfUnitOfWork(session, clock);
        var db = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(baseNow);
        var correctionService = new BrewMeasurementCorrectionService(
            new MeasurementCorrectionCalculator(),
            new UnitConversionCalculator()
        );
        var writer = new BrewActualResultWriter(
            uow,
            new BrewActualResultCalculator(
                correctionService,
                new MeasurementCorrectionCalculator(),
                new BrewRecipeAndBatchCalculator()
            )
        );
        var recalc = recalcOverride ?? new BrewActualResultAutoRecalculator(uow, db, writer);
        return new BrewMeasurementWriteRepository(uow, db, conf, correctionService, recalc, clock);
    }

    private static IBrewActualResultAutoRecalculator CreateFailingRecalculator(
        CommandError error
    ) =>
        new BrewActualResultAutoRecalculator(
            new EfUnitOfWork(
                new MeasurementAutoRecalcTestSession(),
                new FixedTimeProvider(baseNow)
            ),
            BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(baseNow),
            new FailingWriter(error)
        );

    private sealed class MeasurementAutoRecalcTestSession : IUnitOfWorkSession
    {
        public List<DomainOperationRow> Operations { get; } = [];
        public List<DomainAuditRow> Audits { get; } = [];
        public List<BrewSessionRow> Sessions { get; } = [];
        public List<BrewSessionStepRow> Steps { get; } = [];
        public List<BrewPlanRow> Plans { get; } = [];
        public List<BrewPlanRevisionRow> PlanRevisions { get; } = [];
        public List<BrewMeasurementSelectionRow> Selections { get; } = [];
        public List<BrewMeasurementRow> Measurements { get; } = [];
        public List<MeasurementRevisionRow> MeasurementRevisions { get; } = [];
        public List<MeasurementCorrectionRow> MeasurementCorrections { get; } = [];
        public List<BrewIngredientUsageRow> Usages { get; } = [];
        public List<BrewUsageRevisionRow> UsageRevisions { get; } = [];
        public List<BrewEventRow> Events { get; } = [];
        public List<BrewCalculationRow> Calculations { get; } = [];
        public List<CalculationMeasurementInputRow> CalculationMeasurementInputs { get; } = [];
        public List<CalculationUsageInputRow> CalculationUsageInputs { get; } = [];
        public List<UserSettingsRow> Settings { get; } = [];
        public List<MeasurementDeviceRow> Devices { get; } = [];
        public List<EquipmentRow> Equipment { get; } = [];
        public List<ConversationMessageRow> Messages { get; } = [];

        public bool HasQueryFault { get; set; }
        public bool HasPendingChanges { get; private set; }
        public int FlushCount { get; private set; }
        public int CommitCount { get; private set; }
        public int RollbackCount { get; private set; }

        public IQueryable<T> GetTable<T>()
            where T : class
        {
            if (typeof(T) == typeof(DomainOperationRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<DomainOperationRow>(this.Operations);
            }

            if (typeof(T) == typeof(DomainAuditRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<DomainAuditRow>(this.Audits);
            }

            if (typeof(T) == typeof(BrewSessionRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<BrewSessionRow>(this.Sessions);
            }

            if (typeof(T) == typeof(BrewSessionStepRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<BrewSessionStepRow>(this.Steps);
            }

            if (typeof(T) == typeof(BrewPlanRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<BrewPlanRow>(this.Plans);
            }

            if (typeof(T) == typeof(BrewPlanRevisionRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewPlanRevisionRow>(this.PlanRevisions);
            }

            if (typeof(T) == typeof(BrewMeasurementSelectionRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewMeasurementSelectionRow>(this.Selections);
            }

            if (typeof(T) == typeof(BrewMeasurementRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewMeasurementRow>(this.Measurements);
            }

            if (typeof(T) == typeof(MeasurementRevisionRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<MeasurementRevisionRow>(this.MeasurementRevisions);
            }

            if (typeof(T) == typeof(MeasurementCorrectionRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<MeasurementCorrectionRow>(this.MeasurementCorrections);
            }

            if (typeof(T) == typeof(BrewIngredientUsageRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<BrewIngredientUsageRow>(this.Usages);
            }

            if (typeof(T) == typeof(BrewUsageRevisionRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewUsageRevisionRow>(this.UsageRevisions);
            }

            if (typeof(T) == typeof(BrewEventRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<BrewEventRow>(this.Events);
            }

            if (typeof(T) == typeof(BrewCalculationRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<BrewCalculationRow>(this.Calculations);
            }

            if (typeof(T) == typeof(CalculationMeasurementInputRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<CalculationMeasurementInputRow>(
                        this.CalculationMeasurementInputs
                    );
            }

            if (typeof(T) == typeof(CalculationUsageInputRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<CalculationUsageInputRow>(this.CalculationUsageInputs);
            }

            if (typeof(T) == typeof(UserSettingsRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<UserSettingsRow>(this.Settings);
            }

            if (typeof(T) == typeof(MeasurementDeviceRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<MeasurementDeviceRow>(this.Devices);
            }

            if (typeof(T) == typeof(EquipmentRow))
            {
                return (IQueryable<T>)new TestAsyncEnumerable<EquipmentRow>(this.Equipment);
            }

            if (typeof(T) == typeof(ConversationMessageRow))
            {
                return (IQueryable<T>)
                    new TestAsyncEnumerable<ConversationMessageRow>(this.Messages);
            }

            throw new NotSupportedException($"Unexpected table {typeof(T).Name}");
        }

        public void Add<T>(T entity)
            where T : class
        {
            this.HasPendingChanges = true;
            switch (entity)
            {
                case DomainOperationRow op:
                    this.Operations.Add(op);
                    break;
                case DomainAuditRow audit:
                    this.Audits.Add(audit);
                    break;
                case BrewMeasurementRow measurement:
                    this.Measurements.Add(measurement);
                    break;
                case MeasurementRevisionRow rev:
                    this.MeasurementRevisions.Add(rev);
                    break;
                case BrewMeasurementSelectionRow selection:
                    this.Selections.Add(selection);
                    break;
                case MeasurementCorrectionRow corr:
                    this.MeasurementCorrections.Add(corr);
                    break;
                case BrewEventRow ev:
                    this.Events.Add(ev);
                    break;
                case BrewCalculationRow calc:
                    this.Calculations.Add(calc);
                    break;
                case CalculationMeasurementInputRow mi:
                    this.CalculationMeasurementInputs.Add(mi);
                    break;
                case CalculationUsageInputRow ui:
                    this.CalculationUsageInputs.Add(ui);
                    break;
                default:
                    throw new NotSupportedException($"Unexpected Add {typeof(T).Name}");
            }
        }

        public void AddRange<T>(IReadOnlyCollection<T> entities)
            where T : class
        {
            foreach (var entity in entities)
            {
                this.Add(entity);
            }
        }

        public void Remove<T>(T entity)
            where T : class
        {
            this.HasPendingChanges = true;
            if (entity is BrewMeasurementSelectionRow selection)
            {
                this.Selections.RemoveAll(s => s.Id == selection.Id);
                return;
            }

            throw new NotSupportedException($"Unexpected Remove {typeof(T).Name}");
        }

        public void RemoveRange<T>(IReadOnlyCollection<T> entities)
            where T : class =>
            throw new NotSupportedException($"Unexpected RemoveRange {typeof(T).Name}");

        public Task BeginAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        }

        public Task FlushAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            this.FlushCount++;
            this.HasPendingChanges = false;
            return Task.CompletedTask;
        }

        public Task CommitAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            this.CommitCount++;
            return Task.CompletedTask;
        }

        public Task RollbackAsync(CancellationToken cancellationToken)
        {
            this.RollbackCount++;
            this.HasPendingChanges = false;
            return Task.CompletedTask;
        }

        public Task DisposeTransactionAsync(CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class FailingWriter(CommandError error) : IBrewActualResultWriter
    {
        public Task<CommandResult<BrewActualResultWriteReceipt>> StageAsync(
            BrewActualResultWriteContext context,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(CommandResult<BrewActualResultWriteReceipt>.Failure(error));
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
