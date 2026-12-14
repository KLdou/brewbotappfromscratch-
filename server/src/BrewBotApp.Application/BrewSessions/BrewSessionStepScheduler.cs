namespace BrewBotApp.Application.BrewSessions;

public static class BrewSessionStepScheduler
{
    public sealed record StepScheduleNode(
        Guid StepId,
        Guid? ParentStepId,
        int Position,
        string Status,
        int? PlannedDurationSeconds,
        int? PlannedRelativeOffsetSeconds,
        DateTimeOffset? EstimatedStartAt,
        DateTimeOffset? EstimatedEndAt,
        DateTimeOffset? ActualStartAt,
        DateTimeOffset? ActualEndAt
    );

    public sealed record StepScheduleEstimate(
        Guid StepId,
        DateTimeOffset? EstimatedStartAt,
        DateTimeOffset? EstimatedEndAt
    );

    public static IReadOnlyList<StepScheduleEstimate> ComputeInitialEstimates(
        DateTimeOffset startedAt,
        IReadOnlyList<StepScheduleNode> steps
    )
    {
        ArgumentNullException.ThrowIfNull(steps);
        if (steps.Count == 0)
        {
            return [];
        }

        var normalizedStart = BrewSessionValidation.NormalizeUtcToMicroseconds(startedAt);
        var byParent = BuildChildrenLookup(steps);
        var resultById = new Dictionary<Guid, StepScheduleEstimate>(steps.Count);

        ScheduleInitialGroup(
            parentId: Guid.Empty,
            initialCursor: normalizedStart,
            hasInitialCursor: true,
            parentAnchor: null,
            byParent,
            resultById
        );

        var ordered = new List<StepScheduleEstimate>(steps.Count);
        foreach (var step in steps)
        {
            if (resultById.TryGetValue(step.StepId, out var estimate))
            {
                ordered.Add(estimate);
            }
            else
            {
                ordered.Add(
                    new StepScheduleEstimate(
                        step.StepId,
                        step.EstimatedStartAt,
                        step.EstimatedEndAt
                    )
                );
            }
        }

        return ordered;
    }

    public static IReadOnlyList<StepScheduleEstimate> RecalculateDependentEstimates(
        IReadOnlyList<StepScheduleNode> steps
    )
    {
        ArgumentNullException.ThrowIfNull(steps);
        if (steps.Count == 0)
        {
            return [];
        }

        var byParent = BuildChildrenLookup(steps);
        var resultById = new Dictionary<Guid, StepScheduleEstimate>(steps.Count);

        RecalculateGroup(
            parentId: Guid.Empty,
            parentAnchor: null,
            initialCursor: null,
            hasInitialCursor: false,
            isRootGroup: true,
            byParent,
            resultById
        );

        var ordered = new List<StepScheduleEstimate>(steps.Count);
        foreach (var step in steps)
        {
            if (resultById.TryGetValue(step.StepId, out var estimate))
            {
                ordered.Add(estimate);
            }
            else
            {
                ordered.Add(
                    new StepScheduleEstimate(
                        step.StepId,
                        step.EstimatedStartAt,
                        step.EstimatedEndAt
                    )
                );
            }
        }

        return ordered;
    }

    private static Dictionary<Guid, List<StepScheduleNode>> BuildChildrenLookup(
        IReadOnlyList<StepScheduleNode> steps
    )
    {
        var byParent = new Dictionary<Guid, List<StepScheduleNode>>();
        var knownIds = steps.Select(s => s.StepId).ToHashSet();

        foreach (var step in steps)
        {
            var key =
                step.ParentStepId.HasValue && knownIds.Contains(step.ParentStepId.Value)
                    ? step.ParentStepId.Value
                    : Guid.Empty;

            if (!byParent.TryGetValue(key, out var list))
            {
                list = [];
                byParent[key] = list;
            }

            list.Add(step);
        }

        foreach (var list in byParent.Values)
        {
            list.Sort(
                static (a, b) =>
                {
                    var cmp = a.Position.CompareTo(b.Position);
                    return cmp != 0 ? cmp : a.StepId.CompareTo(b.StepId);
                }
            );
        }

        return byParent;
    }

    private static void ScheduleInitialGroup(
        Guid parentId,
        DateTimeOffset? initialCursor,
        bool hasInitialCursor,
        DateTimeOffset? parentAnchor,
        Dictionary<Guid, List<StepScheduleNode>> byParent,
        Dictionary<Guid, StepScheduleEstimate> resultById
    )
    {
        if (!byParent.TryGetValue(parentId, out var siblings))
        {
            return;
        }

        var cursor = initialCursor;
        var canChain = hasInitialCursor && cursor.HasValue;

        foreach (var node in siblings)
        {
            if (resultById.ContainsKey(node.StepId))
            {
                continue;
            }

            DateTimeOffset? stepStart = null;
            if (parentAnchor.HasValue && node.PlannedRelativeOffsetSeconds.HasValue)
            {
                stepStart = BrewSessionValidation.AddSecondsOrNull(
                    parentAnchor.Value,
                    node.PlannedRelativeOffsetSeconds.Value
                );
            }
            else if (canChain)
            {
                stepStart = cursor;
            }

            DateTimeOffset? stepEnd =
                stepStart.HasValue && node.PlannedDurationSeconds.HasValue
                    ? BrewSessionValidation.AddSecondsOrNull(
                        stepStart.Value,
                        node.PlannedDurationSeconds.Value
                    )
                    : null;

            resultById[node.StepId] = new StepScheduleEstimate(node.StepId, stepStart, stepEnd);

            ScheduleInitialGroup(
                node.StepId,
                stepStart,
                hasInitialCursor: stepStart.HasValue,
                parentAnchor: stepStart,
                byParent,
                resultById
            );

            if (IsPointOffsetStep(parentAnchor, node))
            {
                continue;
            }

            if (stepEnd.HasValue)
            {
                cursor = stepEnd.Value;
                canChain = true;
            }
            else
            {
                cursor = null;
                canChain = false;
            }
        }
    }

    public static DateTimeOffset? AddSecondsOrNull(DateTimeOffset anchor, int seconds) =>
        BrewSessionValidation.AddSecondsOrNull(anchor, seconds);

    private static bool IsPointOffsetStep(DateTimeOffset? parentAnchor, StepScheduleNode node) =>
        parentAnchor.HasValue
        && node.PlannedRelativeOffsetSeconds.HasValue
        && !node.PlannedDurationSeconds.HasValue;

    private static void RecalculateGroup(
        Guid parentId,
        DateTimeOffset? parentAnchor,
        DateTimeOffset? initialCursor,
        bool hasInitialCursor,
        bool isRootGroup,
        Dictionary<Guid, List<StepScheduleNode>> byParent,
        Dictionary<Guid, StepScheduleEstimate> resultById
    )
    {
        if (!byParent.TryGetValue(parentId, out var siblings))
        {
            return;
        }

        var cursor = initialCursor;
        var canChain = hasInitialCursor && cursor.HasValue;
        var hasSeenPriorActiveOrCompleted = false;
        var hasBrokenChain = false;

        foreach (var node in siblings)
        {
            if (resultById.ContainsKey(node.StepId))
            {
                continue;
            }

            var isPending = string.Equals(node.Status, "Pending", StringComparison.Ordinal);
            if (!isPending)
            {
                resultById[node.StepId] = new StepScheduleEstimate(
                    node.StepId,
                    node.EstimatedStartAt,
                    node.EstimatedEndAt
                );

                var effectiveStart = node.ActualStartAt ?? node.EstimatedStartAt;
                DateTimeOffset? effectiveEnd;
                if (node.ActualEndAt.HasValue)
                {
                    effectiveEnd = node.ActualEndAt;
                }
                else if (node.EstimatedEndAt.HasValue)
                {
                    effectiveEnd = node.EstimatedEndAt;
                }
                else if (effectiveStart.HasValue && node.PlannedDurationSeconds.HasValue)
                {
                    effectiveEnd = BrewSessionValidation.AddSecondsOrNull(
                        effectiveStart.Value,
                        node.PlannedDurationSeconds.Value
                    );
                }
                else
                {
                    effectiveEnd = null;
                }

                RecalculateGroup(
                    node.StepId,
                    parentAnchor: effectiveStart,
                    initialCursor: effectiveStart,
                    hasInitialCursor: effectiveStart.HasValue,
                    isRootGroup: false,
                    byParent,
                    resultById
                );

                if (
                    string.Equals(node.Status, "Skipped", StringComparison.Ordinal)
                    || string.Equals(node.Status, "Cancelled", StringComparison.Ordinal)
                )
                {
                    continue;
                }

                if (IsPointOffsetStep(parentAnchor, node))
                {
                    continue;
                }

                hasSeenPriorActiveOrCompleted = true;
                if (effectiveEnd.HasValue)
                {
                    cursor = effectiveEnd.Value;
                    canChain = true;
                }
                else
                {
                    cursor = null;
                    canChain = false;
                    hasBrokenChain = true;
                }

                continue;
            }

            DateTimeOffset? stepStart = null;
            if (parentAnchor.HasValue && node.PlannedRelativeOffsetSeconds.HasValue)
            {
                stepStart = BrewSessionValidation.AddSecondsOrNull(
                    parentAnchor.Value,
                    node.PlannedRelativeOffsetSeconds.Value
                );
            }
            else if (canChain)
            {
                stepStart = cursor;
            }
            else if (isRootGroup && !hasSeenPriorActiveOrCompleted && !hasBrokenChain)
            {
                stepStart = node.EstimatedStartAt;
            }

            DateTimeOffset? stepEnd =
                stepStart.HasValue && node.PlannedDurationSeconds.HasValue
                    ? BrewSessionValidation.AddSecondsOrNull(
                        stepStart.Value,
                        node.PlannedDurationSeconds.Value
                    )
                    : null;

            resultById[node.StepId] = new StepScheduleEstimate(node.StepId, stepStart, stepEnd);

            RecalculateGroup(
                node.StepId,
                parentAnchor: stepStart,
                initialCursor: stepStart,
                hasInitialCursor: stepStart.HasValue,
                isRootGroup: false,
                byParent,
                resultById
            );

            if (IsPointOffsetStep(parentAnchor, node))
            {
                continue;
            }

            if (stepEnd.HasValue)
            {
                cursor = stepEnd.Value;
                canChain = true;
            }
            else
            {
                cursor = null;
                canChain = false;
                hasBrokenChain = true;
            }
        }
    }
}
