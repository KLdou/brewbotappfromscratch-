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

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            TimeSpan delay;
            try
            {
                var outcome = await this
                    .runtime.DispatchOnceAsync(stoppingToken)
                    .ConfigureAwait(false);
                switch (outcome)
                {
                    case TelegramRuntimeDispatchOutcome.Healthy:
                        delay = TelegramDispatchWorker.HealthyDelay;
                        break;
                    case TelegramRuntimeDispatchOutcome.Degraded:
                        this.statusReporter.ReportFailure(TelegramDispatchFailureKind.Degraded);
                        delay = TelegramDispatchWorker.BackoffDelay;
                        break;
                    case TelegramRuntimeDispatchOutcome.Busy:
                        this.statusReporter.ReportFailure(TelegramDispatchFailureKind.Busy);
                        delay = TelegramDispatchWorker.BackoffDelay;
                        break;
                    default:
                        this.statusReporter.ReportFailure(
                            TelegramDispatchFailureKind.UnknownOutcome
                        );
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
                this.statusReporter.ReportFailure(TelegramDispatchFailureKind.Error);
                delay = TelegramDispatchWorker.BackoffDelay;
            }

            try
            {
                await Task.Delay(delay, this.timeProvider, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }
}
