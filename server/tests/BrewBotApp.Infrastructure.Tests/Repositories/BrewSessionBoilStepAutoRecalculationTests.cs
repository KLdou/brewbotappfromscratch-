using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.BrewingCalculations.Measurements;
using BrewBotApp.BrewingCalculations.Recipes;
using BrewBotApp.BrewingCalculations.Units;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewSessionBoilStepAutoRecalculationTests
{
    private static readonly Guid ownerId = BrewSessionBoilStepTestData.OwnerId;
    private static readonly Guid sessionId = BrewSessionBoilStepTestData.SessionId;
    private static readonly Guid planId = BrewSessionBoilStepTestData.PlanId;
    private static readonly Guid planRevisionId = BrewSessionBoilStepTestData.PlanRevisionId;
    private static readonly DateTimeOffset baseNow = BrewSessionBoilStepTestData.BaseNow;

    [Fact]
    public async Task ChangeBoilStepAsync_set_replace_and_clear_atomically_recalculate_ActualResult_preserve_history_and_support_replay()
    {
        var session = CreateStandardSession();
        var confirmation = new BrewSessionBoilStepTestData.TestBoilStepConfirmationContext();
        var repo = CreateRepo(session, confirmation);

        var stepAStart = baseNow.AddHours(-3);
        var stepAEnd = baseNow.AddHours(-2);
        var stepBStart = baseNow.AddHours(-2);
        var stepBEnd = baseNow.AddHours(-2).AddMinutes(30);

        session.Steps.Add(
            BrewSessionBoilStepTestData.CreateStep(
                BrewSessionBoilStepTestData.StepAId,
                kind: "Timed",
                nameSnapshot: "Boil A",
                status: "Completed",
                concurrencyVersion: 2L,
                actualStartAt: stepAStart,
                actualEndAt: stepAEnd
            )
        );
        session.Steps.Add(
            BrewSessionBoilStepTestData.CreateStep(
                BrewSessionBoilStepTestData.StepBId,
                kind: "Timed",
                nameSnapshot: "Boil B",
                status: "Completed",
                concurrencyVersion: 3L,
                actualStartAt: stepBStart,
                actualEndAt: stepBEnd
            )
        );

        // 1. First Set (Completed 60m step A) -> new ActualResult with 41.52 IBU & step A snapshot, single version advance
        var setACmd = BrewSessionBoilStepTestData.PrepareChange(
            "boil-auto-set-a",
            sessionId,
            4L,
            "Set",
            BrewSessionBoilStepTestData.StepAId,
            2L
        );
        var setA = await repo.ChangeBoilStepAsync(ownerId, setACmd);

        Assert.True(setA.IsSuccess && setA.Value!.Committed);
        Assert.Equal(5L, setA.Value.SessionConcurrencyVersion);
        Assert.Equal(5L, session.Sessions[0].ConcurrencyVersion);
        var calc1Id = session.Sessions[0].CurrentCalculationId!.Value;
        var calc1 = Assert.Single(session.Calculations);
        Assert.Equal(calc1Id, calc1.Id);
        Assert.Equal("ActualResult", calc1.Scope);
        Assert.Equal(5L, calc1.SessionVersion);
        Assert.Equal(41.52m, calc1.Ibu);
        Assert.Equal(5.32m, calc1.AbvPercent);
        Assert.Equal(BrewSessionBoilStepTestData.StepAId, calc1.BoilStepId);
        Assert.Equal(2L, calc1.BoilStepVersion);
        Assert.Equal("Completed", calc1.BoilStepStatus);
        Assert.Equal(stepAStart, calc1.BoilStartedAt);
        Assert.Equal(stepAEnd, calc1.BoilEndedAt);

        // 2. Replace A -> B (confirmed) -> new ActualResult with step B snapshot, history preserved
        var prevB = await repo.ChangeBoilStepAsync(
            ownerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "boil-auto-rep-b",
                sessionId,
                5L,
                "Set",
                BrewSessionBoilStepTestData.StepBId,
                3L
            )
        );
        Assert.True(prevB.IsSuccess && !prevB.Value!.Committed);
        confirmation.Current = BrewSessionBoilStepTestData.CreateConfirmation(
            ownerId,
            "boil-auto-rep-b",
            sessionId,
            BrewSessionBoilStepTestData.StepBId,
            prevB.Value.Preview!.PreviewHash,
            prevB.Value.Preview.IssuedAtUtc,
            prevB.Value.Preview.ExpiresAtUtc,
            baseNow,
            callbackDigest: Enumerable.Repeat((byte)0x51, 32).ToArray()
        );
        var replaceB = await repo.ChangeBoilStepAsync(
            ownerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "boil-auto-rep-b",
                sessionId,
                5L,
                "Set",
                BrewSessionBoilStepTestData.StepBId,
                3L,
                prevB.Value.Preview.PreviewHash
            )
        );

        Assert.True(replaceB.IsSuccess && replaceB.Value!.Committed);
        Assert.Equal(6L, session.Sessions[0].ConcurrencyVersion);
        Assert.Equal(2, session.Calculations.Count);
        var calc2Id = session.Sessions[0].CurrentCalculationId!.Value;
        Assert.NotEqual(calc1Id, calc2Id);
        var calc2 = session.Calculations.Single(c => c.Id == calc2Id);
        Assert.Equal(BrewSessionBoilStepTestData.StepBId, calc2.BoilStepId);
        Assert.Equal(3L, calc2.BoilStepVersion);
        Assert.Equal("Completed", calc2.BoilStepStatus);
        Assert.Equal(stepBStart, calc2.BoilStartedAt);
        Assert.Equal(stepBEnd, calc2.BoilEndedAt);

        // 3. Clear (confirmed) -> new ActualResult with BoilStepId = null, Ibu = null, BOIL_STEP_MISSING, ABV preserved
        confirmation.Current = null;
        var prevClear = await repo.ChangeBoilStepAsync(
            ownerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "boil-auto-clr",
                sessionId,
                6L,
                "Clear",
                BrewSessionBoilStepTestData.StepBId,
                3L
            )
        );
        Assert.True(prevClear.IsSuccess && !prevClear.Value!.Committed);
        confirmation.Current = BrewSessionBoilStepTestData.CreateConfirmation(
            ownerId,
            "boil-auto-clr",
            sessionId,
            BrewSessionBoilStepTestData.StepBId,
            prevClear.Value.Preview!.PreviewHash,
            prevClear.Value.Preview.IssuedAtUtc,
            prevClear.Value.Preview.ExpiresAtUtc,
            baseNow,
            callbackDigest: Enumerable.Repeat((byte)0x52, 32).ToArray()
        );
        var cleared = await repo.ChangeBoilStepAsync(
            ownerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "boil-auto-clr",
                sessionId,
                6L,
                "Clear",
                BrewSessionBoilStepTestData.StepBId,
                3L,
                prevClear.Value.Preview.PreviewHash
            )
        );

        Assert.True(cleared.IsSuccess && cleared.Value!.Committed);
        Assert.Equal(7L, session.Sessions[0].ConcurrencyVersion);
        Assert.Equal(3, session.Calculations.Count);
        var calc3Id = session.Sessions[0].CurrentCalculationId!.Value;
        var calc3 = session.Calculations.Single(c => c.Id == calc3Id);
        Assert.Null(calc3.BoilStepId);
        Assert.Null(calc3.Ibu);
        Assert.Contains("BOIL_STEP_MISSING", calc3.MissingInputCodes);
        Assert.Equal(5.32m, calc3.AbvPercent);

        // 4. Replay of first Set A works after subsequent changes without creating calculations
        confirmation.Current = null;
        var commitsBeforeReplay = session.CommitCount;
        var replaySetA = await repo.ChangeBoilStepAsync(ownerId, setACmd);
        Assert.True(replaySetA.IsSuccess && replaySetA.Value!.WasReplayed);
        Assert.Equal(setA.Value.OperationId, replaySetA.Value.OperationId);
        Assert.Equal(3, session.Calculations.Count);
        Assert.Equal(commitsBeforeReplay, session.CommitCount);
    }

    [Fact]
    public async Task StageAsync_failure_inside_ChangeBoilStepAsync_rolls_back_entire_transaction()
    {
        var session = CreateStandardSession();
        session.Steps.Add(
            BrewSessionBoilStepTestData.CreateStep(
                BrewSessionBoilStepTestData.StepAId,
                kind: "Timed",
                status: "Completed",
                concurrencyVersion: 2L,
                actualStartAt: baseNow.AddHours(-3),
                actualEndAt: baseNow.AddHours(-2)
            )
        );
        var failure = new CommandError(CommandFailureKind.InvalidData, "BrewPlanId");
        var failingRecalculator = new BrewActualResultAutoRecalculator(
            new EfUnitOfWork(
                new BrewActualResultCommandTestSession(),
                new BrewSessionBoilStepTestData.FixedTimeProvider(baseNow)
            ),
            BrewSessionBoilStepTestData.CreateDummyDbContext(baseNow),
            new FailingWriter(failure)
        );

        var repo = CreateRepo(
            session,
            new UnavailableBrewSessionBoilStepConfirmationContext(),
            recalcOverride: failingRecalculator
        );
        var res = await repo.ChangeBoilStepAsync(
            ownerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "boil-auto-fail",
                sessionId,
                4L,
                "Set",
                BrewSessionBoilStepTestData.StepAId,
                2L
            )
        );

        Assert.False(res.IsSuccess);
        Assert.Equal(failure, res.Error);
        Assert.Equal(0, session.CommitCount);
        Assert.Equal(1, session.RollbackCount);
        var audit = Assert.Single(session.Audits);
        Assert.Throws<ObjectDisposedException>(() => audit.Details!.RootElement.GetRawText());
    }

    private static BrewActualResultCommandTestSession CreateStandardSession()
    {
        var session = new BrewActualResultCommandTestSession();
        session.Plans.Add(
            new BrewPlanRow
            {
                Id = planId,
                UserId = ownerId,
                SourceRecipeVersionId = Guid.NewGuid(),
                SourceRecipeName = "Boil Recalc Recipe",
                SchedulePrecision = "Date",
                CurrentRevisionId = planRevisionId,
                FrozenRevisionId = planRevisionId,
                Name = "Boil Recalc Plan",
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
                NameSnapshot = "Boil Recalc Plan",
                TargetVolumeMl = 20_000m,
                CreatedAt = baseNow.AddDays(-5),
            }
        );
        session.Sessions.Add(
            BrewSessionBoilStepTestData.CreateSession(
                status: "Fermenting",
                concurrencyVersion: 4L,
                boilStepId: null,
                currentCalculationId: null
            )
        );

        SeedSelectedDensity(session, "OG", "PostBoil", "BeforeAlcohol", 1.050m);
        SeedSelectedDensity(session, "FG", "Fermentation", "AlcoholPresent", 1.010m);
        SeedSelectedDensity(session, "PreBoilGravity", "PreBoil", "BeforeAlcohol", 1.050m);
        SeedSelectedPostBoilVolume(session, 20m);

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

    private static void SeedSelectedDensity(
        BrewActualResultCommandTestSession session,
        string role,
        string stage,
        string context,
        decimal sg
    )
    {
        var mId = Guid.NewGuid();
        var rId = Guid.NewGuid();
        session.Measurements.Add(
            new BrewMeasurementRow
            {
                Id = mId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                Kind = "Density",
                CurrentRevisionId = rId,
                CreatedAt = baseNow.AddHours(-2),
                UpdatedAt = baseNow.AddHours(-2),
                ConcurrencyVersion = 1L,
            }
        );
        session.MeasurementRevisions.Add(
            new MeasurementRevisionRow
            {
                Id = rId,
                UserId = ownerId,
                MeasurementId = mId,
                BrewSessionId = sessionId,
                RevisionNumber = 1,
                OperationId = Guid.NewGuid(),
                RawValue = sg,
                RawUnit = "SG",
                Stage = stage,
                Method = "Hydrometer",
                TemperatureC = 20m,
                CalibrationTemperatureC = 20m,
                ObservedOn = DateOnly.FromDateTime(baseNow.UtcDateTime),
                ObservedTimeZone = "UTC",
                TimePrecision = "Date",
                FermentationContext = context,
                IsVoid = false,
                CreatedAt = baseNow.AddHours(-2),
            }
        );
        session.Selections.Add(
            new BrewMeasurementSelectionRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                Role = role,
                MeasurementId = mId,
                OperationId = Guid.NewGuid(),
                CreatedAt = baseNow.AddHours(-2),
                UpdatedAt = baseNow.AddHours(-2),
                ConcurrencyVersion = 1L,
            }
        );
    }

    private static void SeedSelectedPostBoilVolume(
        BrewActualResultCommandTestSession session,
        decimal liters
    )
    {
        var mId = Guid.NewGuid();
        var rId = Guid.NewGuid();
        session.Measurements.Add(
            new BrewMeasurementRow
            {
                Id = mId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                Kind = "Volume",
                CurrentRevisionId = rId,
                CreatedAt = baseNow.AddHours(-2),
                UpdatedAt = baseNow.AddHours(-2),
                ConcurrencyVersion = 1L,
            }
        );
        session.MeasurementRevisions.Add(
            new MeasurementRevisionRow
            {
                Id = rId,
                UserId = ownerId,
                MeasurementId = mId,
                BrewSessionId = sessionId,
                RevisionNumber = 1,
                OperationId = Guid.NewGuid(),
                RawValue = liters,
                RawUnit = "L",
                Stage = "PostBoil",
                Method = "Volumetric",
                ObservedOn = DateOnly.FromDateTime(baseNow.UtcDateTime),
                ObservedTimeZone = "UTC",
                TimePrecision = "Date",
                FermentationContext = "Unknown",
                IsVoid = false,
                CreatedAt = baseNow.AddHours(-2),
            }
        );
        session.Selections.Add(
            new BrewMeasurementSelectionRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                Role = "PostBoilVolume",
                MeasurementId = mId,
                OperationId = Guid.NewGuid(),
                CreatedAt = baseNow.AddHours(-2),
                UpdatedAt = baseNow.AddHours(-2),
                ConcurrencyVersion = 1L,
            }
        );
    }

    private static BrewSessionBoilStepWriteRepository CreateRepo(
        BrewActualResultCommandTestSession session,
        IBrewSessionBoilStepConfirmationContext confirmation,
        IBrewActualResultAutoRecalculator? recalcOverride = null
    )
    {
        var clock = new BrewSessionBoilStepTestData.FixedTimeProvider(baseNow);
        var uow = new EfUnitOfWork(session, clock);
        var db = BrewSessionBoilStepTestData.CreateDummyDbContext(baseNow);
        var writer = new BrewActualResultWriter(
            uow,
            new BrewActualResultCalculator(
                new BrewMeasurementCorrectionService(
                    new MeasurementCorrectionCalculator(),
                    new UnitConversionCalculator()
                ),
                new MeasurementCorrectionCalculator(),
                new BrewRecipeAndBatchCalculator()
            )
        );
        var recalc = recalcOverride ?? new BrewActualResultAutoRecalculator(uow, db, writer);
        return new BrewSessionBoilStepWriteRepository(uow, db, confirmation, recalc, clock);
    }

    private sealed class FailingWriter(CommandError error) : IBrewActualResultWriter
    {
        public Task<CommandResult<BrewActualResultWriteReceipt>> StageAsync(
            BrewActualResultWriteContext context,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(CommandResult<BrewActualResultWriteReceipt>.Failure(error));
    }
}
