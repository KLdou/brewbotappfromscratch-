using BrewBotApp.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Telegram;

/// <summary>
/// Executes one explicit bounded recovery pass over a single bot's stored private slash inbox and
/// reply outbox lanes using fresh scopes for discovery and existing fenced processors for work.
/// </summary>
internal sealed class TelegramDispatchPassRunner
{
    internal const int MinBatchSize = 1;
    internal const int MaxBatchSize = 32;

    private readonly IServiceScopeFactory scopeFactory;
    private readonly TelegramPrivateSlashProcessor slashProcessor;
    private readonly TelegramReplyDeliveryWorker replyDeliveryWorker;
    private readonly TimeProvider timeProvider;

    public TelegramDispatchPassRunner(
        IServiceScopeFactory scopeFactory,
        TelegramPrivateSlashProcessor slashProcessor,
        TelegramReplyDeliveryWorker replyDeliveryWorker,
        TimeProvider timeProvider
    )
    {
        this.scopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
        this.slashProcessor =
            slashProcessor ?? throw new ArgumentNullException(nameof(slashProcessor));
        this.replyDeliveryWorker =
            replyDeliveryWorker ?? throw new ArgumentNullException(nameof(replyDeliveryWorker));
        this.timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public async Task<TelegramDispatchPassResult> RunPassAsync(
        TelegramDispatchPassRequest request,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        TelegramDispatchPassRunner.ValidateRequest(request);
        cancellationToken.ThrowIfCancellationRequested();

        var inboxNowUtc = this.GetValidatedUtcNow();
        TelegramDispatchPassRunner.ValidateLeaseFitsUtcBounds(
            inboxNowUtc,
            request.InboxLeaseDuration,
            nameof(request)
        );
        TelegramDispatchPassRunner.ValidateLeaseFitsUtcBounds(
            inboxNowUtc,
            request.ReplyLeaseDuration,
            nameof(request)
        );

        var (inboxCounts, nextInboxCursor) = await this.RunInboxLaneAsync(
            request,
            inboxNowUtc,
            cancellationToken
        );

        cancellationToken.ThrowIfCancellationRequested();

        var replyNowUtc = this.GetValidatedUtcNow();
        var (replyCounts, nextReplyCursor) = await this.RunReplyLaneAsync(
            request,
            replyNowUtc,
            cancellationToken
        );

        return new TelegramDispatchPassResult(
            inboxCounts,
            replyCounts,
            nextInboxCursor,
            nextReplyCursor
        );
    }

    private async Task<(
        TelegramDispatchInboxCounts Counts,
        TelegramDispatchCursor? NextCursor
    )> RunInboxLaneAsync(
        TelegramDispatchPassRequest request,
        DateTimeOffset cutoffUtc,
        CancellationToken cancellationToken
    )
    {
        IReadOnlyList<TelegramDispatchCandidate>? candidates;
        try
        {
            await using var scope = this.scopeFactory.CreateAsyncScope();
            var reader =
                scope.ServiceProvider.GetRequiredService<ITelegramDispatchCandidateReader>();
            candidates = await reader.ReadInboxCandidatesAsync(
                request.BotKey,
                cutoffUtc,
                request.InboxBatchSize,
                request.InboxAfter,
                cancellationToken
            );
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            return (
                new TelegramDispatchInboxCounts(0, 0, 0, 0, 0, DiscoveryFailed: true),
                request.InboxAfter
            );
        }

        if (candidates is null)
        {
            return (
                new TelegramDispatchInboxCounts(0, 0, 0, 0, 0, DiscoveryFailed: true),
                request.InboxAfter
            );
        }

        var pageCount = Math.Min(candidates.Count, request.InboxBatchSize);
        var nextCursor = TelegramDispatchPassRunner.ComputeNextCursor(
            candidates,
            pageCount,
            request.InboxBatchSize,
            request.InboxAfter
        );

        var seenWorkIds = new HashSet<Guid>();
        var staged = 0;
        var unavailable = 0;
        var failed = 0;
        var skippedDuplicates = 0;

        for (var i = 0; i < pageCount; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var candidate = candidates[i];
            if (!TelegramDispatchPassRunner.IsValidCandidate(candidate))
            {
                failed++;
                continue;
            }

            if (!seenWorkIds.Add(candidate.WorkId))
            {
                skippedDuplicates++;
                continue;
            }

            bool processed;
            try
            {
                processed = await this.slashProcessor.TryProcessAndStageAsync(
                    request.BotKey,
                    candidate.WorkId,
                    request.InboxLeaseDuration,
                    target: null,
                    inventoryGroupEnabled: true,
                    cancellationToken
                );
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception)
            {
                failed++;
                continue;
            }

            if (processed)
            {
                staged++;
            }
            else
            {
                unavailable++;
            }
        }

        return (
            new TelegramDispatchInboxCounts(
                pageCount,
                staged,
                unavailable,
                failed,
                skippedDuplicates,
                DiscoveryFailed: false
            ),
            nextCursor
        );
    }

    private async Task<(
        TelegramDispatchReplyCounts Counts,
        TelegramDispatchCursor? NextCursor
    )> RunReplyLaneAsync(
        TelegramDispatchPassRequest request,
        DateTimeOffset cutoffUtc,
        CancellationToken cancellationToken
    )
    {
        IReadOnlyList<TelegramDispatchCandidate>? candidates;
        try
        {
            await using var scope = this.scopeFactory.CreateAsyncScope();
            var reader =
                scope.ServiceProvider.GetRequiredService<ITelegramDispatchCandidateReader>();
            candidates = await reader.ReadReplyCandidatesAsync(
                request.BotKey,
                cutoffUtc,
                request.ReplyBatchSize,
                request.ReplyAfter,
                cancellationToken
            );
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            return (
                new TelegramDispatchReplyCounts(0, 0, 0, 0, 0, 0, 0, 0, DiscoveryFailed: true),
                request.ReplyAfter
            );
        }

        if (candidates is null)
        {
            return (
                new TelegramDispatchReplyCounts(0, 0, 0, 0, 0, 0, 0, 0, DiscoveryFailed: true),
                request.ReplyAfter
            );
        }

        var pageCount = Math.Min(candidates.Count, request.ReplyBatchSize);
        var nextCursor = TelegramDispatchPassRunner.ComputeNextCursor(
            candidates,
            pageCount,
            request.ReplyBatchSize,
            request.ReplyAfter
        );

        var seenMessageIds = new HashSet<Guid>();
        var sent = 0;
        var suppressed = 0;
        var releasedForRetry = 0;
        var ambiguous = 0;
        var unavailable = 0;
        var failed = 0;
        var skippedDuplicates = 0;

        for (var i = 0; i < pageCount; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var candidate = candidates[i];
            if (!TelegramDispatchPassRunner.IsValidCandidate(candidate))
            {
                failed++;
                continue;
            }

            if (!seenMessageIds.Add(candidate.WorkId))
            {
                skippedDuplicates++;
                continue;
            }

            TelegramReplyDeliveryOutcome outcome;
            try
            {
                outcome = await this.replyDeliveryWorker.TryDeliverAsync(
                    request.BotKey,
                    candidate.WorkId,
                    request.ReplyLeaseDuration,
                    cancellationToken
                );
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception)
            {
                failed++;
                continue;
            }

            switch (outcome)
            {
                case TelegramReplyDeliveryOutcome.Sent:
                    sent++;
                    break;
                case TelegramReplyDeliveryOutcome.Suppressed:
                    suppressed++;
                    break;
                case TelegramReplyDeliveryOutcome.ReleasedForRetry:
                    releasedForRetry++;
                    break;
                case TelegramReplyDeliveryOutcome.Ambiguous:
                    ambiguous++;
                    break;
                case TelegramReplyDeliveryOutcome.Unavailable:
                    unavailable++;
                    break;
                default:
                    failed++;
                    break;
            }
        }

        return (
            new TelegramDispatchReplyCounts(
                pageCount,
                sent,
                suppressed,
                releasedForRetry,
                ambiguous,
                unavailable,
                failed,
                skippedDuplicates,
                DiscoveryFailed: false
            ),
            nextCursor
        );
    }

    private DateTimeOffset GetValidatedUtcNow()
    {
        var nowUtc = this.timeProvider.GetUtcNow();
        if (nowUtc.Offset != TimeSpan.Zero)
        {
            throw new InvalidOperationException("TimeProvider must return UTC timestamps.");
        }

        return TelegramInboxLockedRow.TruncateToPostgresMicroseconds(nowUtc);
    }

    private static TelegramDispatchCursor? ComputeNextCursor(
        IReadOnlyList<TelegramDispatchCandidate> candidates,
        int pageCount,
        int batchSize,
        TelegramDispatchCursor? fallbackCursor
    )
    {
        if (pageCount < batchSize)
        {
            return null;
        }

        for (var i = pageCount - 1; i >= 0; i--)
        {
            var candidate = candidates[i];
            if (TelegramDispatchPassRunner.IsValidCandidate(candidate))
            {
                return new TelegramDispatchCursor(candidate.CreatedAtUtc, candidate.QueueId);
            }
        }

        return fallbackCursor;
    }

    private static bool IsValidCandidate(TelegramDispatchCandidate? candidate) =>
        candidate is not null
        && candidate.QueueId != Guid.Empty
        && candidate.WorkId != Guid.Empty
        && candidate.CreatedAtUtc.Offset == TimeSpan.Zero;

    private static void ValidateRequest(TelegramDispatchPassRequest request)
    {
        TelegramInboxLockedRow.ValidateBotKey(request.BotKey, nameof(request));
        TelegramDispatchPassRunner.ValidateBatchSize(request.InboxBatchSize, nameof(request));
        TelegramDispatchPassRunner.ValidateBatchSize(request.ReplyBatchSize, nameof(request));
        TelegramDispatchPassRunner.ValidateLeaseDuration(
            request.InboxLeaseDuration,
            nameof(request)
        );
        TelegramDispatchPassRunner.ValidateLeaseDuration(
            request.ReplyLeaseDuration,
            nameof(request)
        );
        TelegramDispatchPassRunner.ValidateCursor(request.InboxAfter, nameof(request));
        TelegramDispatchPassRunner.ValidateCursor(request.ReplyAfter, nameof(request));
    }

    internal static void ValidateBatchSize(int batchSize, string paramName)
    {
        if (
            batchSize < TelegramDispatchPassRunner.MinBatchSize
            || batchSize > TelegramDispatchPassRunner.MaxBatchSize
        )
        {
            throw new ArgumentOutOfRangeException(
                paramName,
                $"Batch size must be between {TelegramDispatchPassRunner.MinBatchSize} and {TelegramDispatchPassRunner.MaxBatchSize}."
            );
        }
    }

    internal static void ValidateCursor(TelegramDispatchCursor? cursor, string paramName)
    {
        if (cursor is null)
        {
            return;
        }

        if (cursor.QueueId == Guid.Empty)
        {
            throw new ArgumentException("Cursor QueueId must not be empty.", paramName);
        }

        if (cursor.CreatedAtUtc.Offset != TimeSpan.Zero)
        {
            throw new ArgumentException("Cursor CreatedAtUtc must use UTC offset.", paramName);
        }
    }

    private static void ValidateLeaseDuration(TimeSpan leaseDuration, string paramName)
    {
        if (leaseDuration.Ticks < TelegramInboxLockedRow.PostgresMicrosecondTicks)
        {
            throw new ArgumentOutOfRangeException(
                paramName,
                "Lease duration must be positive and at least one microsecond."
            );
        }
    }

    private static void ValidateLeaseFitsUtcBounds(
        DateTimeOffset nowUtc,
        TimeSpan leaseDuration,
        string paramName
    )
    {
        var remainingTicks = DateTimeOffset.MaxValue.UtcTicks - nowUtc.UtcTicks;
        if (leaseDuration.Ticks > remainingTicks)
        {
            throw new ArgumentOutOfRangeException(
                paramName,
                "Lease duration exceeds the maximum representable UTC timestamp."
            );
        }
    }
}
