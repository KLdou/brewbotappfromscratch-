using System.Globalization;
using BrewBotApp.Application.BrewSessions;

namespace BrewBotApp.Application.Notifications;

public static class ReminderSchedule
{
    public const string KindStepDue = "StepDue";
    public const string KindMashPh = "MashPh";
    public const int MashPhDelaySeconds = 900;

    public sealed record SessionInput(
        Guid UserId,
        Guid BrewPlanId,
        Guid BrewSessionId,
        string SessionStatus,
        bool IsArchived,
        bool GlobalRemindersEnabled,
        bool SessionRemindersEnabled,
        int RepeatSeconds,
        Guid? MashInStepId,
        IReadOnlyList<BrewSessionStepScheduler.StepScheduleNode> Steps
    );

    public sealed record Candidate(
        Guid UserId,
        Guid BrewPlanId,
        Guid BrewSessionId,
        Guid StepId,
        string Kind,
        string DeduplicationKey,
        DateTimeOffset PlannedAtUtc,
        DateTimeOffset? BasisActualStartAtUtc,
        int? DelaySeconds,
        int RepeatSeconds
    );

    public static IReadOnlyList<Candidate> ForSession(SessionInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(input.Steps);

        if (input.UserId == Guid.Empty)
        {
            throw new ArgumentException("UserId must not be empty.", nameof(input));
        }

        if (input.BrewPlanId == Guid.Empty)
        {
            throw new ArgumentException("BrewPlanId must not be empty.", nameof(input));
        }

        if (input.BrewSessionId == Guid.Empty)
        {
            throw new ArgumentException("BrewSessionId must not be empty.", nameof(input));
        }

        if (input.MashInStepId == Guid.Empty)
        {
            throw new ArgumentException("MashInStepId must not be empty.", nameof(input));
        }

        var seenStepIds = new HashSet<Guid>();
        foreach (var step in input.Steps)
        {
            if (step is null)
            {
                throw new ArgumentException("Steps must not contain null entries.", nameof(input));
            }

            if (step.StepId == Guid.Empty)
            {
                throw new ArgumentException("StepId must not be empty.", nameof(input));
            }

            if (!seenStepIds.Add(step.StepId))
            {
                throw new ArgumentException(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Duplicate StepId '{step.StepId:D}' in reminder schedule input."
                    ),
                    nameof(input)
                );
            }
        }

        var remindersEnabled = input.GlobalRemindersEnabled && input.SessionRemindersEnabled;
        if (remindersEnabled && input.RepeatSeconds < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(input),
                input.RepeatSeconds,
                "RepeatSeconds must be positive when reminders are enabled."
            );
        }

        if (!remindersEnabled || input.IsArchived || !IsActiveSessionStatus(input.SessionStatus))
        {
            return [];
        }

        var candidates = new List<Candidate>();
        foreach (var step in input.Steps)
        {
            if (
                string.Equals(step.Status, "Cancelled", StringComparison.Ordinal)
                || string.Equals(step.Status, "Skipped", StringComparison.Ordinal)
            )
            {
                continue;
            }

            if (
                input.MashInStepId.HasValue
                && step.StepId == input.MashInStepId.Value
                && step.ActualStartAt.HasValue
                && (
                    string.Equals(step.Status, "Active", StringComparison.Ordinal)
                    || string.Equals(step.Status, "Completed", StringComparison.Ordinal)
                )
            )
            {
                var basisUtc = BrewSessionValidation.NormalizeUtcToMicroseconds(
                    step.ActualStartAt.Value
                );
                var mashPhAtUtc = BrewSessionValidation.AddSecondsOrNull(
                    basisUtc,
                    MashPhDelaySeconds
                );
                if (mashPhAtUtc.HasValue)
                {
                    candidates.Add(
                        new Candidate(
                            input.UserId,
                            input.BrewPlanId,
                            input.BrewSessionId,
                            step.StepId,
                            KindMashPh,
                            FormatLogicalKey(KindMashPh, input.BrewSessionId, step.StepId),
                            mashPhAtUtc.Value,
                            basisUtc,
                            MashPhDelaySeconds,
                            input.RepeatSeconds
                        )
                    );
                }
            }

            if (
                string.Equals(step.Status, "Active", StringComparison.Ordinal)
                && !step.ActualEndAt.HasValue
                && step.ActualStartAt.HasValue
            )
            {
                var basisUtc = BrewSessionValidation.NormalizeUtcToMicroseconds(
                    step.ActualStartAt.Value
                );
                DateTimeOffset? stepDueAtUtc = null;
                int? delaySeconds = null;

                if (step.PlannedDurationSeconds.HasValue)
                {
                    if (step.PlannedDurationSeconds.Value >= 0)
                    {
                        stepDueAtUtc = BrewSessionValidation.AddSecondsOrNull(
                            basisUtc,
                            step.PlannedDurationSeconds.Value
                        );
                        delaySeconds = step.PlannedDurationSeconds.Value;
                    }
                }
                else if (step.EstimatedEndAt.HasValue)
                {
                    stepDueAtUtc = BrewSessionValidation.NormalizeUtcToMicroseconds(
                        step.EstimatedEndAt.Value
                    );
                }

                if (stepDueAtUtc.HasValue)
                {
                    candidates.Add(
                        new Candidate(
                            input.UserId,
                            input.BrewPlanId,
                            input.BrewSessionId,
                            step.StepId,
                            KindStepDue,
                            FormatLogicalKey(KindStepDue, input.BrewSessionId, step.StepId),
                            stepDueAtUtc.Value,
                            basisUtc,
                            delaySeconds,
                            input.RepeatSeconds
                        )
                    );
                }
            }
        }

        candidates.Sort(
            static (a, b) =>
            {
                var timeCmp = a.PlannedAtUtc.CompareTo(b.PlannedAtUtc);
                return timeCmp != 0
                    ? timeCmp
                    : StringComparer.Ordinal.Compare(a.DeduplicationKey, b.DeduplicationKey);
            }
        );

        return candidates;
    }

    private static bool IsActiveSessionStatus(string? status) =>
        string.Equals(status, "Brewing", StringComparison.Ordinal)
        || string.Equals(status, "Fermenting", StringComparison.Ordinal)
        || string.Equals(status, "Packaging", StringComparison.Ordinal);

    private static string FormatLogicalKey(string kind, Guid sessionId, Guid stepId) =>
        string.Create(CultureInfo.InvariantCulture, $"{kind}:{sessionId:D}:{stepId:D}");
}
