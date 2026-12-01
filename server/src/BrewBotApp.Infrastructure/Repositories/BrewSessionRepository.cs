using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed class BrewSessionRepository : IBrewSessionRepository
{
    private readonly IUnitOfWork unitOfWork;

    public BrewSessionRepository(IUnitOfWork unitOfWork)
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    public async Task<QueryResult<BrewSessionPage>> ListSessionsAsync(
        Guid ownerId,
        BrewSessionListQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner ID cannot be empty.", nameof(ownerId));
        }

        ArgumentNullException.ThrowIfNull(query);

        var sessions = this
            .unitOfWork.GetTable<BrewSessionRow>()
            .AsNoTracking()
            .Where(row => row.UserId == ownerId);

        if (query.BrewPlanId is not null)
        {
            var brewPlanId = query.BrewPlanId.Value;
            sessions = sessions.Where(row => row.BrewPlanId == brewPlanId);
        }

        if (!query.IncludeArchived)
        {
            sessions = sessions.Where(row => row.ArchivedAt == null);
        }

        if (query.Statuses is { Count: > 0 })
        {
            sessions = sessions.Where(row => query.Statuses.Contains(row.Status));
        }

        var totalRows = await sessions.CountAsync(cancellationToken);

        List<BrewSessionSummary> items;
        if (totalRows == 0 || query.Offset >= totalRows)
        {
            items = [];
        }
        else
        {
            items = await sessions
                .OrderByDescending(row => row.StartedAt)
                .ThenBy(row => row.Id)
                .Skip(query.Offset)
                .Take(query.Limit)
                .Select(row => new BrewSessionSummary(
                    row.Id,
                    row.BrewPlanId,
                    row.PlanRevisionId,
                    row.Name,
                    row.Status,
                    row.StartedAt,
                    row.CompletedAt,
                    row.CancelledAt,
                    row.CreatedAt,
                    row.UpdatedAt,
                    row.ArchivedAt
                ))
                .ToListAsync(cancellationToken);
        }

        var hasMore = (long)query.Offset + items.Count < totalRows;
        return QueryResult<BrewSessionPage>.Success(
            new BrewSessionPage(query, items, totalRows, hasMore)
        );
    }

    public async Task<QueryResult<BrewSessionDetails>> GetSessionAsync(
        Guid ownerId,
        BrewSessionDetailsQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner ID cannot be empty.", nameof(ownerId));
        }

        ArgumentNullException.ThrowIfNull(query);

        var root = await this
            .unitOfWork.GetTable<BrewSessionRow>()
            .AsNoTracking()
            .Where(row => row.UserId == ownerId && row.Id == query.BrewSessionId)
            .Where(row => query.IncludeArchived || row.ArchivedAt == null)
            .Select(row => new BrewSessionRootContext
            {
                BrewSessionId = row.Id,
                OwnerId = row.UserId,
                BrewPlanId = row.BrewPlanId,
                PlanRevisionId = row.PlanRevisionId,
                Name = row.Name,
                Status = row.Status,
                StartedAt = row.StartedAt,
                CompletedAt = row.CompletedAt,
                CancelledAt = row.CancelledAt,
                CreatedAt = row.CreatedAt,
                UpdatedAt = row.UpdatedAt,
                ArchivedAt = row.ArchivedAt,
                RemindersEnabled = row.RemindersEnabled,
                InternalNotes = row.InternalNotes,
                PublicNotes = row.PublicNotes,
                FrozenRevision = this
                    .unitOfWork.GetTable<BrewPlanRevisionRow>()
                    .Where(revision =>
                        revision.UserId == ownerId
                        && revision.BrewPlanId == row.BrewPlanId
                        && revision.Id == row.PlanRevisionId
                    )
                    .Select(revision => new BrewSessionFrozenRevisionContext
                    {
                        Id = revision.Id,
                        OwnerId = revision.UserId,
                        PlanId = revision.BrewPlanId,
                        RevisionNumber = revision.RevisionNumber,
                        NameSnapshot = revision.NameSnapshot,
                    })
                    .FirstOrDefault(),
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (root is null)
        {
            return QueryResult<BrewSessionDetails>.Failure(
                new QueryError(QueryFailureKind.NotFound)
            );
        }

        var rootError = BrewSessionDetailProjection.ValidateRoot(
            ownerId,
            query.BrewSessionId,
            root
        );
        if (rootError is not null)
        {
            return QueryResult<BrewSessionDetails>.Failure(rootError);
        }

        var usageRows = await this
            .unitOfWork.GetTable<BrewIngredientUsageRow>()
            .AsNoTracking()
            .Where(row =>
                row.UserId == ownerId
                && row.BrewSessionId == root.BrewSessionId
                && row.BrewPlanId == root.BrewPlanId
                && row.PlanRevisionId == root.PlanRevisionId
                && row.CurrentRevisionId != null
            )
            .Select(row => new BrewSessionUsageContext
            {
                UsageId = row.Id,
                OwnerId = row.UserId,
                SessionId = row.BrewSessionId,
                PlanId = row.BrewPlanId,
                PlanRevisionId = row.PlanRevisionId,
                PlanIngredientId = row.PlanIngredientId,
                InventoryItemId = row.InventoryItemId,
                StockMode = row.StockMode,
                CurrentRevisionId = row.CurrentRevisionId,
                Revision = this
                    .unitOfWork.GetTable<BrewUsageRevisionRow>()
                    .Where(rev =>
                        rev.UserId == ownerId
                        && rev.BrewSessionId == root.BrewSessionId
                        && rev.UsageId == row.Id
                        && rev.Id == row.CurrentRevisionId
                    )
                    .Select(rev => new BrewSessionUsageRevisionContext
                    {
                        Id = rev.Id,
                        OwnerId = rev.UserId,
                        UsageId = rev.UsageId,
                        SessionId = rev.BrewSessionId,
                        RevisionNumber = rev.RevisionNumber,
                        IsVoid = rev.IsVoid,
                        OriginalName = rev.OriginalName,
                        CanonicalAtUseId = rev.CanonicalAtUseId,
                        Amount = rev.Amount,
                        Unit = rev.Unit,
                        IngredientKind = rev.IngredientKind,
                        ManufacturerName = rev.ManufacturerName,
                        CountryOfOrigin = rev.CountryOfOrigin,
                        Form = rev.Form,
                        CropYear = rev.CropYear,
                        AlphaAcidPercent = rev.AlphaAcidPercent,
                        ColorEbc = rev.ColorEbc,
                        ExtractPercent = rev.ExtractPercent,
                        ExtractBasis = rev.ExtractBasis,
                        MoisturePercent = rev.MoisturePercent,
                        ConcentrationPercent = rev.ConcentrationPercent,
                        ConcentrationBasis = rev.ConcentrationBasis,
                        DensityGPerMl = rev.DensityGPerMl,
                        GrainState = rev.GrainState,
                        OccurredAt = rev.OccurredAt,
                        CreatedAt = rev.CreatedAt,
                        Notes = rev.Notes,
                    })
                    .FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);

        var stepRows = await this
            .unitOfWork.GetTable<BrewSessionStepRow>()
            .AsNoTracking()
            .Where(row =>
                row.UserId == ownerId
                && row.BrewSessionId == root.BrewSessionId
                && row.BrewPlanId == root.BrewPlanId
                && row.PlanRevisionId == root.PlanRevisionId
            )
            .Select(row => new BrewSessionStepContext
            {
                StepId = row.Id,
                OwnerId = row.UserId,
                SessionId = row.BrewSessionId,
                PlanId = row.BrewPlanId,
                PlanRevisionId = row.PlanRevisionId,
                PlanStepId = row.PlanStepId,
                ParentStepId = row.ParentStepId,
                Kind = row.Kind,
                NameSnapshot = row.NameSnapshot,
                Position = row.Position,
                Status = row.Status,
                EstimatedStartAt = row.EstimatedStartAt,
                EstimatedEndAt = row.EstimatedEndAt,
                ActualStartAt = row.ActualStartAt,
                ActualEndAt = row.ActualEndAt,
                ConfirmedAt = row.ConfirmedAt,
                Notes = row.Notes,
            })
            .ToListAsync(cancellationToken);

        return BrewSessionDetailProjection.BuildDetails(
            ownerId,
            query.BrewSessionId,
            root,
            usageRows,
            stepRows
        );
    }
}
