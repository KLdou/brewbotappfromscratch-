using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class BrewPlanFixtureReaderGateTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Normal_and_already_disabled_recovery_restore_original_login(
        bool initiallyEnabled
    )
    {
        var primary = new Session { CanLogin = initiallyEnabled };
        var factory = new Factory(new Session());
        await Run(
            primary,
            factory,
            token =>
            {
                Assert.False(primary.CanLogin);
                Assert.False(token.IsCancellationRequested);
                return Task.CompletedTask;
            }
        );
        Assert.True(primary.CanLogin);
        Assert.Equal(new[] { "proof", "NOLOGIN", "proof", "LOGIN" }, primary.Events);
        Assert.Equal(0, factory.Opens);
        Assert.False(primary.Disposed); // Caller owns the primary connection.
    }

    [Fact]
    public async Task Ambiguous_disable_failure_still_restores_login_without_running_body()
    {
        var primary = new Session { FailDisableAfterEffect = true };
        var bodyCalls = 0;
        await Assert.ThrowsAsync<IOException>(() =>
            Run(
                primary,
                new Factory(new Session()),
                _ =>
                {
                    bodyCalls++;
                    return Task.CompletedTask;
                }
            )
        );
        Assert.Equal(0, bodyCalls);
        Assert.True(primary.CanLogin);
        Assert.Equal(new[] { "proof", "NOLOGIN", "proof", "LOGIN" }, primary.Events);
    }

    [Fact]
    public async Task Body_failure_preserves_error_after_restoring_reader()
    {
        var primary = new Session();
        var error = new InvalidDataException("synthetic body failure");
        var actual = await Assert.ThrowsAsync<InvalidDataException>(() =>
            Run(primary, new Factory(new Session()), _ => Task.FromException(error))
        );
        Assert.Same(error, actual);
        Assert.True(primary.CanLogin);
        Assert.Equal(1, primary.Events.Count(e => e == "LOGIN"));
    }

    [Fact]
    public async Task Broken_primary_uses_fresh_proven_connection_for_restoration()
    {
        var primary = new Session();
        var fresh = new Session { CanLogin = false };
        var factory = new Factory(fresh);
        await Run(
            primary,
            factory,
            _ =>
            {
                primary.FailProof = true;
                return Task.CompletedTask;
            }
        );
        Assert.Equal(1, factory.Opens);
        Assert.Equal(new[] { "proof", "LOGIN" }, fresh.Events);
        Assert.True(fresh.CanLogin);
        Assert.True(fresh.Disposed);
    }

    [Fact]
    public async Task Cancelled_body_cannot_cancel_login_cleanup()
    {
        var primary = new Session();
        using var cancellation = new CancellationTokenSource();
        TaskCanceledException? original = null;
        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Run(
                primary,
                new Factory(new Session()),
                async token =>
                {
                    cancellation.Cancel();
                    try
                    {
                        await Task.FromCanceled(token);
                    }
                    catch (TaskCanceledException exception)
                    {
                        original = exception;
                        throw;
                    }
                },
                cancellation.Token
            )
        );
        Assert.Same(original, error);
        Assert.True(primary.CanLogin);
        Assert.True(primary.LastLoginTokenCanBeCancelled);
        Assert.False(primary.LastLoginTokenCancelled);
    }

    [Fact]
    public async Task Foreign_primary_and_fallback_are_never_given_login()
    {
        var primary = new Session();
        var fresh = new Session { Foreign = true };
        var factory = new Factory(fresh);
        var error = await Record.ExceptionAsync(() =>
            Run(
                primary,
                factory,
                _ =>
                {
                    primary.Foreign = true;
                    return Task.CompletedTask;
                }
            )
        );
        Assert.True(error is InvalidOperationException or AggregateException);
        Assert.DoesNotContain("LOGIN", primary.Events);
        Assert.DoesNotContain("LOGIN", fresh.Events);
        Assert.True(fresh.Disposed);
    }

    [Fact]
    public async Task Primary_cleanup_deadline_leaves_a_fresh_bounded_attempt_for_fallback()
    {
        var clock = new ManualDeadlineTimeProvider();
        var primary = new Session { WaitForCleanupDeadline = true };
        var fresh = new Session { CanLogin = false };
        var factory = new Factory(fresh);
        var runTask = Run(primary, factory, _ => Task.CompletedTask, timeProvider: clock);

        await primary.CleanupWaiting.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(new[] { TimeSpan.FromSeconds(20) }, clock.InitialDelays);
        clock.Advance(TimeSpan.FromMilliseconds(19_999));
        Assert.False(runTask.IsCompleted);
        Assert.Equal(0, factory.Opens);

        clock.Advance(TimeSpan.FromMilliseconds(1));
        await runTask.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(
            new[] { TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(20) },
            clock.InitialDelays
        );

        Assert.Equal(1, factory.Opens);
        Assert.Equal(new[] { "proof", "LOGIN" }, fresh.Events);
        Assert.True(fresh.CanLogin);
        Assert.True(fresh.LastLoginTokenCanBeCancelled);
        Assert.False(fresh.LastLoginTokenCancelled);
        Assert.True(fresh.Disposed);
    }

    [Fact]
    public async Task Precancelled_gate_performs_no_mutation_or_body()
    {
        var primary = new Session();
        var calls = 0;
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            Run(
                primary,
                new Factory(new Session()),
                _ =>
                {
                    calls++;
                    return Task.CompletedTask;
                },
                cancellation.Token
            )
        );
        Assert.Empty(primary.Events);
        Assert.Equal(0, calls);
    }

    private static Task Run(
        Session primary,
        Factory factory,
        Func<CancellationToken, Task> body,
        CancellationToken token = default,
        TimeProvider? timeProvider = null
    )
    {
        var entry = BrewPlanFixtureMaintenanceGuardTests.Entry();
        var settings = ReadTestDatabaseSettings.Create(
            BrewPlanFixtureMaintenanceGuardTests.Connection(),
            entry.Generation,
            entry.DatabaseOid,
            entry.ReaderRoleOid,
            entry.ServerIdentity,
            entry.OwnershipNonce
        );
        return BrewPlanFixtureReaderGate.RunAsync(
            settings,
            entry,
            primary,
            factory,
            body,
            token,
            timeProvider
        );
    }

    private sealed class Factory(Session fresh) : IBrewPlanFixtureReaderGateSessionFactory
    {
        public int Opens { get; private set; }

        public Task<IBrewPlanFixtureReaderGateSession> OpenFreshAsync(
            CancellationToken cancellationToken
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            this.Opens++;
            return Task.FromResult<IBrewPlanFixtureReaderGateSession>(fresh);
        }
    }

    private sealed class Session : IBrewPlanFixtureReaderGateSession
    {
        public bool CanLogin { get; set; } = true;
        public bool FailDisableAfterEffect { get; init; }
        public bool FailProof { get; set; }
        public bool WaitForCleanupDeadline { get; init; }
        public bool Foreign { get; set; }
        public bool Disposed { get; private set; }
        public bool LastLoginTokenCanBeCancelled { get; private set; }
        public bool LastLoginTokenCancelled { get; private set; }
        public TaskCompletionSource CleanupWaiting { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public List<string> Events { get; } = [];

        public Task<EquipmentFixtureOwnershipSnapshot> ReadOwnershipAsync(
            CancellationToken cancellationToken
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            this.Events.Add("proof");
            if (this.WaitForCleanupDeadline && !this.CanLogin)
            {
                this.CleanupWaiting.TrySetResult();
                return WaitUntilCancelled(cancellationToken);
            }
            if (this.FailProof)
            {
                throw new IOException("synthetic broken primary");
            }
            var entry = BrewPlanFixtureMaintenanceGuardTests.Entry();
            var marker = "BrewBotAppRead:v1:" + entry.Generation + ":" + entry.OwnershipNonce;
            return Task.FromResult(
                new EquipmentFixtureOwnershipSnapshot(
                    entry.DatabaseName,
                    this.Foreign ? 999u : entry.DatabaseOid,
                    entry.ReaderRoleName,
                    entry.ReaderRoleOid,
                    entry.ServerIdentity,
                    marker,
                    marker
                )
            );
        }

        public Task SetCanLoginAsync(bool canLogin, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            this.Events.Add(canLogin ? "LOGIN" : "NOLOGIN");
            this.CanLogin = canLogin;
            if (canLogin)
            {
                this.LastLoginTokenCanBeCancelled = cancellationToken.CanBeCanceled;
                this.LastLoginTokenCancelled = cancellationToken.IsCancellationRequested;
            }
            if (!canLogin && this.FailDisableAfterEffect)
            {
                throw new IOException("synthetic ambiguous NOLOGIN");
            }
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            this.Disposed = true;
            return ValueTask.CompletedTask;
        }

        private static async Task<EquipmentFixtureOwnershipSnapshot> WaitUntilCancelled(
            CancellationToken token
        )
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            throw new InvalidOperationException("Cleanup cancellation was expected.");
        }
    }

    private sealed class ManualDeadlineTimeProvider : TimeProvider
    {
        private readonly object gate = new();
        private readonly List<ManualTimer> timers = [];
        private readonly List<TimeSpan> initialDelays = [];
        private long elapsedTicks;

        public TimeSpan[] InitialDelays
        {
            get
            {
                lock (this.gate)
                {
                    return this.initialDelays.ToArray();
                }
            }
        }

        public override long GetTimestamp()
        {
            lock (this.gate)
            {
                return this.elapsedTicks;
            }
        }

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override ITimer CreateTimer(
            TimerCallback callback,
            object? state,
            TimeSpan dueTime,
            TimeSpan period
        )
        {
            var timer = new ManualTimer(this, callback, state);
            timer.Change(dueTime, period);
            lock (this.gate)
            {
                this.timers.Add(timer);
                this.initialDelays.Add(dueTime);
            }

            return timer;
        }

        public void Advance(TimeSpan delta)
        {
            List<ManualTimer> due = [];
            lock (this.gate)
            {
                this.elapsedTicks += delta.Ticks;
                foreach (var timer in this.timers)
                {
                    if (timer.IsDue(this.elapsedTicks))
                    {
                        timer.MarkFired();
                        due.Add(timer);
                    }
                }
            }

            foreach (var timer in due)
            {
                timer.Invoke();
            }
        }

        private sealed class ManualTimer(
            ManualDeadlineTimeProvider owner,
            TimerCallback callback,
            object? state
        ) : ITimer
        {
            private long? dueAtTicks;
            private bool disposed;

            public bool IsDue(long nowTicks) =>
                !this.disposed && this.dueAtTicks.HasValue && nowTicks >= this.dueAtTicks.Value;

            public void MarkFired() => this.dueAtTicks = null;

            public void Invoke() => callback(state);

            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                lock (owner.gate)
                {
                    if (this.disposed)
                    {
                        return false;
                    }

                    this.dueAtTicks =
                        dueTime == Timeout.InfiniteTimeSpan
                            ? null
                            : owner.elapsedTicks + dueTime.Ticks;
                    return true;
                }
            }

            public void Dispose()
            {
                lock (owner.gate)
                {
                    this.disposed = true;
                    this.dueAtTicks = null;
                }
            }

            public ValueTask DisposeAsync()
            {
                this.Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }
}
