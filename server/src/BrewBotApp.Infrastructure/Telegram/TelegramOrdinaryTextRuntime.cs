using BrewBotApp.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Telegram;

/// <summary>
/// Independent single-flight runtime for opt-in recovery of stored ordinary private Telegram text
/// updates using ephemeral seek pagination and the real metered processor.
/// </summary>
internal sealed class TelegramOrdinaryTextRuntime : ITelegramOrdinaryTextRuntime
{
    private const int maxCandidatesPerDispatch = 1;

    private readonly string botKey;
    private readonly IServiceScopeFactory scopeFactory;
    private readonly TelegramPrivateOrdinaryTextProcessor ordinaryTextProcessor;
    private readonly TimeProvider timeProvider;
    private int dispatchInFlight;
    private TelegramDispatchCursor? ordinaryCursor;

    internal TelegramOrdinaryTextRuntime(
        string botKey,
        IServiceScopeFactory scopeFactory,
        TelegramPrivateOrdinaryTextProcessor ordinaryTextProcessor,
        TimeProvider timeProvider
    )
    {
        TelegramInboxLockedRow.ValidateBotKey(botKey, nameof(botKey));
        this.botKey = botKey;
        this.scopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
        this.ordinaryTextProcessor =
            ordinaryTextProcessor ?? throw new ArgumentNullException(nameof(ordinaryTextProcessor));
        this.timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public async Task<TelegramRuntimeDispatchOutcome> DispatchOnceAsync(
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (Interlocked.CompareExchange(ref this.dispatchInFlight, 1, 0) != 0)
        {
            return TelegramRuntimeDispatchOutcome.Busy;
        }

        try
        {
            DateTimeOffset cutoffUtc;
            try
            {
                if (!this.TryGetValidatedCutoffUtc(out cutoffUtc))
                {
                    return TelegramRuntimeDispatchOutcome.Degraded;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception)
            {
                return TelegramRuntimeDispatchOutcome.Degraded;
            }

            IReadOnlyList<TelegramDispatchCandidate>? candidates;
            try
            {
                await using var readScope = this.scopeFactory.CreateAsyncScope();
                var reader =
                    readScope.ServiceProvider.GetRequiredService<ITelegramOrdinaryTextCandidateReader>();
                candidates = await reader
                    .ReadOrdinaryInboxCandidatesAsync(
                        this.botKey,
                        cutoffUtc,
                        TelegramOrdinaryTextRuntime.maxCandidatesPerDispatch,
                        this.ordinaryCursor,
                        cancellationToken
                    )
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception)
            {
                return TelegramRuntimeDispatchOutcome.Degraded;
            }

            cancellationToken.ThrowIfCancellationRequested();

            if (
                candidates is null
                || candidates.Count > TelegramOrdinaryTextRuntime.maxCandidatesPerDispatch
            )
            {
                return TelegramRuntimeDispatchOutcome.Degraded;
            }

            if (candidates.Count == 0)
            {
                this.ordinaryCursor = null;
                return TelegramRuntimeDispatchOutcome.Healthy;
            }

            var candidate = candidates[0];
            if (!TelegramOrdinaryTextRuntime.IsValidOrdinaryCandidate(candidate))
            {
                return TelegramRuntimeDispatchOutcome.Degraded;
            }

            var nextCursor = new TelegramDispatchCursor(candidate.CreatedAtUtc, candidate.QueueId);

            try
            {
                _ = await this
                    .ordinaryTextProcessor.TryProcessAndStageAsync(
                        this.botKey,
                        candidate.WorkId,
                        TelegramRuntimeConfiguration.DispatchLeaseDuration,
                        inventoryGroupEnabled: true,
                        cancellationToken
                    )
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception)
            {
                this.ordinaryCursor = nextCursor;
                return TelegramRuntimeDispatchOutcome.Degraded;
            }

            this.ordinaryCursor = nextCursor;
            return TelegramRuntimeDispatchOutcome.Healthy;
        }
        finally
        {
            Interlocked.Exchange(ref this.dispatchInFlight, 0);
        }
    }

    public override string ToString() =>
        $"{nameof(TelegramOrdinaryTextRuntime)} {{ HasBotKey = true, BotKey = [redacted] }}";

    private bool TryGetValidatedCutoffUtc(out DateTimeOffset cutoffUtc)
    {
        var nowUtc = this.timeProvider.GetUtcNow();
        if (nowUtc.Offset != TimeSpan.Zero)
        {
            cutoffUtc = default;
            return false;
        }

        cutoffUtc = TelegramInboxLockedRow.TruncateToPostgresMicroseconds(nowUtc);
        var remainingTicks = DateTimeOffset.MaxValue.UtcTicks - cutoffUtc.UtcTicks;
        if (TelegramRuntimeConfiguration.DispatchLeaseDuration.Ticks > remainingTicks)
        {
            cutoffUtc = default;
            return false;
        }

        return true;
    }

    private static bool IsValidOrdinaryCandidate(TelegramDispatchCandidate? candidate) =>
        candidate is not null
        && candidate.QueueId != Guid.Empty
        && candidate.WorkId != Guid.Empty
        && candidate.QueueId == candidate.WorkId
        && candidate.CreatedAtUtc.Offset == TimeSpan.Zero
        && candidate.CreatedAtUtc != DateTimeOffset.MinValue;
}
