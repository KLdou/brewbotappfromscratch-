using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed class BrewSessionProgressReadRepository : IBrewSessionProgressReadRepository
{
    private readonly IUnitOfWork unitOfWork;
    private readonly TimeProvider timeProvider;

    public BrewSessionProgressReadRepository(IUnitOfWork unitOfWork, TimeProvider timeProvider)
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        this.timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public async Task<QueryResult<BrewSessionProgress>> GetSessionProgressAsync(
        Guid ownerId,
        BrewSessionProgressQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateOwner(ownerId);
        ArgumentNullException.ThrowIfNull(query);
        if (query.BrewSessionId == Guid.Empty)
        {
            throw new ArgumentException("Brew session id must not be empty.", nameof(query));
        }

        var root = await BuildSessionRootQueryable(
                this.unitOfWork.GetTable<BrewSessionRow>(),
                this.unitOfWork.GetTable<BrewPlanRevisionRow>(),
                ownerId,
                query.BrewSessionId,
                query.IncludeArchived
            )
            .FirstOrDefaultAsync(cancellationToken);

        if (root is null)
        {
            return QueryResult<BrewSessionProgress>.Failure(
                new QueryError(QueryFailureKind.NotFound, "BrewSessionId")
            );
        }

        if (
            root.BrewPlanId == Guid.Empty
            || root.PlanRevisionId == Guid.Empty
            || root.FrozenRevision is null
            || root.FrozenRevision.Id != root.PlanRevisionId
            || root.FrozenRevision.RevisionNumber < 1
            || string.IsNullOrWhiteSpace(root.FrozenRevision.NameSnapshot)
        )
        {
            return QueryResult<BrewSessionProgress>.Failure(
                new QueryError(QueryFailureKind.InvalidData, "PlanRevisionId")
            );
        }

        var stepRows = await BuildSessionStepsQueryable(
                this.unitOfWork.GetTable<BrewSessionStepRow>(),
                ownerId,
                root.BrewSessionId,
                root.BrewPlanId,
                root.PlanRevisionId
            )
            .ToListAsync(cancellationToken);

        IReadOnlyDictionary<Guid, PlanStepTargetProjection> planStepMap;
        if (stepRows.Any(s => s.PlanStepId.HasValue))
        {
            var planStepRows = await BuildPlanStepsQueryable(
                    this.unitOfWork.GetTable<BrewPlanStepRow>(),
                    ownerId,
                    root.BrewPlanId,
                    root.PlanRevisionId
                )
                .ToListAsync(cancellationToken);

            planStepMap = planStepRows.ToDictionary(p => p.PlanStepId);
        }
        else
        {
            planStepMap = new Dictionary<Guid, PlanStepTargetProjection>();
        }

        var asOf = InventoryAuditJson.TruncateToUtcMicroseconds(
            query.AsOf ?? this.timeProvider.GetUtcNow()
        );
        var isActiveSession =
            string.Equals(root.Status, "Brewing", StringComparison.Ordinal)
            || string.Equals(root.Status, "Fermenting", StringComparison.Ordinal)
            || string.Equals(root.Status, "Packaging", StringComparison.Ordinal);

        var items = BuildProgressItems(asOf, stepRows, planStepMap, isActiveSession);
        var currentSteps = items
            .Where(s => string.Equals(s.Status, "Active", StringComparison.Ordinal))
            .ToList();
        var nextSteps = isActiveSession ? SelectNextSteps(items, currentSteps) : [];

        return QueryResult<BrewSessionProgress>.Success(
            new BrewSessionProgress(
                root.BrewSessionId,
                root.BrewPlanId,
                root.PlanRevisionId,
                root.Name,
                root.FrozenRevision.NameSnapshot,
                root.Status,
                root.ConcurrencyVersion,
                root.StartedAt,
                asOf,
                items.Count,
                items.Count(s => string.Equals(s.Status, "Completed", StringComparison.Ordinal)),
                currentSteps.Count,
                items.Count(s => string.Equals(s.Status, "Pending", StringComparison.Ordinal)),
                items.Count(s => string.Equals(s.Status, "Skipped", StringComparison.Ordinal)),
                items.Count(s => string.Equals(s.Status, "Cancelled", StringComparison.Ordinal)),
                currentSteps,
                nextSteps,
                items
            )
        );
    }

    internal static IReadOnlyList<BrewSessionStepProgressItem> BuildProgressItems(
        DateTimeOffset asOf,
        IReadOnlyList<SessionStepProjection> stepRows,
        IReadOnlyDictionary<Guid, PlanStepTargetProjection> planStepMap,
        bool isActiveSession = true
    )
    {
        var ordered = stepRows.OrderBy(s => s.Position).ThenBy(s => s.StepId).ToList();
        var items = new List<BrewSessionStepProgressItem>(ordered.Count);

        foreach (var step in ordered)
        {
            PlanStepTargetProjection? target = null;
            if (step.PlanStepId.HasValue)
            {
                planStepMap.TryGetValue(step.PlanStepId.Value, out target);
            }

            long? elapsedSeconds = null;
            long? remainingSeconds = null;
            var isOverdue = false;

            if (isActiveSession && string.Equals(step.Status, "Active", StringComparison.Ordinal))
            {
                var startAnchor = step.ActualStartAt ?? step.EstimatedStartAt;
                if (startAnchor.HasValue)
                {
                    elapsedSeconds = Math.Max(
                        0L,
                        (long)Math.Floor((asOf - startAnchor.Value).TotalSeconds)
                    );
                }

                if (step.EstimatedEndAt.HasValue)
                {
                    if (asOf < step.EstimatedEndAt.Value)
                    {
                        remainingSeconds = (long)
                            Math.Ceiling((step.EstimatedEndAt.Value - asOf).TotalSeconds);
                        isOverdue = false;
                    }
                    else
                    {
                        remainingSeconds = 0L;
                        isOverdue = asOf > step.EstimatedEndAt.Value;
                    }
                }
            }
            else if (string.Equals(step.Status, "Completed", StringComparison.Ordinal))
            {
                if (step.ActualStartAt.HasValue && step.ActualEndAt.HasValue)
                {
                    elapsedSeconds = Math.Max(
                        0L,
                        (long)
                            Math.Floor(
                                (step.ActualEndAt.Value - step.ActualStartAt.Value).TotalSeconds
                            )
                    );
                }
            }

            items.Add(
                new BrewSessionStepProgressItem(
                    step.StepId,
                    step.PlanStepId,
                    step.ParentStepId,
                    step.Kind,
                    step.NameSnapshot,
                    step.Position,
                    step.Status,
                    step.ConcurrencyVersion,
                    step.EstimatedStartAt,
                    step.EstimatedEndAt,
                    step.ActualStartAt,
                    step.ActualEndAt,
                    step.ConfirmedAt,
                    step.Notes,
                    target?.DurationSeconds,
                    target?.RelativeOffsetSeconds,
                    target?.TemperatureMinC,
                    target?.TemperatureMaxC,
                    target?.PhMin,
                    target?.PhMax,
                    target?.ExpectedMeasurement,
                    target?.Description,
                    elapsedSeconds,
                    remainingSeconds,
                    isOverdue
                )
            );
        }

        return items;
    }

    internal static IReadOnlyList<BrewSessionStepProgressItem> SelectNextSteps(
        IReadOnlyList<BrewSessionStepProgressItem> allSteps,
        IReadOnlyList<BrewSessionStepProgressItem> currentSteps
    )
    {
        var pendingChildren = new List<BrewSessionStepProgressItem>();
        var pendingSiblings = new List<BrewSessionStepProgressItem>();
        var addedIds = new HashSet<Guid>();

        // 1. Pending children of active steps (e.g., sub-steps/checks during active Mash/Boil)
        foreach (var active in currentSteps)
        {
            var firstPendingChild = allSteps.FirstOrDefault(s =>
                s.ParentStepId == active.StepId
                && string.Equals(s.Status, "Pending", StringComparison.Ordinal)
            );
            if (firstPendingChild is not null && addedIds.Add(firstPendingChild.StepId))
            {
                pendingChildren.Add(firstPendingChild);
            }
        }

        // 2. Next pending sibling in the active scope
        foreach (var active in currentSteps)
        {
            var nextSibling = allSteps.FirstOrDefault(s =>
                s.ParentStepId == active.ParentStepId
                && string.Equals(s.Status, "Pending", StringComparison.Ordinal)
                && (
                    s.Position > active.Position
                    || (s.Position == active.Position && s.StepId.CompareTo(active.StepId) > 0)
                )
            );
            if (nextSibling is not null && addedIds.Add(nextSibling.StepId))
            {
                pendingSiblings.Add(nextSibling);
            }
        }

        var orderedChildren = pendingChildren
            .OrderBy(s => s.EstimatedStartAt ?? DateTimeOffset.MaxValue)
            .ThenBy(s => s.Position)
            .ThenBy(s => s.StepId)
            .ToList();

        var orderedSiblings = pendingSiblings
            .OrderBy(s => s.EstimatedStartAt ?? DateTimeOffset.MaxValue)
            .ThenBy(s => s.Position)
            .ThenBy(s => s.StepId)
            .ToList();

        var result = new List<BrewSessionStepProgressItem>(
            orderedChildren.Count + orderedSiblings.Count + 1
        );
        result.AddRange(orderedChildren);
        result.AddRange(orderedSiblings);

        // 3. Fallback: first pending top-level step only when no root step is active
        // and no root sibling was already selected.
        if (
            !currentSteps.Any(c => !c.ParentStepId.HasValue)
            && !pendingSiblings.Any(s => !s.ParentStepId.HasValue)
        )
        {
            var firstPendingRoot = allSteps.FirstOrDefault(s =>
                !s.ParentStepId.HasValue
                && string.Equals(s.Status, "Pending", StringComparison.Ordinal)
            );
            if (firstPendingRoot is not null && addedIds.Add(firstPendingRoot.StepId))
            {
                result.Add(firstPendingRoot);
            }
        }

        return result;
    }

    internal static IQueryable<SessionRootProjection> BuildSessionRootQueryable(
        IQueryable<BrewSessionRow> sessions,
        IQueryable<BrewPlanRevisionRow> revisions,
        Guid ownerId,
        Guid brewSessionId,
        bool includeArchived
    ) =>
        sessions
            .AsNoTracking()
            .Where(row => row.UserId == ownerId && row.Id == brewSessionId)
            .Where(row => includeArchived || row.ArchivedAt == null)
            .Select(row => new SessionRootProjection
            {
                BrewSessionId = row.Id,
                BrewPlanId = row.BrewPlanId,
                PlanRevisionId = row.PlanRevisionId,
                Name = row.Name,
                Status = row.Status,
                StartedAt = row.StartedAt,
                ConcurrencyVersion = row.ConcurrencyVersion,
                FrozenRevision = revisions
                    .Where(rev =>
                        rev.UserId == ownerId
                        && rev.BrewPlanId == row.BrewPlanId
                        && rev.Id == row.PlanRevisionId
                    )
                    .Select(rev => new FrozenRevisionProjection
                    {
                        Id = rev.Id,
                        RevisionNumber = rev.RevisionNumber,
                        NameSnapshot = rev.NameSnapshot,
                    })
                    .FirstOrDefault(),
            });

    internal static IQueryable<SessionStepProjection> BuildSessionStepsQueryable(
        IQueryable<BrewSessionStepRow> steps,
        Guid ownerId,
        Guid brewSessionId,
        Guid brewPlanId,
        Guid planRevisionId
    ) =>
        steps
            .AsNoTracking()
            .Where(row =>
                row.UserId == ownerId
                && row.BrewSessionId == brewSessionId
                && row.BrewPlanId == brewPlanId
                && row.PlanRevisionId == planRevisionId
            )
            .OrderBy(row => row.Position)
            .ThenBy(row => row.Id)
            .Select(row => new SessionStepProjection
            {
                StepId = row.Id,
                PlanStepId = row.PlanStepId,
                ParentStepId = row.ParentStepId,
                Kind = row.Kind,
                NameSnapshot = row.NameSnapshot,
                Position = row.Position,
                Status = row.Status,
                ConcurrencyVersion = row.ConcurrencyVersion,
                EstimatedStartAt = row.EstimatedStartAt,
                EstimatedEndAt = row.EstimatedEndAt,
                ActualStartAt = row.ActualStartAt,
                ActualEndAt = row.ActualEndAt,
                ConfirmedAt = row.ConfirmedAt,
                Notes = row.Notes,
            });

    internal static IQueryable<PlanStepTargetProjection> BuildPlanStepsQueryable(
        IQueryable<BrewPlanStepRow> planSteps,
        Guid ownerId,
        Guid brewPlanId,
        Guid planRevisionId
    ) =>
        planSteps
            .AsNoTracking()
            .Where(row =>
                row.UserId == ownerId
                && row.BrewPlanId == brewPlanId
                && row.PlanRevisionId == planRevisionId
            )
            .Select(row => new PlanStepTargetProjection
            {
                PlanStepId = row.Id,
                Description = row.Description,
                DurationSeconds = row.DurationSeconds,
                RelativeOffsetSeconds = row.RelativeOffsetSeconds,
                TemperatureMinC = row.TemperatureMinC,
                TemperatureMaxC = row.TemperatureMaxC,
                PhMin = row.PhMin,
                PhMax = row.PhMax,
                ExpectedMeasurement = row.ExpectedMeasurement,
            });

    private static void ValidateOwner(Guid ownerId)
    {
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner id must not be empty.", nameof(ownerId));
        }
    }

    internal sealed class SessionRootProjection
    {
        public Guid BrewSessionId { get; init; }
        public Guid BrewPlanId { get; init; }
        public Guid PlanRevisionId { get; init; }
        public string? Name { get; init; }
        public string Status { get; init; } = string.Empty;
        public DateTimeOffset StartedAt { get; init; }
        public long ConcurrencyVersion { get; init; }
        public FrozenRevisionProjection? FrozenRevision { get; init; }
    }

    internal sealed class FrozenRevisionProjection
    {
        public Guid Id { get; init; }
        public int RevisionNumber { get; init; }
        public string NameSnapshot { get; init; } = string.Empty;
    }

    internal sealed class SessionStepProjection
    {
        public Guid StepId { get; init; }
        public Guid? PlanStepId { get; init; }
        public Guid? ParentStepId { get; init; }
        public string Kind { get; init; } = string.Empty;
        public string NameSnapshot { get; init; } = string.Empty;
        public int Position { get; init; }
        public string Status { get; init; } = string.Empty;
        public long ConcurrencyVersion { get; init; }
        public DateTimeOffset? EstimatedStartAt { get; init; }
        public DateTimeOffset? EstimatedEndAt { get; init; }
        public DateTimeOffset? ActualStartAt { get; init; }
        public DateTimeOffset? ActualEndAt { get; init; }
        public DateTimeOffset? ConfirmedAt { get; init; }
        public string? Notes { get; init; }
    }

    internal sealed class PlanStepTargetProjection
    {
        public Guid PlanStepId { get; init; }
        public string? Description { get; init; }
        public int? DurationSeconds { get; init; }
        public int? RelativeOffsetSeconds { get; init; }
        public decimal? TemperatureMinC { get; init; }
        public decimal? TemperatureMaxC { get; init; }
        public decimal? PhMin { get; init; }
        public decimal? PhMax { get; init; }
        public string? ExpectedMeasurement { get; init; }
    }
}
