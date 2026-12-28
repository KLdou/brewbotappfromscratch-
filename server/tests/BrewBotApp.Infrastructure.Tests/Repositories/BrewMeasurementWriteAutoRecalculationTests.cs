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

        static void AssertRolledBackDurably<T>(
            MeasurementAutoRecalcTestSession session,
            MeasurementSpyWriter spy,
            MeasurementDurableSnapshot baseline,
            int flushesBefore,
            int commitsBefore,
            int rollbacksBefore,
            CommandResult<T> result,
            CommandError expectedError
        )
            where T : class
        {
            Assert.False(result.IsSuccess);
            Assert.Equal(expectedError, result.Error);
            Assert.Equal(1, spy.CallCount);
            var flushAtEntry = spy.FlushCountAtEntry.Single();
            Assert.True(flushAtEntry > flushesBefore);
            Assert.Equal(flushAtEntry, session.FlushCount);
            Assert.Equal(commitsBefore, session.CommitCount);
            Assert.Equal(rollbacksBefore + 1, session.RollbackCount);
            Assert.Null(session.TentativeSnapshot);

            var tentative = spy.TentativeAtEntry.Single()!;
            Assert.NotEqual(
                baseline.Sessions.Single(s => s.Id == sessionId).ConcurrencyVersion,
                tentative.Sessions.Single(s => s.Id == sessionId).ConcurrencyVersion
            );
            Assert.True(tentative.Operations.Length > baseline.Operations.Length);
            Assert.True(tentative.Audits.Length > baseline.Audits.Length);
            Assert.True(tentative.Events.Length > baseline.Events.Length);
            AssertSnapshotsEqual(baseline, session.ReadDurableSnapshot());
        }

        static async Task AssertSameScopeRejectedBeforeMutationAsync(
            MeasurementAutoRecalcTestSession session,
            MeasurementSpyWriter spy,
            MeasurementDurableSnapshot baseline,
            Func<Task> sameScopeCommand
        )
        {
            var flushesAfterFailure = session.FlushCount;
            var commitsAfterFailure = session.CommitCount;
            var rollbacksAfterFailure = session.RollbackCount;
            var spyCallsAfterFailure = spy.CallCount;
            var opsAfterFailure = session.Operations.Count;
            var auditsAfterFailure = session.Audits.Count;
            var eventsAfterFailure = session.Events.Count;
            var measurementsAfterFailure = session.Measurements.Count;

            var reuseFailure = await Assert.ThrowsAsync<InvalidOperationException>(
                sameScopeCommand
            );
            Assert.Equal("The Unit of Work has failed and cannot be reused.", reuseFailure.Message);
            Assert.Equal(flushesAfterFailure, session.FlushCount);
            Assert.Equal(commitsAfterFailure, session.CommitCount);
            Assert.Equal(rollbacksAfterFailure, session.RollbackCount);
            Assert.Equal(spyCallsAfterFailure, spy.CallCount);
            Assert.Null(session.TentativeSnapshot);
            Assert.Equal(opsAfterFailure, session.Operations.Count);
            Assert.Equal(auditsAfterFailure, session.Audits.Count);
            Assert.Equal(eventsAfterFailure, session.Events.Count);
            Assert.Equal(measurementsAfterFailure, session.Measurements.Count);
            AssertSnapshotsEqual(baseline, session.ReadDurableSnapshot());
        }

        // 1. ChangeSelection Set failure rolls back (shared real UoW/DbContext/AutoRecalculator, failing writer only)
        {
            var session = CreateStandardSession(initialCalcId: null);
            using var setupDb = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(baseNow);
            var setupRepo = CreateRealRepo(
                session,
                new UnavailableBrewMeasurementConfirmationContext(),
                dbOverride: setupDb
            );
            var rec = await setupRepo.RecordAsync(
                ownerId,
                BrewMeasurementWriteRepositoryTests.PrepareRecord(
                    "rb-rec-1",
                    sessionId,
                    1L,
                    MakeSgInput(1.050m, "PostBoil", "BeforeAlcohol")
                )
            );
            Assert.True(rec.IsSuccess);
            session.SeedDurableBaseline();
            var baseline = session.ReadDurableSnapshot();
            var flushesBefore = session.FlushCount;
            var commitsBefore = session.CommitCount;
            var rollbacksBefore = session.RollbackCount;

            using var failDb = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(baseNow);
            var (failingRepo, spy, failUow) = CreateRepoWithSpyWriter(
                session,
                new UnavailableBrewMeasurementConfirmationContext(),
                failDb,
                inner: null,
                failWith: failure
            );
            var failedSel = await failingRepo.ChangeSelectionAsync(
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
            AssertRolledBackDurably(
                session,
                spy,
                baseline,
                flushesBefore,
                commitsBefore,
                rollbacksBefore,
                failedSel,
                failure
            );
            var tentative = spy.TentativeAtEntry.Single()!;
            Assert.Contains(
                tentative.Selections,
                s => s.Role == "OG" && s.MeasurementId == rec.Value.MeasurementId
            );

            // Same scope rejects valid subsequent independent command before mutation (exact guard, live fixture)
            await AssertSameScopeRejectedBeforeMutationAsync(
                session,
                spy,
                baseline,
                () =>
                    failingRepo.RecordAsync(
                        ownerId,
                        BrewMeasurementWriteRepositoryTests.PrepareRecord(
                            "rb-sel-same-scope-next",
                            sessionId,
                            2L,
                            MakeSgInput(1.048m, "PostBoil", "BeforeAlcohol")
                        )
                    )
            );
            await failUow.DisposeAsync();
            await failDb.DisposeAsync();

            // Fresh scope from equivalent durable baseline (not mutated tracked state) commits cleanly
            var freshSession = CreateStandardSession(initialCalcId: null);
            using (
                var freshSetupDb = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(baseNow)
            )
            {
                var freshSetupRepo = CreateRealRepo(
                    freshSession,
                    new UnavailableBrewMeasurementConfirmationContext(),
                    dbOverride: freshSetupDb
                );
                var freshRec = await freshSetupRepo.RecordAsync(
                    ownerId,
                    BrewMeasurementWriteRepositoryTests.PrepareRecord(
                        "rb-rec-1",
                        sessionId,
                        1L,
                        MakeSgInput(1.050m, "PostBoil", "BeforeAlcohol")
                    )
                );
                Assert.True(freshRec.IsSuccess);
            }

            freshSession.SeedDurableBaseline();
            var freshBaseline = freshSession.ReadDurableSnapshot();
            Assert.Equal(
                baseline.Sessions.Single().ConcurrencyVersion,
                freshBaseline.Sessions.Single().ConcurrencyVersion
            );
            Assert.Null(freshBaseline.Sessions.Single().CurrentCalculationId);
            Assert.Empty(freshBaseline.Selections);
            var freshCommitsBefore = freshSession.CommitCount;
            var freshRollbacksBefore = freshSession.RollbackCount;

            await using var freshDb = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(
                baseNow
            );
            var freshRepo = CreateRealRepo(
                freshSession,
                new UnavailableBrewMeasurementConfirmationContext(),
                dbOverride: freshDb
            );
            var freshNext = await freshRepo.RecordAsync(
                ownerId,
                BrewMeasurementWriteRepositoryTests.PrepareRecord(
                    "rb-sel-fresh-scope-next",
                    sessionId,
                    2L,
                    MakeSgInput(1.048m, "PostBoil", "BeforeAlcohol")
                )
            );
            Assert.True(freshNext.IsSuccess && freshNext.Value!.Committed);
            Assert.Equal(freshCommitsBefore + 1, freshSession.CommitCount);
            Assert.Equal(freshRollbacksBefore, freshSession.RollbackCount);
            var freshDurable = freshSession.ReadDurableSnapshot();
            Assert.Equal(3L, freshDurable.Sessions.Single().ConcurrencyVersion);
            Assert.Contains(
                freshDurable.Operations,
                o => o.IdempotencyKey == "rb-sel-fresh-scope-next" && o.Status == "Committed"
            );
            Assert.Equal(2, freshDurable.Measurements.Length);
        }

        // 2. Revise selected failure rolls back (preserves real non-null prior calculation)
        {
            var session = CreateStandardSession(initialCalcId: null);
            var conf = new TestBrewMeasurementConfirmationContext();
            using var setupDb = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(baseNow);
            var workingRepo = CreateRealRepo(session, conf, dbOverride: setupDb);
            var rec = await workingRepo.RecordAsync(
                ownerId,
                BrewMeasurementWriteRepositoryTests.PrepareRecord(
                    "rb-rec-2",
                    sessionId,
                    1L,
                    MakeSgInput(1.050m, "PostBoil", "BeforeAlcohol")
                )
            );
            Assert.True(rec.IsSuccess);
            var setOg = await workingRepo.ChangeSelectionAsync(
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
            Assert.True(setOg.IsSuccess);
            var priorCalcId = session.Sessions[0].CurrentCalculationId;
            Assert.NotNull(priorCalcId);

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
            Assert.True(preview.IsSuccess && !preview.Value!.Committed);
            conf.Current = new BrewMeasurementConfirmation(
                ownerId,
                "BrewMeasurementRevise",
                "rb-rev-fail",
                sessionId,
                rec.Value.MeasurementId,
                preview.Value.Preview!.PreviewHash,
                preview.Value.Preview.IssuedAtUtc,
                preview.Value.Preview.ExpiresAtUtc,
                baseNow,
                null,
                Enumerable.Repeat((byte)0x41, 32).ToArray()
            );

            session.SeedDurableBaseline();
            var baseline = session.ReadDurableSnapshot();
            Assert.Equal(priorCalcId, baseline.Sessions.Single().CurrentCalculationId);
            var flushesBefore = session.FlushCount;
            var commitsBefore = session.CommitCount;
            var rollbacksBefore = session.RollbackCount;

            using var failDb = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(baseNow);
            var (failingRepo, spy, failUow) = CreateRepoWithSpyWriter(
                session,
                conf,
                failDb,
                inner: null,
                failWith: failure
            );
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
            AssertRolledBackDurably(
                session,
                spy,
                baseline,
                flushesBefore,
                commitsBefore,
                rollbacksBefore,
                failedRev,
                failure
            );
            var tentative = spy.TentativeAtEntry.Single()!;
            Assert.True(
                tentative.MeasurementRevisions.Length > baseline.MeasurementRevisions.Length
            );
            Assert.NotEqual(
                baseline
                    .Measurements.Single(m => m.Id == rec.Value.MeasurementId)
                    .CurrentRevisionId,
                tentative
                    .Measurements.Single(m => m.Id == rec.Value.MeasurementId)
                    .CurrentRevisionId
            );

            // Same scope rejects valid subsequent independent command before mutation (exact guard, live fixture)
            await AssertSameScopeRejectedBeforeMutationAsync(
                session,
                spy,
                baseline,
                () =>
                    failingRepo.RecordAsync(
                        ownerId,
                        BrewMeasurementWriteRepositoryTests.PrepareRecord(
                            "rb-rev-same-scope-next",
                            sessionId,
                            3L,
                            MakeSgInput(1.048m, "PostBoil", "BeforeAlcohol")
                        )
                    )
            );
            await failUow.DisposeAsync();
            await failDb.DisposeAsync();

            // Fresh scope from equivalent durable baseline (not mutated tracked state) commits cleanly
            var freshSession = CreateStandardSession(initialCalcId: null);
            using (
                var freshSetupDb = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(baseNow)
            )
            {
                var freshSetupRepo = CreateRealRepo(
                    freshSession,
                    new UnavailableBrewMeasurementConfirmationContext(),
                    dbOverride: freshSetupDb
                );
                var freshRec = await freshSetupRepo.RecordAsync(
                    ownerId,
                    BrewMeasurementWriteRepositoryTests.PrepareRecord(
                        "rb-rec-2",
                        sessionId,
                        1L,
                        MakeSgInput(1.050m, "PostBoil", "BeforeAlcohol")
                    )
                );
                Assert.True(freshRec.IsSuccess);
                var freshSel = await freshSetupRepo.ChangeSelectionAsync(
                    ownerId,
                    BrewMeasurementWriteSelectionTests.PrepareSelection(
                        "rb-sel-2",
                        sessionId,
                        2L,
                        "OG",
                        "Set",
                        freshRec.Value!.MeasurementId,
                        freshRec.Value.RevisionId!.Value
                    )
                );
                Assert.True(freshSel.IsSuccess);
            }

            freshSession.SeedDurableBaseline();
            var freshBaseline = freshSession.ReadDurableSnapshot();
            var freshPriorCalcId = freshBaseline.Sessions.Single().CurrentCalculationId;
            Assert.NotNull(freshPriorCalcId);
            Assert.Equal(
                baseline.Sessions.Single().ConcurrencyVersion,
                freshBaseline.Sessions.Single().ConcurrencyVersion
            );
            var freshCommitsBefore = freshSession.CommitCount;
            var freshRollbacksBefore = freshSession.RollbackCount;

            await using var freshDb = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(
                baseNow
            );
            var freshRepo = CreateRealRepo(
                freshSession,
                new UnavailableBrewMeasurementConfirmationContext(),
                dbOverride: freshDb
            );
            var freshNext = await freshRepo.RecordAsync(
                ownerId,
                BrewMeasurementWriteRepositoryTests.PrepareRecord(
                    "rb-rev-fresh-scope-next",
                    sessionId,
                    3L,
                    MakeSgInput(1.048m, "PostBoil", "BeforeAlcohol")
                )
            );
            Assert.True(freshNext.IsSuccess && freshNext.Value!.Committed);
            Assert.Equal(freshCommitsBefore + 1, freshSession.CommitCount);
            Assert.Equal(freshRollbacksBefore, freshSession.RollbackCount);
            var freshDurable = freshSession.ReadDurableSnapshot();
            Assert.Equal(4L, freshDurable.Sessions.Single().ConcurrencyVersion);
            Assert.Equal(freshPriorCalcId, freshDurable.Sessions.Single().CurrentCalculationId);
            Assert.Contains(
                freshDurable.Operations,
                o => o.IdempotencyKey == "rb-rev-fresh-scope-next" && o.Status == "Committed"
            );
            Assert.Equal(2, freshDurable.Measurements.Length);
        }

        // 3. Correct selected (with explicit null CurrentCalculationId setup so recalc triggers) failure rolls back
        {
            var session = CreateStandardSession(initialCalcId: null);
            using var setupDb = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(baseNow);
            var workingRepo = CreateRealRepo(
                session,
                new UnavailableBrewMeasurementConfirmationContext(),
                dbOverride: setupDb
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
            Assert.True(rec.IsSuccess);
            var setOg = await workingRepo.ChangeSelectionAsync(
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
            Assert.True(setOg.IsSuccess);
            session.Sessions[0].CurrentCalculationId = null;
            session.SeedDurableBaseline();
            var baseline = session.ReadDurableSnapshot();
            Assert.Null(baseline.Sessions.Single().CurrentCalculationId);
            var flushesBefore = session.FlushCount;
            var commitsBefore = session.CommitCount;
            var rollbacksBefore = session.RollbackCount;

            using var failDb = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(baseNow);
            var (failingRepo, spy, failUow) = CreateRepoWithSpyWriter(
                session,
                new UnavailableBrewMeasurementConfirmationContext(),
                failDb,
                inner: null,
                failWith: failure
            );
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
            AssertRolledBackDurably(
                session,
                spy,
                baseline,
                flushesBefore,
                commitsBefore,
                rollbacksBefore,
                failedCor,
                failure
            );
            var tentative = spy.TentativeAtEntry.Single()!;
            Assert.True(
                tentative.MeasurementCorrections.Length > baseline.MeasurementCorrections.Length
            );

            // Same scope rejects valid subsequent independent command before mutation (exact guard, live fixture)
            await AssertSameScopeRejectedBeforeMutationAsync(
                session,
                spy,
                baseline,
                () =>
                    failingRepo.RecordAsync(
                        ownerId,
                        BrewMeasurementWriteRepositoryTests.PrepareRecord(
                            "rb-cor-same-scope-next",
                            sessionId,
                            3L,
                            MakeSgInput(1.048m, "PostBoil", "BeforeAlcohol")
                        )
                    )
            );
            await failUow.DisposeAsync();
            await failDb.DisposeAsync();

            // Fresh scope from equivalent durable baseline (not mutated tracked state) commits cleanly
            var freshSession = CreateStandardSession(initialCalcId: null);
            using (
                var freshSetupDb = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(baseNow)
            )
            {
                var freshSetupRepo = CreateRealRepo(
                    freshSession,
                    new UnavailableBrewMeasurementConfirmationContext(),
                    dbOverride: freshSetupDb
                );
                var freshRec = await freshSetupRepo.RecordAsync(
                    ownerId,
                    BrewMeasurementWriteRepositoryTests.PrepareRecord(
                        "rb-rec-3",
                        sessionId,
                        1L,
                        MakeSgInput(1.050m, "PostBoil", "BeforeAlcohol")
                    )
                );
                Assert.True(freshRec.IsSuccess);
                var freshSel = await freshSetupRepo.ChangeSelectionAsync(
                    ownerId,
                    BrewMeasurementWriteSelectionTests.PrepareSelection(
                        "rb-sel-3",
                        sessionId,
                        2L,
                        "OG",
                        "Set",
                        freshRec.Value!.MeasurementId,
                        freshRec.Value.RevisionId!.Value
                    )
                );
                Assert.True(freshSel.IsSuccess);
            }

            freshSession.Sessions[0].CurrentCalculationId = null;
            freshSession.SeedDurableBaseline();
            var freshBaseline = freshSession.ReadDurableSnapshot();
            Assert.Null(freshBaseline.Sessions.Single().CurrentCalculationId);
            Assert.Equal(
                baseline.Sessions.Single().ConcurrencyVersion,
                freshBaseline.Sessions.Single().ConcurrencyVersion
            );
            var freshCommitsBefore = freshSession.CommitCount;
            var freshRollbacksBefore = freshSession.RollbackCount;

            await using var freshDb = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(
                baseNow
            );
            var freshRepo = CreateRealRepo(
                freshSession,
                new UnavailableBrewMeasurementConfirmationContext(),
                dbOverride: freshDb
            );
            var freshNext = await freshRepo.RecordAsync(
                ownerId,
                BrewMeasurementWriteRepositoryTests.PrepareRecord(
                    "rb-cor-fresh-scope-next",
                    sessionId,
                    3L,
                    MakeSgInput(1.048m, "PostBoil", "BeforeAlcohol")
                )
            );
            Assert.True(freshNext.IsSuccess && freshNext.Value!.Committed);
            Assert.Equal(freshCommitsBefore + 1, freshSession.CommitCount);
            Assert.Equal(freshRollbacksBefore, freshSession.RollbackCount);
            var freshDurable = freshSession.ReadDurableSnapshot();
            Assert.Equal(4L, freshDurable.Sessions.Single().ConcurrencyVersion);
            Assert.Contains(
                freshDurable.Operations,
                o => o.IdempotencyKey == "rb-cor-fresh-scope-next" && o.Status == "Committed"
            );
            Assert.Equal(2, freshDurable.Measurements.Length);
        }
    }

    [Fact]
    public async Task Final_pointer_flush_failure_rolls_back_calculation_and_input_link_while_success_publishes_durably()
    {
        var pointerFault = new InvalidOperationException("Simulated pointer flush failure");

        // 1. Real writer flushes new calculation + measurement input, then final pointer flush throws unmapped exception
        {
            var session = CreateStandardSession(initialCalcId: null);
            using var setupDb = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(baseNow);
            var setupRepo = CreateRealRepo(
                session,
                new UnavailableBrewMeasurementConfirmationContext(),
                dbOverride: setupDb
            );
            var rec = await setupRepo.RecordAsync(
                ownerId,
                BrewMeasurementWriteRepositoryTests.PrepareRecord(
                    "pf-rec",
                    sessionId,
                    1L,
                    MakeSgInput(1.050m, "PostBoil", "BeforeAlcohol")
                )
            );
            Assert.True(rec.IsSuccess);
            session.SeedDurableBaseline();
            var baseline = session.ReadDurableSnapshot();
            Assert.Null(baseline.Sessions.Single().CurrentCalculationId);
            var commitsBefore = session.CommitCount;
            var rollbacksBefore = session.RollbackCount;

            MeasurementDurableSnapshot? snapshotBeforePointerThrow = null;
            session.OnFlush = () =>
            {
                if (
                    session.Calculations.Count > baseline.Calculations.Length
                    && session.Sessions[0].CurrentCalculationId is not null
                )
                {
                    snapshotBeforePointerThrow = session.TentativeSnapshot;
                    throw pointerFault;
                }
            };

            using var failDb = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(baseNow);
            var (repo, spy) = CreateRealRepoWithForwardingSpy(
                session,
                new UnavailableBrewMeasurementConfirmationContext(),
                failDb
            );

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                repo.ChangeSelectionAsync(
                    ownerId,
                    BrewMeasurementWriteSelectionTests.PrepareSelection(
                        "pf-set-og-fail",
                        sessionId,
                        2L,
                        "OG",
                        "Set",
                        rec.Value!.MeasurementId,
                        rec.Value.RevisionId!.Value
                    )
                )
            );

            Assert.Same(pointerFault, ex);
            Assert.Equal(1, spy.CallCount);
            Assert.Equal(commitsBefore, session.CommitCount);
            Assert.Equal(rollbacksBefore + 1, session.RollbackCount);
            Assert.Null(session.TentativeSnapshot);

            // Preceding successful tentative flush had calculation + measurement input, with previous (null) pointer.
            Assert.NotNull(snapshotBeforePointerThrow);
            Assert.Single(snapshotBeforePointerThrow!.Calculations);
            var stagedCalc = snapshotBeforePointerThrow.Calculations[0];
            Assert.Contains(
                snapshotBeforePointerThrow.CalculationMeasurementInputs,
                i =>
                    i.CalculationId == stagedCalc.Id
                    && i.Role == "OG"
                    && i.MeasurementRevisionId == rec.Value!.RevisionId!.Value
            );
            Assert.Null(snapshotBeforePointerThrow.Sessions.Single().CurrentCalculationId);

            // Full durable rollback matches baseline.
            AssertSnapshotsEqual(baseline, session.ReadDurableSnapshot());
        }

        // 2. Durable success control — same real writer without flush fault publishes calculation, pointer, selection, and input revision
        {
            var session = CreateStandardSession(initialCalcId: null);
            using var db = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(baseNow);
            var (repo, spy) = CreateRealRepoWithForwardingSpy(
                session,
                new UnavailableBrewMeasurementConfirmationContext(),
                db
            );
            var rec = await repo.RecordAsync(
                ownerId,
                BrewMeasurementWriteRepositoryTests.PrepareRecord(
                    "pf-ok-rec",
                    sessionId,
                    1L,
                    MakeSgInput(1.050m, "PostBoil", "BeforeAlcohol")
                )
            );
            Assert.True(rec.IsSuccess);
            var commitsBefore = session.CommitCount;
            var rollbacksBefore = session.RollbackCount;

            var setOg = await repo.ChangeSelectionAsync(
                ownerId,
                BrewMeasurementWriteSelectionTests.PrepareSelection(
                    "pf-ok-set-og",
                    sessionId,
                    2L,
                    "OG",
                    "Set",
                    rec.Value!.MeasurementId,
                    rec.Value.RevisionId!.Value
                )
            );

            Assert.True(setOg.IsSuccess, $"Unexpected error: {setOg.Error}");
            Assert.Equal(1, spy.CallCount);
            Assert.Equal(commitsBefore + 1, session.CommitCount);
            Assert.Equal(rollbacksBefore, session.RollbackCount);
            Assert.Null(session.TentativeSnapshot);

            var durable = session.ReadDurableSnapshot();
            var dSession = durable.Sessions.Single();
            Assert.Equal(3L, dSession.ConcurrencyVersion);
            Assert.NotNull(dSession.CurrentCalculationId);
            var dCalc = Assert.Single(durable.Calculations);
            Assert.Equal(dSession.CurrentCalculationId.Value, dCalc.Id);
            Assert.Equal("ActualResult", dCalc.Scope);
            var dSel = Assert.Single(durable.Selections, s => s.Role == "OG");
            Assert.Equal(rec.Value.MeasurementId, dSel.MeasurementId);
            var dInput = Assert.Single(
                durable.CalculationMeasurementInputs,
                i => i.CalculationId == dCalc.Id && i.Role == "OG"
            );
            Assert.Equal(rec.Value.RevisionId, dInput.MeasurementRevisionId);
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
        IBrewActualResultAutoRecalculator? recalcOverride = null,
        BrewBotDbContext? dbOverride = null
    )
    {
        var clock = new FixedTimeProvider(baseNow);
        var uow = new EfUnitOfWork(session, clock);
        var db = dbOverride ?? BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(baseNow);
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

    private static (
        BrewMeasurementWriteRepository Repo,
        MeasurementSpyWriter Spy,
        EfUnitOfWork Uow
    ) CreateRepoWithSpyWriter(
        MeasurementAutoRecalcTestSession session,
        IBrewMeasurementConfirmationContext conf,
        BrewBotDbContext db,
        IBrewActualResultWriter? inner,
        CommandError? failWith
    )
    {
        var clock = new FixedTimeProvider(baseNow);
        var uow = new EfUnitOfWork(session, clock);
        var correctionService = new BrewMeasurementCorrectionService(
            new MeasurementCorrectionCalculator(),
            new UnitConversionCalculator()
        );
        var spy = new MeasurementSpyWriter(
            inner,
            failWith,
            () => session.FlushCount,
            () => session.TentativeSnapshot
        );
        var recalc = new BrewActualResultAutoRecalculator(uow, db, spy);
        return (
            new BrewMeasurementWriteRepository(uow, db, conf, correctionService, recalc, clock),
            spy,
            uow
        );
    }

    private static (
        BrewMeasurementWriteRepository Repo,
        MeasurementSpyWriter Spy
    ) CreateRealRepoWithForwardingSpy(
        MeasurementAutoRecalcTestSession session,
        IBrewMeasurementConfirmationContext conf,
        BrewBotDbContext db
    )
    {
        var clock = new FixedTimeProvider(baseNow);
        var uow = new EfUnitOfWork(session, clock);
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
        var spy = new MeasurementSpyWriter(
            writer,
            failWith: null,
            () => session.FlushCount,
            () => session.TentativeSnapshot
        );
        var recalc = new BrewActualResultAutoRecalculator(uow, db, spy);
        return (
            new BrewMeasurementWriteRepository(uow, db, conf, correctionService, recalc, clock),
            spy
        );
    }

    private static void AssertSnapshotsEqual(
        MeasurementDurableSnapshot expected,
        MeasurementDurableSnapshot actual
    )
    {
        Assert.Equal(expected.Sessions, actual.Sessions);
        Assert.Equal(expected.Selections, actual.Selections);
        Assert.Equal(expected.Measurements, actual.Measurements);
        Assert.Equal(expected.MeasurementRevisions, actual.MeasurementRevisions);
        Assert.Equal(expected.MeasurementCorrections, actual.MeasurementCorrections);
        Assert.Equal(expected.Events, actual.Events);
        Assert.Equal(expected.Operations, actual.Operations);
        Assert.Equal(expected.Audits, actual.Audits);
        Assert.Equal(expected.Calculations, actual.Calculations);
        Assert.Equal(expected.CalculationMeasurementInputs, actual.CalculationMeasurementInputs);
        Assert.Equal(expected.CalculationUsageInputs, actual.CalculationUsageInputs);
    }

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
        public Action? OnFlush { get; set; }
        public MeasurementDurableSnapshot? TentativeSnapshot { get; private set; }
        public MeasurementDurableSnapshot? DurableSnapshot { get; private set; }

        public void SeedDurableBaseline()
        {
            this.DurableSnapshot = this.CaptureSnapshot();
            this.TentativeSnapshot = null;
        }

        public MeasurementDurableSnapshot ReadDurableSnapshot() =>
            this.DurableSnapshot ?? this.CaptureSnapshot();

        public MeasurementDurableSnapshot CaptureSnapshot() =>
            new(
                this.Sessions.Select(s => new SessionSnap(
                        s.Id,
                        s.Status,
                        s.ConcurrencyVersion,
                        s.CurrentCalculationId
                    ))
                    .OrderBy(s => s.Id)
                    .ToArray(),
                this.Selections.Select(s => new SelectionSnap(
                        s.Id,
                        s.Role,
                        s.MeasurementId,
                        s.ConcurrencyVersion
                    ))
                    .OrderBy(s => s.Id)
                    .ToArray(),
                this.Measurements.Select(m => new MeasurementSnap(
                        m.Id,
                        m.CurrentRevisionId,
                        m.ConcurrencyVersion
                    ))
                    .OrderBy(m => m.Id)
                    .ToArray(),
                this.MeasurementRevisions.Select(r => new MeasurementRevSnap(
                        r.Id,
                        r.MeasurementId,
                        r.RevisionNumber,
                        r.RawValue,
                        r.IsVoid
                    ))
                    .OrderBy(r => r.Id)
                    .ToArray(),
                this.MeasurementCorrections.Select(c => new MeasurementCorrSnap(
                        c.Id,
                        c.MeasurementRevisionId,
                        c.State,
                        c.CorrectedValue,
                        c.CorrectedUnit
                    ))
                    .OrderBy(c => c.Id)
                    .ToArray(),
                this.Events.Select(e => new EventSnap(e.Id, e.OperationId, e.Kind, e.StepId))
                    .OrderBy(e => e.Id)
                    .ToArray(),
                this.Operations.Select(o => new OpSnap(o.Id, o.IdempotencyKey, o.Kind, o.Status))
                    .OrderBy(o => o.Id)
                    .ToArray(),
                this.Audits.Select(a => new AuditSnap(a.Id, a.OperationId, a.EntityId, a.Action))
                    .OrderBy(a => a.Id)
                    .ToArray(),
                this.Calculations.Select(c => new CalcSnap(
                        c.Id,
                        c.Scope,
                        c.SessionVersion,
                        c.Ibu,
                        c.AbvPercent
                    ))
                    .OrderBy(c => c.Id)
                    .ToArray(),
                this.CalculationMeasurementInputs.Select(i => new CalcMeasurementInputSnap(
                        i.CalculationId,
                        i.MeasurementRevisionId,
                        i.CorrectionId,
                        i.Role
                    ))
                    .OrderBy(i => i.CalculationId)
                    .ThenBy(i => i.MeasurementRevisionId)
                    .ToArray(),
                this.CalculationUsageInputs.Select(i => new CalcUsageInputSnap(
                        i.CalculationId,
                        i.UsageRevisionId
                    ))
                    .OrderBy(i => i.CalculationId)
                    .ThenBy(i => i.UsageRevisionId)
                    .ToArray()
            );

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
            this.DurableSnapshot ??= this.CaptureSnapshot();
            this.TentativeSnapshot = null;
            return Task.CompletedTask;
        }

        public Task FlushAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            this.FlushCount++;
            this.OnFlush?.Invoke();
            this.HasPendingChanges = false;
            this.TentativeSnapshot = this.CaptureSnapshot();
            return Task.CompletedTask;
        }

        public Task CommitAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            this.CommitCount++;
            if (this.TentativeSnapshot is not null)
            {
                this.DurableSnapshot = this.TentativeSnapshot;
            }

            this.TentativeSnapshot = null;
            return Task.CompletedTask;
        }

        public Task RollbackAsync(CancellationToken cancellationToken)
        {
            this.RollbackCount++;
            this.HasPendingChanges = false;
            this.TentativeSnapshot = null;
            return Task.CompletedTask;
        }

        public Task DisposeTransactionAsync(CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed record SessionSnap(
        Guid Id,
        string Status,
        long ConcurrencyVersion,
        Guid? CurrentCalculationId
    );

    private sealed record SelectionSnap(
        Guid Id,
        string Role,
        Guid MeasurementId,
        long ConcurrencyVersion
    );

    private sealed record MeasurementSnap(
        Guid Id,
        Guid? CurrentRevisionId,
        long ConcurrencyVersion
    );

    private sealed record MeasurementRevSnap(
        Guid Id,
        Guid MeasurementId,
        int RevisionNumber,
        decimal RawValue,
        bool IsVoid
    );

    private sealed record MeasurementCorrSnap(
        Guid Id,
        Guid MeasurementRevisionId,
        string State,
        decimal? CorrectedValue,
        string? CorrectedUnit
    );

    private sealed record EventSnap(Guid Id, Guid OperationId, string Kind, Guid? StepId);

    private sealed record OpSnap(Guid Id, string IdempotencyKey, string Kind, string Status);

    private sealed record AuditSnap(Guid Id, Guid OperationId, Guid EntityId, string Action);

    private sealed record CalcSnap(
        Guid Id,
        string Scope,
        long? SessionVersion,
        decimal? Ibu,
        decimal? AbvPercent
    );

    private sealed record CalcMeasurementInputSnap(
        Guid CalculationId,
        Guid MeasurementRevisionId,
        Guid? CorrectionId,
        string? Role
    );

    private sealed record CalcUsageInputSnap(Guid CalculationId, Guid UsageRevisionId);

    // Snapshot arrays hold fresh scalar record copies (not immutable collections)
    // with no references to mutable tracked rows or disposable JsonDocuments.
    private sealed record MeasurementDurableSnapshot(
        SessionSnap[] Sessions,
        SelectionSnap[] Selections,
        MeasurementSnap[] Measurements,
        MeasurementRevSnap[] MeasurementRevisions,
        MeasurementCorrSnap[] MeasurementCorrections,
        EventSnap[] Events,
        OpSnap[] Operations,
        AuditSnap[] Audits,
        CalcSnap[] Calculations,
        CalcMeasurementInputSnap[] CalculationMeasurementInputs,
        CalcUsageInputSnap[] CalculationUsageInputs
    );

    private sealed class MeasurementSpyWriter(
        IBrewActualResultWriter? inner,
        CommandError? failWith,
        Func<int> flushCountReader,
        Func<MeasurementDurableSnapshot?> tentativeReader
    ) : IBrewActualResultWriter
    {
        public int CallCount { get; private set; }
        public List<int> FlushCountAtEntry { get; } = [];
        public List<MeasurementDurableSnapshot?> TentativeAtEntry { get; } = [];

        public Task<CommandResult<BrewActualResultWriteReceipt>> StageAsync(
            BrewActualResultWriteContext context,
            CancellationToken cancellationToken = default
        )
        {
            this.CallCount++;
            this.FlushCountAtEntry.Add(flushCountReader());
            this.TentativeAtEntry.Add(tentativeReader());
            if (failWith is not null)
            {
                return Task.FromResult(
                    CommandResult<BrewActualResultWriteReceipt>.Failure(failWith)
                );
            }

            return inner!.StageAsync(context, cancellationToken);
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
