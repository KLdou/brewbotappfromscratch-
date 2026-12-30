using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.BrewSessions.Queries;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Communication.Turns;
using BrewBotApp.Application.Notifications;

namespace BrewBotApp.Application.Communication.BrewDay;

public sealed class BrewDayReadHandler : IBrewDayReadHandler
{
    public const int DefaultRemindersLimit = 50;

    private const string statusCommand = "/status";
    private const string timersCommand = "/timers";

    private readonly IApplicationActorContext actorContext;
    private readonly IBrewSessionProgressQueries progressQueries;
    private readonly ISessionReminderReadQueries reminderQueries;

    public BrewDayReadHandler(
        IApplicationActorContext actorContext,
        IBrewSessionProgressQueries progressQueries,
        ISessionReminderReadQueries reminderQueries
    )
    {
        this.actorContext = actorContext ?? throw new ArgumentNullException(nameof(actorContext));
        this.progressQueries =
            progressQueries ?? throw new ArgumentNullException(nameof(progressQueries));
        this.reminderQueries =
            reminderQueries ?? throw new ArgumentNullException(nameof(reminderQueries));
    }

    public async Task<BrewDayReadResult> HandleAsync(
        InventoryVerifiedTurnEnvelope envelope,
        BrewDayReadTarget? target,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(envelope);

        var correlationId = envelope.CorrelationId;
        if (correlationId == Guid.Empty)
        {
            return new BrewDayReadResult(BrewDayReadOutcome.InvalidRequest, correlationId);
        }

        if (this.actorContext.UserId == Guid.Empty)
        {
            return new BrewDayReadResult(BrewDayReadOutcome.AuthenticationRequired, correlationId);
        }

        if (
            !envelope.IsIdentityAllowed
            || !envelope.IsIdentityActive
            || envelope.ResolvedUserId == Guid.Empty
            || envelope.ResolvedUserId != this.actorContext.UserId
        )
        {
            return new BrewDayReadResult(BrewDayReadOutcome.PermissionDenied, correlationId);
        }

        if (envelope.UpdateKind != InventoryTurnUpdateKind.TextMessage)
        {
            return new BrewDayReadResult(BrewDayReadOutcome.UnsupportedUpdateKind, correlationId);
        }

        if (string.IsNullOrWhiteSpace(envelope.Text))
        {
            return new BrewDayReadResult(BrewDayReadOutcome.InvalidRequest, correlationId);
        }

        var trimmedText = envelope.Text.Trim();
        var isStatus = string.Equals(
            trimmedText,
            statusCommand,
            StringComparison.OrdinalIgnoreCase
        );
        var isTimers =
            !isStatus
            && string.Equals(trimmedText, timersCommand, StringComparison.OrdinalIgnoreCase);

        if (!isStatus && !isTimers)
        {
            return new BrewDayReadResult(BrewDayReadOutcome.Unhandled, correlationId);
        }

        if (target is null)
        {
            return new BrewDayReadResult(
                BrewDayReadOutcome.SessionSelectionRequired,
                correlationId
            );
        }

        if (
            target.OwnerUserId == Guid.Empty
            || target.BrewSessionId == Guid.Empty
            || target.RemindersOffset < 0
        )
        {
            return new BrewDayReadResult(BrewDayReadOutcome.InvalidRequest, correlationId);
        }

        if (target.OwnerUserId != this.actorContext.UserId)
        {
            return new BrewDayReadResult(BrewDayReadOutcome.PermissionDenied, correlationId);
        }

        if (
            !IsCompleteScope(envelope.ConversationScope)
            || !IsCompleteScope(target.ConversationScope)
        )
        {
            return new BrewDayReadResult(BrewDayReadOutcome.InvalidRequest, correlationId);
        }

        if (!ScopesMatchOrdinal(envelope.ConversationScope!, target.ConversationScope!))
        {
            return new BrewDayReadResult(BrewDayReadOutcome.PermissionDenied, correlationId);
        }

        if (isStatus)
        {
            return await HandleStatusAsync(correlationId, target, cancellationToken);
        }

        return await HandleTimersAsync(correlationId, target, cancellationToken);
    }

    private async Task<BrewDayReadResult> HandleStatusAsync(
        Guid correlationId,
        BrewDayReadTarget target,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var query = new BrewSessionProgressQuery(
            BrewSessionId: target.BrewSessionId,
            AsOf: null,
            IncludeArchived: false
        );
        var queryResult = await this.progressQueries.GetSessionProgressAsync(
            query,
            cancellationToken
        );
        cancellationToken.ThrowIfCancellationRequested();

        if (!queryResult.IsSuccess || queryResult.Value is null)
        {
            return new BrewDayReadResult(
                Outcome: BrewDayReadOutcome.QueryFailed,
                CorrelationId: correlationId,
                QueryFailureKind: queryResult.Error?.Kind ?? QueryFailureKind.InvalidData
            );
        }

        var progress = queryResult.Value;
        if (
            progress.BrewSessionId != target.BrewSessionId
            || progress.CompletedStepCount < 0
            || progress.TotalStepCount < 0
            || progress.CompletedStepCount > progress.TotalStepCount
            || progress.CurrentSteps is null
            || progress.NextSteps is null
        )
        {
            return new BrewDayReadResult(BrewDayReadOutcome.InvalidQueryResponse, correlationId);
        }

        if (
            !TryProjectSteps(progress.CurrentSteps, out var currentSteps)
            || !TryProjectSteps(progress.NextSteps, out var nextSteps)
        )
        {
            return new BrewDayReadResult(BrewDayReadOutcome.InvalidQueryResponse, correlationId);
        }

        var statusView = new BrewDayStatusView(
            BrewSessionId: progress.BrewSessionId,
            Status: progress.Status,
            CompletedStepCount: progress.CompletedStepCount,
            TotalStepCount: progress.TotalStepCount,
            CurrentSteps: currentSteps,
            NextSteps: nextSteps
        );

        return new BrewDayReadResult(
            Outcome: BrewDayReadOutcome.Status,
            CorrelationId: correlationId,
            Status: statusView
        );
    }

    private async Task<BrewDayReadResult> HandleTimersAsync(
        Guid correlationId,
        BrewDayReadTarget target,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var query = new SessionRemindersQuery(
            BrewSessionId: target.BrewSessionId,
            Offset: target.RemindersOffset,
            Limit: DefaultRemindersLimit
        );
        var queryResult = await this.reminderQueries.GetSessionRemindersAsync(
            query,
            cancellationToken
        );
        cancellationToken.ThrowIfCancellationRequested();

        if (!queryResult.IsSuccess || queryResult.Value is null)
        {
            return new BrewDayReadResult(
                Outcome: BrewDayReadOutcome.QueryFailed,
                CorrelationId: correlationId,
                QueryFailureKind: queryResult.Error?.Kind ?? QueryFailureKind.InvalidData
            );
        }

        var page = queryResult.Value;
        if (
            page.BrewSessionId != target.BrewSessionId
            || page.Items is null
            || page.TotalCount < 0
            || page.Offset != target.RemindersOffset
            || page.Limit != DefaultRemindersLimit
            || page.Items.Count > page.Limit
            || page.TotalCount < page.Items.Count
            || (page.Items.Count > 0 && (long)page.Offset + page.Items.Count > page.TotalCount)
            || (page.Items.Count == 0 && page.Offset < page.TotalCount)
        )
        {
            return new BrewDayReadResult(BrewDayReadOutcome.InvalidQueryResponse, correlationId);
        }

        var projectedItems = new BrewDayTimerItem[page.Items.Count];
        for (var i = 0; i < page.Items.Count; i++)
        {
            var item = page.Items[i];
            if (item is null)
            {
                return new BrewDayReadResult(
                    BrewDayReadOutcome.InvalidQueryResponse,
                    correlationId
                );
            }

            projectedItems[i] = new BrewDayTimerItem(
                Kind: item.Kind,
                StepId: item.StepId,
                Status: item.Status,
                PlannedAtUtc: item.PlannedAtUtc,
                NextDueAtUtc: item.NextDueAtUtc,
                IsDue: item.IsDue,
                NotificationId: item.NotificationId
            );
        }

        var isEmpty = page.TotalCount == 0 && projectedItems.Length == 0;
        var hasMore = (long)page.Offset + projectedItems.Length < page.TotalCount;
        var isPartial = !isEmpty && (page.Offset > 0 || projectedItems.Length < page.TotalCount);

        var timersView = new BrewDayTimersView(
            BrewSessionId: page.BrewSessionId,
            AsOfUtc: page.AsOfUtc,
            TotalCount: page.TotalCount,
            Offset: page.Offset,
            Limit: page.Limit,
            IsEmpty: isEmpty,
            IsPartial: isPartial,
            HasMore: hasMore,
            Items: projectedItems
        );

        return new BrewDayReadResult(
            Outcome: BrewDayReadOutcome.Timers,
            CorrelationId: correlationId,
            Timers: timersView
        );
    }

    private static bool TryProjectSteps(
        IReadOnlyList<BrewSessionStepProgressItem> steps,
        out IReadOnlyList<BrewDayStepStatus> projected
    )
    {
        var items = new BrewDayStepStatus[steps.Count];
        for (var i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            if (step is null || step.StepId == Guid.Empty)
            {
                projected = [];
                return false;
            }

            items[i] = new BrewDayStepStatus(
                StepId: step.StepId,
                Name: step.NameSnapshot,
                Status: step.Status,
                RemainingSeconds: step.RemainingSeconds,
                IsOverdue: step.IsOverdue
            );
        }

        projected = items;
        return true;
    }

    private static bool IsCompleteScope(InventoryTurnConversationScope? scope) =>
        scope is not null
        && !string.IsNullOrWhiteSpace(scope.BotKey)
        && !string.IsNullOrWhiteSpace(scope.ChatKey)
        && !string.IsNullOrWhiteSpace(scope.ChannelOrThreadKey);

    private static bool ScopesMatchOrdinal(
        InventoryTurnConversationScope left,
        InventoryTurnConversationScope right
    ) =>
        string.Equals(left.BotKey, right.BotKey, StringComparison.Ordinal)
        && string.Equals(left.ChatKey, right.ChatKey, StringComparison.Ordinal)
        && string.Equals(
            left.ChannelOrThreadKey,
            right.ChannelOrThreadKey,
            StringComparison.Ordinal
        );
}
