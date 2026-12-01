using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Infrastructure.Repositories;

/// <summary>
/// Pure projection validation and in-memory assembly seam for BrewSession detail reads.
/// </summary>
public static class BrewSessionDetailProjection
{
    public static QueryError? ValidateRoot(
        Guid expectedOwnerId,
        Guid expectedSessionId,
        BrewSessionRootContext root
    )
    {
        ArgumentNullException.ThrowIfNull(root);

        if (
            expectedOwnerId == Guid.Empty
            || expectedSessionId == Guid.Empty
            || root.OwnerId != expectedOwnerId
            || root.BrewSessionId == Guid.Empty
            || root.BrewSessionId != expectedSessionId
        )
        {
            return new QueryError(QueryFailureKind.InvalidData, "BrewSessionId");
        }

        if (
            root.BrewPlanId == Guid.Empty
            || root.PlanRevisionId == Guid.Empty
            || root.FrozenRevision is null
            || root.FrozenRevision.Id != root.PlanRevisionId
            || root.FrozenRevision.OwnerId != expectedOwnerId
            || root.FrozenRevision.PlanId != root.BrewPlanId
            || root.FrozenRevision.RevisionNumber < 1
            || string.IsNullOrEmpty(root.FrozenRevision.NameSnapshot?.Trim(' '))
        )
        {
            return new QueryError(QueryFailureKind.InvalidData, "PlanRevisionId");
        }

        return null;
    }

    public static QueryResult<BrewSessionDetails> BuildDetails(
        Guid expectedOwnerId,
        Guid expectedSessionId,
        BrewSessionRootContext root,
        IReadOnlyList<BrewSessionUsageContext> usages,
        IReadOnlyList<BrewSessionStepContext> steps
    )
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(usages);
        ArgumentNullException.ThrowIfNull(steps);

        var rootError = ValidateRoot(expectedOwnerId, expectedSessionId, root);
        if (rootError is not null)
        {
            return QueryResult<BrewSessionDetails>.Failure(rootError);
        }

        var assembledIngredients = new List<BrewSessionActualIngredient>(usages.Count);
        foreach (var usage in usages)
        {
            if (
                usage.UsageId == Guid.Empty
                || usage.OwnerId != expectedOwnerId
                || usage.SessionId != expectedSessionId
                || usage.PlanId != root.BrewPlanId
                || usage.PlanRevisionId != root.PlanRevisionId
            )
            {
                return QueryResult<BrewSessionDetails>.Failure(
                    new QueryError(QueryFailureKind.InvalidData, "ActualIngredients")
                );
            }

            if (usage.CurrentRevisionId is null)
            {
                if (usage.Revision is not null)
                {
                    return QueryResult<BrewSessionDetails>.Failure(
                        new QueryError(QueryFailureKind.InvalidData, "CurrentRevisionId")
                    );
                }

                continue;
            }

            if (
                usage.CurrentRevisionId == Guid.Empty
                || usage.Revision is null
                || usage.Revision.Id == Guid.Empty
                || usage.Revision.Id != usage.CurrentRevisionId
                || usage.Revision.OwnerId != expectedOwnerId
                || usage.Revision.UsageId != usage.UsageId
                || usage.Revision.SessionId != expectedSessionId
                || usage.Revision.RevisionNumber < 1
            )
            {
                return QueryResult<BrewSessionDetails>.Failure(
                    new QueryError(QueryFailureKind.InvalidData, "CurrentRevisionId")
                );
            }

            if (usage.Revision.IsVoid)
            {
                continue;
            }

            assembledIngredients.Add(
                new BrewSessionActualIngredient(
                    usage.UsageId,
                    usage.Revision.Id,
                    usage.Revision.RevisionNumber,
                    usage.PlanIngredientId,
                    usage.InventoryItemId,
                    usage.StockMode,
                    usage.Revision.OriginalName,
                    usage.Revision.CanonicalAtUseId,
                    usage.Revision.Amount,
                    usage.Revision.Unit,
                    usage.Revision.IngredientKind,
                    usage.Revision.ManufacturerName,
                    usage.Revision.CountryOfOrigin,
                    usage.Revision.Form,
                    usage.Revision.CropYear,
                    usage.Revision.AlphaAcidPercent,
                    usage.Revision.ColorEbc,
                    usage.Revision.ExtractPercent,
                    usage.Revision.ExtractBasis,
                    usage.Revision.MoisturePercent,
                    usage.Revision.ConcentrationPercent,
                    usage.Revision.ConcentrationBasis,
                    usage.Revision.DensityGPerMl,
                    usage.Revision.GrainState,
                    usage.Revision.OccurredAt,
                    usage.Revision.CreatedAt,
                    usage.Revision.Notes
                )
            );
        }

        var orderedIngredients = assembledIngredients
            .OrderBy(item => item.OccurredAt is null)
            .ThenBy(item => item.OccurredAt)
            .ThenBy(item => item.UsageId)
            .ToArray();

        var assembledSteps = new List<BrewSessionActualStep>(steps.Count);
        foreach (var step in steps)
        {
            if (
                step.StepId == Guid.Empty
                || step.OwnerId != expectedOwnerId
                || step.SessionId != expectedSessionId
                || step.PlanId != root.BrewPlanId
                || step.PlanRevisionId != root.PlanRevisionId
            )
            {
                return QueryResult<BrewSessionDetails>.Failure(
                    new QueryError(QueryFailureKind.InvalidData, "ActualSteps")
                );
            }

            assembledSteps.Add(
                new BrewSessionActualStep(
                    step.StepId,
                    step.PlanStepId,
                    step.ParentStepId,
                    step.Kind,
                    step.NameSnapshot,
                    step.Position,
                    step.Status,
                    step.EstimatedStartAt,
                    step.EstimatedEndAt,
                    step.ActualStartAt,
                    step.ActualEndAt,
                    step.ConfirmedAt,
                    step.Notes
                )
            );
        }

        var orderedSteps = assembledSteps
            .OrderBy(step => step.Position)
            .ThenBy(step => step.StepId)
            .ToArray();

        var metadata = new BrewSessionSummary(
            root.BrewSessionId,
            root.BrewPlanId,
            root.PlanRevisionId,
            root.Name,
            root.Status,
            root.StartedAt,
            root.CompletedAt,
            root.CancelledAt,
            root.CreatedAt,
            root.UpdatedAt,
            root.ArchivedAt
        );
        var frozenPlanReference = new BrewSessionFrozenPlanReference(
            root.BrewPlanId,
            root.FrozenRevision!.Id,
            root.FrozenRevision.RevisionNumber,
            root.FrozenRevision.NameSnapshot
        );

        return QueryResult<BrewSessionDetails>.Success(
            new BrewSessionDetails(
                metadata,
                frozenPlanReference,
                orderedIngredients,
                orderedSteps,
                root.RemindersEnabled,
                root.InternalNotes,
                root.PublicNotes
            )
        );
    }
}

public sealed record BrewSessionRootContext
{
    public Guid BrewSessionId { get; init; }
    public Guid OwnerId { get; init; }
    public Guid BrewPlanId { get; init; }
    public Guid PlanRevisionId { get; init; }
    public string? Name { get; init; }
    public string Status { get; init; } = null!;
    public DateTimeOffset StartedAt { get; init; }
    public DateTimeOffset? CompletedAt { get; init; }
    public DateTimeOffset? CancelledAt { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; init; }
    public DateTimeOffset? ArchivedAt { get; init; }
    public bool RemindersEnabled { get; init; }
    public string? InternalNotes { get; init; }
    public string? PublicNotes { get; init; }
    public BrewSessionFrozenRevisionContext? FrozenRevision { get; init; }
}

public sealed record BrewSessionFrozenRevisionContext
{
    public Guid Id { get; init; }
    public Guid OwnerId { get; init; }
    public Guid PlanId { get; init; }
    public int RevisionNumber { get; init; }
    public string NameSnapshot { get; init; } = null!;
}

public sealed record BrewSessionUsageContext
{
    public Guid UsageId { get; init; }
    public Guid OwnerId { get; init; }
    public Guid SessionId { get; init; }
    public Guid PlanId { get; init; }
    public Guid PlanRevisionId { get; init; }
    public Guid? PlanIngredientId { get; init; }
    public Guid? InventoryItemId { get; init; }
    public string StockMode { get; init; } = null!;
    public Guid? CurrentRevisionId { get; init; }
    public BrewSessionUsageRevisionContext? Revision { get; init; }
}

public sealed record BrewSessionUsageRevisionContext
{
    public Guid Id { get; init; }
    public Guid OwnerId { get; init; }
    public Guid UsageId { get; init; }
    public Guid SessionId { get; init; }
    public int RevisionNumber { get; init; }
    public bool IsVoid { get; init; }
    public string OriginalName { get; init; } = null!;
    public Guid? CanonicalAtUseId { get; init; }
    public decimal Amount { get; init; }
    public string Unit { get; init; } = null!;
    public string? IngredientKind { get; init; }
    public string? ManufacturerName { get; init; }
    public string? CountryOfOrigin { get; init; }
    public string? Form { get; init; }
    public int? CropYear { get; init; }
    public decimal? AlphaAcidPercent { get; init; }
    public decimal? ColorEbc { get; init; }
    public decimal? ExtractPercent { get; init; }
    public string? ExtractBasis { get; init; }
    public decimal? MoisturePercent { get; init; }
    public decimal? ConcentrationPercent { get; init; }
    public string? ConcentrationBasis { get; init; }
    public decimal? DensityGPerMl { get; init; }
    public string? GrainState { get; init; }
    public DateTimeOffset? OccurredAt { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public string? Notes { get; init; }
}

public sealed record BrewSessionStepContext
{
    public Guid StepId { get; init; }
    public Guid OwnerId { get; init; }
    public Guid SessionId { get; init; }
    public Guid PlanId { get; init; }
    public Guid PlanRevisionId { get; init; }
    public Guid? PlanStepId { get; init; }
    public Guid? ParentStepId { get; init; }
    public string Kind { get; init; } = null!;
    public string NameSnapshot { get; init; } = null!;
    public int Position { get; init; }
    public string Status { get; init; } = null!;
    public DateTimeOffset? EstimatedStartAt { get; init; }
    public DateTimeOffset? EstimatedEndAt { get; init; }
    public DateTimeOffset? ActualStartAt { get; init; }
    public DateTimeOffset? ActualEndAt { get; init; }
    public DateTimeOffset? ConfirmedAt { get; init; }
    public string? Notes { get; init; }
}
