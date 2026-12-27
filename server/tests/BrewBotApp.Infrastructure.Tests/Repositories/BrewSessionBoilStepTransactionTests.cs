using System.Reflection;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewSessionBoilStepTransactionTests
{
    [Fact]
    public async Task ChangeBoilStepAsync_with_EfUnitOfWork_handles_dirty_guard_cancellation_concurrency_idempotency_unique_unrelated_error_and_same_scope_preview_confirm_replay()
    {
        // 1. Dirty ChangeTracker guard throws InvalidOperationException before transaction
        {
            var session = new BrewSessionBoilStepTestSession();
            var db = BrewSessionBoilStepTestData.CreateDummyDbContext(
                BrewSessionBoilStepTestData.BaseNow
            );
            db.Attach(BrewSessionBoilStepTestData.CreateSession()).State = EntityState.Modified;
            var txUow = new EfUnitOfWork(
                session,
                new BrewSessionBoilStepTestData.FixedTimeProvider(
                    BrewSessionBoilStepTestData.BaseNow
                )
            );
            var repo = new BrewSessionBoilStepWriteRepository(
                txUow,
                db,
                new UnavailableBrewSessionBoilStepConfirmationContext(),
                BrewSessionBoilStepTestData.CreateRealAutoRecalculator(txUow, db),
                new BrewSessionBoilStepTestData.FixedTimeProvider(
                    BrewSessionBoilStepTestData.BaseNow
                )
            );
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                repo.ChangeBoilStepAsync(
                    BrewSessionBoilStepTestData.OwnerId,
                    BrewSessionBoilStepTestData.PrepareChange(
                        "tx-dirty",
                        BrewSessionBoilStepTestData.SessionId,
                        4L,
                        "Set",
                        BrewSessionBoilStepTestData.StepAId,
                        2L
                    )
                )
            );
        }

        // 2. DbUpdateConcurrencyException on flush -> Conflict(ExpectedSessionConcurrencyVersion), rollback, 0 commits
        {
            var session = new BrewSessionBoilStepTestSession
            {
                FlushFailureAt = 1,
                FlushFailure = new DbUpdateConcurrencyException("boil race"),
            };
            session.Sessions.Add(BrewSessionBoilStepTestData.CreateSession(concurrencyVersion: 4L));
            session.Steps.Add(
                BrewSessionBoilStepTestData.CreateStep(
                    BrewSessionBoilStepTestData.StepAId,
                    concurrencyVersion: 2L
                )
            );
            var txUow = new EfUnitOfWork(
                session,
                new BrewSessionBoilStepTestData.FixedTimeProvider(
                    BrewSessionBoilStepTestData.BaseNow
                )
            );
            var txDb = BrewSessionBoilStepTestData.CreateDummyDbContext(
                BrewSessionBoilStepTestData.BaseNow
            );
            var repo = new BrewSessionBoilStepWriteRepository(
                txUow,
                txDb,
                new UnavailableBrewSessionBoilStepConfirmationContext(),
                BrewSessionBoilStepTestData.CreateRealAutoRecalculator(txUow, txDb),
                new BrewSessionBoilStepTestData.FixedTimeProvider(
                    BrewSessionBoilStepTestData.BaseNow
                )
            );
            var res = await repo.ChangeBoilStepAsync(
                BrewSessionBoilStepTestData.OwnerId,
                BrewSessionBoilStepTestData.PrepareChange(
                    "tx-race",
                    BrewSessionBoilStepTestData.SessionId,
                    4L,
                    "Set",
                    BrewSessionBoilStepTestData.StepAId,
                    2L
                )
            );
            Assert.Equal(CommandFailureKind.Conflict, res.Error?.Kind);
            Assert.Equal("ExpectedSessionConcurrencyVersion", res.Error?.Field);
            Assert.Equal(1, session.RollbackCount);
            Assert.Equal(0, session.CommitCount);
        }

        // 3. uq_domain_operation_idempotency UniqueViolation -> Conflict(IdempotencyKey); unrelated constraint -> not hidden
        {
            var session = new BrewSessionBoilStepTestSession
            {
                FlushFailureAt = 1,
                FlushFailure = new DbUpdateException(
                    "dup key",
                    CreatePostgresException("23505", "uq_domain_operation_idempotency")
                ),
            };
            session.Sessions.Add(BrewSessionBoilStepTestData.CreateSession(concurrencyVersion: 4L));
            session.Steps.Add(
                BrewSessionBoilStepTestData.CreateStep(
                    BrewSessionBoilStepTestData.StepAId,
                    concurrencyVersion: 2L
                )
            );
            var txUow = new EfUnitOfWork(
                session,
                new BrewSessionBoilStepTestData.FixedTimeProvider(
                    BrewSessionBoilStepTestData.BaseNow
                )
            );
            var txDb = BrewSessionBoilStepTestData.CreateDummyDbContext(
                BrewSessionBoilStepTestData.BaseNow
            );
            var repo = new BrewSessionBoilStepWriteRepository(
                txUow,
                txDb,
                new UnavailableBrewSessionBoilStepConfirmationContext(),
                BrewSessionBoilStepTestData.CreateRealAutoRecalculator(txUow, txDb),
                new BrewSessionBoilStepTestData.FixedTimeProvider(
                    BrewSessionBoilStepTestData.BaseNow
                )
            );
            var res = await repo.ChangeBoilStepAsync(
                BrewSessionBoilStepTestData.OwnerId,
                BrewSessionBoilStepTestData.PrepareChange(
                    "tx-dup",
                    BrewSessionBoilStepTestData.SessionId,
                    4L,
                    "Set",
                    BrewSessionBoilStepTestData.StepAId,
                    2L
                )
            );
            Assert.Equal(CommandFailureKind.Conflict, res.Error?.Kind);
            Assert.Equal("IdempotencyKey", res.Error?.Field);
            Assert.Equal(1, session.RollbackCount);

            var unrelatedSession = new BrewSessionBoilStepTestSession
            {
                FlushFailureAt = 1,
                FlushFailure = new DbUpdateException(
                    "other error",
                    CreatePostgresException("23505", "fk_other_constraint")
                ),
            };
            unrelatedSession.Sessions.Add(
                BrewSessionBoilStepTestData.CreateSession(concurrencyVersion: 4L)
            );
            unrelatedSession.Steps.Add(
                BrewSessionBoilStepTestData.CreateStep(
                    BrewSessionBoilStepTestData.StepAId,
                    concurrencyVersion: 2L
                )
            );
            var unrelatedUow = new EfUnitOfWork(
                unrelatedSession,
                new BrewSessionBoilStepTestData.FixedTimeProvider(
                    BrewSessionBoilStepTestData.BaseNow
                )
            );
            var unrelatedDb = BrewSessionBoilStepTestData.CreateDummyDbContext(
                BrewSessionBoilStepTestData.BaseNow
            );
            var unrelatedRepo = new BrewSessionBoilStepWriteRepository(
                unrelatedUow,
                unrelatedDb,
                new UnavailableBrewSessionBoilStepConfirmationContext(),
                BrewSessionBoilStepTestData.CreateRealAutoRecalculator(unrelatedUow, unrelatedDb),
                new BrewSessionBoilStepTestData.FixedTimeProvider(
                    BrewSessionBoilStepTestData.BaseNow
                )
            );
            await Assert.ThrowsAsync<DbUpdateException>(() =>
                unrelatedRepo.ChangeBoilStepAsync(
                    BrewSessionBoilStepTestData.OwnerId,
                    BrewSessionBoilStepTestData.PrepareChange(
                        "tx-other",
                        BrewSessionBoilStepTestData.SessionId,
                        4L,
                        "Set",
                        BrewSessionBoilStepTestData.StepAId,
                        2L
                    )
                )
            );
            Assert.Equal(1, unrelatedSession.RollbackCount);
        }

        // 4. Repeated preview -> confirm -> clean replay in the SAME scope
        {
            var session = new BrewSessionBoilStepTestSession();
            session.Sessions.Add(
                BrewSessionBoilStepTestData.CreateSession(
                    concurrencyVersion: 4L,
                    boilStepId: BrewSessionBoilStepTestData.StepAId,
                    updatedAt: BrewSessionBoilStepTestData.BaseNow
                )
            );
            session.Steps.Add(
                BrewSessionBoilStepTestData.CreateStep(
                    BrewSessionBoilStepTestData.StepAId,
                    concurrencyVersion: 2L
                )
            );
            session.Steps.Add(
                BrewSessionBoilStepTestData.CreateStep(
                    BrewSessionBoilStepTestData.StepBId,
                    concurrencyVersion: 3L
                )
            );
            var confirmation = new BrewSessionBoilStepTestData.TestBoilStepConfirmationContext();
            var uow = new EfUnitOfWork(
                session,
                new BrewSessionBoilStepTestData.FixedTimeProvider(
                    BrewSessionBoilStepTestData.BaseNow
                )
            );
            var db = BrewSessionBoilStepTestData.CreateDummyDbContext(
                BrewSessionBoilStepTestData.BaseNow
            );
            // Attach a stale Unchanged BrewSessionRow in tracker to verify stale tracker detachment without ChangeTracker.Clear()
            var staleTrackedSession = BrewSessionBoilStepTestData.CreateSession(
                concurrencyVersion: 1L,
                boilStepId: null
            );
            db.Attach(staleTrackedSession);
            var unrelatedTracked = BrewSessionBoilStepTestData.CreateSession(
                id: BrewSessionBoilStepTestData.OtherSessionId,
                concurrencyVersion: 99L
            );
            db.Attach(unrelatedTracked);

            var repo = new BrewSessionBoilStepWriteRepository(
                uow,
                db,
                confirmation,
                BrewSessionBoilStepTestData.CreateRealAutoRecalculator(uow, db),
                new BrewSessionBoilStepTestData.FixedTimeProvider(
                    BrewSessionBoilStepTestData.BaseNow
                )
            );

            var p1 = await repo.ChangeBoilStepAsync(
                BrewSessionBoilStepTestData.OwnerId,
                BrewSessionBoilStepTestData.PrepareChange(
                    "same-scope-rep",
                    BrewSessionBoilStepTestData.SessionId,
                    4L,
                    "Set",
                    BrewSessionBoilStepTestData.StepBId,
                    3L
                )
            );
            Assert.True(p1.IsSuccess);
            Assert.Equal(EntityState.Detached, db.Entry(staleTrackedSession).State);
            Assert.Equal(EntityState.Unchanged, db.Entry(unrelatedTracked).State);

            var p2 = await repo.ChangeBoilStepAsync(
                BrewSessionBoilStepTestData.OwnerId,
                BrewSessionBoilStepTestData.PrepareChange(
                    "same-scope-rep",
                    BrewSessionBoilStepTestData.SessionId,
                    4L,
                    "Set",
                    BrewSessionBoilStepTestData.StepBId,
                    3L
                )
            );
            Assert.True(p2.IsSuccess);
            Assert.Equal(2, session.RollbackCount);
            Assert.Equal(0, session.CommitCount);

            confirmation.Current = BrewSessionBoilStepTestData.CreateConfirmation(
                BrewSessionBoilStepTestData.OwnerId,
                "same-scope-rep",
                BrewSessionBoilStepTestData.SessionId,
                BrewSessionBoilStepTestData.StepBId,
                p2.Value!.Preview!.PreviewHash,
                p2.Value.Preview.IssuedAtUtc,
                p2.Value.Preview.ExpiresAtUtc,
                BrewSessionBoilStepTestData.BaseNow,
                callbackDigest: new byte[32]
            );
            var confirmCmd = BrewSessionBoilStepTestData.PrepareChange(
                "same-scope-rep",
                BrewSessionBoilStepTestData.SessionId,
                4L,
                "Set",
                BrewSessionBoilStepTestData.StepBId,
                3L,
                p2.Value.Preview.PreviewHash
            );
            var committed = await repo.ChangeBoilStepAsync(
                BrewSessionBoilStepTestData.OwnerId,
                confirmCmd
            );
            Assert.True(committed.IsSuccess);
            Assert.Equal(5L, session.Sessions[0].ConcurrencyVersion);
            Assert.Equal(2, session.RollbackCount);
            Assert.Equal(1, session.CommitCount);

            var replayed = await repo.ChangeBoilStepAsync(
                BrewSessionBoilStepTestData.OwnerId,
                confirmCmd
            );
            Assert.True(replayed.IsSuccess);
            Assert.True(replayed.Value!.WasReplayed);
            Assert.Equal(3, session.RollbackCount);
            Assert.Equal(1, session.CommitCount);
        }
    }

    [Fact]
    public async Task ChangeBoilStepAsync_cancels_cleanly_on_cancellation_and_advances_attached_BrewBotDbContext_session_version_once_even_when_UpdatedAt_equals_now()
    {
        // Cancellation inside flush rolls back
        var cancelSession = new BrewSessionBoilStepTestSession();
        cancelSession.Sessions.Add(
            BrewSessionBoilStepTestData.CreateSession(concurrencyVersion: 4L)
        );
        cancelSession.Steps.Add(
            BrewSessionBoilStepTestData.CreateStep(
                BrewSessionBoilStepTestData.StepAId,
                concurrencyVersion: 2L
            )
        );
        var cts = new CancellationTokenSource();
        var cancelUow = new EfUnitOfWork(
            cancelSession,
            new BrewSessionBoilStepTestData.FixedTimeProvider(BrewSessionBoilStepTestData.BaseNow)
        );
        var cancelDb = BrewSessionBoilStepTestData.CreateDummyDbContext(
            BrewSessionBoilStepTestData.BaseNow
        );
        var cancelRepo = new BrewSessionBoilStepWriteRepository(
            cancelUow,
            cancelDb,
            new UnavailableBrewSessionBoilStepConfirmationContext(),
            BrewSessionBoilStepTestData.CreateRealAutoRecalculator(cancelUow, cancelDb),
            new BrewSessionBoilStepTestData.FixedTimeProvider(BrewSessionBoilStepTestData.BaseNow)
        );
        cts.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            cancelRepo.ChangeBoilStepAsync(
                BrewSessionBoilStepTestData.OwnerId,
                BrewSessionBoilStepTestData.PrepareChange(
                    "tx-cancel",
                    BrewSessionBoilStepTestData.SessionId,
                    4L,
                    "Set",
                    BrewSessionBoilStepTestData.StepAId,
                    2L
                ),
                cts.Token
            )
        );

        // Real BrewBotDbContext single version advance when UpdatedAt == now
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=model_only;Username=unused")
            .AddInterceptors(new StopBeforeDatabaseInterceptor())
            .Options;
        using var db = new BrewBotDbContext(
            options,
            new BrewSessionBoilStepTestData.FixedTimeProvider(BrewSessionBoilStepTestData.BaseNow)
        );
        var trackedSession = BrewSessionBoilStepTestData.CreateSession(
            concurrencyVersion: 7L,
            boilStepId: null,
            updatedAt: BrewSessionBoilStepTestData.BaseNow
        );
        db.Attach(trackedSession);
        trackedSession.BoilStepId = BrewSessionBoilStepTestData.StepAId;
        trackedSession.CurrentCalculationId = null;
        trackedSession.UpdatedAt = BrewSessionBoilStepTestData.BaseNow;
        db.Entry(trackedSession).Property(x => x.UpdatedAt).IsModified = true;

        await Assert.ThrowsAsync<StopBeforeDatabaseException>(() => db.SaveChangesAsync());
        Assert.Equal(8L, trackedSession.ConcurrencyVersion);
        Assert.Equal(
            7L,
            db.Entry(trackedSession).Property(x => x.ConcurrencyVersion).OriginalValue
        );
    }

    [Fact]
    public async Task ChangeBoilStepAsync_with_disabled_AutoDetectChanges_rejects_clean_tracker_before_transaction_and_succeeds_after_reenable()
    {
        var session = new BrewSessionBoilStepTestSession();
        session.Sessions.Add(
            BrewSessionBoilStepTestData.CreateSession(
                concurrencyVersion: 4L,
                boilStepId: null,
                currentCalculationId: BrewSessionBoilStepTestData.CalcId,
                updatedAt: BrewSessionBoilStepTestData.BaseNow.AddHours(-1)
            )
        );
        session.Steps.Add(
            BrewSessionBoilStepTestData.CreateStep(
                BrewSessionBoilStepTestData.StepAId,
                kind: "Timed",
                status: "Completed",
                concurrencyVersion: 2L,
                actualStartAt: BrewSessionBoilStepTestData.BaseNow.AddHours(-3),
                actualEndAt: BrewSessionBoilStepTestData.BaseNow.AddHours(-2)
            )
        );
        session.RecordInitialDurableState();

        var clock = new BrewSessionBoilStepTestData.FixedTimeProvider(
            BrewSessionBoilStepTestData.BaseNow
        );
        var uow = new EfUnitOfWork(session, clock);
        using var db = BrewSessionBoilStepTestData.CreateDummyDbContext(
            BrewSessionBoilStepTestData.BaseNow
        );
        var unrelatedSession = BrewSessionBoilStepTestData.CreateSession(
            id: BrewSessionBoilStepTestData.OtherSessionId,
            concurrencyVersion: 99L
        );
        db.Attach(unrelatedSession);
        Assert.False(db.ChangeTracker.HasChanges());
        Assert.Single(db.ChangeTracker.Entries());

        var repo = new BrewSessionBoilStepWriteRepository(
            uow,
            db,
            new UnavailableBrewSessionBoilStepConfirmationContext(),
            BrewSessionBoilStepTestData.CreateRealAutoRecalculator(uow, db),
            clock
        );
        var cmd = BrewSessionBoilStepTestData.PrepareChange(
            "tx-boil-autodetect",
            BrewSessionBoilStepTestData.SessionId,
            4L,
            "Set",
            BrewSessionBoilStepTestData.StepAId,
            2L
        );

        db.ChangeTracker.AutoDetectChangesEnabled = false;
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repo.ChangeBoilStepAsync(BrewSessionBoilStepTestData.OwnerId, cmd)
        );
        Assert.Contains("AutoDetectChangesEnabled", ex.Message, StringComparison.Ordinal);
        Assert.False(db.ChangeTracker.AutoDetectChangesEnabled);
        Assert.Equal(0, session.BeginCount);
        Assert.Equal(0, session.FlushCount);
        Assert.Equal(0, session.CommitCount);
        Assert.Equal(0, session.RollbackCount);
        Assert.Equal(4L, session.Sessions[0].ConcurrencyVersion);
        Assert.Null(session.Sessions[0].BoilStepId);
        Assert.Equal(BrewSessionBoilStepTestData.CalcId, session.Sessions[0].CurrentCalculationId);
        Assert.Empty(session.Operations);
        Assert.Empty(session.Audits);
        Assert.Empty(session.Events);
        var baselineCalc = Assert.Single(session.Calculations);
        Assert.Equal(BrewSessionBoilStepTestData.CalcId, baselineCalc.Id);

        var durableBefore = session.DurableState;
        var durableSessionBefore = Assert.Single(durableBefore.Sessions);
        Assert.Equal(4L, durableSessionBefore.ConcurrencyVersion);
        Assert.Null(durableSessionBefore.BoilStepId);
        Assert.Equal(BrewSessionBoilStepTestData.CalcId, durableSessionBefore.CurrentCalculationId);
        Assert.Empty(durableBefore.Operations);
        Assert.Empty(durableBefore.Audits);
        Assert.Empty(durableBefore.Events);
        Assert.Single(durableBefore.Calculations);

        var entryAfterReject = Assert.Single(db.ChangeTracker.Entries());
        Assert.Same(unrelatedSession, entryAfterReject.Entity);
        Assert.Equal(EntityState.Unchanged, entryAfterReject.State);
        Assert.False(db.ChangeTracker.HasChanges());

        db.ChangeTracker.AutoDetectChangesEnabled = true;
        var retry = await repo.ChangeBoilStepAsync(BrewSessionBoilStepTestData.OwnerId, cmd);
        Assert.True(retry.IsSuccess && retry.Value!.Committed, $"Unexpected error: {retry.Error}");
        Assert.Equal(1, session.CommitCount);
        Assert.Equal(0, session.RollbackCount);
        Assert.Equal(5L, session.Sessions[0].ConcurrencyVersion);
        Assert.Equal(BrewSessionBoilStepTestData.StepAId, session.Sessions[0].BoilStepId);
        Assert.NotNull(session.Sessions[0].CurrentCalculationId);
        var newCalcId = session.Sessions[0].CurrentCalculationId!.Value;
        Assert.NotEqual(BrewSessionBoilStepTestData.CalcId, newCalcId);
        Assert.Equal(2, session.Calculations.Count);
        Assert.Contains(
            session.Calculations,
            c => c.Id == BrewSessionBoilStepTestData.CalcId && c.Scope == "ActualForecast"
        );
        var newCalc = session.Calculations.Single(c => c.Id == newCalcId);
        Assert.Equal("ActualResult", newCalc.Scope);
        Assert.Equal(5L, newCalc.SessionVersion);
        Assert.Equal(BrewSessionBoilStepTestData.StepAId, newCalc.BoilStepId);
        Assert.Single(session.Operations);
        Assert.Single(session.Audits);
        Assert.Single(session.Events);

        var durableAfter = session.DurableState;
        var durableSessionAfter = Assert.Single(durableAfter.Sessions);
        Assert.Equal(5L, durableSessionAfter.ConcurrencyVersion);
        Assert.Equal(BrewSessionBoilStepTestData.StepAId, durableSessionAfter.BoilStepId);
        Assert.Equal(newCalcId, durableSessionAfter.CurrentCalculationId);
        Assert.Equal(2, durableAfter.Calculations.Count);
        Assert.Single(durableAfter.Operations);
        Assert.Single(durableAfter.Audits);
        Assert.Single(durableAfter.Events);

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
