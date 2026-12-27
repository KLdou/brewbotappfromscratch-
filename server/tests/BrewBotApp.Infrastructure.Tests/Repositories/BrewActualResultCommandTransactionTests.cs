using System.Reflection;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using static BrewBotApp.Infrastructure.Tests.Repositories.BrewActualResultCommandTestData;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewActualResultCommandTransactionTests
{
    [Fact]
    public async Task RecalculateAsync_with_EfUnitOfWork_enforces_dirty_guard_targeted_detachment_3phase_flush_failures_and_non_poisoning_replay()
    {
        // 1. Dirty ChangeTracker guard throws InvalidOperationException before transaction
        {
            var session = new BrewActualResultCommandTestSession();
            var db = CreateDummyDbContext(BaseNow);
            db.Attach(MakeSession()).State = EntityState.Modified;
            var repo = CreateRepo(session, dbOverride: db);

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                repo.RecalculateAsync(OwnerId, PrepareRecalculate("tx-dirty", SessionId, 4L))
            );
            Assert.Equal(0, session.FlushCount);
        }

        // 2. Targeted detachment of stale Unchanged BrewSessionRow + strict 3-phase flush ordering
        {
            var previousCalcId = DeterministicGuid("prev-calc");
            var session = new BrewActualResultCommandTestSession();
            var trackedSessionRow = MakeSession(
                status: "Fermenting",
                concurrencyVersion: 4L,
                boilStepId: BoilStepId,
                currentCalculationId: previousCalcId
            );
            session.Sessions.Add(trackedSessionRow);
            SeedStandardBrewFacts(session);
            session.Calculations.Add(
                new BrewCalculationRow
                {
                    Id = previousCalcId,
                    UserId = OwnerId,
                    BrewPlanId = PlanId,
                    PlanRevisionId = PlanRevisionId,
                    BrewSessionId = SessionId,
                    Scope = "ActualForecast",
                    PlanVersion = PlanConcurrencyVersion,
                    SessionVersion = 4L,
                    EngineVersion = "1.0.0",
                    EfficiencySource = "Unknown",
                    MissingInputCodes = [],
                    CreatedAt = BaseNow.AddMinutes(-10),
                }
            );

            var db = CreateDummyDbContext(BaseNow);
            var staleTracked = MakeSession(concurrencyVersion: 1L, currentCalculationId: null);
            db.Attach(staleTracked);
            var unrelatedTracked = MakeSession(id: OtherSessionId, concurrencyVersion: 99L);
            db.Attach(unrelatedTracked);

            var phaseObservations = new List<(int Phase, long Version, Guid? CalcId, int Calcs)>();
            session.OnFlush = flushNum =>
            {
                phaseObservations.Add(
                    (
                        flushNum,
                        trackedSessionRow.ConcurrencyVersion,
                        trackedSessionRow.CurrentCalculationId,
                        session.Calculations.Count(c => c.Id != previousCalcId)
                    )
                );
            };

            var repo = CreateRepo(session, dbOverride: db);
            var res = await repo.RecalculateAsync(
                OwnerId,
                PrepareRecalculate("tx-3phase", SessionId, 4L)
            );

            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            Assert.Equal(EntityState.Detached, db.Entry(staleTracked).State);
            Assert.Equal(EntityState.Unchanged, db.Entry(unrelatedTracked).State);

            Assert.Equal(4, phaseObservations.Count);
            // Phase 1: version advanced to 5, CurrentCalculationId still previousCalcId, 0 new calcs
            Assert.Equal((1, 5L, (Guid?)previousCalcId, 0), phaseObservations[0]);
            // Phase 2: new calc flushed, CurrentCalculationId still previousCalcId
            Assert.Equal((2, 5L, (Guid?)previousCalcId, 1), phaseObservations[1]);
            // Phase 3: CurrentCalculationId updated to new CalcId, version STILL 5 (single advance!)
            Assert.Equal((3, 5L, (Guid?)res.Value!.CalculationId, 1), phaseObservations[2]);
            // CommitAsync safety flush preserves exact Phase 3 state without extra version advance
            Assert.Equal((4, 5L, (Guid?)res.Value!.CalculationId, 1), phaseObservations[3]);

            // Replay on same UoW does not poison UoW
            var uowField = typeof(BrewActualResultWriteRepository).GetField(
                "unitOfWork",
                BindingFlags.Instance | BindingFlags.NonPublic
            );
            var uow = (EfUnitOfWork)uowField!.GetValue(repo)!;
            var replay = await repo.RecalculateAsync(
                OwnerId,
                PrepareRecalculate("tx-3phase", SessionId, 4L)
            );
            Assert.True(replay.IsSuccess);
            Assert.True(replay.Value!.WasReplayed);
            await uow.SaveChangesAsync();
            Assert.Equal(5, session.FlushCount);
        }

        // 3. DbUpdateConcurrencyException at Phase 1 / Phase 2 -> Conflict(ExpectedSessionConcurrencyVersion), disposes audit.Details
        foreach (var failPhase in new[] { 1, 2 })
        {
            var session = new BrewActualResultCommandTestSession
            {
                FlushFailureAt = failPhase,
                FlushFailure = new DbUpdateConcurrencyException("race"),
            };
            session.Sessions.Add(
                MakeSession(status: "Fermenting", concurrencyVersion: 4L, boilStepId: BoilStepId)
            );
            SeedStandardBrewFacts(session);
            var repo = CreateRepo(session);

            var res = await repo.RecalculateAsync(
                OwnerId,
                PrepareRecalculate($"tx-race-{failPhase}", SessionId, 4L)
            );

            Assert.Equal(CommandFailureKind.Conflict, res.Error?.Kind);
            Assert.Equal("ExpectedSessionConcurrencyVersion", res.Error?.Field);
            Assert.Equal(1, session.RollbackCount);
            Assert.Equal(0, session.CommitCount);
            if (failPhase == 2)
            {
                var audit = Assert.Single(session.Audits, a => a.EntityKind == "BrewCalculation");
                Assert.Throws<ObjectDisposedException>(() =>
                    audit.Details!.RootElement.GetRawText()
                );
            }
        }

        // 4. uq_domain_operation_idempotency at Phase 2 -> Conflict(IdempotencyKey), disposes audit.Details; unrelated DbUpdateException -> rethrown
        {
            var session = new BrewActualResultCommandTestSession
            {
                FlushFailureAt = 2,
                FlushFailure = new DbUpdateException(
                    "dup",
                    CreatePostgresException("23505", "uq_domain_operation_idempotency")
                ),
            };
            session.Sessions.Add(
                MakeSession(status: "Fermenting", concurrencyVersion: 4L, boilStepId: BoilStepId)
            );
            SeedStandardBrewFacts(session);
            var repo = CreateRepo(session);

            var res = await repo.RecalculateAsync(
                OwnerId,
                PrepareRecalculate("tx-dup", SessionId, 4L)
            );
            Assert.Equal(CommandFailureKind.Conflict, res.Error?.Kind);
            Assert.Equal("IdempotencyKey", res.Error?.Field);
            Assert.Equal(1, session.RollbackCount);
            Assert.Equal(0, session.CommitCount);
            var audit = Assert.Single(session.Audits, a => a.EntityKind == "BrewCalculation");
            Assert.Throws<ObjectDisposedException>(() => audit.Details!.RootElement.GetRawText());

            var unrelatedSession = new BrewActualResultCommandTestSession
            {
                FlushFailureAt = 2,
                FlushFailure = new DbUpdateException(
                    "other",
                    CreatePostgresException("23505", "fk_other_constraint")
                ),
            };
            unrelatedSession.Sessions.Add(
                MakeSession(status: "Fermenting", concurrencyVersion: 4L, boilStepId: BoilStepId)
            );
            SeedStandardBrewFacts(unrelatedSession);
            var unrelatedRepo = CreateRepo(unrelatedSession);

            await Assert.ThrowsAsync<DbUpdateException>(() =>
                unrelatedRepo.RecalculateAsync(
                    OwnerId,
                    PrepareRecalculate("tx-other", SessionId, 4L)
                )
            );
            Assert.Equal(1, unrelatedSession.RollbackCount);
            var unrelatedAudit = Assert.Single(
                unrelatedSession.Audits,
                a => a.EntityKind == "BrewCalculation"
            );
            Assert.Throws<ObjectDisposedException>(() =>
                unrelatedAudit.Details!.RootElement.GetRawText()
            );
        }
    }

    [Fact]
    public async Task RecalculateAsync_cancels_cleanly_and_real_BrewBotDbContext_advances_version_once_in_phase1_and_suppresses_in_phase3()
    {
        // Cancellation during flush rolls back and disposes audit.Details
        {
            var session = new BrewActualResultCommandTestSession();
            session.Sessions.Add(
                MakeSession(status: "Fermenting", concurrencyVersion: 4L, boilStepId: BoilStepId)
            );
            SeedStandardBrewFacts(session);
            using var cts = new CancellationTokenSource();
            session.OnFlush = flushNum =>
            {
                if (flushNum == 2)
                {
                    cts.Cancel();
                }
            };
            var repo = CreateRepo(session);

            await Assert.ThrowsAsync<OperationCanceledException>(() =>
                repo.RecalculateAsync(
                    OwnerId,
                    PrepareRecalculate("tx-cancel", SessionId, 4L),
                    cts.Token
                )
            );
            Assert.Equal(1, session.RollbackCount);
            Assert.Equal(0, session.CommitCount);
            var audit = Assert.Single(session.Audits, a => a.EntityKind == "BrewCalculation");
            Assert.Throws<ObjectDisposedException>(() => audit.Details!.RootElement.GetRawText());
        }

        // Real BrewBotDbContext: Phase 1 advances ConcurrencyVersion once even when UpdatedAt == now; Phase 3 suppresses version advance
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=model_only;Username=unused")
            .AddInterceptors(new StopBeforeDatabaseInterceptor())
            .Options;
        using var db = new BrewBotDbContext(options, new FixedTimeProvider(BaseNow));
        var trackedSession = MakeSession(
            concurrencyVersion: 7L,
            currentCalculationId: null,
            updatedAt: BaseNow
        );
        db.Attach(trackedSession);

        // Phase 1 simulation
        trackedSession.UpdatedAt = BaseNow;
        db.Entry(trackedSession).Property(x => x.UpdatedAt).IsModified = true;
        await Assert.ThrowsAsync<StopBeforeDatabaseException>(() => db.SaveChangesAsync());
        Assert.Equal(8L, trackedSession.ConcurrencyVersion);

        // Simulate EF accepting Phase 1 changes so OriginalValue becomes 8L
        db.ChangeTracker.AcceptAllChanges();

        // Phase 3 simulation under SuppressConcurrencyVersionAdvance()
        trackedSession.CurrentCalculationId = DeterministicGuid("new-calc");
        using (db.SuppressConcurrencyVersionAdvance())
        {
            await Assert.ThrowsAsync<StopBeforeDatabaseException>(() => db.SaveChangesAsync());
        }

        Assert.Equal(8L, trackedSession.ConcurrencyVersion);
    }

    [Fact]
    public async Task RecalculateAsync_with_disabled_AutoDetectChanges_rejects_clean_tracker_before_transaction_and_succeeds_after_reenable()
    {
        var previousCalcId = DeterministicGuid("autodetect-prev-calc");
        var beginCount = 0;
        var session = new BrewActualResultCommandTestSession { OnBegin = () => beginCount++ };
        session.Sessions.Add(
            MakeSession(
                status: "Fermenting",
                concurrencyVersion: 4L,
                boilStepId: BoilStepId,
                currentCalculationId: previousCalcId
            )
        );
        SeedStandardBrewFacts(session);
        session.Calculations.Add(
            new BrewCalculationRow
            {
                Id = previousCalcId,
                UserId = OwnerId,
                BrewPlanId = PlanId,
                PlanRevisionId = PlanRevisionId,
                BrewSessionId = SessionId,
                Scope = "ActualForecast",
                PlanVersion = PlanConcurrencyVersion,
                SessionVersion = 4L,
                EngineVersion = "1.0.0",
                EfficiencySource = "Unknown",
                MissingInputCodes = [],
                CreatedAt = BaseNow.AddMinutes(-10),
            }
        );

        using var db = CreateDummyDbContext(BaseNow);
        var unrelatedSession = MakeSession(id: OtherSessionId, concurrencyVersion: 99L);
        db.Attach(unrelatedSession);
        Assert.False(db.ChangeTracker.HasChanges());
        Assert.Single(db.ChangeTracker.Entries());

        var repo = CreateRepo(session, dbOverride: db);
        var cmd = PrepareRecalculate("tx-recalc-autodetect", SessionId, 4L);

        db.ChangeTracker.AutoDetectChangesEnabled = false;
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repo.RecalculateAsync(OwnerId, cmd)
        );
        Assert.Contains("AutoDetectChangesEnabled", ex.Message, StringComparison.Ordinal);
        Assert.False(db.ChangeTracker.AutoDetectChangesEnabled);
        Assert.Equal(0, beginCount);
        Assert.Equal(0, session.FlushCount);
        Assert.Equal(0, session.CommitCount);
        Assert.Equal(0, session.RollbackCount);
        Assert.Equal(4L, session.Sessions[0].ConcurrencyVersion);
        Assert.Equal(previousCalcId, session.Sessions[0].CurrentCalculationId);
        Assert.Empty(session.Operations);
        Assert.Empty(session.Audits);
        Assert.Empty(session.Events);
        var baselineCalc = Assert.Single(session.Calculations);
        Assert.Equal(previousCalcId, baselineCalc.Id);
        Assert.Empty(session.CalculationMeasurementInputs);
        Assert.Empty(session.CalculationUsageInputs);

        var entryAfterReject = Assert.Single(db.ChangeTracker.Entries());
        Assert.Same(unrelatedSession, entryAfterReject.Entity);
        Assert.Equal(EntityState.Unchanged, entryAfterReject.State);
        Assert.False(db.ChangeTracker.HasChanges());

        db.ChangeTracker.AutoDetectChangesEnabled = true;
        var retry = await repo.RecalculateAsync(OwnerId, cmd);
        Assert.True(retry.IsSuccess, $"Unexpected retry error: {retry.Error}");
        Assert.Equal(1, beginCount);
        Assert.Equal(1, session.CommitCount);
        Assert.Equal(0, session.RollbackCount);
        Assert.Equal(5L, session.Sessions[0].ConcurrencyVersion);
        Assert.NotNull(session.Sessions[0].CurrentCalculationId);
        var newCalcId = session.Sessions[0].CurrentCalculationId!.Value;
        Assert.NotEqual(previousCalcId, newCalcId);
        Assert.Equal(2, session.Calculations.Count);
        Assert.Contains(
            session.Calculations,
            c => c.Id == previousCalcId && c.Scope == "ActualForecast"
        );
        var newCalc = session.Calculations.Single(c => c.Id == newCalcId);
        Assert.Equal("ActualResult", newCalc.Scope);
        Assert.Equal(5L, newCalc.SessionVersion);
        Assert.Single(session.Operations);
        Assert.Single(session.Audits, a => a.EntityKind == "BrewCalculation");
        Assert.Single(session.Events);
        Assert.NotEmpty(session.CalculationMeasurementInputs);

        var entryAfterRetry = Assert.Single(db.ChangeTracker.Entries());
        Assert.Same(unrelatedSession, entryAfterRetry.Entity);
        Assert.Equal(EntityState.Unchanged, entryAfterRetry.State);
    }

    private static PostgresException CreatePostgresException(string sqlState, string constraintName)
    {
        var ctor = typeof(PostgresException).GetConstructor(
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
            binder: null,
            types:
            [
                typeof(string),
                typeof(string),
                typeof(string),
                typeof(string),
                typeof(string),
                typeof(string),
                typeof(string),
                typeof(string),
                typeof(string),
                typeof(string),
                typeof(string),
                typeof(string),
                typeof(string),
                typeof(string),
                typeof(string),
                typeof(string),
                typeof(string),
            ],
            modifiers: null
        );
        if (ctor is not null)
        {
            return (PostgresException)
                ctor.Invoke([
                    "ERROR",
                    "ERROR",
                    sqlState,
                    "err",
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    "brew",
                    "domain_operation",
                    null,
                    null,
                    constraintName,
                    null,
                ]);
        }

        return new PostgresException(
            "err",
            "ERROR",
            "ERROR",
            sqlState,
            constraintName: constraintName
        );
    }

    private sealed class StopBeforeDatabaseInterceptor : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        ) => throw new StopBeforeDatabaseException();
    }

    private sealed class StopBeforeDatabaseException : Exception { }
}
