using System.Buffers.Binary;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using BrewBotApp.Application.BrewSessions.Commands;
using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Queries;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Equipment.Commands;
using BrewBotApp.Application.Equipment.Models.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Postgres.IntegrationTests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Postgres.IntegrationTests.Commands;

public sealed class BrewSessionSlice7CDatabaseTests(OwnedPersistenceFixture fixture)
    : IClassFixture<OwnedPersistenceFixture>
{
    private readonly OwnedPersistenceFixture fixture = fixture;

    [Fact]
    public async Task Slice7C_stage_transfer_packaging_completion_and_cancellation_constraints_work_in_postgres()
    {
        var ownerId = Guid.NewGuid();
        var otherOwnerId = Guid.NewGuid();
        var t0 = new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);
        var clock = new FixedTimeProvider(t0);
        var seeded1 = await this.SeedSessionAsync(ownerId, t0, "Session 1");
        var seeded2 = await this.SeedSessionAsync(ownerId, t0, "Session 2");

        await using (var scope = this.fixture.CreateCommandTestSession(ownerId, clock))
        {
            var commands = scope.ServiceProvider.GetRequiredService<IBrewSessionPostBrewCommands>();
            var queries = scope.ServiceProvider.GetRequiredService<IBrewSessionPostBrewQueries>();

            // 1. BRE-13 Transition Brewing -> Fermenting + fill fermenter 1
            var tr = await commands.TransitionStageAsync(
                new TransitionBrewSessionStageCommand(
                    "pg-7c-stage-1",
                    seeded1.SessionId,
                    1L,
                    "Fermenting",
                    StageKind: "PrimaryFermentation",
                    OccurredAt: t0.AddHours(2),
                    TargetTemperatureMinC: 18m,
                    TargetTemperatureMaxC: 20m,
                    FillEquipmentId: seeded1.Fermenter1Id
                )
            );
            Assert.True(tr.IsSuccess, $"Unexpected error: {tr.Error}");
            Assert.Equal("Fermenting", tr.Value!.SessionStatus);
            Assert.NotNull(tr.Value.FilledEquipmentUse);
            var use1Id = tr.Value.FilledEquipmentUse!.EquipmentUseId;

            // 2. BRE-15 FullTransfer fermenter 1 -> fermenter 2 (two-phase NOT DEFERRABLE FK end_event_id)
            var xfer = await commands.RecordEquipmentTransferAsync(
                new RecordBrewEquipmentTransferCommand(
                    "pg-7c-xfer-1",
                    seeded1.SessionId,
                    tr.Value.SessionConcurrencyVersion,
                    "FullTransfer",
                    SourceEquipmentUseId: use1Id,
                    TargetEquipmentId: seeded1.Fermenter2Id,
                    TargetRole: "Secondary",
                    TransferredVolumeMl: 20000m,
                    OccurredAt: t0.AddDays(7)
                )
            );
            Assert.True(xfer.IsSuccess, $"Unexpected error: {xfer.Error}");
            Assert.NotNull(xfer.Value!.EndedEquipmentUse!.EndEventId);
            var use2Id = xfer.Value.StartedEquipmentUse!.EquipmentUseId;

            // 3. BRE-16 Packaging + release fermenter 2
            var pkg = await commands.RecordPackagingAsync(
                new RecordBrewPackagingCommand(
                    "pg-7c-pkg-1",
                    seeded1.SessionId,
                    xfer.Value.SessionConcurrencyVersion,
                    [new BrewPackagingEntryInput("Bottle", 38, 500m)],
                    OccurredAt: t0.AddDays(14),
                    TransitionToPackaging: true,
                    ReleaseEquipmentUseIds: [use2Id]
                )
            );
            Assert.True(pkg.IsSuccess, $"Unexpected error: {pkg.Error}");
            Assert.Equal("Packaging", pkg.Value!.SessionStatus);
            Assert.Equal(19000m, pkg.Value.TotalPackagedVolumeMl);

            var pkgList = await queries.ListPackagingEntriesAsync(
                new BrewSessionPackagingQuery(seeded1.SessionId)
            );
            Assert.True(pkgList.IsSuccess);
            Assert.Equal(38, pkgList.Value!.TotalFilledContainers);

            // 4. BRE-17 Complete without FG -> succeeds with MissingFinalGravity warning & releases reservations
            var comp = await commands.CompleteSessionAsync(
                new CompleteBrewSessionCommand(
                    "pg-7c-comp-1",
                    seeded1.SessionId,
                    pkg.Value.SessionConcurrencyVersion,
                    CompletedAt: t0.AddDays(15)
                )
            );
            Assert.True(comp.IsSuccess, $"Unexpected error: {comp.Error}");
            Assert.Equal("Completed", comp.Value!.SessionStatus);
            Assert.Equal("Completed", comp.Value.PlanStatus);
            Assert.Contains(comp.Value.Warnings, w => w.Code == "MissingFinalGravity");
            Assert.Single(comp.Value.ReleasedReservations);

            // Idempotent replay check
            var replayComp = await commands.CompleteSessionAsync(
                new CompleteBrewSessionCommand(
                    "pg-7c-comp-1",
                    seeded1.SessionId,
                    pkg.Value.SessionConcurrencyVersion,
                    CompletedAt: t0.AddDays(15)
                )
            );
            Assert.True(replayComp.IsSuccess);
            Assert.True(replayComp.Value!.WasReplayed);

            // 5. BRE-18 Cancel preview + confirmed cancel on seeded2 (keeps occupied fermenter open)
            var fill2 = await commands.RecordEquipmentTransferAsync(
                new RecordBrewEquipmentTransferCommand(
                    "pg-7c-s2-fill",
                    seeded2.SessionId,
                    1L,
                    "Fill",
                    TargetEquipmentId: seeded1.Fermenter1Id,
                    OccurredAt: t0.AddHours(1)
                )
            );
            Assert.True(fill2.IsSuccess);

            var cancelConfirmContext = new TestPostgresCancellationConfirmationContext();
            var cancelWriteRepo =
                new BrewBotApp.Infrastructure.Repositories.BrewSessionPostBrewWriteRepository(
                    scope.ServiceProvider.GetRequiredService<BrewBotApp.Application.Persistence.IUnitOfWork>(),
                    scope.ServiceProvider.GetRequiredService<BrewBotApp.Infrastructure.Persistence.BrewBotDbContext>(),
                    scope.ServiceProvider.GetRequiredService<BrewBotApp.Infrastructure.Repositories.IBrewActualResultAutoRecalculator>(),
                    clock,
                    cancelConfirmContext
                );
            var cancelCommands = new BrewSessionPostBrewCommands(
                scope.ServiceProvider.GetRequiredService<BrewBotApp.Application.Common.Identity.ICommandAccessService>(),
                cancelWriteRepo
            );

            var cancelPreview = await cancelCommands.CancelSessionAsync(
                new CancelBrewSessionCommand(
                    "pg-7c-cancel-prev",
                    seeded2.SessionId,
                    fill2.Value!.SessionConcurrencyVersion,
                    ConfirmCancellation: false,
                    CancelledAt: t0.AddHours(3),
                    Reason: "Equipment failure"
                )
            );
            Assert.True(cancelPreview.IsSuccess);
            Assert.False(cancelPreview.Value!.Cancelled);
            Assert.True(cancelPreview.Value.RequiresUsageReviewConfirmation);
            Assert.NotNull(cancelPreview.Value.CancellationPreview);

            var cancelPreviewMeta = cancelPreview.Value.CancellationPreview!;
            cancelConfirmContext.Current =
                new BrewBotApp.Application.BrewSessions.BrewSessionCancellationConfirmation(
                    ownerId,
                    "BrewSessionCancel",
                    "pg-7c-cancel-conf",
                    seeded2.SessionId,
                    cancelPreviewMeta.PreviewHash,
                    cancelPreviewMeta.IssuedAtUtc,
                    cancelPreviewMeta.ExpiresAtUtc,
                    clock.GetUtcNow(),
                    SourceMessageId: null,
                    CallbackDigest: Enumerable.Repeat((byte)0x5C, 32).ToArray()
                );
            var cancelConfirm = await cancelCommands.CancelSessionAsync(
                new CancelBrewSessionCommand(
                    "pg-7c-cancel-conf",
                    seeded2.SessionId,
                    fill2.Value.SessionConcurrencyVersion,
                    ConfirmCancellation: true,
                    CancelledAt: t0.AddHours(3),
                    Reason: "Equipment failure",
                    ConfirmedPreviewHash: cancelPreviewMeta.PreviewHash
                )
            );
            cancelConfirmContext.Current = null;
            Assert.True(cancelConfirm.IsSuccess, $"Unexpected error: {cancelConfirm.Error}");
            Assert.True(cancelConfirm.Value!.Cancelled);
            Assert.Equal("Cancelled", cancelConfirm.Value.SessionStatus);
            Assert.Single(cancelConfirm.Value.RemainingOccupiedEquipmentUses);
            Assert.Contains(
                cancelConfirm.Value.Warnings,
                w => w.Code == "OccupiedEquipmentRemains"
            );

            // Release still allowed on Cancelled session
            var releaseAfterCancel = await commands.RecordEquipmentTransferAsync(
                new RecordBrewEquipmentTransferCommand(
                    "pg-7c-s2-rel",
                    seeded2.SessionId,
                    cancelConfirm.Value.SessionConcurrencyVersion,
                    "Release",
                    SourceEquipmentUseId: fill2.Value.StartedEquipmentUse!.EquipmentUseId,
                    OccurredAt: t0.AddHours(4)
                )
            );
            Assert.True(releaseAfterCancel.IsSuccess);
        }

        // Cross-owner isolation
        await using (var foreignScope = this.fixture.CreateCommandTestSession(otherOwnerId, clock))
        {
            var foreignCommands =
                foreignScope.ServiceProvider.GetRequiredService<IBrewSessionPostBrewCommands>();
            var foreignRes = await foreignCommands.CompleteSessionAsync(
                new CompleteBrewSessionCommand("pg-7c-foreign", seeded1.SessionId, 1L)
            );
            Assert.False(foreignRes.IsSuccess);
            Assert.Equal(CommandFailureKind.NotFound, foreignRes.Error!.Kind);
        }
    }

    private async Task<SeededSessionContext> SeedSessionAsync(
        Guid ownerId,
        DateTimeOffset t0,
        string label
    )
    {
        await using var db = this.fixture.CreateRuntimeContext();
        if (!await db.AppUsers.AnyAsync(u => u.Id == ownerId))
        {
            db.AppUsers.Add(
                new AppUserRow
                {
                    Id = ownerId,
                    DisplayName = "Owner",
                    CreatedAt = t0,
                    UpdatedAt = t0,
                    ConcurrencyVersion = 1L,
                }
            );
        }

        var recipeId = Guid.NewGuid();
        var recipeVersionId = Guid.NewGuid();
        var proposalOpId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        var planRevisionId = Guid.NewGuid();
        var planIngId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var canonicalId = Guid.NewGuid();
        var ferm1Id = Guid.NewGuid();
        var ferm2Id = Guid.NewGuid();

        db.Set<CanonicalIngredientRow>()
            .Add(
                new CanonicalIngredientRow
                {
                    Id = canonicalId,
                    CanonicalKey = $"malt:pilsner-{canonicalId:N}",
                    Kind = "Malt",
                    Name = $"Pilsner-{canonicalId:N}",
                    Aliases = [],
                    IsActive = true,
                    DefaultStockMode = "Tracked",
                    CreatedAt = t0,
                    UpdatedAt = t0,
                    ConcurrencyVersion = 1L,
                }
            );
        db.Set<DomainOperationRow>()
            .Add(
                new DomainOperationRow
                {
                    Id = proposalOpId,
                    UserId = ownerId,
                    Kind = "TestSeed",
                    IdempotencyKey = $"seed-{proposalOpId:N}",
                    RequestHash = new string('a', 64),
                    Status = "Committed",
                    CommittedAt = t0,
                    CreatedAt = t0,
                    UpdatedAt = t0,
                    ConcurrencyVersion = 1L,
                }
            );
        db.Set<RecipeRow>()
            .Add(
                new RecipeRow
                {
                    Id = recipeId,
                    UserId = ownerId,
                    Name = $"Recipe {label}",
                    State = "Proposed",
                    Visibility = "Private",
                    CreatedAt = t0,
                    UpdatedAt = t0,
                    ConcurrencyVersion = 1L,
                }
            );
        db.Set<RecipeVersionRow>()
            .Add(
                new RecipeVersionRow
                {
                    Id = recipeVersionId,
                    UserId = ownerId,
                    RecipeId = recipeId,
                    RevisionNumber = 1,
                    NameSnapshot = $"Recipe {label}",
                    SourceKind = "Dialogue",
                    ProposalOperationId = proposalOpId,
                    AcceptedAt = t0,
                    CreatedAt = t0,
                }
            );
        await using var seedTx = await db.Database.BeginTransactionAsync();
        var plan = new BrewPlanRow
        {
            Id = planId,
            UserId = ownerId,
            SourceRecipeVersionId = recipeVersionId,
            SourceRecipeName = $"Recipe {label}",
            Name = $"Plan {label}",
            Status = "Started",
            SchedulePrecision = "Unscheduled",
            CurrentRevisionId = planRevisionId,
            FrozenRevisionId = null,
            FrozenAt = null,
            CreatedAt = t0,
            UpdatedAt = t0,
            ConcurrencyVersion = 1L,
        };
        db.Set<BrewPlanRow>().Add(plan);
        await db.SaveChangesAsync();
        db.Set<BrewPlanRevisionRow>()
            .Add(
                new BrewPlanRevisionRow
                {
                    Id = planRevisionId,
                    UserId = ownerId,
                    BrewPlanId = planId,
                    SourceRecipeVersionId = recipeVersionId,
                    RevisionNumber = 1,
                    NameSnapshot = $"Plan {label}",
                    TargetVolumeMl = 20000m,
                    TargetVolumeBasis = "IntoFermenter",
                    OperationId = proposalOpId,
                    CreatedAt = t0,
                }
            );
        await db.SaveChangesAsync();
        plan.FrozenRevisionId = planRevisionId;
        plan.FrozenAt = t0;
        await db.SaveChangesAsync();
        await seedTx.CommitAsync();
        db.Set<BrewPlanIngredientRow>()
            .Add(
                new BrewPlanIngredientRow
                {
                    Id = planIngId,
                    UserId = ownerId,
                    BrewPlanId = planId,
                    PlanRevisionId = planRevisionId,
                    SourceRecipeVersionId = recipeVersionId,
                    CanonicalIngredientId = canonicalId,
                    OriginalName = "Pilsner",
                    Amount = 4000m,
                    Unit = "g",
                    IngredientKind = "Malt",
                    PropertyBasis = "Explicit",
                    StockMode = "Tracked",
                    Position = 0,
                    Stage = "Mash",
                    CreatedAt = t0,
                }
            );
        db.Set<InventoryReservationRow>()
            .Add(
                new InventoryReservationRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    BrewPlanId = planId,
                    PlanRevisionId = planRevisionId,
                    PlanIngredientId = planIngId,
                    CanonicalIngredientId = canonicalId,
                    RequiredAmount = 4000m,
                    RequiredUnit = "g",
                    FulfilledAmount = 0m,
                    ReservedAmount = 4000m,
                    Status = "Active",
                    CreatedAt = t0,
                    UpdatedAt = t0,
                    ConcurrencyVersion = 1L,
                }
            );
        db.Set<BrewSessionRow>()
            .Add(
                new BrewSessionRow
                {
                    Id = sessionId,
                    UserId = ownerId,
                    BrewPlanId = planId,
                    PlanRevisionId = planRevisionId,
                    Status = "Brewing",
                    StartedAt = t0,
                    CreatedAt = t0,
                    UpdatedAt = t0,
                    ConcurrencyVersion = 1L,
                }
            );
        db.Set<EquipmentRow>()
            .Add(
                new EquipmentRow
                {
                    Id = ferm1Id,
                    UserId = ownerId,
                    Kind = "Fermenter",
                    Name = $"Fermenter 1 {label}",
                    OperationalStatus = "Serviceable",
                    CapacityMl = 25000m,
                    CreatedAt = t0,
                    UpdatedAt = t0,
                    ConcurrencyVersion = 1L,
                }
            );
        db.Set<EquipmentRow>()
            .Add(
                new EquipmentRow
                {
                    Id = ferm2Id,
                    UserId = ownerId,
                    Kind = "Fermenter",
                    Name = $"Fermenter 2 {label}",
                    OperationalStatus = "Serviceable",
                    CapacityMl = 25000m,
                    CreatedAt = t0,
                    UpdatedAt = t0,
                    ConcurrencyVersion = 1L,
                }
            );

        await db.SaveChangesAsync();

        await using var verify = this.fixture.CreateRuntimeContext();
        var seededPlan = await verify
            .Set<BrewPlanRow>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == planId);
        Assert.Equal(planRevisionId, seededPlan.CurrentRevisionId);
        Assert.Equal(planRevisionId, seededPlan.FrozenRevisionId);
        Assert.Equal(t0, seededPlan.FrozenAt);
        Assert.True(seededPlan.ConcurrencyVersion >= 1L);

        var seededSession = await verify
            .Set<BrewSessionRow>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == sessionId);
        Assert.Equal("Brewing", seededSession.Status);
        Assert.Equal(planRevisionId, seededSession.PlanRevisionId);
        Assert.Equal(1L, seededSession.ConcurrencyVersion);

        return new SeededSessionContext(sessionId, ferm1Id, ferm2Id);
    }

    private sealed record SeededSessionContext(
        Guid SessionId,
        Guid Fermenter1Id,
        Guid Fermenter2Id
    );

    private sealed class TestPostgresCancellationConfirmationContext
        : BrewBotApp.Application.BrewSessions.IBrewSessionCancellationConfirmationContext
    {
        public BrewBotApp.Application.BrewSessions.BrewSessionCancellationConfirmation? Current { get; set; }
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Archive_first_under_commit_barrier_blocks_and_rejects_concurrent_fill(
        bool useStageTransition
    )
    {
        var ownerId = Guid.NewGuid();
        var t0 = new DateTimeOffset(2026, 12, 28, 10, 0, 0, TimeSpan.Zero);
        var clock = new FixedTimeProvider(t0.AddHours(1));
        var seeded = await this.SeedSessionAsync(
            ownerId,
            t0,
            useStageTransition ? "ArchiveFirst-Transition" : "ArchiveFirst-Transfer"
        );
        var ownerEquipmentLockKey = ComputeOwnerEquipmentLockKey(ownerId);
        var waitTimeout = TimeSpan.FromSeconds(15);

        var readyToCommit = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var releaseCommit = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var lockAttempted = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        using var cts = new CancellationTokenSource(waitTimeout);

        try
        {
            await using var archiveScope = this.fixture.CreateCommandTestSession(
                ownerId,
                clock,
                interceptors: new CommitBarrierInterceptor(readyToCommit, releaseCommit.Task)
            );
            var archiveTask = archiveScope
                .ServiceProvider.GetRequiredService<IEquipmentCommands>()
                .ArchiveEquipmentAsync(
                    new ArchiveEquipmentCommand(
                        $"pg-arch-first-arch-{useStageTransition}",
                        seeded.Fermenter1Id,
                        1L,
                        "Retiring fermenter"
                    ),
                    cts.Token
                );

            await readyToCommit.Task.WaitAsync(waitTimeout);

            await using var fillScope = this.fixture.CreateCommandTestSession(
                ownerId,
                clock,
                interceptors: new EquipmentLockAttemptObserverInterceptor(
                    ownerEquipmentLockKey,
                    lockAttempted
                )
            );
            var postBrew =
                fillScope.ServiceProvider.GetRequiredService<IBrewSessionPostBrewCommands>();
            Task<(bool IsSuccess, CommandError? Error)> fillTask = useStageTransition
                ? ExecuteStageTransitionFillAsync(
                    postBrew,
                    $"pg-arch-first-tr-{useStageTransition}",
                    seeded.SessionId,
                    seeded.Fermenter1Id,
                    t0.AddHours(1),
                    cts.Token
                )
                : ExecuteTransferFillAsync(
                    postBrew,
                    $"pg-arch-first-xfer-{useStageTransition}",
                    seeded.SessionId,
                    seeded.Fermenter1Id,
                    t0.AddHours(1),
                    cts.Token
                );

            await lockAttempted.Task.WaitAsync(waitTimeout);
            Assert.False(fillTask.IsCompleted);
            releaseCommit.TrySetResult();

            var archiveResult = await archiveTask.WaitAsync(waitTimeout);
            var (fillSucceeded, fillError) = await fillTask.WaitAsync(waitTimeout);

            Assert.True(
                archiveResult.IsSuccess,
                $"Unexpected archive error: {archiveResult.Error}"
            );
            Assert.Empty(archiveResult.Value!.ActiveOccupancies);
            Assert.False(fillSucceeded);
            Assert.NotNull(fillError);
            Assert.Equal(CommandFailureKind.Conflict, fillError!.Kind);
            Assert.Equal(
                useStageTransition ? "FillEquipmentId" : "TargetEquipmentId",
                fillError.Field
            );

            await using var verify = this.fixture.CreateRuntimeContext();
            var equipment = await verify
                .Set<EquipmentRow>()
                .AsNoTracking()
                .SingleAsync(e => e.Id == seeded.Fermenter1Id, cts.Token);
            Assert.NotNull(equipment.ArchivedAt);
            Assert.Empty(
                await verify
                    .Set<BrewEquipmentUseRow>()
                    .AsNoTracking()
                    .Where(u => u.UserId == ownerId && u.EquipmentId == seeded.Fermenter1Id)
                    .ToListAsync(cts.Token)
            );
        }
        finally
        {
            releaseCommit.TrySetResult();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Fill_first_under_commit_barrier_blocks_archive_reports_open_use_and_allows_release(
        bool useStageTransition
    )
    {
        var ownerId = Guid.NewGuid();
        var t0 = new DateTimeOffset(2026, 12, 28, 10, 0, 0, TimeSpan.Zero);
        var clock = new FixedTimeProvider(t0.AddHours(1));
        var seeded = await this.SeedSessionAsync(
            ownerId,
            t0,
            useStageTransition ? "FillFirst-Transition" : "FillFirst-Transfer"
        );
        var ownerEquipmentLockKey = ComputeOwnerEquipmentLockKey(ownerId);
        var waitTimeout = TimeSpan.FromSeconds(15);

        var readyToCommit = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var releaseCommit = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var lockAttempted = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        using var cts = new CancellationTokenSource(waitTimeout);

        Guid startedUseId;
        long nextSessionVersion;

        try
        {
            await using var fillScope = this.fixture.CreateCommandTestSession(
                ownerId,
                clock,
                interceptors: new CommitBarrierInterceptor(readyToCommit, releaseCommit.Task)
            );
            var postBrew =
                fillScope.ServiceProvider.GetRequiredService<IBrewSessionPostBrewCommands>();
            Task<(
                bool IsSuccess,
                Guid? StartedUseId,
                long SessionVersion,
                CommandError? Error
            )> fillTask = useStageTransition
                ? ExecuteStageTransitionFillWithDetailsAsync(
                    postBrew,
                    $"pg-fill-first-tr-{useStageTransition}",
                    seeded.SessionId,
                    seeded.Fermenter1Id,
                    t0.AddHours(1),
                    cts.Token
                )
                : ExecuteTransferFillWithDetailsAsync(
                    postBrew,
                    $"pg-fill-first-xfer-{useStageTransition}",
                    seeded.SessionId,
                    seeded.Fermenter1Id,
                    t0.AddHours(1),
                    cts.Token
                );

            await readyToCommit.Task.WaitAsync(waitTimeout);

            await using var archiveScope = this.fixture.CreateCommandTestSession(
                ownerId,
                clock,
                interceptors: new EquipmentLockAttemptObserverInterceptor(
                    ownerEquipmentLockKey,
                    lockAttempted
                )
            );
            var archiveTask = archiveScope
                .ServiceProvider.GetRequiredService<IEquipmentCommands>()
                .ArchiveEquipmentAsync(
                    new ArchiveEquipmentCommand(
                        $"pg-fill-first-arch-{useStageTransition}",
                        seeded.Fermenter1Id,
                        1L,
                        "Retiring occupied fermenter"
                    ),
                    cts.Token
                );

            await lockAttempted.Task.WaitAsync(waitTimeout);
            Assert.False(archiveTask.IsCompleted);
            releaseCommit.TrySetResult();

            var (fillSucceeded, useId, sessionVersion, fillError) = await fillTask.WaitAsync(
                waitTimeout
            );
            var archiveResult = await archiveTask.WaitAsync(waitTimeout);

            Assert.True(fillSucceeded, $"Unexpected fill error: {fillError}");
            Assert.NotNull(useId);
            startedUseId = useId!.Value;
            nextSessionVersion = sessionVersion;

            Assert.True(
                archiveResult.IsSuccess,
                $"Unexpected archive error: {archiveResult.Error}"
            );
            var activeUse = Assert.Single(archiveResult.Value!.ActiveOccupancies);
            Assert.Equal(startedUseId, activeUse.EquipmentUseId);
            Assert.Equal(seeded.SessionId, activeUse.BrewSessionId);

            await using var verify = this.fixture.CreateRuntimeContext();
            var equipment = await verify
                .Set<EquipmentRow>()
                .AsNoTracking()
                .SingleAsync(e => e.Id == seeded.Fermenter1Id, cts.Token);
            Assert.NotNull(equipment.ArchivedAt);
            var openUse = await verify
                .Set<BrewEquipmentUseRow>()
                .AsNoTracking()
                .SingleAsync(u => u.Id == startedUseId, cts.Token);
            Assert.Null(openUse.EndedAt);
        }
        finally
        {
            releaseCommit.TrySetResult();
        }

        // Releasing the previously occupied archived equipment must still succeed.
        await using var releaseScope = this.fixture.CreateCommandTestSession(ownerId, clock);
        var releaseResult = await releaseScope
            .ServiceProvider.GetRequiredService<IBrewSessionPostBrewCommands>()
            .RecordEquipmentTransferAsync(
                new RecordBrewEquipmentTransferCommand(
                    $"pg-fill-first-release-{useStageTransition}",
                    seeded.SessionId,
                    nextSessionVersion,
                    "Release",
                    SourceEquipmentUseId: startedUseId,
                    OccurredAt: t0.AddHours(2)
                ),
                cts.Token
            );
        Assert.True(releaseResult.IsSuccess, $"Unexpected release error: {releaseResult.Error}");
        Assert.NotNull(releaseResult.Value!.EndedEquipmentUse?.EndedAt);
    }

    private static async Task<(
        bool IsSuccess,
        CommandError? Error
    )> ExecuteStageTransitionFillAsync(
        IBrewSessionPostBrewCommands commands,
        string idempotencyKey,
        Guid sessionId,
        Guid equipmentId,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken
    )
    {
        var result = await commands.TransitionStageAsync(
            new TransitionBrewSessionStageCommand(
                idempotencyKey,
                sessionId,
                1L,
                "Fermenting",
                StageKind: "PrimaryFermentation",
                OccurredAt: occurredAt,
                FillEquipmentId: equipmentId
            ),
            cancellationToken
        );
        return (result.IsSuccess, result.Error);
    }

    private static async Task<(bool IsSuccess, CommandError? Error)> ExecuteTransferFillAsync(
        IBrewSessionPostBrewCommands commands,
        string idempotencyKey,
        Guid sessionId,
        Guid equipmentId,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken
    )
    {
        var result = await commands.RecordEquipmentTransferAsync(
            new RecordBrewEquipmentTransferCommand(
                idempotencyKey,
                sessionId,
                1L,
                "Fill",
                TargetEquipmentId: equipmentId,
                TargetRole: "Primary",
                TransferredVolumeMl: 20000m,
                OccurredAt: occurredAt
            ),
            cancellationToken
        );
        return (result.IsSuccess, result.Error);
    }

    private static async Task<(
        bool IsSuccess,
        Guid? StartedUseId,
        long SessionVersion,
        CommandError? Error
    )> ExecuteStageTransitionFillWithDetailsAsync(
        IBrewSessionPostBrewCommands commands,
        string idempotencyKey,
        Guid sessionId,
        Guid equipmentId,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken
    )
    {
        var result = await commands.TransitionStageAsync(
            new TransitionBrewSessionStageCommand(
                idempotencyKey,
                sessionId,
                1L,
                "Fermenting",
                StageKind: "PrimaryFermentation",
                OccurredAt: occurredAt,
                FillEquipmentId: equipmentId
            ),
            cancellationToken
        );
        return (
            result.IsSuccess,
            result.Value?.FilledEquipmentUse?.EquipmentUseId,
            result.Value?.SessionConcurrencyVersion ?? 0L,
            result.Error
        );
    }

    private static async Task<(
        bool IsSuccess,
        Guid? StartedUseId,
        long SessionVersion,
        CommandError? Error
    )> ExecuteTransferFillWithDetailsAsync(
        IBrewSessionPostBrewCommands commands,
        string idempotencyKey,
        Guid sessionId,
        Guid equipmentId,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken
    )
    {
        var result = await commands.RecordEquipmentTransferAsync(
            new RecordBrewEquipmentTransferCommand(
                idempotencyKey,
                sessionId,
                1L,
                "Fill",
                TargetEquipmentId: equipmentId,
                TargetRole: "Primary",
                TransferredVolumeMl: 20000m,
                OccurredAt: occurredAt
            ),
            cancellationToken
        );
        return (
            result.IsSuccess,
            result.Value?.StartedEquipmentUse?.EquipmentUseId,
            result.Value?.SessionConcurrencyVersion ?? 0L,
            result.Error
        );
    }

    private static long ComputeOwnerEquipmentLockKey(Guid ownerId)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"brewbot:equipment:v1:{ownerId:N}"));
        return BinaryPrimitives.ReadInt64BigEndian(hash);
    }

    private sealed class CommitBarrierInterceptor(
        TaskCompletionSource readyToCommit,
        Task releaseCommit
    ) : DbTransactionInterceptor
    {
        public override async ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction,
            TransactionEventData eventData,
            InterceptionResult result,
            CancellationToken cancellationToken = default
        )
        {
            readyToCommit.TrySetResult();
            await releaseCommit.WaitAsync(cancellationToken);
            return await base.TransactionCommittingAsync(
                transaction,
                eventData,
                result,
                cancellationToken
            );
        }
    }

    private sealed class EquipmentLockAttemptObserverInterceptor(
        long expectedLockKey,
        TaskCompletionSource lockAttempted
    ) : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            this.Observe(command);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default
        )
        {
            this.Observe(command);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        private void Observe(DbCommand command)
        {
            if (
                command.CommandText.Contains("pg_advisory_xact_lock", StringComparison.Ordinal)
                && command.Parameters.Count > 0
                && command.Parameters[0].Value is long lockKey
                && lockKey == expectedLockKey
            )
            {
                lockAttempted.TrySetResult();
            }
        }
    }
}
