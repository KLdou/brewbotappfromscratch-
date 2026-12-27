using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewSessionPostBrewWriteReplayTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid planId = Guid.Parse("77777777-7777-7777-7777-777777777701");
    private static readonly Guid revisionId = Guid.Parse("77777777-7777-7777-7777-777777777702");
    private static readonly Guid sessionId = Guid.Parse("88888888-8888-8888-8888-888888888801");
    private static readonly Guid equipmentId1 = Guid.Parse("99999999-9999-9999-9999-999999999901");
    private static readonly Guid equipmentId2 = Guid.Parse("99999999-9999-9999-9999-999999999902");
    private static readonly Guid useId1 = Guid.Parse("66666666-6666-6666-6666-666666666601");
    private static readonly Guid planIngId1 = Guid.Parse("55555555-5555-5555-5555-555555555501");
    private static readonly Guid reservationId1 = Guid.Parse(
        "44444444-4444-4444-4444-444444444401"
    );
    private static readonly Guid usageId1 = Guid.Parse("33333333-3333-3333-3333-333333333301");
    private static readonly Guid usageRevId1 = Guid.Parse("33333333-3333-3333-3333-333333333302");
    private static readonly DateTimeOffset t0 = new(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset fixedNow = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);
    private static readonly string hashA = new('a', 64);
    private static readonly string hashB = new('b', 64);

    [Fact]
    public void AuditSnapshots_round_trip_all_five_operations_and_reject_corrupt_documents()
    {
        var opId = Guid.NewGuid();
        var ev = new BrewSessionEventSummary(
            Guid.NewGuid(),
            opId,
            "StageTransitioned",
            fixedNow,
            "Transitioned",
            null,
            fixedNow
        );
        var useSummary = new BrewSessionEquipmentUseSummary(
            useId1,
            equipmentId1,
            null,
            "Fermenter",
            "SS BrewBucket #1",
            "Fermenter",
            "Serviceable",
            26000m,
            null,
            fixedNow,
            null,
            null,
            1L
        );
        var warning = new BrewSessionPostBrewWarning(
            "EquipmentOperationalStatus",
            "Faulty",
            EquipmentId: equipmentId1
        );

        var transition = new TransitionBrewSessionStageResult(
            opId,
            sessionId,
            "Brewing",
            "Fermenting",
            2L,
            null,
            null,
            useSummary,
            [warning],
            ev,
            fixedNow,
            WasReplayed: false
        );
        using (var doc = BrewSessionPostBrewAuditSnapshots.CreateTransitionStageAudit(transition))
        {
            Assert.True(
                BrewSessionPostBrewAuditSnapshots.TryParseTransitionStageAudit(
                    doc,
                    opId,
                    fixedNow,
                    out var parsed
                )
            );
            Assert.True(parsed!.WasReplayed);
            Assert.Equal("Fermenting", parsed.SessionStatus);
            Assert.Equal(useId1, parsed.FilledEquipmentUse!.EquipmentUseId);
        }

        var transfer = new RecordBrewEquipmentTransferResult(
            opId,
            sessionId,
            "Fermenting",
            3L,
            "FullTransfer",
            useSummary with
            {
                EndedAt = fixedNow,
                EndEventId = ev.EventId,
                ConcurrencyVersion = 2L,
            },
            useSummary with
            {
                EquipmentUseId = Guid.NewGuid(),
                EquipmentId = equipmentId2,
            },
            [warning],
            ev,
            fixedNow,
            WasReplayed: false
        );
        using (var doc = BrewSessionPostBrewAuditSnapshots.CreateEquipmentTransferAudit(transfer))
        {
            Assert.True(
                BrewSessionPostBrewAuditSnapshots.TryParseEquipmentTransferAudit(
                    doc,
                    opId,
                    fixedNow,
                    out var parsed
                )
            );
            Assert.True(parsed!.WasReplayed);
            Assert.Equal("FullTransfer", parsed.TransferKind);
            Assert.Equal(2L, parsed.EndedEquipmentUse!.ConcurrencyVersion);
        }

        var pkg = new RecordBrewPackagingResult(
            opId,
            sessionId,
            "Fermenting",
            "Packaging",
            4L,
            [
                new BrewSessionPackagingEntrySummary(
                    Guid.NewGuid(),
                    "Bottle",
                    38,
                    500m,
                    19000m,
                    new DateOnly(2026, 12, 14),
                    opId,
                    fixedNow
                ),
            ],
            [
                useSummary with
                {
                    EndedAt = fixedNow,
                    EndEventId = ev.EventId,
                    ConcurrencyVersion = 2L,
                },
            ],
            19000m,
            38,
            ev,
            fixedNow,
            WasReplayed: false
        );
        using (var doc = BrewSessionPostBrewAuditSnapshots.CreatePackagingAudit(pkg))
        {
            Assert.True(
                BrewSessionPostBrewAuditSnapshots.TryParsePackagingAudit(
                    doc,
                    opId,
                    fixedNow,
                    out var parsed
                )
            );
            Assert.True(parsed!.WasReplayed);
            Assert.Single(parsed.AddedEntries);
            Assert.Equal(19000m, parsed.TotalPackagedVolumeMl);
        }

        var releasedRes = new BrewSessionReleasedReservationSummary(
            reservationId1,
            planIngId1,
            null,
            null,
            5000m,
            4800m,
            200m,
            "g",
            "Released",
            2L
        );
        var complete = new CompleteBrewSessionResult(
            opId,
            sessionId,
            planId,
            "Packaging",
            "Completed",
            5L,
            "Completed",
            3L,
            fixedNow,
            [],
            [useSummary],
            [releasedRes],
            [warning],
            ev,
            fixedNow,
            WasReplayed: false
        );
        using (var doc = BrewSessionPostBrewAuditSnapshots.CreateCompleteSessionAudit(complete))
        {
            Assert.True(
                BrewSessionPostBrewAuditSnapshots.TryParseCompleteSessionAudit(
                    doc,
                    opId,
                    fixedNow,
                    out var parsed
                )
            );
            Assert.True(parsed!.WasReplayed);
            Assert.Single(parsed.ReleasedReservations);
            Assert.Single(parsed.RemainingOccupiedEquipmentUses);
        }

        var cancel = new CancelBrewSessionResult(
            Cancelled: true,
            RequiresUsageReviewConfirmation: false,
            opId,
            sessionId,
            planId,
            "Brewing",
            "Cancelled",
            5L,
            "Cancelled",
            3L,
            fixedNow,
            [
                new BrewSessionCancellationUsageItem(
                    usageId1,
                    usageRevId1,
                    null,
                    null,
                    "Tracked",
                    "Pilsner",
                    4800m,
                    "g"
                ),
            ],
            [releasedRes with { NewStatus = "Cancelled" }],
            [useSummary],
            [warning],
            ev,
            fixedNow,
            WasReplayed: false
        );
        using (var doc = BrewSessionPostBrewAuditSnapshots.CreateCancelSessionAudit(cancel))
        {
            Assert.True(
                BrewSessionPostBrewAuditSnapshots.TryParseCancelSessionAudit(
                    doc,
                    opId,
                    fixedNow,
                    out var parsed
                )
            );
            Assert.True(parsed!.WasReplayed);
            Assert.True(parsed.Cancelled);
            Assert.Single(parsed.RecordedActualUsages);
        }

        using var badDoc = JsonDocument.Parse("{\"schemaVersion\":999}");
        Assert.False(
            BrewSessionPostBrewAuditSnapshots.TryParseTransitionStageAudit(
                badDoc,
                opId,
                fixedNow,
                out _
            )
        );
        Assert.False(
            BrewSessionPostBrewAuditSnapshots.TryParseCompleteSessionAudit(
                null,
                opId,
                fixedNow,
                out _
            )
        );
    }

    [Fact]
    public async Task WriteRepository_idempotent_replay_and_hash_mismatch_use_clean_rollback()
    {
        var uow = new PostBrewCapturingUnitOfWork();
        var db = CreateDummyDbContext(fixedNow);
        var repo = new BrewSessionPostBrewWriteRepository(
            uow,
            db,
            new NoOpAutoRecalculator(),
            new FixedTimeProvider(fixedNow)
        );

        var opId = Guid.NewGuid();
        var ev = new BrewSessionEventSummary(
            Guid.NewGuid(),
            opId,
            "StageTransitioned",
            fixedNow,
            "Transitioned",
            null,
            fixedNow
        );
        var result = new TransitionBrewSessionStageResult(
            opId,
            sessionId,
            "Brewing",
            "Fermenting",
            2L,
            null,
            null,
            null,
            [],
            ev,
            fixedNow,
            WasReplayed: false
        );

        uow.Operations.Add(
            new DomainOperationRow
            {
                Id = opId,
                UserId = ownerId,
                Kind = "BrewSessionTransitionStage",
                IdempotencyKey = "k-replay",
                RequestHash = hashA,
                Status = "Committed",
                CommittedAt = fixedNow,
                CreatedAt = fixedNow,
            }
        );
        uow.Audits.Add(
            new DomainAuditRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OperationId = opId,
                EntityKind = "BrewSession",
                EntityId = sessionId,
                Action = "BrewSessionStageTransitioned",
                Details = BrewSessionPostBrewAuditSnapshots.CreateTransitionStageAudit(result),
                CreatedAt = fixedNow,
            }
        );

        var replayed = await repo.TransitionStageAsync(
            ownerId,
            new PreparedTransitionBrewSessionStage(
                "k-replay",
                hashA,
                sessionId,
                1L,
                "Fermenting",
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null
            )
        );
        Assert.True(replayed.IsSuccess);
        Assert.True(replayed.Value!.WasReplayed);
        Assert.False(uow.LastTransaction!.Committed);
        Assert.True(uow.LastTransaction.RolledBackCleanly);
        Assert.Equal(0, uow.SaveChangesCallCount);

        var mismatch = await repo.TransitionStageAsync(
            ownerId,
            new PreparedTransitionBrewSessionStage(
                "k-replay",
                hashB,
                sessionId,
                1L,
                "Fermenting",
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null
            )
        );
        Assert.False(mismatch.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, mismatch.Error!.Kind);
        Assert.Equal("IdempotencyKey", mismatch.Error.Field);
        Assert.True(uow.LastTransaction!.RolledBackCleanly);
    }

    [Fact]
    public async Task RecordEquipmentTransferAsync_flushes_BrewEvent_before_setting_EndEventId_in_phase2()
    {
        var uow = new PostBrewCapturingUnitOfWork();
        var db = CreateDummyDbContext(fixedNow);
        SeedActiveSessionAndEquipment(uow);
        uow.EquipmentUses.Add(
            new BrewEquipmentUseRow
            {
                Id = useId1,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                EquipmentId = equipmentId1,
                Role = "Fermenter",
                NameSnapshot = "Primary #1",
                CapacityMl = 25000m,
                StartedAt = t0,
                EndedAt = null,
                EndEventId = null,
                CreatedAt = t0,
                UpdatedAt = t0,
                ConcurrencyVersion = 1L,
            }
        );

        var repo = new BrewSessionPostBrewWriteRepository(
            uow,
            db,
            new NoOpAutoRecalculator(),
            new FixedTimeProvider(fixedNow)
        );

        var res = await repo.RecordEquipmentTransferAsync(
            ownerId,
            new PreparedRecordBrewEquipmentTransfer(
                "k-transfer-1",
                hashA,
                sessionId,
                1L,
                "FullTransfer",
                useId1,
                equipmentId2,
                null,
                "Secondary",
                30000m,
                fixedNow,
                "Transferred"
            )
        );

        Assert.True(res.IsSuccess);
        Assert.Equal(2, uow.SaveChangesCallCount);
        Assert.True(uow.LastTransaction!.Committed);
        Assert.NotNull(res.Value!.EndedEquipmentUse);
        Assert.Equal(fixedNow, res.Value.EndedEquipmentUse!.EndedAt);
        Assert.Equal(res.Value.RecordedEvent.EventId, res.Value.EndedEquipmentUse.EndEventId);
        Assert.Equal(2L, res.Value.EndedEquipmentUse.ConcurrencyVersion);
        Assert.NotNull(res.Value.StartedEquipmentUse);
        Assert.Equal(equipmentId2, res.Value.StartedEquipmentUse!.EquipmentId);
        Assert.Contains(res.Value.Warnings, w => w.Code == "EquipmentCapacityExceeded");
        Assert.Contains(res.Value.Warnings, w => w.Code == "EquipmentOperationalStatus");
    }

    [Fact]
    public async Task CancelSessionAsync_preview_rolls_back_cleanly_and_confirm_preserves_usages_and_open_fermenter()
    {
        var uow = new PostBrewCapturingUnitOfWork();
        var db = CreateDummyDbContext(fixedNow);
        SeedActiveSessionAndEquipment(uow);
        uow.EquipmentUses.Add(
            new BrewEquipmentUseRow
            {
                Id = useId1,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                EquipmentId = equipmentId1,
                Role = "Fermenter",
                NameSnapshot = "Primary #1",
                CapacityMl = 25000m,
                StartedAt = t0,
                EndedAt = null,
                EndEventId = null,
                CreatedAt = t0,
                UpdatedAt = t0,
                ConcurrencyVersion = 1L,
            }
        );
        uow.Usages.Add(
            new BrewIngredientUsageRow
            {
                Id = usageId1,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                StockMode = "Tracked",
                CurrentRevisionId = usageRevId1,
                CreatedAt = t0,
                UpdatedAt = t0,
                ConcurrencyVersion = 1L,
            }
        );
        uow.UsageRevisions.Add(
            new BrewUsageRevisionRow
            {
                Id = usageRevId1,
                UserId = ownerId,
                UsageId = usageId1,
                BrewSessionId = sessionId,
                RevisionNumber = 1,
                OperationId = Guid.NewGuid(),
                OriginalName = "Pilsner Malt",
                Amount = 4800m,
                Unit = "g",
                IsVoid = false,
                CreatedAt = t0,
            }
        );
        uow.Reservations.Add(
            new InventoryReservationRow
            {
                Id = reservationId1,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                PlanIngredientId = planIngId1,
                RequiredAmount = 5000m,
                RequiredUnit = "g",
                FulfilledAmount = 4800m,
                ReservedAmount = 200m,
                Status = "Active",
                CreatedAt = t0,
                UpdatedAt = t0,
                ConcurrencyVersion = 1L,
            }
        );

        var repo = new BrewSessionPostBrewWriteRepository(
            uow,
            db,
            new NoOpAutoRecalculator(),
            new FixedTimeProvider(fixedNow)
        );

        var preview = await repo.CancelSessionAsync(
            ownerId,
            new PreparedCancelBrewSession(
                "k-cancel-preview",
                hashA,
                sessionId,
                1L,
                ConfirmCancellation: false,
                CancelledAt: null,
                Reason: null,
                Notes: null
            )
        );
        Assert.True(preview.IsSuccess);
        Assert.False(preview.Value!.Cancelled);
        Assert.True(preview.Value.RequiresUsageReviewConfirmation);
        Assert.Single(preview.Value.RecordedActualUsages);
        Assert.Single(preview.Value.ReleasedReservations);
        Assert.Single(preview.Value.RemainingOccupiedEquipmentUses);
        Assert.Contains(
            preview.Value.Warnings,
            w => w.Code == "OccupiedEquipmentWillNotBeAutoReleased"
        );
        Assert.True(uow.LastTransaction!.RolledBackCleanly);
        Assert.Equal(0, uow.SaveChangesCallCount);

        var confirmed = await repo.CancelSessionAsync(
            ownerId,
            new PreparedCancelBrewSession(
                "k-cancel-confirm",
                hashB,
                sessionId,
                1L,
                ConfirmCancellation: true,
                CancelledAt: fixedNow,
                Reason: "Stuck fermentation",
                Notes: null
            )
        );
        Assert.True(confirmed.IsSuccess);
        Assert.True(confirmed.Value!.Cancelled);
        Assert.False(confirmed.Value.RequiresUsageReviewConfirmation);
        Assert.Equal("Cancelled", confirmed.Value.SessionStatus);
        Assert.Equal("Cancelled", confirmed.Value.PlanStatus);
        Assert.Single(confirmed.Value.ReleasedReservations);
        Assert.Equal(0m, uow.Reservations[0].ReservedAmount);
        Assert.Equal("Cancelled", uow.Reservations[0].Status);
        Assert.Null(uow.EquipmentUses[0].EndedAt);
        Assert.Contains(confirmed.Value.Warnings, w => w.Code == "OccupiedEquipmentRemains");
        Assert.True(uow.LastTransaction!.Committed);
    }

    [Fact]
    public async Task CompleteSessionAsync_allows_missing_fg_and_packaging_and_releases_reservations()
    {
        var uow = new PostBrewCapturingUnitOfWork();
        var db = CreateDummyDbContext(fixedNow);
        SeedActiveSessionAndEquipment(uow);
        uow.Reservations.Add(
            new InventoryReservationRow
            {
                Id = reservationId1,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                PlanIngredientId = planIngId1,
                RequiredAmount = 5000m,
                RequiredUnit = "g",
                FulfilledAmount = 0m,
                ReservedAmount = 5000m,
                Status = "Active",
                CreatedAt = t0,
                UpdatedAt = t0,
                ConcurrencyVersion = 1L,
            }
        );

        var repo = new BrewSessionPostBrewWriteRepository(
            uow,
            db,
            new NoOpAutoRecalculator(),
            new FixedTimeProvider(fixedNow)
        );

        var res = await repo.CompleteSessionAsync(
            ownerId,
            new PreparedCompleteBrewSession("k-comp", hashA, sessionId, 1L, fixedNow, [], null)
        );
        Assert.True(res.IsSuccess);
        Assert.Equal("Completed", res.Value!.SessionStatus);
        Assert.Equal("Completed", res.Value.PlanStatus);
        Assert.Contains(res.Value.Warnings, w => w.Code == "MissingFinalGravity");
        Assert.Contains(res.Value.Warnings, w => w.Code == "MissingPackagedVolume");
        Assert.Equal("Released", res.Value.ReleasedReservations[0].NewStatus);
        Assert.Equal(0m, uow.Reservations[0].ReservedAmount);
        Assert.Single(uow.ReservationEvents);
        Assert.Equal(-5000m, uow.ReservationEvents[0].ReservedDelta);
    }

    [Fact]
    public async Task ReadRepository_projects_equipment_uses_and_packaging_entries_with_totals()
    {
        var uow = new PostBrewCapturingUnitOfWork();
        SeedActiveSessionAndEquipment(uow);
        uow.EquipmentUses.Add(
            new BrewEquipmentUseRow
            {
                Id = useId1,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                EquipmentId = equipmentId1,
                Role = "Fermenter",
                NameSnapshot = "Primary #1",
                StartedAt = t0,
                EndedAt = null,
                ConcurrencyVersion = 1L,
            }
        );
        uow.PackagingEntries.Add(
            new PackagingEntryRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                ContainerKind = "Bottle",
                FilledCount = 38,
                NominalVolumeMl = 500m,
                PackagedOn = new DateOnly(2026, 12, 14),
                OperationId = Guid.NewGuid(),
                CreatedAt = fixedNow,
            }
        );

        var readRepo = new BrewSessionPostBrewReadRepository(uow);
        var uses = await readRepo.ListEquipmentUsesAsync(
            ownerId,
            new BrewSessionEquipmentUsesQuery(sessionId, ActiveOnly: true)
        );
        Assert.True(uses.IsSuccess);
        Assert.Equal(1, uses.Value!.ActiveCount);
        Assert.Single(uses.Value.Uses);

        var pkg = await readRepo.ListPackagingEntriesAsync(
            ownerId,
            new BrewSessionPackagingQuery(sessionId)
        );
        Assert.True(pkg.IsSuccess);
        Assert.Equal(19000m, pkg.Value!.TotalPackagedVolumeMl);
        Assert.Equal(38, pkg.Value.TotalFilledContainers);

        var missing = await readRepo.ListPackagingEntriesAsync(
            ownerId,
            new BrewSessionPackagingQuery(Guid.NewGuid())
        );
        Assert.False(missing.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, missing.Error!.Kind);
    }

    private static void SeedActiveSessionAndEquipment(PostBrewCapturingUnitOfWork uow)
    {
        uow.Plans.Add(
            new BrewPlanRow
            {
                Id = planId,
                UserId = ownerId,
                SourceRecipeVersionId = Guid.NewGuid(),
                SourceRecipeName = "Czech Pilsner",
                Name = "Pilsner Plan",
                Status = "Started",
                SchedulePrecision = "Unscheduled",
                CurrentRevisionId = revisionId,
                FrozenRevisionId = revisionId,
                FrozenAt = t0,
                CreatedAt = t0,
                UpdatedAt = t0,
                ConcurrencyVersion = 2L,
            }
        );
        uow.Sessions.Add(
            new BrewSessionRow
            {
                Id = sessionId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                Status = "Brewing",
                StartedAt = t0,
                CreatedAt = t0,
                UpdatedAt = t0,
                ConcurrencyVersion = 1L,
            }
        );
        uow.Equipment.Add(
            new EquipmentRow
            {
                Id = equipmentId1,
                UserId = ownerId,
                Kind = "Fermenter",
                Name = "Primary #1",
                OperationalStatus = "Serviceable",
                CapacityMl = 25000m,
                CreatedAt = t0,
                UpdatedAt = t0,
                ConcurrencyVersion = 1L,
            }
        );
        uow.Equipment.Add(
            new EquipmentRow
            {
                Id = equipmentId2,
                UserId = ownerId,
                Kind = "Fermenter",
                Name = "Secondary #2",
                OperationalStatus = "Faulty",
                CapacityMl = 25000m,
                CreatedAt = t0,
                UpdatedAt = t0,
                ConcurrencyVersion = 1L,
            }
        );
    }

    private sealed class PostBrewCapturingUnitOfWork : IUnitOfWork
    {
        public List<DomainOperationRow> Operations { get; } = [];
        public List<DomainAuditRow> Audits { get; } = [];
        public List<BrewPlanRow> Plans { get; } = [];
        public List<BrewSessionRow> Sessions { get; } = [];
        public List<BrewSessionStepRow> Steps { get; } = [];
        public List<EquipmentRow> Equipment { get; } = [];
        public List<BrewPlanEquipmentRow> PlanEquipment { get; } = [];
        public List<BrewEquipmentUseRow> EquipmentUses { get; } = [];
        public List<PackagingEntryRow> PackagingEntries { get; } = [];
        public List<BrewEventRow> Events { get; } = [];
        public List<BrewIngredientUsageRow> Usages { get; } = [];
        public List<BrewUsageRevisionRow> UsageRevisions { get; } = [];
        public List<InventoryReservationRow> Reservations { get; } = [];
        public List<ReservationEventRow> ReservationEvents { get; } = [];
        public List<BrewMeasurementSelectionRow> MeasurementSelections { get; } = [];
        public List<UserSettingsRow> UserSettings { get; } = [];

        public CapturingTransaction? LastTransaction { get; private set; }
        public int SaveChangesCallCount { get; private set; }

        public IRepository<T> GetRepository<T>()
            where T : class => throw new NotSupportedException();

        public IQueryable<TEntity> GetTable<TEntity>()
            where TEntity : class
        {
            object table = typeof(TEntity) switch
            {
                var t when t == typeof(DomainOperationRow) => this.Operations,
                var t when t == typeof(DomainAuditRow) => this.Audits,
                var t when t == typeof(BrewPlanRow) => this.Plans,
                var t when t == typeof(BrewSessionRow) => this.Sessions,
                var t when t == typeof(BrewSessionStepRow) => this.Steps,
                var t when t == typeof(EquipmentRow) => this.Equipment,
                var t when t == typeof(BrewPlanEquipmentRow) => this.PlanEquipment,
                var t when t == typeof(BrewEquipmentUseRow) => this.EquipmentUses,
                var t when t == typeof(PackagingEntryRow) => this.PackagingEntries,
                var t when t == typeof(BrewEventRow) => this.Events,
                var t when t == typeof(BrewIngredientUsageRow) => this.Usages,
                var t when t == typeof(BrewUsageRevisionRow) => this.UsageRevisions,
                var t when t == typeof(InventoryReservationRow) => this.Reservations,
                var t when t == typeof(ReservationEventRow) => this.ReservationEvents,
                var t when t == typeof(BrewMeasurementSelectionRow) => this.MeasurementSelections,
                var t when t == typeof(UserSettingsRow) => this.UserSettings,
                _ => throw new NotSupportedException($"Unexpected entity {typeof(TEntity).Name}"),
            };
            return new TestAsyncEnumerable<TEntity>((IEnumerable<TEntity>)table);
        }

        public void Add<TEntity>(TEntity entity)
            where TEntity : class
        {
            switch (entity)
            {
                case DomainOperationRow op:
                    this.Operations.Add(op);
                    break;
                case DomainAuditRow audit:
                    this.Audits.Add(audit);
                    break;
                case BrewEquipmentUseRow use:
                    this.EquipmentUses.Add(use);
                    break;
                case PackagingEntryRow pkg:
                    this.PackagingEntries.Add(pkg);
                    break;
                case BrewEventRow ev:
                    this.Events.Add(ev);
                    break;
                case ReservationEventRow resEv:
                    this.ReservationEvents.Add(resEv);
                    break;
            }
        }

        public void AddRange<TEntity>(IEnumerable<TEntity> entities)
            where TEntity : class
        {
            foreach (var e in entities)
            {
                this.Add(e);
            }
        }

        public void Remove<TEntity>(TEntity entity)
            where TEntity : class { }

        public void RemoveRange<TEntity>(IEnumerable<TEntity> entities)
            where TEntity : class { }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            this.SaveChangesCallCount++;
            return Task.FromResult(1);
        }

        Task IUnitOfWork.SaveChangesAsync(CancellationToken cancellationToken)
        {
            this.SaveChangesCallCount++;
            return Task.CompletedTask;
        }

        public Task<IUnitOfWorkTransaction> BeginTransactionAsync(
            CancellationToken cancellationToken = default
        )
        {
            var tx = new CapturingTransaction();
            this.LastTransaction = tx;
            return Task.FromResult<IUnitOfWorkTransaction>(tx);
        }

        public Task<T> ExecuteAsync<T>(
            Func<IUnitOfWorkScope, CancellationToken, Task<T>> action,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class CapturingTransaction : IUnitOfWorkTransaction
    {
        public bool Committed { get; private set; }
        public bool RolledBackCleanly { get; private set; }

        public Task CommitAsync(CancellationToken cancellationToken = default)
        {
            this.Committed = true;
            return Task.CompletedTask;
        }

        public Task RollbackCleanAsync(CancellationToken cancellationToken = default)
        {
            this.RolledBackCleanly = true;
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private static BrewBotDbContext CreateDummyDbContext(DateTimeOffset now)
    {
        var conn = new SuppressDbConnection();
        var builder = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(conn)
            .AddInterceptors(new SuppressLockInterceptor());
        return new BrewBotDbContext(builder.Options, new FixedTimeProvider(now));
    }

    private sealed class SuppressLockInterceptor : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        ) => ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(0));
    }

    private sealed class SuppressDbConnection : DbConnection
    {
        [AllowNull]
        public override string ConnectionString { get; set; } = string.Empty;
        public override string Database => "dummy";
        public override string DataSource => "dummy";
        public override string ServerVersion => "18.6";
        public override System.Data.ConnectionState State => System.Data.ConnectionState.Open;

        public override void ChangeDatabase(string databaseName) { }

        public override void Close() { }

        public override void Open() { }

        protected override DbTransaction BeginDbTransaction(
            System.Data.IsolationLevel isolationLevel
        ) => throw new NotSupportedException();

        protected override DbCommand CreateDbCommand() => new SuppressDbCommand(this);
    }

    private sealed class SuppressDbCommand(DbConnection connection) : DbCommand
    {
        private readonly SuppressParameterCollection parameters = new();

        [AllowNull]
        public override string CommandText { get; set; } = string.Empty;
        public override int CommandTimeout { get; set; }
        public override System.Data.CommandType CommandType { get; set; }
        public override bool DesignTimeVisible { get; set; }
        public override System.Data.UpdateRowSource UpdatedRowSource { get; set; }

        [AllowNull]
        protected override DbConnection DbConnection { get; set; } = connection;
        protected override DbParameterCollection DbParameterCollection => this.parameters;
        protected override DbTransaction? DbTransaction { get; set; }

        public override void Cancel() { }

        public override int ExecuteNonQuery() => 0;

        public override object? ExecuteScalar() => null;

        public override void Prepare() { }

        protected override DbParameter CreateDbParameter() => new SuppressDbParameter();

        protected override DbDataReader ExecuteDbDataReader(System.Data.CommandBehavior behavior) =>
            throw new NotSupportedException();
    }

    private sealed class SuppressDbParameter : DbParameter
    {
        public override System.Data.DbType DbType { get; set; }
        public override System.Data.ParameterDirection Direction { get; set; }
        public override bool IsNullable { get; set; }

        [AllowNull]
        public override string ParameterName { get; set; } = string.Empty;

        [AllowNull]
        public override string SourceColumn { get; set; } = string.Empty;
        public override object? Value { get; set; }
        public override bool SourceColumnNullMapping { get; set; }
        public override int Size { get; set; }

        public override void ResetDbType() { }
    }

    private sealed class SuppressParameterCollection : DbParameterCollection
    {
        private readonly List<object> items = [];
        public override int Count => this.items.Count;
        public override object SyncRoot => this.items;

        public override int Add(object value)
        {
            this.items.Add(value);
            return this.items.Count - 1;
        }

        public override void AddRange(Array values)
        {
            foreach (var v in values)
            {
                this.items.Add(v!);
            }
        }

        public override void Clear() => this.items.Clear();

        public override bool Contains(object value) => this.items.Contains(value);

        public override bool Contains(string value) => false;

        public override void CopyTo(Array array, int index) =>
            this.items.ToArray().CopyTo(array, index);

        public override System.Collections.IEnumerator GetEnumerator() =>
            this.items.GetEnumerator();

        public override int IndexOf(object value) => this.items.IndexOf(value);

        public override int IndexOf(string parameterName) => -1;

        public override void Insert(int index, object value) => this.items.Insert(index, value);

        public override void Remove(object value) => this.items.Remove(value);

        public override void RemoveAt(int index) => this.items.RemoveAt(index);

        public override void RemoveAt(string parameterName) { }

        protected override DbParameter GetParameter(int index) => (DbParameter)this.items[index];

        protected override DbParameter GetParameter(string parameterName) =>
            throw new NotSupportedException();

        protected override void SetParameter(int index, DbParameter value) =>
            this.items[index] = value;

        protected override void SetParameter(string parameterName, DbParameter value) { }
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class NoOpAutoRecalculator : IBrewActualResultAutoRecalculator
    {
        public Task<
            CommandResult<BrewActualResultAutoRecalculationResult>
        > ApplyAfterDomainFlushAsync(
            BrewSessionRow session,
            BrewActualResultWriteContext context,
            CancellationToken cancellationToken = default
        ) =>
            Task.FromResult(
                CommandResult<BrewActualResultAutoRecalculationResult>.Success(
                    new BrewActualResultAutoRecalculationResult(null)
                )
            );
    }

    [Fact]
    public async Task Replay_accepts_valid_identities_including_terminal_release_and_completed_packaging_and_rejects_corrupted_audits()
    {
        var opId = Guid.NewGuid();
        var otherSessionId = Guid.NewGuid();
        var otherOpId = Guid.NewGuid();

        BrewSessionEventSummary MakeEv(string kind, Guid? evOpId = null) =>
            new(Guid.NewGuid(), evOpId ?? opId, kind, fixedNow, "Event", null, fixedNow);

        // --- Valid positives ---
        var validTransition = new TransitionBrewSessionStageResult(
            opId,
            sessionId,
            "Brewing",
            "Fermenting",
            2L,
            null,
            null,
            null,
            [],
            MakeEv("StageTransitioned"),
            fixedNow,
            false
        );
        var validMilestone = new TransitionBrewSessionStageResult(
            opId,
            sessionId,
            "Fermenting",
            "Fermenting",
            2L,
            null,
            null,
            null,
            [],
            MakeEv("StageMilestoneRecorded"),
            fixedNow,
            false
        );
        var validTerminalRelease = new RecordBrewEquipmentTransferResult(
            opId,
            sessionId,
            "Completed",
            4L,
            "Release",
            null,
            null,
            [],
            MakeEv("EquipmentReleased"),
            fixedNow,
            false
        );
        var validCompletedPkg = new RecordBrewPackagingResult(
            opId,
            sessionId,
            "Completed",
            "Completed",
            5L,
            [
                new BrewSessionPackagingEntrySummary(
                    Guid.NewGuid(),
                    "Bottle",
                    10,
                    500m,
                    5000m,
                    new DateOnly(2026, 12, 14),
                    opId,
                    fixedNow
                ),
            ],
            [],
            5000m,
            10,
            MakeEv("PackagingRecorded"),
            fixedNow,
            false
        );
        var validComplete = new CompleteBrewSessionResult(
            opId,
            sessionId,
            planId,
            "Packaging",
            "Completed",
            5L,
            "Completed",
            2L,
            fixedNow,
            [],
            [],
            [],
            [],
            MakeEv("SessionCompleted"),
            fixedNow,
            false
        );
        var validCancel = new CancelBrewSessionResult(
            Cancelled: true,
            RequiresUsageReviewConfirmation: false,
            opId,
            sessionId,
            planId,
            "Brewing",
            "Cancelled",
            2L,
            "Cancelled",
            2L,
            fixedNow,
            [],
            [],
            [],
            [],
            MakeEv("SessionCancelled"),
            fixedNow,
            false
        );

        Assert.True(
            (
                await ReplayTransitionAsync(
                    opId,
                    sessionId,
                    BrewSessionPostBrewAuditSnapshots.CreateTransitionStageAudit(validTransition),
                    expectedVer: 1L,
                    targetStatus: "Fermenting"
                )
            ).IsSuccess
        );
        Assert.True(
            (
                await ReplayTransitionAsync(
                    opId,
                    sessionId,
                    BrewSessionPostBrewAuditSnapshots.CreateTransitionStageAudit(validMilestone),
                    expectedVer: 1L,
                    targetStatus: "Fermenting",
                    stageKind: "Secondary"
                )
            ).IsSuccess
        );
        Assert.True(
            (
                await ReplayTransferAsync(
                    opId,
                    sessionId,
                    BrewSessionPostBrewAuditSnapshots.CreateEquipmentTransferAudit(
                        validTerminalRelease
                    ),
                    expectedVer: 3L,
                    transferKind: "Release"
                )
            ).IsSuccess
        );
        Assert.True(
            (
                await ReplayPackagingAsync(
                    opId,
                    sessionId,
                    BrewSessionPostBrewAuditSnapshots.CreatePackagingAudit(validCompletedPkg),
                    expectedVer: 4L,
                    transitionToPackaging: false
                )
            ).IsSuccess
        );
        Assert.True(
            (
                await ReplayCompleteAsync(
                    opId,
                    sessionId,
                    BrewSessionPostBrewAuditSnapshots.CreateCompleteSessionAudit(validComplete),
                    expectedVer: 4L
                )
            ).IsSuccess
        );
        Assert.True(
            (
                await ReplayCancelAsync(
                    opId,
                    sessionId,
                    BrewSessionPostBrewAuditSnapshots.CreateCancelSessionAudit(validCancel),
                    expectedVer: 1L
                )
            ).IsSuccess
        );

        // --- Wrong EntityId / Empty EntityId / Duplicates ---
        await AssertReplayInvalidAsync(() =>
            ReplayTransitionAsync(
                opId,
                otherSessionId,
                BrewSessionPostBrewAuditSnapshots.CreateTransitionStageAudit(validTransition),
                1L,
                "Fermenting"
            )
        );
        await AssertReplayInvalidAsync(() =>
            ReplayTransitionAsync(
                opId,
                Guid.Empty,
                BrewSessionPostBrewAuditSnapshots.CreateTransitionStageAudit(validTransition),
                1L,
                "Fermenting"
            )
        );
        await AssertReplayInvalidAsync(() =>
            ReplayTransitionAsync(
                opId,
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreateTransitionStageAudit(validTransition),
                1L,
                "Fermenting",
                addCorruptDuplicate: true
            )
        );

        // --- Wrong payload session, nested opId, session version, status/event invariants ---
        await AssertReplayInvalidAsync(() =>
            ReplayTransitionAsync(
                opId,
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreateTransitionStageAudit(
                    validTransition with
                    {
                        BrewSessionId = otherSessionId,
                    }
                ),
                1L,
                "Fermenting"
            )
        );
        await AssertReplayInvalidAsync(() =>
            ReplayTransitionAsync(
                opId,
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreateTransitionStageAudit(
                    validTransition with
                    {
                        RecordedEvent = MakeEv("StageTransitioned", otherOpId),
                    }
                ),
                1L,
                "Fermenting"
            )
        );
        await AssertReplayInvalidAsync(() =>
            ReplayTransitionAsync(
                opId,
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreateTransitionStageAudit(
                    validTransition with
                    {
                        SessionConcurrencyVersion = 99L,
                    }
                ),
                1L,
                "Fermenting"
            )
        );
        await AssertReplayInvalidAsync(() =>
            ReplayTransitionAsync(
                opId,
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreateTransitionStageAudit(
                    validTransition with
                    {
                        RecordedEvent = MakeEv("StageMilestoneRecorded"),
                    }
                ),
                1L,
                "Fermenting"
            )
        );
        await AssertReplayInvalidAsync(() =>
            ReplayTransitionAsync(
                opId,
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreateTransitionStageAudit(
                    validTransition with
                    {
                        SessionStatus = "Packaging",
                    }
                ),
                1L,
                "Fermenting"
            )
        );

        // Transfer: non-Release on terminal Completed rejected; wrong event kind rejected; wrong transferKind rejected
        await AssertReplayInvalidAsync(() =>
            ReplayTransferAsync(
                opId,
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreateEquipmentTransferAudit(
                    validTerminalRelease with
                    {
                        TransferKind = "FullTransfer",
                        RecordedEvent = MakeEv("EquipmentTransfer"),
                    }
                ),
                3L,
                "FullTransfer"
            )
        );
        await AssertReplayInvalidAsync(() =>
            ReplayTransferAsync(
                opId,
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreateEquipmentTransferAudit(
                    validTerminalRelease with
                    {
                        RecordedEvent = MakeEv("EquipmentTransfer"),
                    }
                ),
                3L,
                "Release"
            )
        );
        await AssertReplayInvalidAsync(() =>
            ReplayTransferAsync(
                opId,
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreateEquipmentTransferAudit(
                    validTerminalRelease with
                    {
                        TransferKind = "PartialTransfer",
                    }
                ),
                3L,
                "Release"
            )
        );

        // Packaging: wrong entry opId, transitionToPackaging on Completed, wrong status when transitionToPackaging=false
        await AssertReplayInvalidAsync(() =>
            ReplayPackagingAsync(
                opId,
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreatePackagingAudit(
                    validCompletedPkg with
                    {
                        AddedEntries =
                        [
                            validCompletedPkg.AddedEntries[0] with
                            {
                                OperationId = otherOpId,
                            },
                        ],
                    }
                ),
                4L,
                transitionToPackaging: false
            )
        );
        await AssertReplayInvalidAsync(() =>
            ReplayPackagingAsync(
                opId,
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreatePackagingAudit(validCompletedPkg),
                4L,
                transitionToPackaging: true
            )
        );
        await AssertReplayInvalidAsync(() =>
            ReplayPackagingAsync(
                opId,
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreatePackagingAudit(
                    validCompletedPkg with
                    {
                        PreviousStatus = "Fermenting",
                        SessionStatus = "Packaging",
                    }
                ),
                4L,
                transitionToPackaging: false
            )
        );

        // Complete: wrong plan status, plan version 1, wrong event kind, inactive previous status
        await AssertReplayInvalidAsync(() =>
            ReplayCompleteAsync(
                opId,
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreateCompleteSessionAudit(
                    validComplete with
                    {
                        PlanStatus = "Started",
                    }
                ),
                4L
            )
        );
        await AssertReplayInvalidAsync(() =>
            ReplayCompleteAsync(
                opId,
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreateCompleteSessionAudit(
                    validComplete with
                    {
                        PlanConcurrencyVersion = 1L,
                    }
                ),
                4L
            )
        );
        await AssertReplayInvalidAsync(() =>
            ReplayCompleteAsync(
                opId,
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreateCompleteSessionAudit(
                    validComplete with
                    {
                        RecordedEvent = MakeEv("SessionCancelled"),
                    }
                ),
                4L
            )
        );
        await AssertReplayInvalidAsync(() =>
            ReplayCompleteAsync(
                opId,
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreateCompleteSessionAudit(
                    validComplete with
                    {
                        PreviousStatus = "Completed",
                    }
                ),
                4L
            )
        );

        // Cancel: wrong plan status, plan version 1, wrong event kind, wrong entityId
        await AssertReplayInvalidAsync(() =>
            ReplayCancelAsync(
                opId,
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreateCancelSessionAudit(
                    validCancel with
                    {
                        PlanStatus = "Completed",
                    }
                ),
                1L
            )
        );
        await AssertReplayInvalidAsync(() =>
            ReplayCancelAsync(
                opId,
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreateCancelSessionAudit(
                    validCancel with
                    {
                        PlanConcurrencyVersion = 1L,
                    }
                ),
                1L
            )
        );
        await AssertReplayInvalidAsync(() =>
            ReplayCancelAsync(
                opId,
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreateCancelSessionAudit(
                    validCancel with
                    {
                        RecordedEvent = MakeEv("SessionCompleted"),
                    }
                ),
                1L
            )
        );
        await AssertReplayInvalidAsync(() =>
            ReplayCancelAsync(
                opId,
                otherSessionId,
                BrewSessionPostBrewAuditSnapshots.CreateCancelSessionAudit(validCancel),
                1L
            )
        );
        await AssertReplayInvalidAsync(() =>
            ReplayTransitionAsync(
                opId,
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreateTransitionStageAudit(validTransition),
                0L,
                "Fermenting"
            )
        );
        await AssertReplayInvalidAsync(() =>
            ReplayTransitionAsync(
                opId,
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreateTransitionStageAudit(validTransition),
                long.MaxValue,
                "Fermenting"
            )
        );
        using (
            var dupDoc = BrewSessionPostBrewAuditSnapshots.CreateTransitionStageAudit(
                validTransition
            )
        )
        {
            await AssertReplayInvalidAsync(() =>
                ReplayTransitionAsync(
                    opId,
                    sessionId,
                    dupDoc,
                    1L,
                    "Fermenting",
                    addCorruptDuplicate: true
                )
            );
            Assert.Throws<ObjectDisposedException>(() => dupDoc.RootElement.ValueKind);
        }
    }

    private static async Task AssertReplayInvalidAsync<T>(Func<Task<CommandResult<T>>> action)
        where T : class
    {
        var res = await action();
        Assert.False(res.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, res.Error!.Kind);
        Assert.Equal("IdempotencyKey", res.Error.Field);
    }

    private static (
        BrewSessionPostBrewWriteRepository Repo,
        PostBrewCapturingUnitOfWork Uow
    ) CreateReplayRepo(
        BrewBotDbContext db,
        Guid opId,
        string opKind,
        string auditAction,
        Guid entityId,
        JsonDocument auditDoc,
        bool addCorruptDuplicate = false
    )
    {
        var uow = new PostBrewCapturingUnitOfWork();
        uow.Operations.Add(
            new DomainOperationRow
            {
                Id = opId,
                UserId = ownerId,
                Kind = opKind,
                IdempotencyKey = "k-c",
                RequestHash = hashA,
                Status = "Committed",
                CommittedAt = fixedNow,
                CreatedAt = fixedNow,
            }
        );
        uow.Audits.Add(
            new DomainAuditRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OperationId = opId,
                EntityKind = "BrewSession",
                EntityId = entityId,
                Action = auditAction,
                Details = auditDoc,
                CreatedAt = fixedNow,
            }
        );
        if (addCorruptDuplicate)
        {
            uow.Audits.Add(
                new DomainAuditRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    OperationId = opId,
                    EntityKind = "BrewSession",
                    EntityId = Guid.NewGuid(),
                    Action = auditAction,
                    Details = JsonDocument.Parse("{\"schemaVersion\":999}"),
                    CreatedAt = fixedNow,
                }
            );
        }

        return (
            new BrewSessionPostBrewWriteRepository(
                uow,
                db,
                new NoOpAutoRecalculator(),
                new FixedTimeProvider(fixedNow)
            ),
            uow
        );
    }

    private static async Task<
        CommandResult<TransitionBrewSessionStageResult>
    > ReplayTransitionAsync(
        Guid opId,
        Guid entityId,
        JsonDocument doc,
        long expectedVer,
        string targetStatus,
        string? stageKind = null,
        bool addCorruptDuplicate = false
    )
    {
        using var db = CreateDummyDbContext(fixedNow);
        var (repo, uow) = CreateReplayRepo(
            db,
            opId,
            "BrewSessionTransitionStage",
            "BrewSessionStageTransitioned",
            entityId,
            doc,
            addCorruptDuplicate
        );
        var res = await repo.TransitionStageAsync(
            ownerId,
            new PreparedTransitionBrewSessionStage(
                "k-c",
                hashA,
                sessionId,
                expectedVer,
                targetStatus,
                stageKind,
                null,
                fixedNow,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null
            )
        );
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });
        return res;
    }

    private static async Task<CommandResult<RecordBrewEquipmentTransferResult>> ReplayTransferAsync(
        Guid opId,
        Guid entityId,
        JsonDocument doc,
        long expectedVer,
        string transferKind
    )
    {
        using var db = CreateDummyDbContext(fixedNow);
        var (repo, uow) = CreateReplayRepo(
            db,
            opId,
            "BrewSessionRecordEquipmentTransfer",
            "BrewSessionEquipmentTransferRecorded",
            entityId,
            doc
        );
        var res = await repo.RecordEquipmentTransferAsync(
            ownerId,
            new PreparedRecordBrewEquipmentTransfer(
                "k-c",
                hashA,
                sessionId,
                expectedVer,
                transferKind,
                useId1,
                null,
                null,
                null,
                null,
                fixedNow,
                null
            )
        );
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });
        return res;
    }

    private static async Task<CommandResult<RecordBrewPackagingResult>> ReplayPackagingAsync(
        Guid opId,
        Guid entityId,
        JsonDocument doc,
        long expectedVer,
        bool transitionToPackaging
    )
    {
        using var db = CreateDummyDbContext(fixedNow);
        var (repo, uow) = CreateReplayRepo(
            db,
            opId,
            "BrewSessionRecordPackaging",
            "BrewSessionPackagingRecorded",
            entityId,
            doc
        );
        var res = await repo.RecordPackagingAsync(
            ownerId,
            new PreparedRecordBrewPackaging(
                "k-c",
                hashA,
                sessionId,
                expectedVer,
                [new BrewPackagingEntryInput("Bottle", 10, 500m)],
                new DateOnly(2026, 12, 14),
                fixedNow,
                transitionToPackaging,
                [],
                null
            )
        );
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });
        return res;
    }

    private static async Task<CommandResult<CompleteBrewSessionResult>> ReplayCompleteAsync(
        Guid opId,
        Guid entityId,
        JsonDocument doc,
        long expectedVer
    )
    {
        using var db = CreateDummyDbContext(fixedNow);
        var (repo, uow) = CreateReplayRepo(
            db,
            opId,
            "BrewSessionComplete",
            "BrewSessionCompleted",
            entityId,
            doc
        );
        var res = await repo.CompleteSessionAsync(
            ownerId,
            new PreparedCompleteBrewSession(
                "k-c",
                hashA,
                sessionId,
                expectedVer,
                fixedNow,
                [],
                null
            )
        );
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });
        return res;
    }

    private static async Task<CommandResult<CancelBrewSessionResult>> ReplayCancelAsync(
        Guid opId,
        Guid entityId,
        JsonDocument doc,
        long expectedVer
    )
    {
        using var db = CreateDummyDbContext(fixedNow);
        var (repo, uow) = CreateReplayRepo(
            db,
            opId,
            "BrewSessionCancel",
            "BrewSessionCancelled",
            entityId,
            doc
        );
        var res = await repo.CancelSessionAsync(
            ownerId,
            new PreparedCancelBrewSession(
                "k-c",
                hashA,
                sessionId,
                expectedVer,
                ConfirmCancellation: true,
                fixedNow,
                "Cancelled",
                null
            )
        );
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });
        return res;
    }
}
