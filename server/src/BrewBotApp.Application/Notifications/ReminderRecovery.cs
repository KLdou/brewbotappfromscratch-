using System.Globalization;
using BrewBotApp.Application.BrewSessions;

namespace BrewBotApp.Application.Notifications;

public static class ReminderRecovery
{
    public sealed record DueNotificationInput(
        Guid UserId,
        Guid BrewPlanId,
        Guid? BrewSessionId,
        Guid NotificationId,
        DateTimeOffset DueAtUtc
    );

    public sealed record RecoveryItem(
        Guid NotificationId,
        DateTimeOffset DueAtUtc,
        TimeSpan Lateness
    );

    public sealed record RecoveryGroup(
        Guid UserId,
        Guid BrewPlanId,
        Guid? BrewSessionId,
        DateTimeOffset EarliestDueAtUtc,
        IReadOnlyList<RecoveryItem> Items
    );

    public static IReadOnlyList<RecoveryGroup> GroupDue(
        DateTimeOffset now,
        IReadOnlyList<DueNotificationInput> items
    )
    {
        ArgumentNullException.ThrowIfNull(items);

        var nowUtc = BrewSessionValidation.NormalizeUtcToMicroseconds(now);
        var seenByOwnerAndId =
            new Dictionary<
                (Guid UserId, Guid NotificationId),
                (Guid BrewPlanId, Guid? BrewSessionId, DateTimeOffset DueAtUtc)
            >();
        var groupsByKey =
            new Dictionary<
                (Guid UserId, Guid BrewPlanId, Guid? BrewSessionId),
                List<RecoveryItem>
            >();

        foreach (var item in items)
        {
            if (item is null)
            {
                throw new ArgumentException("Items must not contain null entries.", nameof(items));
            }

            if (item.UserId == Guid.Empty)
            {
                throw new ArgumentException("UserId must not be empty.", nameof(items));
            }

            if (item.BrewPlanId == Guid.Empty)
            {
                throw new ArgumentException("BrewPlanId must not be empty.", nameof(items));
            }

            if (item.BrewSessionId == Guid.Empty)
            {
                throw new ArgumentException("BrewSessionId must not be empty.", nameof(items));
            }

            if (item.NotificationId == Guid.Empty)
            {
                throw new ArgumentException("NotificationId must not be empty.", nameof(items));
            }

            var dueUtc = BrewSessionValidation.NormalizeUtcToMicroseconds(item.DueAtUtc);
            var identityKey = (item.UserId, item.NotificationId);
            var normalizedTuple = (item.BrewPlanId, item.BrewSessionId, dueUtc);

            if (seenByOwnerAndId.TryGetValue(identityKey, out var existing))
            {
                if (existing != normalizedTuple)
                {
                    throw new ArgumentException(
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Conflicting duplicate notification '{item.NotificationId:D}' for owner '{item.UserId:D}'."
                        ),
                        nameof(items)
                    );
                }

                continue;
            }

            seenByOwnerAndId[identityKey] = normalizedTuple;

            if (dueUtc > nowUtc)
            {
                continue;
            }

            var groupKey = (item.UserId, item.BrewPlanId, item.BrewSessionId);
            if (!groupsByKey.TryGetValue(groupKey, out var list))
            {
                list = [];
                groupsByKey[groupKey] = list;
            }

            list.Add(new RecoveryItem(item.NotificationId, dueUtc, nowUtc - dueUtc));
        }

        if (groupsByKey.Count == 0)
        {
            return [];
        }

        var groups = new List<RecoveryGroup>(groupsByKey.Count);
        foreach (var (key, list) in groupsByKey)
        {
            list.Sort(
                static (a, b) =>
                {
                    var timeCmp = a.DueAtUtc.CompareTo(b.DueAtUtc);
                    return timeCmp != 0
                        ? timeCmp
                        : StringComparer.Ordinal.Compare(
                            a.NotificationId.ToString("D"),
                            b.NotificationId.ToString("D")
                        );
                }
            );

            groups.Add(
                new RecoveryGroup(
                    key.UserId,
                    key.BrewPlanId,
                    key.BrewSessionId,
                    list[0].DueAtUtc,
                    list
                )
            );
        }

        groups.Sort(
            static (a, b) =>
            {
                var timeCmp = a.EarliestDueAtUtc.CompareTo(b.EarliestDueAtUtc);
                if (timeCmp != 0)
                {
                    return timeCmp;
                }

                var userCmp = StringComparer.Ordinal.Compare(
                    a.UserId.ToString("D"),
                    b.UserId.ToString("D")
                );
                if (userCmp != 0)
                {
                    return userCmp;
                }

                var planCmp = StringComparer.Ordinal.Compare(
                    a.BrewPlanId.ToString("D"),
                    b.BrewPlanId.ToString("D")
                );
                if (planCmp != 0)
                {
                    return planCmp;
                }

                return StringComparer.Ordinal.Compare(
                    a.BrewSessionId?.ToString("D") ?? string.Empty,
                    b.BrewSessionId?.ToString("D") ?? string.Empty
                );
            }
        );

        return groups;
    }
}
