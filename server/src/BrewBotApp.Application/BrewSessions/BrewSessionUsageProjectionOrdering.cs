namespace BrewBotApp.Application.BrewSessions;

internal static class BrewSessionUsageProjectionOrdering
{
    internal readonly record struct PlanSchedule(
        DateTimeOffset? ScheduledAtUtc,
        DateOnly? ScheduledOn
    )
    {
        public bool HasAnyDate => this.ScheduledAtUtc.HasValue || this.ScheduledOn.HasValue;
    }

    internal static (
        Guid? UniqueLatestPlanId,
        IReadOnlyList<Guid> CandidatePlanIds
    ) ResolveLatestOrCandidates(
        IReadOnlyList<Guid> planIds,
        Dictionary<Guid, PlanSchedule> schedules
    )
    {
        if (planIds.Count == 1)
        {
            return (planIds[0], []);
        }

        // Find the undominated plans under strict partial order:
        // compare UTC instants when both known; else compare ScheduledOn when both known;
        // never invent a local date from UTC for mixed precision.
        var undominated = new List<Guid>();
        foreach (var candidate in planIds)
        {
            var candSched = schedules.GetValueOrDefault(candidate);
            var dominated = false;
            foreach (var other in planIds)
            {
                if (other == candidate)
                {
                    continue;
                }

                var otherSched = schedules.GetValueOrDefault(other);
                if (TryCompare(otherSched, candSched, out var cmp) && cmp > 0)
                {
                    dominated = true;
                    break;
                }
            }

            if (!dominated)
            {
                undominated.Add(candidate);
            }
        }

        if (undominated.Count == 1)
        {
            var best = undominated[0];
            var bestSched = schedules.GetValueOrDefault(best);
            var dominatesAll = planIds.All(other =>
                other == best
                || (
                    TryCompare(bestSched, schedules.GetValueOrDefault(other), out var cmp)
                    && cmp > 0
                )
            );
            if (dominatesAll)
            {
                return (best, []);
            }

            return (null, [.. planIds.OrderBy(id => id)]);
        }

        if (undominated.Count == 0)
        {
            // Contradictory ordering cycle: never return an empty candidate set.
            return (null, [.. planIds.OrderBy(id => id)]);
        }

        return (null, [.. undominated.OrderBy(id => id)]);
    }

    private static bool TryCompare(PlanSchedule left, PlanSchedule right, out int comparison)
    {
        if (left.ScheduledAtUtc.HasValue && right.ScheduledAtUtc.HasValue)
        {
            comparison = left.ScheduledAtUtc.Value.CompareTo(right.ScheduledAtUtc.Value);
            return true;
        }

        if (left.ScheduledOn.HasValue && right.ScheduledOn.HasValue)
        {
            comparison = left.ScheduledOn.Value.CompareTo(right.ScheduledOn.Value);
            return true;
        }

        comparison = 0;
        return false;
    }
}
