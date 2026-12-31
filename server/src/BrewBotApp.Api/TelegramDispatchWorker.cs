using BrewBotApp.Infrastructure.Telegram;

namespace BrewBotApp.Api;

internal sealed class TelegramDispatchWorker : BackgroundService
{
    internal static readonly TimeSpan HealthyDelay = TimeSpan.FromSeconds(1);
    internal static readonly TimeSpan BackoffDelay = TimeSpan.FromSeconds(5);

    private readonly ITelegramRuntime runtime;
    private readonly TimeProvider timeProvider;
    private readonly ITelegramDispatchStatusReporter statusReporter;

    public TelegramDispatchWorker(
        ITelegramRuntime runtime,
        TimeProvider timeProvider,
        ITelegramDispatchStatusReporter statusReporter
    )
    {
        this.runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
        this.timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        this.statusReporter =
            statusReporter ?? throw new ArgumentNullException(nameof(statusReporter));
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        TelegramDispatchWorker.RunLoopAsync(
            this.runtime.DispatchOnceAsync,
            this.timeProvider,
            this.statusReporter,
            stoppingToken
        );

    internal static async Task RunLoopAsync(
        Func<CancellationToken, Task<TelegramRuntimeDispatchOutcome>> dispatchOnceAsync,
        TimeProvider timeProvider,
        ITelegramDispatchStatusReporter statusReporter,
        CancellationToken stoppingToken
    )
    {
        ArgumentNullException.ThrowIfNull(dispatchOnceAsync);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(statusReporter);

        while (!stoppingToken.IsCancellationRequested)
        {
            TimeSpan delay;
            try
            {
                var outcome = await dispatchOnceAsync(stoppingToken).ConfigureAwait(false);
                switch (outcome)
                {
                    case TelegramRuntimeDispatchOutcome.Healthy:
                        delay = TelegramDispatchWorker.HealthyDelay;
                        break;
                    case TelegramRuntimeDispatchOutcome.Degraded:
                        statusReporter.ReportFailure(TelegramDispatchFailureKind.Degraded);
                        delay = TelegramDispatchWorker.BackoffDelay;
                        break;
                    case TelegramRuntimeDispatchOutcome.Busy:
                        statusReporter.ReportFailure(TelegramDispatchFailureKind.Busy);
                        delay = TelegramDispatchWorker.BackoffDelay;
                        break;
                    default:
                        statusReporter.ReportFailure(TelegramDispatchFailureKind.UnknownOutcome);
                        delay = TelegramDispatchWorker.BackoffDelay;
                        break;
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception)
            {
                statusReporter.ReportFailure(TelegramDispatchFailureKind.Error);
                delay = TelegramDispatchWorker.BackoffDelay;
            }

            try
            {
                await Task.Delay(delay, timeProvider, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }
}
