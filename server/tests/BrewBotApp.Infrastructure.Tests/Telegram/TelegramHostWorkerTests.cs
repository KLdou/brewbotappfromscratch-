using BrewBotApp.Api;
using BrewBotApp.Infrastructure.Telegram;

namespace BrewBotApp.Infrastructure.Tests.Telegram;

public sealed class TelegramHostWorkerTests
{
    private const string secretSentinel = "WORKER_SENTINEL_1a2b3c4d";

    [Fact]
    public async Task Worker_applies_healthy_and_backoff_cadence_and_recovers_after_failures()
    {
        var sequence = new Queue<Func<CancellationToken, Task<TelegramRuntimeDispatchOutcome>>>([
            _ => Task.FromResult(TelegramRuntimeDispatchOutcome.Healthy),
            _ => Task.FromResult(TelegramRuntimeDispatchOutcome.Degraded),
            _ => Task.FromResult(TelegramRuntimeDispatchOutcome.Busy),
            _ => Task.FromResult((TelegramRuntimeDispatchOutcome)99),
            _ =>
                throw new InvalidOperationException(
                    $"boom {TelegramHostWorkerTests.secretSentinel}"
                ),
            _ => throw new OperationCanceledException("internal non-shutdown cancellation"),
            _ => Task.FromResult(TelegramRuntimeDispatchOutcome.Healthy),
        ]);

        var timeProvider = new DeterministicTimeProvider();
        var reporter = new RecordingStatusReporter();
        var runtime = new SequenceRuntime(sequence);
        var worker = new TelegramDispatchWorker(runtime, timeProvider, reporter);

        using var cts = new CancellationTokenSource();
        await worker.StartAsync(cts.Token);

        var expectedDelays = new[]
        {
            TimeSpan.FromSeconds(1),
            TimeSpan.FromSeconds(5),
            TimeSpan.FromSeconds(5),
            TimeSpan.FromSeconds(5),
            TimeSpan.FromSeconds(5),
            TimeSpan.FromSeconds(5),
            TimeSpan.FromSeconds(1),
        };

        for (var i = 0; i < expectedDelays.Length; i++)
        {
            var pendingDelay = await timeProvider.WaitForNextDelayAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(expectedDelays[i], pendingDelay.DueTime);
            Assert.Equal(i + 1, runtime.Calls);

            if (i == expectedDelays.Length - 1)
            {
                await cts.CancelAsync();
                await worker.StopAsync(CancellationToken.None);
            }
            else
            {
                pendingDelay.Fire();
            }
        }

        Assert.Equal(expectedDelays.Length, runtime.Calls);
        Assert.Equal(1, runtime.MaxConcurrent);
        Assert.Equal(
            [
                TelegramDispatchFailureKind.Degraded,
                TelegramDispatchFailureKind.Busy,
                TelegramDispatchFailureKind.UnknownOutcome,
                TelegramDispatchFailureKind.Error,
                TelegramDispatchFailureKind.Error,
            ],
            reporter.Failures
        );
    }

    [Fact]
    public async Task Worker_never_overlaps_or_retries_immediately()
    {
        var firstEntered = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var releaseFirst = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var callCount = 0;

        var timeProvider = new DeterministicTimeProvider();
        var reporter = new RecordingStatusReporter();
        var runtime = new CallbackRuntime(async ct =>
        {
            var current = Interlocked.Increment(ref callCount);
            if (current == 1)
            {
                firstEntered.TrySetResult();
                await releaseFirst.Task.WaitAsync(ct);
            }

            return TelegramRuntimeDispatchOutcome.Healthy;
        });

        var worker = new TelegramDispatchWorker(runtime, timeProvider, reporter);
        using var cts = new CancellationTokenSource();
        await worker.StartAsync(cts.Token);

        await firstEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(1, runtime.Calls);
        Assert.Equal(1, runtime.MaxConcurrent);
        Assert.Equal(0, timeProvider.DelayCount);

        releaseFirst.TrySetResult();
        var firstDelay = await timeProvider.WaitForNextDelayAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(TimeSpan.FromSeconds(1), firstDelay.DueTime);
        Assert.Equal(1, runtime.Calls);

        firstDelay.Fire();
        var secondDelay = await timeProvider.WaitForNextDelayAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(2, runtime.Calls);
        Assert.Equal(1, runtime.MaxConcurrent);
        Assert.Equal(TimeSpan.FromSeconds(1), secondDelay.DueTime);

        await cts.CancelAsync();
        await worker.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Worker_propagates_shutdown_cancellation_during_pass_and_stops_promptly()
    {
        var passEntered = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var passCanceled = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );

        var timeProvider = new DeterministicTimeProvider();
        var reporter = new RecordingStatusReporter();
        var runtime = new CallbackRuntime(async ct =>
        {
            passEntered.TrySetResult();
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, ct);
                return TelegramRuntimeDispatchOutcome.Healthy;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                passCanceled.TrySetResult();
                throw;
            }
        });

        var worker = new TelegramDispatchWorker(runtime, timeProvider, reporter);
        await worker.StartAsync(CancellationToken.None);
        await passEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        await worker.StopAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
        await passCanceled.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(0, timeProvider.DelayCount);
        Assert.Empty(reporter.Failures);
    }

    [Fact]
    public async Task Worker_does_not_call_runtime_when_pre_canceled()
    {
        var timeProvider = new DeterministicTimeProvider();
        var reporter = new RecordingStatusReporter();
        var runtime = new CallbackRuntime(_ =>
            Task.FromResult(TelegramRuntimeDispatchOutcome.Healthy)
        );
        var worker = new TelegramDispatchWorker(runtime, timeProvider, reporter);

        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        await worker.StartAsync(cts.Token);
        await worker.StopAsync(CancellationToken.None);

        Assert.Equal(0, runtime.Calls);
        Assert.Equal(0, timeProvider.DelayCount);
    }

    [Fact]
    public async Task Ordinary_worker_applies_healthy_and_backoff_cadence_and_recovers_after_failures()
    {
        var sequence = new Queue<Func<CancellationToken, Task<TelegramRuntimeDispatchOutcome>>>([
            _ => Task.FromResult(TelegramRuntimeDispatchOutcome.Healthy),
            _ => Task.FromResult(TelegramRuntimeDispatchOutcome.Degraded),
            _ => Task.FromResult(TelegramRuntimeDispatchOutcome.Busy),
            _ => Task.FromResult((TelegramRuntimeDispatchOutcome)99),
            _ =>
                throw new InvalidOperationException(
                    $"boom {TelegramHostWorkerTests.secretSentinel}"
                ),
            _ => throw new OperationCanceledException("internal non-shutdown cancellation"),
            _ => Task.FromResult(TelegramRuntimeDispatchOutcome.Healthy),
        ]);

        var timeProvider = new DeterministicTimeProvider();
        var reporter = new RecordingStatusReporter();
        var runtime = new SequenceOrdinaryRuntime(sequence);
        var worker = new TelegramOrdinaryDispatchWorker(runtime, timeProvider, reporter);

        using var cts = new CancellationTokenSource();
        await worker.StartAsync(cts.Token);

        var expectedDelays = new[]
        {
            TelegramDispatchWorker.HealthyDelay,
            TelegramDispatchWorker.BackoffDelay,
            TelegramDispatchWorker.BackoffDelay,
            TelegramDispatchWorker.BackoffDelay,
            TelegramDispatchWorker.BackoffDelay,
            TelegramDispatchWorker.BackoffDelay,
            TelegramDispatchWorker.HealthyDelay,
        };

        for (var i = 0; i < expectedDelays.Length; i++)
        {
            var pendingDelay = await timeProvider.WaitForNextDelayAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(expectedDelays[i], pendingDelay.DueTime);
            Assert.Equal(i + 1, runtime.Calls);

            if (i == expectedDelays.Length - 1)
            {
                await cts.CancelAsync();
                await worker.StopAsync(CancellationToken.None);
            }
            else
            {
                pendingDelay.Fire();
            }
        }

        Assert.Equal(expectedDelays.Length, runtime.Calls);
        Assert.Equal(1, runtime.MaxConcurrent);
        Assert.Equal(
            [
                TelegramDispatchFailureKind.Degraded,
                TelegramDispatchFailureKind.Busy,
                TelegramDispatchFailureKind.UnknownOutcome,
                TelegramDispatchFailureKind.Error,
                TelegramDispatchFailureKind.Error,
            ],
            reporter.Failures
        );
    }

    [Fact]
    public async Task Ordinary_worker_never_overlaps_or_retries_immediately()
    {
        var firstEntered = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var releaseFirst = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var callCount = 0;

        var timeProvider = new DeterministicTimeProvider();
        var reporter = new RecordingStatusReporter();
        var runtime = new CallbackOrdinaryRuntime(async ct =>
        {
            var current = Interlocked.Increment(ref callCount);
            if (current == 1)
            {
                firstEntered.TrySetResult();
                await releaseFirst.Task.WaitAsync(ct);
            }

            return TelegramRuntimeDispatchOutcome.Healthy;
        });

        var worker = new TelegramOrdinaryDispatchWorker(runtime, timeProvider, reporter);
        using var cts = new CancellationTokenSource();
        await worker.StartAsync(cts.Token);

        await firstEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(1, runtime.Calls);
        Assert.Equal(1, runtime.MaxConcurrent);
        Assert.Equal(0, timeProvider.DelayCount);

        releaseFirst.TrySetResult();
        var firstDelay = await timeProvider.WaitForNextDelayAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(TelegramDispatchWorker.HealthyDelay, firstDelay.DueTime);
        Assert.Equal(1, runtime.Calls);

        firstDelay.Fire();
        var secondDelay = await timeProvider.WaitForNextDelayAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(2, runtime.Calls);
        Assert.Equal(1, runtime.MaxConcurrent);
        Assert.Equal(TelegramDispatchWorker.HealthyDelay, secondDelay.DueTime);

        await cts.CancelAsync();
        await worker.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Ordinary_worker_propagates_shutdown_cancellation_during_pass_and_stops_promptly()
    {
        var passEntered = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var passCanceled = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );

        var timeProvider = new DeterministicTimeProvider();
        var reporter = new RecordingStatusReporter();
        var runtime = new CallbackOrdinaryRuntime(async ct =>
        {
            passEntered.TrySetResult();
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, ct);
                return TelegramRuntimeDispatchOutcome.Healthy;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                passCanceled.TrySetResult();
                throw;
            }
        });

        var worker = new TelegramOrdinaryDispatchWorker(runtime, timeProvider, reporter);
        await worker.StartAsync(CancellationToken.None);
        await passEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        await worker.StopAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
        await passCanceled.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(0, timeProvider.DelayCount);
        Assert.Empty(reporter.Failures);
    }

    [Fact]
    public async Task Ordinary_worker_does_not_call_runtime_when_pre_canceled()
    {
        var timeProvider = new DeterministicTimeProvider();
        var reporter = new RecordingStatusReporter();
        var runtime = new CallbackOrdinaryRuntime(_ =>
            Task.FromResult(TelegramRuntimeDispatchOutcome.Healthy)
        );
        var worker = new TelegramOrdinaryDispatchWorker(runtime, timeProvider, reporter);

        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        await worker.StartAsync(cts.Token);
        await worker.StopAsync(CancellationToken.None);

        Assert.Equal(0, runtime.Calls);
        Assert.Equal(0, timeProvider.DelayCount);
    }

    private sealed class SequenceOrdinaryRuntime : ITelegramOrdinaryTextRuntime
    {
        private readonly Queue<Func<CancellationToken, Task<TelegramRuntimeDispatchOutcome>>> steps;
        private int calls;
        private int inFlight;
        private int maxConcurrent;

        internal int Calls => Volatile.Read(ref this.calls);
        internal int MaxConcurrent => Volatile.Read(ref this.maxConcurrent);

        internal SequenceOrdinaryRuntime(
            Queue<Func<CancellationToken, Task<TelegramRuntimeDispatchOutcome>>> steps
        )
        {
            this.steps = steps;
        }

        public async Task<TelegramRuntimeDispatchOutcome> DispatchOnceAsync(
            CancellationToken cancellationToken = default
        )
        {
            Interlocked.Increment(ref this.calls);
            var concurrent = Interlocked.Increment(ref this.inFlight);
            TelegramHostWorkerTests.UpdateMax(ref this.maxConcurrent, concurrent);
            try
            {
                var next = this.steps.Dequeue();
                return await next(cancellationToken);
            }
            finally
            {
                Interlocked.Decrement(ref this.inFlight);
            }
        }
    }

    private sealed class CallbackOrdinaryRuntime : ITelegramOrdinaryTextRuntime
    {
        private readonly Func<CancellationToken, Task<TelegramRuntimeDispatchOutcome>> callback;
        private int calls;
        private int inFlight;
        private int maxConcurrent;

        internal int Calls => Volatile.Read(ref this.calls);
        internal int MaxConcurrent => Volatile.Read(ref this.maxConcurrent);

        internal CallbackOrdinaryRuntime(
            Func<CancellationToken, Task<TelegramRuntimeDispatchOutcome>> callback
        )
        {
            this.callback = callback;
        }

        public async Task<TelegramRuntimeDispatchOutcome> DispatchOnceAsync(
            CancellationToken cancellationToken = default
        )
        {
            Interlocked.Increment(ref this.calls);
            var concurrent = Interlocked.Increment(ref this.inFlight);
            TelegramHostWorkerTests.UpdateMax(ref this.maxConcurrent, concurrent);
            try
            {
                return await this.callback(cancellationToken);
            }
            finally
            {
                Interlocked.Decrement(ref this.inFlight);
            }
        }
    }

    private sealed class SequenceRuntime : ITelegramRuntime
    {
        private readonly Queue<Func<CancellationToken, Task<TelegramRuntimeDispatchOutcome>>> steps;
        private int calls;
        private int inFlight;
        private int maxConcurrent;

        internal int Calls => Volatile.Read(ref this.calls);
        internal int MaxConcurrent => Volatile.Read(ref this.maxConcurrent);

        internal SequenceRuntime(
            Queue<Func<CancellationToken, Task<TelegramRuntimeDispatchOutcome>>> steps
        )
        {
            this.steps = steps;
        }

        public Task<TelegramRuntimeReceiveOutcome> ReceiveAsync(
            string? secretTokenHeader,
            Stream body,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public async Task<TelegramRuntimeDispatchOutcome> DispatchOnceAsync(
            CancellationToken cancellationToken = default
        )
        {
            Interlocked.Increment(ref this.calls);
            var concurrent = Interlocked.Increment(ref this.inFlight);
            TelegramHostWorkerTests.UpdateMax(ref this.maxConcurrent, concurrent);
            try
            {
                var next = this.steps.Dequeue();
                return await next(cancellationToken);
            }
            finally
            {
                Interlocked.Decrement(ref this.inFlight);
            }
        }
    }

    private sealed class CallbackRuntime : ITelegramRuntime
    {
        private readonly Func<CancellationToken, Task<TelegramRuntimeDispatchOutcome>> callback;
        private int calls;
        private int inFlight;
        private int maxConcurrent;

        internal int Calls => Volatile.Read(ref this.calls);
        internal int MaxConcurrent => Volatile.Read(ref this.maxConcurrent);

        internal CallbackRuntime(
            Func<CancellationToken, Task<TelegramRuntimeDispatchOutcome>> callback
        )
        {
            this.callback = callback;
        }

        public Task<TelegramRuntimeReceiveOutcome> ReceiveAsync(
            string? secretTokenHeader,
            Stream body,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public async Task<TelegramRuntimeDispatchOutcome> DispatchOnceAsync(
            CancellationToken cancellationToken = default
        )
        {
            Interlocked.Increment(ref this.calls);
            var concurrent = Interlocked.Increment(ref this.inFlight);
            TelegramHostWorkerTests.UpdateMax(ref this.maxConcurrent, concurrent);
            try
            {
                return await this.callback(cancellationToken);
            }
            finally
            {
                Interlocked.Decrement(ref this.inFlight);
            }
        }
    }

    private static void UpdateMax(ref int target, int value)
    {
        while (true)
        {
            var snapshot = Volatile.Read(ref target);
            if (value <= snapshot)
            {
                return;
            }

            if (Interlocked.CompareExchange(ref target, value, snapshot) == snapshot)
            {
                return;
            }
        }
    }

    private sealed class RecordingStatusReporter : ITelegramDispatchStatusReporter
    {
        internal List<TelegramDispatchFailureKind> Failures { get; } = [];

        public void ReportFailure(TelegramDispatchFailureKind kind)
        {
            lock (this.Failures)
            {
                this.Failures.Add(kind);
            }
        }
    }

    private sealed class DeterministicTimeProvider : TimeProvider
    {
        private readonly object gate = new();
        private readonly Queue<PendingDelay> pending = new();
        private readonly Queue<TaskCompletionSource<PendingDelay>> waiters = new();
        private int delayCount;

        internal int DelayCount => Volatile.Read(ref this.delayCount);

        internal Task<PendingDelay> WaitForNextDelayAsync(TimeSpan timeout)
        {
            lock (this.gate)
            {
                if (this.pending.Count > 0)
                {
                    return Task.FromResult(this.pending.Dequeue());
                }

                var waiter = new TaskCompletionSource<PendingDelay>(
                    TaskCreationOptions.RunContinuationsAsynchronously
                );
                this.waiters.Enqueue(waiter);
                return waiter.Task.WaitAsync(timeout);
            }
        }

        public override ITimer CreateTimer(
            TimerCallback callback,
            object? state,
            TimeSpan dueTime,
            TimeSpan period
        )
        {
            if (dueTime == Timeout.InfiniteTimeSpan)
            {
                return new PendingDelay(callback, state, dueTime);
            }

            Interlocked.Increment(ref this.delayCount);
            var delay = new PendingDelay(callback, state, dueTime);
            TaskCompletionSource<PendingDelay>? waiter = null;
            lock (this.gate)
            {
                if (this.waiters.Count > 0)
                {
                    waiter = this.waiters.Dequeue();
                }
                else
                {
                    this.pending.Enqueue(delay);
                }
            }

            waiter?.TrySetResult(delay);
            return delay;
        }

        internal sealed class PendingDelay : ITimer
        {
            private readonly TimerCallback callback;
            private readonly object? state;
            private int firedOrDisposed;

            internal TimeSpan DueTime { get; }

            internal PendingDelay(TimerCallback callback, object? state, TimeSpan dueTime)
            {
                this.callback = callback;
                this.state = state;
                this.DueTime = dueTime;
            }

            internal void Fire()
            {
                if (Interlocked.Exchange(ref this.firedOrDisposed, 1) == 0)
                {
                    this.callback(this.state);
                }
            }

            public bool Change(TimeSpan dueTime, TimeSpan period) => true;

            public void Dispose() => Interlocked.Exchange(ref this.firedOrDisposed, 1);

            public ValueTask DisposeAsync()
            {
                this.Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }
}
