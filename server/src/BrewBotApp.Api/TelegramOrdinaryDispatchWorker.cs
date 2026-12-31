using BrewBotApp.Infrastructure.Telegram;

namespace BrewBotApp.Api;

internal sealed class TelegramOrdinaryDispatchWorker : BackgroundService
{
    private readonly ITelegramOrdinaryTextRuntime runtime;
    private readonly TimeProvider timeProvider;
    private readonly ITelegramDispatchStatusReporter statusReporter;

    public TelegramOrdinaryDispatchWorker(
        ITelegramOrdinaryTextRuntime runtime,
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
}
