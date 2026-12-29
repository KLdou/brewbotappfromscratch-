using BrewBotApp.Application.BrewSessions;

namespace BrewBotApp.Application.Notifications;

public static class ReminderReadProjection
{
    public static SessionRemindersPage Project(
        Guid brewSessionId,
        Guid brewPlanId,
        Guid planRevisionId,
        ReminderReconciliationInput input,
        int offset,
        int limit
    )
    {
        ArgumentNullException.ThrowIfNull(input);

        if (brewSessionId == Guid.Empty)
        {
            throw new ArgumentException("BrewSessionId must not be empty.", nameof(brewSessionId));
        }

        if (brewPlanId == Guid.Empty)
        {
            throw new ArgumentException("BrewPlanId must not be empty.", nameof(brewPlanId));
        }

        if (planRevisionId == Guid.Empty)
        {
            throw new ArgumentException(
                "PlanRevisionId must not be empty.",
                nameof(planRevisionId)
            );
        }

        if (input.Scope is null)
        {
            throw new ArgumentException(
                "Reconciliation input scope must not be null.",
                nameof(input)
            );
        }

        if (input.Scope.BrewSessionId != brewSessionId)
        {
            throw new ArgumentException(
                "Reconciliation input BrewSessionId must match requested brewSessionId.",
                nameof(input)
            );
        }

        if (input.Scope.BrewPlanId != brewPlanId)
        {
            throw new ArgumentException(
                "Reconciliation input BrewPlanId must match requested brewPlanId.",
                nameof(input)
            );
        }

        if (offset < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(offset), offset, "Offset must be >= 0.");
        }

        if (limit < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(limit), limit, "Limit must be >= 1.");
        }

        var asOfUtc = BrewSessionValidation.NormalizeUtcToMicroseconds(input.Now);
        var decision = ReminderReconciliation.Reconcile(input);

        var existingById = new Dictionary<Guid, ExistingReminderNotification>(input.Existing.Count);
        foreach (var existing in input.Existing)
        {
            existingById[existing.NotificationId] = existing;
        }

        var repeatUpdateById = new Dictionary<Guid, int>(decision.RepeatUpdates.Count);
        foreach (var update in decision.RepeatUpdates)
        {
            repeatUpdateById[update.NotificationId] = update.RepeatSeconds;
        }

        var insertByKey = new Dictionary<string, InsertReminderAction>(
            decision.Inserts.Count,
            StringComparer.Ordinal
        );
        foreach (var insert in decision.Inserts)
        {
            insertByKey[insert.DeduplicationKey] = insert;
        }

        var entries = new List<ProjectedEntry>(decision.EffectiveDueItems.Count);
        foreach (var due in decision.EffectiveDueItems)
        {
            if (due.NotificationId.HasValue)
            {
                var existing = existingById[due.NotificationId.Value];
                var effectiveRepeat = repeatUpdateById.TryGetValue(
                    existing.NotificationId,
                    out var updatedRepeat
                )
                    ? updatedRepeat
                    : existing.RepeatSeconds;

                var item = new SessionReminderItem(
                    Kind: existing.Kind,
                    StepId: existing.StepId,
                    PlannedAtUtc: BrewSessionValidation.NormalizeUtcToMicroseconds(
                        existing.PlannedAtUtc
                    ),
                    BasisActualStartAtUtc: existing.BasisActualStartAtUtc.HasValue
                        ? BrewSessionValidation.NormalizeUtcToMicroseconds(
                            existing.BasisActualStartAtUtc.Value
                        )
                        : null,
                    DelaySeconds: existing.DelaySeconds,
                    NextDueAtUtc: due.DueAtUtc,
                    IsDue: due.IsDue,
                    EffectiveRepeatSeconds: effectiveRepeat,
                    ScheduleGeneration: existing.ScheduleGeneration,
                    Status: existing.Status,
                    LastSuccessfulSentAtUtc: existing.LastSuccessfulSentAtUtc.HasValue
                        ? BrewSessionValidation.NormalizeUtcToMicroseconds(
                            existing.LastSuccessfulSentAtUtc.Value
                        )
                        : null,
                    NotificationId: existing.NotificationId,
                    ConcurrencyVersion: existing.ConcurrencyVersion
                );

                entries.Add(new ProjectedEntry(item, due.DeduplicationKey));
            }
            else
            {
                var insert = insertByKey[due.DeduplicationKey];
                var item = new SessionReminderItem(
                    Kind: insert.Kind,
                    StepId: insert.StepId,
                    PlannedAtUtc: insert.PlannedAtUtc,
                    BasisActualStartAtUtc: insert.BasisActualStartAtUtc,
                    DelaySeconds: insert.DelaySeconds,
                    NextDueAtUtc: due.DueAtUtc,
                    IsDue: due.IsDue,
                    EffectiveRepeatSeconds: insert.RepeatSeconds,
                    ScheduleGeneration: insert.ScheduleGeneration,
                    Status: insert.Status,
                    LastSuccessfulSentAtUtc: null,
                    NotificationId: null,
                    ConcurrencyVersion: null
                );

                entries.Add(new ProjectedEntry(item, due.DeduplicationKey));
            }
        }

        entries.Sort(CompareEntries);

        var totalCount = entries.Count;
        var pageItems =
            offset >= totalCount
                ? Array.Empty<SessionReminderItem>()
                : entries.Skip(offset).Take(limit).Select(static e => e.Item).ToArray();

        return new SessionRemindersPage(
            BrewSessionId: brewSessionId,
            BrewPlanId: brewPlanId,
            PlanRevisionId: planRevisionId,
            AsOfUtc: asOfUtc,
            TotalCount: totalCount,
            Offset: offset,
            Limit: limit,
            Items: pageItems
        );
    }

    private static int CompareEntries(ProjectedEntry a, ProjectedEntry b)
    {
        var cmp = a.Item.NextDueAtUtc.CompareTo(b.Item.NextDueAtUtc);
        if (cmp != 0)
        {
            return cmp;
        }

        cmp = StringComparer.Ordinal.Compare(a.Item.Kind, b.Item.Kind);
        if (cmp != 0)
        {
            return cmp;
        }

        cmp = Nullable.Compare(a.Item.StepId, b.Item.StepId);
        if (cmp != 0)
        {
            return cmp;
        }

        cmp = a.Item.PlannedAtUtc.CompareTo(b.Item.PlannedAtUtc);
        if (cmp != 0)
        {
            return cmp;
        }

        cmp = a.Item.ScheduleGeneration.CompareTo(b.Item.ScheduleGeneration);
        if (cmp != 0)
        {
            return cmp;
        }

        cmp = Nullable.Compare(a.Item.NotificationId, b.Item.NotificationId);
        if (cmp != 0)
        {
            return cmp;
        }

        return StringComparer.Ordinal.Compare(a.DeduplicationKey, b.DeduplicationKey);
    }

    private readonly record struct ProjectedEntry(
        SessionReminderItem Item,
        string DeduplicationKey
    );
}
