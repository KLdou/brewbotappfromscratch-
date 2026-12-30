using System.Globalization;
using BrewBotApp.Application.BrewSessions;

namespace BrewBotApp.Application.Notifications;

public static class ReminderReconciliation
{
    public const string KindCustom = "Custom";
    private const int mashPhMinDelaySeconds = 600;
    private const int mashPhMaxDelaySeconds = 1200;

    public static ReminderReconciliationDecision Reconcile(ReminderReconciliationInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(input.Scope);
        ArgumentNullException.ThrowIfNull(input.Desired);
        ArgumentNullException.ThrowIfNull(input.Existing);

        var scope = input.Scope;
        ValidateScope(scope);

        var nowUtc = BrewSessionValidation.NormalizeUtcToMicroseconds(input.Now);

        var desiredByKey = new Dictionary<string, NormalizedCandidate>(StringComparer.Ordinal);
        var desiredSingletonKinds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var candidate in input.Desired)
        {
            var normalized = ValidateAndNormalizeCandidate(candidate, scope);
            if (!desiredByKey.TryAdd(normalized.DeduplicationKey, normalized))
            {
                throw new ArgumentException(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Duplicate desired DeduplicationKey '{normalized.DeduplicationKey}'."
                    ),
                    nameof(input)
                );
            }

            if (IsSingletonRole(normalized.Kind) && !desiredSingletonKinds.Add(normalized.Kind))
            {
                throw new ArgumentException(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Multiple desired targets for singleton reminder role '{normalized.Kind}'."
                    ),
                    nameof(input)
                );
            }
        }

        var seenNotificationIds = new HashSet<Guid>();
        var existingByKey = new Dictionary<string, List<NormalizedExisting>>(
            StringComparer.Ordinal
        );
        var occupiedByKey = new Dictionary<string, HashSet<int>>(StringComparer.Ordinal);

        foreach (var existing in input.Existing)
        {
            var normalized = ValidateAndNormalizeExisting(existing, scope, seenNotificationIds);
            AddOccupiedGeneration(
                occupiedByKey,
                existing.DeduplicationKey,
                existing.ScheduleGeneration
            );
            if (normalized is null)
            {
                // Custom notifications are explicitly left untouched, but still occupy their logical generation.
                continue;
            }

            if (!existingByKey.TryGetValue(normalized.DeduplicationKey, out var list))
            {
                list = [];
                existingByKey[normalized.DeduplicationKey] = list;
            }

            list.Add(normalized);
        }

        if (input.OccupiedGenerations is not null)
        {
            foreach (var occupied in input.OccupiedGenerations)
            {
                ValidateOccupiedGeneration(occupied, scope);
                AddOccupiedGeneration(
                    occupiedByKey,
                    occupied.DeduplicationKey,
                    occupied.ScheduleGeneration
                );
            }
        }

        // Validate history invariants per key before producing any actions.
        var latestByKey = new Dictionary<string, NormalizedExisting>(StringComparer.Ordinal);
        foreach (var pair in existingByKey)
        {
            var key = pair.Key;
            var history = pair.Value;
            history.Sort(static (a, b) => a.ScheduleGeneration.CompareTo(b.ScheduleGeneration));

            NormalizedExisting? activeRow = null;
            for (var i = 0; i < history.Count; i++)
            {
                var current = history[i];
                if (i > 0 && history[i - 1].ScheduleGeneration == current.ScheduleGeneration)
                {
                    throw new ArgumentException(
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Duplicate ScheduleGeneration {current.ScheduleGeneration} for DeduplicationKey '{key}'."
                        ),
                        nameof(input)
                    );
                }

                if (IsActiveStatus(current.Status))
                {
                    if (activeRow is not null)
                    {
                        throw new ArgumentException(
                            string.Create(
                                CultureInfo.InvariantCulture,
                                $"Multiple active notifications exist for DeduplicationKey '{key}'."
                            ),
                            nameof(input)
                        );
                    }

                    activeRow = current;
                }
            }

            var latest = history[^1];
            if (activeRow is not null && activeRow.ScheduleGeneration < latest.ScheduleGeneration)
            {
                throw new ArgumentException(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Active notification generation {activeRow.ScheduleGeneration} is older than latest generation {latest.ScheduleGeneration} for DeduplicationKey '{key}'."
                    ),
                    nameof(input)
                );
            }

            latestByKey[key] = latest;
        }

        var allKeys = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var key in desiredByKey.Keys)
        {
            allKeys.Add(key);
        }

        foreach (var key in latestByKey.Keys)
        {
            allKeys.Add(key);
        }

        var closures = new List<CloseReminderAction>();
        var repeatUpdates = new List<UpdateReminderRepeatAction>();
        var inserts = new List<InsertReminderAction>();
        var effectiveDueItems = new List<EffectiveReminderDue>();

        foreach (var key in allKeys)
        {
            var hasDesired = desiredByKey.TryGetValue(key, out var desired);
            var hasExisting = latestByKey.TryGetValue(key, out var latest);

            if (!hasDesired && hasExisting)
            {
                if (IsActiveStatus(latest!.Status))
                {
                    EnsureVersionIncrementable(latest.ConcurrencyVersion, latest.NotificationId);
                    var isSingletonReplacement =
                        IsSingletonRole(latest.Kind) && desiredSingletonKinds.Contains(latest.Kind);
                    closures.Add(
                        new CloseReminderAction(
                            latest.NotificationId,
                            latest.ConcurrencyVersion,
                            latest.DeduplicationKey,
                            latest.ScheduleGeneration,
                            isSingletonReplacement
                                ? ReminderCloseReason.Superseded
                                : ReminderCloseReason.Cancelled,
                            isSingletonReplacement
                                ? ReminderNotificationStatuses.Superseded
                                : ReminderNotificationStatuses.Cancelled
                        )
                    );
                }

                continue;
            }

            if (hasDesired && !hasExisting)
            {
                var nextGen = AllocateNextGeneration(
                    key,
                    latestManagedGeneration: null,
                    occupiedByKey
                );
                var insert = CreateInsert(desired!, nextGen);
                inserts.Add(insert);
                effectiveDueItems.Add(
                    new EffectiveReminderDue(
                        NotificationId: null,
                        insert.DeduplicationKey,
                        insert.ScheduleGeneration,
                        insert.Kind,
                        insert.Status,
                        insert.PlannedAtUtc,
                        insert.PlannedAtUtc <= nowUtc
                    )
                );
                continue;
            }

            // Both desired and existing exist for this key.
            var isIdentical = IsIdenticalOccurrence(latest!, desired!);
            if (isIdentical)
            {
                if (IsActiveStatus(latest!.Status))
                {
                    var effectiveRepeat = latest.RepeatSeconds;
                    if (
                        latest.RepeatSeconds.HasValue
                        && latest.RepeatSeconds.Value != desired!.RepeatSeconds
                    )
                    {
                        EnsureVersionIncrementable(
                            latest.ConcurrencyVersion,
                            latest.NotificationId
                        );
                        repeatUpdates.Add(
                            new UpdateReminderRepeatAction(
                                latest.NotificationId,
                                latest.ConcurrencyVersion,
                                latest.DeduplicationKey,
                                latest.ScheduleGeneration,
                                desired.RepeatSeconds
                            )
                        );
                        effectiveRepeat = desired.RepeatSeconds;
                    }

                    TryAddEffectiveDueForPreservedActive(
                        latest,
                        effectiveRepeat,
                        nowUtc,
                        effectiveDueItems
                    );
                }
                else if (
                    string.Equals(
                        latest.Status,
                        ReminderNotificationStatuses.Acknowledged,
                        StringComparison.Ordinal
                    )
                )
                {
                    // Acknowledged latest identical occurrence stays silent; never modify acknowledged history.
                }
                else
                {
                    // Superseded or Cancelled: never reopen closed history in place; insert next free above latest.
                    var nextGen = AllocateNextGeneration(
                        key,
                        latest.ScheduleGeneration,
                        occupiedByKey
                    );
                    var insert = CreateInsert(desired!, nextGen);
                    inserts.Add(insert);
                    effectiveDueItems.Add(
                        new EffectiveReminderDue(
                            NotificationId: null,
                            insert.DeduplicationKey,
                            insert.ScheduleGeneration,
                            insert.Kind,
                            insert.Status,
                            insert.PlannedAtUtc,
                            insert.PlannedAtUtc <= nowUtc
                        )
                    );
                }
            }
            else
            {
                // Changed timing, basis, delay, or target/kind.
                if (IsActiveStatus(latest!.Status))
                {
                    EnsureVersionIncrementable(latest.ConcurrencyVersion, latest.NotificationId);
                    closures.Add(
                        new CloseReminderAction(
                            latest.NotificationId,
                            latest.ConcurrencyVersion,
                            latest.DeduplicationKey,
                            latest.ScheduleGeneration,
                            ReminderCloseReason.Superseded,
                            ReminderNotificationStatuses.Superseded
                        )
                    );
                }

                var nextGen = AllocateNextGeneration(key, latest.ScheduleGeneration, occupiedByKey);
                var insert = CreateInsert(desired!, nextGen);
                inserts.Add(insert);
                effectiveDueItems.Add(
                    new EffectiveReminderDue(
                        NotificationId: null,
                        insert.DeduplicationKey,
                        insert.ScheduleGeneration,
                        insert.Kind,
                        insert.Status,
                        insert.PlannedAtUtc,
                        insert.PlannedAtUtc <= nowUtc
                    )
                );
            }
        }

        closures.Sort(
            static (a, b) =>
            {
                var keyCmp = StringComparer.Ordinal.Compare(a.DeduplicationKey, b.DeduplicationKey);
                if (keyCmp != 0)
                {
                    return keyCmp;
                }

                var genCmp = a.ScheduleGeneration.CompareTo(b.ScheduleGeneration);
                return genCmp != 0 ? genCmp : a.NotificationId.CompareTo(b.NotificationId);
            }
        );

        repeatUpdates.Sort(
            static (a, b) =>
            {
                var keyCmp = StringComparer.Ordinal.Compare(a.DeduplicationKey, b.DeduplicationKey);
                if (keyCmp != 0)
                {
                    return keyCmp;
                }

                var genCmp = a.ScheduleGeneration.CompareTo(b.ScheduleGeneration);
                return genCmp != 0 ? genCmp : a.NotificationId.CompareTo(b.NotificationId);
            }
        );

        inserts.Sort(
            static (a, b) =>
            {
                var keyCmp = StringComparer.Ordinal.Compare(a.DeduplicationKey, b.DeduplicationKey);
                return keyCmp != 0 ? keyCmp : a.ScheduleGeneration.CompareTo(b.ScheduleGeneration);
            }
        );

        effectiveDueItems.Sort(
            static (a, b) =>
            {
                var dueCmp = a.DueAtUtc.CompareTo(b.DueAtUtc);
                if (dueCmp != 0)
                {
                    return dueCmp;
                }

                var keyCmp = StringComparer.Ordinal.Compare(a.DeduplicationKey, b.DeduplicationKey);
                if (keyCmp != 0)
                {
                    return keyCmp;
                }

                var genCmp = a.ScheduleGeneration.CompareTo(b.ScheduleGeneration);
                if (genCmp != 0)
                {
                    return genCmp;
                }

                return Nullable.Compare(a.NotificationId, b.NotificationId);
            }
        );

        return new ReminderReconciliationDecision(
            closures,
            repeatUpdates,
            inserts,
            effectiveDueItems
        );
    }

    private static void ValidateScope(ReminderReconciliationScope scope)
    {
        if (scope.UserId == Guid.Empty)
        {
            throw new ArgumentException("Scope UserId must not be empty.", nameof(scope));
        }

        if (scope.BrewPlanId == Guid.Empty)
        {
            throw new ArgumentException("Scope BrewPlanId must not be empty.", nameof(scope));
        }

        if (scope.BrewSessionId == Guid.Empty)
        {
            throw new ArgumentException("Scope BrewSessionId must not be empty.", nameof(scope));
        }
    }

    private static NormalizedCandidate ValidateAndNormalizeCandidate(
        ReminderSchedule.Candidate candidate,
        ReminderReconciliationScope scope
    )
    {
        if (candidate is null)
        {
            throw new ArgumentException("Desired must not contain null entries.");
        }

        if (candidate.UserId != scope.UserId)
        {
            throw new ArgumentException("Desired candidate UserId does not match scope.");
        }

        if (candidate.BrewPlanId != scope.BrewPlanId)
        {
            throw new ArgumentException("Desired candidate BrewPlanId does not match scope.");
        }

        if (candidate.BrewSessionId != scope.BrewSessionId)
        {
            throw new ArgumentException("Desired candidate BrewSessionId does not match scope.");
        }

        if (candidate.StepId == Guid.Empty)
        {
            throw new ArgumentException("Desired candidate StepId must not be empty.");
        }

        if (string.IsNullOrWhiteSpace(candidate.DeduplicationKey))
        {
            throw new ArgumentException("Desired candidate DeduplicationKey must not be empty.");
        }

        if (candidate.DelaySeconds.HasValue && candidate.DelaySeconds.Value < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(candidate),
                candidate.DelaySeconds.Value,
                "DelaySeconds must be non-negative."
            );
        }

        if (candidate.RepeatSeconds < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(candidate),
                candidate.RepeatSeconds,
                "RepeatSeconds must be positive."
            );
        }

        var plannedAtUtc = BrewSessionValidation.NormalizeUtcToMicroseconds(candidate.PlannedAtUtc);
        DateTimeOffset? basisUtc = candidate.BasisActualStartAtUtc.HasValue
            ? BrewSessionValidation.NormalizeUtcToMicroseconds(
                candidate.BasisActualStartAtUtc.Value
            )
            : null;

        ValidateManagedKindAndTargets(
            candidate.Kind,
            candidate.DeduplicationKey,
            candidate.BrewPlanId,
            candidate.BrewSessionId,
            candidate.StepId,
            basisUtc,
            candidate.DelaySeconds
        );

        return new NormalizedCandidate(
            candidate.UserId,
            candidate.BrewPlanId,
            candidate.BrewSessionId,
            candidate.StepId,
            candidate.Kind,
            candidate.DeduplicationKey,
            plannedAtUtc,
            basisUtc,
            candidate.DelaySeconds,
            candidate.RepeatSeconds
        );
    }

    private static NormalizedExisting? ValidateAndNormalizeExisting(
        ExistingReminderNotification existing,
        ReminderReconciliationScope scope,
        HashSet<Guid> seenNotificationIds
    )
    {
        if (existing is null)
        {
            throw new ArgumentException("Existing must not contain null entries.");
        }

        if (existing.NotificationId == Guid.Empty)
        {
            throw new ArgumentException("Existing NotificationId must not be empty.");
        }

        if (!seenNotificationIds.Add(existing.NotificationId))
        {
            throw new ArgumentException(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Duplicate existing NotificationId '{existing.NotificationId:D}'."
                )
            );
        }

        if (existing.UserId != scope.UserId)
        {
            throw new ArgumentException("Existing notification UserId does not match scope.");
        }

        if (existing.BrewPlanId == Guid.Empty)
        {
            throw new ArgumentException("Existing BrewPlanId must not be empty.");
        }

        if (existing.BrewSessionId == Guid.Empty)
        {
            throw new ArgumentException("Existing BrewSessionId must not be empty.");
        }

        if (existing.StepId == Guid.Empty)
        {
            throw new ArgumentException("Existing StepId must not be empty.");
        }

        if (existing.StepId.HasValue && !existing.BrewSessionId.HasValue)
        {
            throw new ArgumentException("Existing StepId requires BrewSessionId.");
        }

        if (existing.BrewSessionId.HasValue && !existing.BrewPlanId.HasValue)
        {
            throw new ArgumentException("Existing BrewSessionId requires BrewPlanId.");
        }

        if (string.IsNullOrWhiteSpace(existing.DeduplicationKey))
        {
            throw new ArgumentException("Existing DeduplicationKey must not be empty.");
        }

        if (!IsValidStatus(existing.Status))
        {
            throw new ArgumentException(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Invalid notification status '{existing.Status}'."
                )
            );
        }

        if (existing.ScheduleGeneration < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(existing),
                existing.ScheduleGeneration,
                "ScheduleGeneration must be at least 1."
            );
        }

        if (existing.ConcurrencyVersion < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(existing),
                existing.ConcurrencyVersion,
                "ConcurrencyVersion must be at least 1."
            );
        }

        if (existing.DelaySeconds.HasValue && existing.DelaySeconds.Value < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(existing),
                existing.DelaySeconds.Value,
                "DelaySeconds must be non-negative."
            );
        }

        if (existing.RepeatSeconds.HasValue && existing.RepeatSeconds.Value < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(existing),
                existing.RepeatSeconds.Value,
                "RepeatSeconds must be positive when specified."
            );
        }

        if (string.Equals(existing.Kind, KindCustom, StringComparison.Ordinal))
        {
            return null;
        }

        if (existing.BrewPlanId != scope.BrewPlanId)
        {
            throw new ArgumentException(
                "Existing managed notification BrewPlanId does not match scope."
            );
        }

        if (existing.BrewSessionId != scope.BrewSessionId)
        {
            throw new ArgumentException(
                "Existing managed notification BrewSessionId does not match scope."
            );
        }

        var plannedAtUtc = BrewSessionValidation.NormalizeUtcToMicroseconds(existing.PlannedAtUtc);
        DateTimeOffset? basisUtc = existing.BasisActualStartAtUtc.HasValue
            ? BrewSessionValidation.NormalizeUtcToMicroseconds(existing.BasisActualStartAtUtc.Value)
            : null;
        DateTimeOffset? lastSentUtc = existing.LastSuccessfulSentAtUtc.HasValue
            ? BrewSessionValidation.NormalizeUtcToMicroseconds(
                existing.LastSuccessfulSentAtUtc.Value
            )
            : null;

        ValidateManagedKindAndTargets(
            existing.Kind,
            existing.DeduplicationKey,
            existing.BrewPlanId.Value,
            existing.BrewSessionId,
            existing.StepId,
            basisUtc,
            existing.DelaySeconds
        );

        return new NormalizedExisting(
            existing.NotificationId,
            existing.UserId,
            existing.BrewPlanId.Value,
            existing.BrewSessionId,
            existing.StepId,
            existing.Kind,
            existing.DeduplicationKey,
            plannedAtUtc,
            basisUtc,
            existing.DelaySeconds,
            existing.ScheduleGeneration,
            existing.RepeatSeconds,
            existing.Status,
            existing.ConcurrencyVersion,
            lastSentUtc
        );
    }

    private static void ValidateManagedKindAndTargets(
        string kind,
        string deduplicationKey,
        Guid brewPlanId,
        Guid? brewSessionId,
        Guid? stepId,
        DateTimeOffset? basisActualStartAtUtc,
        int? delaySeconds
    )
    {
        if (brewPlanId == Guid.Empty)
        {
            throw new ArgumentException("Managed notification requires non-empty BrewPlanId.");
        }

        string expectedKey;
        switch (kind)
        {
            case ReminderSchedule.KindPlanOverdue:
                if (brewSessionId.HasValue || stepId.HasValue)
                {
                    throw new ArgumentException(
                        "PlanOverdue notifications must not have BrewSessionId or StepId."
                    );
                }

                expectedKey = string.Create(
                    CultureInfo.InvariantCulture,
                    $"{ReminderSchedule.KindPlanOverdue}:{brewPlanId:D}"
                );
                break;

            case ReminderSchedule.KindWaterSalts:
                if (!brewSessionId.HasValue || stepId.HasValue)
                {
                    throw new ArgumentException(
                        "WaterSalts notifications require BrewSessionId and null StepId."
                    );
                }

                expectedKey = string.Create(
                    CultureInfo.InvariantCulture,
                    $"{ReminderSchedule.KindWaterSalts}:{brewSessionId.Value:D}"
                );
                break;

            case ReminderSchedule.KindMashPh:
                if (!brewSessionId.HasValue || !stepId.HasValue)
                {
                    throw new ArgumentException(
                        "MashPh notifications require BrewSessionId and StepId."
                    );
                }

                if (
                    !basisActualStartAtUtc.HasValue
                    || !delaySeconds.HasValue
                    || delaySeconds.Value < mashPhMinDelaySeconds
                    || delaySeconds.Value > mashPhMaxDelaySeconds
                )
                {
                    throw new ArgumentException(
                        "MashPh notifications require BasisActualStartAtUtc and DelaySeconds between 600 and 1200."
                    );
                }

                expectedKey = string.Create(
                    CultureInfo.InvariantCulture,
                    $"{ReminderSchedule.KindMashPh}:{brewSessionId.Value:D}:{stepId.Value:D}"
                );
                break;

            case ReminderSchedule.KindStepDue:
            case ReminderSchedule.KindBoilGravity:
            case ReminderSchedule.KindFinalWortGravity:
            case ReminderSchedule.KindIodineTest:
                if (!brewSessionId.HasValue || !stepId.HasValue)
                {
                    throw new ArgumentException(
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"{kind} notifications require BrewSessionId and StepId."
                        )
                    );
                }

                expectedKey = string.Create(
                    CultureInfo.InvariantCulture,
                    $"{kind}:{brewSessionId.Value:D}:{stepId.Value:D}"
                );
                break;

            default:
                throw new ArgumentException(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Invalid managed notification kind '{kind}'."
                    )
                );
        }

        if (!string.Equals(deduplicationKey, expectedKey, StringComparison.Ordinal))
        {
            throw new ArgumentException(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Managed notification DeduplicationKey '{deduplicationKey}' does not match expected '{expectedKey}'."
                )
            );
        }
    }

    private static bool IsSingletonRole(string kind) =>
        string.Equals(kind, ReminderSchedule.KindMashPh, StringComparison.Ordinal)
        || string.Equals(kind, ReminderSchedule.KindBoilGravity, StringComparison.Ordinal)
        || string.Equals(kind, ReminderSchedule.KindFinalWortGravity, StringComparison.Ordinal)
        || string.Equals(kind, ReminderSchedule.KindIodineTest, StringComparison.Ordinal);

    private static bool IsValidStatus(string? status) =>
        string.Equals(status, ReminderNotificationStatuses.Pending, StringComparison.Ordinal)
        || string.Equals(status, ReminderNotificationStatuses.Sent, StringComparison.Ordinal)
        || string.Equals(
            status,
            ReminderNotificationStatuses.Acknowledged,
            StringComparison.Ordinal
        )
        || string.Equals(status, ReminderNotificationStatuses.Failed, StringComparison.Ordinal)
        || string.Equals(status, ReminderNotificationStatuses.Superseded, StringComparison.Ordinal)
        || string.Equals(status, ReminderNotificationStatuses.Cancelled, StringComparison.Ordinal);

    private static bool IsActiveStatus(string status) =>
        string.Equals(status, ReminderNotificationStatuses.Pending, StringComparison.Ordinal)
        || string.Equals(status, ReminderNotificationStatuses.Sent, StringComparison.Ordinal)
        || string.Equals(status, ReminderNotificationStatuses.Failed, StringComparison.Ordinal);

    private static bool IsIdenticalOccurrence(
        NormalizedExisting existing,
        NormalizedCandidate desired
    ) =>
        string.Equals(existing.Kind, desired.Kind, StringComparison.Ordinal)
        && existing.BrewPlanId == desired.BrewPlanId
        && existing.BrewSessionId == desired.BrewSessionId
        && existing.StepId == desired.StepId
        && existing.PlannedAtUtc == desired.PlannedAtUtc
        && existing.BasisActualStartAtUtc == desired.BasisActualStartAtUtc
        && existing.DelaySeconds == desired.DelaySeconds;

    private static InsertReminderAction CreateInsert(
        NormalizedCandidate desired,
        int scheduleGeneration
    ) =>
        new(
            desired.UserId,
            desired.BrewPlanId,
            desired.BrewSessionId,
            desired.StepId,
            desired.Kind,
            desired.DeduplicationKey,
            desired.PlannedAtUtc,
            desired.BasisActualStartAtUtc,
            desired.DelaySeconds,
            scheduleGeneration,
            desired.RepeatSeconds,
            ReminderNotificationStatuses.Pending
        );

    private static void TryAddEffectiveDueForPreservedActive(
        NormalizedExisting existing,
        int? effectiveRepeatSeconds,
        DateTimeOffset nowUtc,
        List<EffectiveReminderDue> effectiveDueItems
    )
    {
        if (
            string.Equals(
                existing.Status,
                ReminderNotificationStatuses.Pending,
                StringComparison.Ordinal
            )
        )
        {
            effectiveDueItems.Add(
                new EffectiveReminderDue(
                    existing.NotificationId,
                    existing.DeduplicationKey,
                    existing.ScheduleGeneration,
                    existing.Kind,
                    existing.Status,
                    existing.PlannedAtUtc,
                    existing.PlannedAtUtc <= nowUtc
                )
            );
            return;
        }

        if (
            string.Equals(
                existing.Status,
                ReminderNotificationStatuses.Sent,
                StringComparison.Ordinal
            )
        )
        {
            if (!existing.LastSuccessfulSentAtUtc.HasValue || !effectiveRepeatSeconds.HasValue)
            {
                return;
            }

            var repeatDueUtc = BrewSessionValidation.AddSecondsOrNull(
                existing.LastSuccessfulSentAtUtc.Value,
                effectiveRepeatSeconds.Value
            );
            if (!repeatDueUtc.HasValue)
            {
                throw new OverflowException(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Clock arithmetic overflow computing repeat due for notification '{existing.NotificationId:D}'."
                    )
                );
            }

            var nextDueUtc =
                repeatDueUtc.Value > existing.PlannedAtUtc
                    ? repeatDueUtc.Value
                    : existing.PlannedAtUtc;

            effectiveDueItems.Add(
                new EffectiveReminderDue(
                    existing.NotificationId,
                    existing.DeduplicationKey,
                    existing.ScheduleGeneration,
                    existing.Kind,
                    existing.Status,
                    nextDueUtc,
                    nextDueUtc <= nowUtc
                )
            );
        }
    }

    private static void ValidateOccupiedGeneration(
        OccupiedReminderGeneration occupied,
        ReminderReconciliationScope scope
    )
    {
        if (occupied is null)
        {
            throw new ArgumentException("OccupiedGenerations must not contain null entries.");
        }

        if (occupied.UserId == Guid.Empty)
        {
            throw new ArgumentException("Occupied generation UserId must not be empty.");
        }

        if (occupied.UserId != scope.UserId)
        {
            throw new ArgumentException("Occupied generation UserId does not match scope.");
        }

        if (string.IsNullOrWhiteSpace(occupied.DeduplicationKey))
        {
            throw new ArgumentException("Occupied generation DeduplicationKey must not be empty.");
        }

        if (occupied.ScheduleGeneration < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(occupied),
                occupied.ScheduleGeneration,
                "Occupied generation ScheduleGeneration must be at least 1."
            );
        }
    }

    private static void AddOccupiedGeneration(
        Dictionary<string, HashSet<int>> occupiedByKey,
        string deduplicationKey,
        int scheduleGeneration
    )
    {
        if (!occupiedByKey.TryGetValue(deduplicationKey, out var set))
        {
            set = [];
            occupiedByKey[deduplicationKey] = set;
        }

        set.Add(scheduleGeneration);
    }

    private static int AllocateNextGeneration(
        string key,
        int? latestManagedGeneration,
        Dictionary<string, HashSet<int>> occupiedByKey
    )
    {
        int candidate;
        if (latestManagedGeneration.HasValue)
        {
            if (latestManagedGeneration.Value == int.MaxValue)
            {
                throw new OverflowException(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"ScheduleGeneration overflow for DeduplicationKey '{key}'."
                    )
                );
            }

            candidate = latestManagedGeneration.Value + 1;
        }
        else
        {
            candidate = 1;
        }

        if (occupiedByKey.TryGetValue(key, out var occupied))
        {
            while (occupied.Contains(candidate))
            {
                if (candidate == int.MaxValue)
                {
                    throw new OverflowException(
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"ScheduleGeneration overflow for DeduplicationKey '{key}'."
                        )
                    );
                }

                candidate++;
            }
        }

        return candidate;
    }

    private static void EnsureVersionIncrementable(long currentVersion, Guid notificationId)
    {
        if (currentVersion == long.MaxValue)
        {
            throw new OverflowException(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"ConcurrencyVersion overflow for notification '{notificationId:D}'."
                )
            );
        }
    }

    private sealed record NormalizedCandidate(
        Guid UserId,
        Guid BrewPlanId,
        Guid? BrewSessionId,
        Guid? StepId,
        string Kind,
        string DeduplicationKey,
        DateTimeOffset PlannedAtUtc,
        DateTimeOffset? BasisActualStartAtUtc,
        int? DelaySeconds,
        int RepeatSeconds
    );

    private sealed record NormalizedExisting(
        Guid NotificationId,
        Guid UserId,
        Guid BrewPlanId,
        Guid? BrewSessionId,
        Guid? StepId,
        string Kind,
        string DeduplicationKey,
        DateTimeOffset PlannedAtUtc,
        DateTimeOffset? BasisActualStartAtUtc,
        int? DelaySeconds,
        int ScheduleGeneration,
        int? RepeatSeconds,
        string Status,
        long ConcurrencyVersion,
        DateTimeOffset? LastSuccessfulSentAtUtc
    );
}
