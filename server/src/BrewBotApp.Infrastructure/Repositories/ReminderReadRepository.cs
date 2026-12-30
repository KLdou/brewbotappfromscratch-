using System.Data;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Notifications;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed class ReminderReadRepository : ISessionReminderReadRepository
{
    private const string missingSettingsMessage = "Scoped reminder settings were not found.";
    private const string missingSessionMessage = "Scoped brew session was not found.";

    internal sealed record OwnedSessionRootProjection(
        Guid BrewSessionId,
        Guid BrewPlanId,
        Guid PlanRevisionId
    );

    private readonly IUnitOfWork unitOfWork;
    private readonly BrewBotDbContext dbContext;
    private readonly TimeProvider timeProvider;
    private readonly Func<CancellationToken, Task<IAsyncDisposable>> beginReadSnapshotAsync;

    public ReminderReadRepository(
        IUnitOfWork unitOfWork,
        BrewBotDbContext dbContext,
        TimeProvider? timeProvider = null
    )
        : this(unitOfWork, dbContext, timeProvider, beginReadSnapshotAsync: null) { }

    internal ReminderReadRepository(
        IUnitOfWork unitOfWork,
        BrewBotDbContext dbContext,
        TimeProvider? timeProvider,
        Func<CancellationToken, Task<IAsyncDisposable>>? beginReadSnapshotAsync
    )
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        this.dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        this.timeProvider = timeProvider ?? TimeProvider.System;
        this.beginReadSnapshotAsync =
            beginReadSnapshotAsync ?? this.BeginRepeatableReadSnapshotAsync;
    }

    internal static IQueryable<OwnedSessionRootProjection> BuildOwnedSessionRootQueryable(
        IQueryable<BrewSessionRow> sessions,
        Guid ownerId,
        Guid brewSessionId
    ) =>
        sessions
            .AsNoTracking()
            .Where(s => s.UserId == ownerId && s.Id == brewSessionId && s.ArchivedAt == null)
            .Select(s => new OwnedSessionRootProjection(s.Id, s.BrewPlanId, s.PlanRevisionId));

    internal static IQueryable<Guid> BuildFrozenRevisionExistsQueryable(
        IQueryable<BrewPlanRevisionRow> revisions,
        Guid ownerId,
        Guid brewPlanId,
        Guid planRevisionId
    ) =>
        revisions
            .AsNoTracking()
            .Where(r => r.UserId == ownerId && r.BrewPlanId == brewPlanId && r.Id == planRevisionId)
            .Select(r => r.Id);

    public async Task<QueryResult<SessionRemindersPage>> GetSessionRemindersAsync(
        Guid ownerId,
        SessionRemindersQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner id must not be empty.", nameof(ownerId));
        }

        ArgumentNullException.ThrowIfNull(query);

        if (query.BrewSessionId == Guid.Empty)
        {
            throw new ArgumentException("Brew session id must not be empty.", nameof(query));
        }

        if (query.Offset < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(query),
                query.Offset,
                "Offset must be >= 0."
            );
        }

        if (query.Limit is < 1 or > 200)
        {
            throw new ArgumentOutOfRangeException(
                nameof(query),
                query.Limit,
                "Limit must be between 1 and 200."
            );
        }

        if (this.dbContext.Database.CurrentTransaction is not null)
        {
            throw new InvalidOperationException(
                "Cannot start a session reminder read snapshot when a database transaction is already active."
            );
        }

        if (!this.dbContext.ChangeTracker.AutoDetectChangesEnabled)
        {
            this.dbContext.ChangeTracker.DetectChanges();
        }

        if (this.dbContext.ChangeTracker.HasChanges())
        {
            throw new InvalidOperationException(
                "Cannot start a session reminder read snapshot when the scoped DbContext has pending unsaved changes."
            );
        }

        await using var snapshot = await this.beginReadSnapshotAsync(cancellationToken);

        var asOfUtc = InventoryAuditJson.TruncateToUtcMicroseconds(this.timeProvider.GetUtcNow());

        var root = await BuildOwnedSessionRootQueryable(
                this.unitOfWork.GetTable<BrewSessionRow>(),
                ownerId,
                query.BrewSessionId
            )
            .SingleOrDefaultAsync(cancellationToken);

        if (root is null)
        {
            return QueryResult<SessionRemindersPage>.Failure(
                new QueryError(QueryFailureKind.NotFound, "BrewSessionId")
            );
        }

        if (root.BrewPlanId == Guid.Empty)
        {
            return QueryResult<SessionRemindersPage>.Failure(
                new QueryError(QueryFailureKind.InvalidData, "BrewPlanId")
            );
        }

        if (root.PlanRevisionId == Guid.Empty)
        {
            return QueryResult<SessionRemindersPage>.Failure(
                new QueryError(QueryFailureKind.InvalidData, "PlanRevisionId")
            );
        }

        var revisionExists = await BuildFrozenRevisionExistsQueryable(
                this.unitOfWork.GetTable<BrewPlanRevisionRow>(),
                ownerId,
                root.BrewPlanId,
                root.PlanRevisionId
            )
            .AnyAsync(cancellationToken);

        if (!revisionExists)
        {
            return QueryResult<SessionRemindersPage>.Failure(
                new QueryError(QueryFailureKind.InvalidData, "PlanRevisionId")
            );
        }

        var scope = new ReminderReconciliationScope(ownerId, root.BrewPlanId, root.BrewSessionId);

        ReminderReconciliationInput input;
        try
        {
            input = await ReminderStore.LoadReconciliationInputAsync(
                this.unitOfWork,
                scope,
                asOfUtc,
                cancellationToken
            );
        }
        catch (InvalidOperationException ex) when (TryGetMissingScopeField(ex, out var field))
        {
            return QueryResult<SessionRemindersPage>.Failure(
                new QueryError(QueryFailureKind.InvalidData, field)
            );
        }

        try
        {
            var page = ReminderReadProjection.Project(
                root.BrewSessionId,
                root.BrewPlanId,
                root.PlanRevisionId,
                input,
                query.Offset,
                query.Limit
            );
            return QueryResult<SessionRemindersPage>.Success(page);
        }
        catch (Exception ex) when (ex is ArgumentException or OverflowException)
        {
            return QueryResult<SessionRemindersPage>.Failure(
                new QueryError(QueryFailureKind.InvalidData, "Notifications")
            );
        }
    }

    private async Task<IAsyncDisposable> BeginRepeatableReadSnapshotAsync(
        CancellationToken cancellationToken
    ) =>
        await this.dbContext.Database.BeginTransactionAsync(
            IsolationLevel.RepeatableRead,
            cancellationToken
        );

    private static bool TryGetMissingScopeField(InvalidOperationException ex, out string field)
    {
        if (string.Equals(ex.Message, missingSettingsMessage, StringComparison.Ordinal))
        {
            field = "UserSettings";
            return true;
        }

        if (string.Equals(ex.Message, missingSessionMessage, StringComparison.Ordinal))
        {
            field = "BrewSessionId";
            return true;
        }

        field = string.Empty;
        return false;
    }
}
