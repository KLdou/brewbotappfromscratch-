using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Commands;
using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Repositories;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewSessionBoilStepHistoricalPreviewTests
{
    private static readonly Guid ownerId = BrewSessionBoilStepTestData.OwnerId;
    private static readonly Guid sessionId = BrewSessionBoilStepTestData.SessionId;
    private static readonly Guid planId = BrewSessionBoilStepTestData.PlanId;
    private static readonly Guid planRevisionId = BrewSessionBoilStepTestData.PlanRevisionId;
    private static readonly Guid step1Id = BrewSessionBoilStepTestData.StepAId;
    private static readonly Guid step2Id = BrewSessionBoilStepTestData.StepBId;
    private static readonly DateTimeOffset baseNow = BrewSessionBoilStepTestData.BaseNow;

    [Theory]
    [InlineData("Set", true)]
    [InlineData("Set", false)]
    [InlineData("Clear", true)]
    [InlineData("Clear", false)]
    public async Task ChangeBoilStepAsync_rejects_legacy_live_preview_accepts_current_preview_replays_legacy_committed_and_rejects_forged_codes(
        string action,
        bool hasCurrentCalc
    )
    {
        Guid? prevCalcId = hasCurrentCalc
            ? Guid.Parse("55555555-5555-5555-5555-555555555501")
            : null;
        var targetStepId = action == "Set" ? step2Id : step1Id;
        var step1Snap = new BrewSessionBoilStepSnapshot(
            step1Id,
            1L,
            "Timed",
            "Boil 1",
            "Completed",
            baseNow.AddHours(-2),
            baseNow.AddHours(-1)
        );
        var step2Snap = new BrewSessionBoilStepSnapshot(
            step2Id,
            1L,
            "Timed",
            "Boil 2",
            "Completed",
            baseNow.AddHours(-2),
            baseNow.AddHours(-1)
        );
        var proposedSnap = action == "Set" ? step2Snap : null;

        // Independent exact legacy pre-auto-recalc consequence codes vs current codes
        var legacyCodes = new List<string>
        {
            action == "Clear" ? "BoilStepCleared" : "BoilStepReplaced",
        };
        if (prevCalcId.HasValue)
        {
            legacyCodes.Add("CurrentCalculationCleared");
        }

        legacyCodes.Add("BoilIntervalChangedAffectsHopAdditionsAndTinsethIbu");
        if (action == "Clear")
        {
            legacyCodes.Add("IbuUnavailableWithoutBoilStep");
        }

        var currentCodes = new List<string>
        {
            action == "Clear" ? "BoilStepCleared" : "BoilStepReplaced",
            prevCalcId.HasValue ? "CurrentCalculationReplaced" : "ActualResultCreated",
            "BoilIntervalChangedAffectsHopAdditionsAndTinsethIbu",
        };
        if (action == "Clear")
        {
            currentCodes.Add("IbuUnavailableWithoutBoilStep");
        }

        var issuedAt = baseNow;
        var expiresAt = baseNow.AddMinutes(30);
        var key = $"boil-hist-{action}-{hasCurrentCalc}";
        var baseCmd = new ChangeBrewSessionBoilStepCommand(
            key,
            sessionId,
            5L,
            action,
            targetStepId,
            1L,
            ConfirmedPreviewHash: null
        );

        var legacyHash = BrewSessionBoilStepHash.ComputePreviewHash(
            ownerId,
            baseCmd,
            5L,
            planId,
            planRevisionId,
            step1Snap,
            proposedSnap,
            prevCalcId,
            legacyCodes,
            issuedAt,
            expiresAt
        );
        var currentHash = BrewSessionBoilStepHash.ComputePreviewHash(
            ownerId,
            baseCmd,
            5L,
            planId,
            planRevisionId,
            step1Snap,
            proposedSnap,
            prevCalcId,
            currentCodes,
            issuedAt,
            expiresAt
        );
        Assert.NotEqual(legacyHash, currentHash);

        // 1. Live preview equals independently computed currentHash
        var liveSession = CreateSeededSession(version: 5L, boilStepId: step1Id, calcId: prevCalcId);
        var conf = new BrewSessionBoilStepTestData.TestBoilStepConfirmationContext();
        using var liveDb = BrewSessionBoilStepTestData.CreateDummyDbContext(baseNow);
        var liveRepo = CreateRepo(liveSession, liveDb, conf, baseNow);

        var preview = await liveRepo.ChangeBoilStepAsync(ownerId, Prepare(baseCmd));
        Assert.True(preview.IsSuccess && !preview.Value!.Committed);
        Assert.Equal(currentHash, preview.Value.Preview!.PreviewHash);

        // 2. Unexpired legacy preview hash is rejected in live confirmation with Conflict("ConfirmedPreviewHash")
        conf.Current = BrewSessionBoilStepTestData.CreateConfirmation(
            ownerId,
            key,
            sessionId,
            targetStepId,
            legacyHash,
            issuedAt,
            expiresAt,
            baseNow,
            callbackDigest: Enumerable.Repeat((byte)0x41, 32).ToArray()
        );
        var rejected = await liveRepo.ChangeBoilStepAsync(
            ownerId,
            Prepare(baseCmd with { ConfirmedPreviewHash = legacyHash })
        );
        Assert.False(rejected.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, rejected.Error?.Kind);
        Assert.Equal("ConfirmedPreviewHash", rejected.Error?.Field);
        Assert.Equal(0, liveSession.FlushCount);

        // 3. Current preview hash is accepted and commits
        conf.Current = conf.Current with
        {
            PreviewHash = currentHash,
            CallbackDigest = Enumerable.Repeat((byte)0x42, 32).ToArray(),
        };
        var committed = await liveRepo.ChangeBoilStepAsync(
            ownerId,
            Prepare(baseCmd with { ConfirmedPreviewHash = currentHash })
        );
        Assert.True(
            committed.IsSuccess && committed.Value!.Committed,
            $"Live commit failed: {committed.Error}"
        );
        Assert.Equal(6L, committed.Value.SessionConcurrencyVersion);

        // 4. Separate previously committed operation with exact legacy codes replays cleanly
        var replaySession = CreateSeededSession(
            version: 6L,
            boilStepId: action == "Set" ? step2Id : null,
            calcId: Guid.NewGuid()
        );
        var histOpId = Guid.NewGuid();
        var histCommittedAt = baseNow.AddMinutes(1);
        var histKey = $"boil-legacy-committed-{action}-{hasCurrentCalc}";
        var histCmd = baseCmd with { IdempotencyKey = histKey };
        var histLegacyHash = BrewSessionBoilStepHash.ComputePreviewHash(
            ownerId,
            histCmd,
            5L,
            planId,
            planRevisionId,
            step1Snap,
            proposedSnap,
            prevCalcId,
            legacyCodes,
            issuedAt,
            expiresAt
        );
        var histPrepared = Prepare(histCmd with { ConfirmedPreviewHash = histLegacyHash });

        replaySession.Operations.Add(
            new DomainOperationRow
            {
                Id = histOpId,
                UserId = ownerId,
                IdempotencyKey = histKey,
                Kind = "BrewSessionBoilStepChange",
                RequestHash = histPrepared.RequestHash,
                TargetSessionId = sessionId,
                Status = "Committed",
                CreatedAt = histCommittedAt,
                CommittedAt = histCommittedAt,
                ConfirmedPreviewHash = histLegacyHash,
                ConfirmedAt = baseNow,
                ConfirmationCallbackDigest = Enumerable.Repeat((byte)0x43, 32).ToArray(),
            }
        );
        var histResult = new BrewSessionBoilStepResult(
            sessionId,
            6L,
            action,
            targetStepId,
            step1Snap,
            proposedSnap,
            Committed: true,
            WasReplayed: false,
            OperationId: histOpId,
            CommittedAt: histCommittedAt,
            Preview: null
        );
        var auditDoc = BrewSessionBoilStepAuditSnapshots.CreateBoilStepAudit(
            histResult,
            5L,
            1L,
            planId,
            planRevisionId,
            prevCalcId,
            legacyCodes,
            issuedAt,
            expiresAt,
            histLegacyHash
        );
        replaySession.Audits.Add(
            new DomainAuditRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OperationId = histOpId,
                EntityKind = "BrewSession",
                EntityId = sessionId,
                Action = "BrewSessionBoilStepChange",
                Details = auditDoc,
                CreatedAt = histCommittedAt,
            }
        );

        using var replayDb = BrewSessionBoilStepTestData.CreateDummyDbContext(
            histCommittedAt.AddDays(10)
        );
        var replayRepo = CreateRepo(
            replaySession,
            replayDb,
            new UnavailableBrewSessionBoilStepConfirmationContext(),
            histCommittedAt.AddDays(10)
        );
        var replayed = await replayRepo.ChangeBoilStepAsync(ownerId, histPrepared);
        Assert.True(
            replayed.IsSuccess && replayed.Value!.WasReplayed,
            $"Legacy replay failed: {replayed.Error}"
        );
        Assert.Equal(histOpId, replayed.Value.OperationId);
        Assert.Equal(6L, replayed.Value.SessionConcurrencyVersion);
        Assert.Equal(0, replaySession.FlushCount);
        Assert.Equal(0, replaySession.CommitCount);
        Assert.Equal(1, replaySession.RollbackCount);

        // 5. Forging ONE code (even with coherently recomputed hash) MUST be rejected with InvalidData("IdempotencyKey")
        var forgedCodes = new List<string>(currentCodes)
        {
            [currentCodes.Count - 1] = "ForgedCode",
        };
        var forgedHash = BrewSessionBoilStepHash.ComputePreviewHash(
            ownerId,
            histCmd,
            5L,
            planId,
            planRevisionId,
            step1Snap,
            proposedSnap,
            prevCalcId,
            forgedCodes,
            issuedAt,
            expiresAt
        );
        var forgedPrepared = Prepare(histCmd with { ConfirmedPreviewHash = forgedHash });
        replaySession.Operations[0].RequestHash = forgedPrepared.RequestHash;
        replaySession.Operations[0].ConfirmedPreviewHash = forgedHash;
        replaySession.Audits[0].Details = BrewSessionBoilStepAuditSnapshots.CreateBoilStepAudit(
            histResult,
            5L,
            1L,
            planId,
            planRevisionId,
            prevCalcId,
            forgedCodes,
            issuedAt,
            expiresAt,
            forgedHash
        );
        var forgedRes = await replayRepo.ChangeBoilStepAsync(ownerId, forgedPrepared);
        Assert.False(forgedRes.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, forgedRes.Error?.Kind);
        Assert.Equal("IdempotencyKey", forgedRes.Error?.Field);
    }

    private static PreparedChangeBrewSessionBoilStep Prepare(
        ChangeBrewSessionBoilStepCommand cmd
    ) => new(cmd, BrewSessionBoilStepHash.ComputeChangeBoilStepHash(cmd));

    private static BrewSessionBoilStepTestSession CreateSeededSession(
        long version,
        Guid? boilStepId,
        Guid? calcId
    )
    {
        var session = new BrewSessionBoilStepTestSession();
        session.Plans.Add(
            new BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans.BrewPlanRow
            {
                Id = planId,
                UserId = ownerId,
                Name = "Boil Plan",
                Status = "Started",
                CurrentRevisionId = planRevisionId,
                FrozenRevisionId = planRevisionId,
                SchedulePrecision = "Date",
                CreatedAt = baseNow.AddDays(-5),
                UpdatedAt = baseNow.AddDays(-5),
                ConcurrencyVersion = 2L,
            }
        );
        session.PlanRevisions.Add(
            new BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans.BrewPlanRevisionRow
            {
                Id = planRevisionId,
                UserId = ownerId,
                BrewPlanId = planId,
                SourceRecipeVersionId = Guid.NewGuid(),
                RevisionNumber = 1,
                NameSnapshot = "Boil Plan",
                TargetVolumeMl = 20_000m,
                CreatedAt = baseNow.AddDays(-5),
            }
        );
        if (calcId.HasValue)
        {
            session.Calculations.Add(
                new BrewCalculationRow
                {
                    Id = calcId.Value,
                    UserId = ownerId,
                    BrewPlanId = planId,
                    PlanRevisionId = planRevisionId,
                    BrewSessionId = sessionId,
                    Scope = "ActualResult",
                    PlanVersion = 2L,
                    SessionVersion = version,
                    EngineVersion = "1.0.0",
                    EfficiencySource = "Unknown",
                    MissingInputCodes = [],
                    CreatedAt = baseNow.AddHours(-1),
                }
            );
        }

        session.Sessions.Add(
            BrewSessionBoilStepTestData.CreateSession(
                concurrencyVersion: version,
                boilStepId: boilStepId,
                currentCalculationId: calcId
            )
        );
        session.Steps.Add(
            BrewSessionBoilStepTestData.CreateStep(
                step1Id,
                nameSnapshot: "Boil 1",
                status: "Completed",
                concurrencyVersion: 1L,
                actualStartAt: baseNow.AddHours(-2),
                actualEndAt: baseNow.AddHours(-1)
            )
        );
        session.Steps.Add(
            BrewSessionBoilStepTestData.CreateStep(
                step2Id,
                nameSnapshot: "Boil 2",
                status: "Completed",
                concurrencyVersion: 1L,
                actualStartAt: baseNow.AddHours(-2),
                actualEndAt: baseNow.AddHours(-1)
            )
        );
        return session;
    }

    private static BrewSessionBoilStepWriteRepository CreateRepo(
        BrewSessionBoilStepTestSession session,
        BrewBotDbContext db,
        IBrewSessionBoilStepConfirmationContext confirmationContext,
        DateTimeOffset now
    )
    {
        var clock = new FixedTimeProvider(now);
        var uow = new EfUnitOfWork(session, clock);
        return new BrewSessionBoilStepWriteRepository(
            uow,
            db,
            confirmationContext,
            BrewSessionBoilStepTestData.CreateRealAutoRecalculator(uow, db),
            clock
        );
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
