using System.Globalization;
using BrewBotApp.Application.BrewSessions;

namespace BrewBotApp.Application.Notifications;

public static class PlanReminderSchedule
{
    private const int minRepeatSeconds = 1;
    private const int maxRepeatSeconds = 86400;

    public sealed record PlanInput(
        Guid UserId,
        Guid BrewPlanId,
        string PlanStatus,
        bool IsArchived,
        bool IsFrozen,
        bool HasStartedSession,
        bool GlobalRemindersEnabled,
        int RepeatSeconds,
        string SchedulePrecision,
        DateOnly? ScheduledOn,
        DateTimeOffset? ScheduledAt,
        string? ScheduleTimeZone
    );

    public static IReadOnlyList<ReminderSchedule.Candidate> ForPlan(PlanInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        if (input.UserId == Guid.Empty)
        {
            throw new ArgumentException("UserId must not be empty.", nameof(input));
        }

        if (input.BrewPlanId == Guid.Empty)
        {
            throw new ArgumentException("BrewPlanId must not be empty.", nameof(input));
        }

        if (
            input.GlobalRemindersEnabled
            && (input.RepeatSeconds < minRepeatSeconds || input.RepeatSeconds > maxRepeatSeconds)
        )
        {
            throw new ArgumentOutOfRangeException(
                nameof(input),
                input.RepeatSeconds,
                "RepeatSeconds must be between 1 and 86400 when reminders are enabled."
            );
        }

        if (
            !input.GlobalRemindersEnabled
            || input.IsArchived
            || input.IsFrozen
            || input.HasStartedSession
            || !string.Equals(input.PlanStatus, "Planned", StringComparison.Ordinal)
        )
        {
            return [];
        }

        var plannedAtUtc = ResolveOverdueAtUtc(input);
        if (!plannedAtUtc.HasValue)
        {
            return [];
        }

        return
        [
            new ReminderSchedule.Candidate(
                input.UserId,
                input.BrewPlanId,
                BrewSessionId: null,
                StepId: null,
                ReminderSchedule.KindPlanOverdue,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{ReminderSchedule.KindPlanOverdue}:{input.BrewPlanId:D}"
                ),
                plannedAtUtc.Value,
                BasisActualStartAtUtc: null,
                DelaySeconds: null,
                input.RepeatSeconds
            ),
        ];
    }

    private static DateTimeOffset? ResolveOverdueAtUtc(PlanInput input)
    {
        if (string.Equals(input.SchedulePrecision, "Instant", StringComparison.Ordinal))
        {
            return input.ScheduledAt.HasValue
                ? BrewSessionValidation.NormalizeUtcToMicroseconds(input.ScheduledAt.Value)
                : null;
        }

        if (string.Equals(input.SchedulePrecision, "Date", StringComparison.Ordinal))
        {
            if (
                !input.ScheduledOn.HasValue
                || input.ScheduledOn.Value == DateOnly.MaxValue
                || string.IsNullOrWhiteSpace(input.ScheduleTimeZone)
            )
            {
                return null;
            }

            if (
                !TimeZoneInfo.TryFindSystemTimeZoneById(
                    input.ScheduleTimeZone.Trim(),
                    out var timeZone
                )
            )
            {
                return null;
            }

            var nextDay = input.ScheduledOn.Value.AddDays(1);
            var localCandidate = nextDay.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);

            while (timeZone.IsInvalidTime(localCandidate))
            {
                if (localCandidate > DateTime.MaxValue.AddMinutes(-1))
                {
                    return null;
                }

                localCandidate = localCandidate.AddMinutes(1);
            }

            var offset = timeZone.IsAmbiguousTime(localCandidate)
                ? GetMaxOffset(timeZone.GetAmbiguousTimeOffsets(localCandidate))
                : timeZone.GetUtcOffset(localCandidate);

            var utcTicks = localCandidate.Ticks - offset.Ticks;
            if (
                utcTicks < DateTimeOffset.MinValue.Ticks
                || utcTicks > DateTimeOffset.MaxValue.Ticks
            )
            {
                return null;
            }

            return BrewSessionValidation.NormalizeUtcToMicroseconds(
                new DateTimeOffset(utcTicks, TimeSpan.Zero)
            );
        }

        return null;
    }

    private static TimeSpan GetMaxOffset(TimeSpan[] offsets)
    {
        var max = offsets[0];
        for (var i = 1; i < offsets.Length; i++)
        {
            if (offsets[i] > max)
            {
                max = offsets[i];
            }
        }

        return max;
    }
}
