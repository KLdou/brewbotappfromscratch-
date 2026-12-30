using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using BrewBotApp.Application.BrewSessions.Commands;
using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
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
    private const string historicalPackagingRequestHash =
        "358c64c7ffb620bdc6e93feb5ecbbc984cc74ec20f3636714dc922e9e1e2da08";
    private static readonly Guid historicalPackagingOperationId = Guid.Parse(
        "cccccccc-cccc-cccc-cccc-cccccccccc01"
    );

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
                TargetPlanId = planId,
                TargetSessionId = sessionId,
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

        var confirmationContext = new MutableCancellationConfirmationContext();
        var repo = new BrewSessionPostBrewWriteRepository(
            uow,
            db,
            new NoOpAutoRecalculator(),
            new FixedTimeProvider(fixedNow),
            confirmationContext
        );

        var preview = await repo.CancelSessionAsync(
            ownerId,
            new PreparedCancelBrewSession(
                "k-cancel-preview",
                hashA,
                sessionId,
                1L,
                ConfirmCancellation: false,
                CancelledAt: fixedNow,
                Reason: "Stuck fermentation",
                Notes: null
            )
        );
        Assert.True(preview.IsSuccess);
        Assert.False(preview.Value!.Cancelled);
        Assert.True(preview.Value.RequiresUsageReviewConfirmation);
        Assert.NotNull(preview.Value.CancellationPreview);
        Assert.Single(preview.Value.RecordedActualUsages);
        Assert.Single(preview.Value.ReleasedReservations);
        Assert.Single(preview.Value.RemainingOccupiedEquipmentUses);
        Assert.Contains(
            preview.Value.Warnings,
            w => w.Code == "OccupiedEquipmentWillNotBeAutoReleased"
        );
        Assert.True(uow.LastTransaction!.RolledBackCleanly);
        Assert.Equal(0, uow.SaveChangesCallCount);

        var previewMeta = preview.Value.CancellationPreview!;
        confirmationContext.Current =
            new BrewBotApp.Application.BrewSessions.BrewSessionCancellationConfirmation(
                ownerId,
                "BrewSessionCancel",
                "k-cancel-confirm",
                sessionId,
                previewMeta.PreviewHash,
                previewMeta.IssuedAtUtc,
                previewMeta.ExpiresAtUtc,
                fixedNow,
                SourceMessageId: null,
                CallbackDigest: Enumerable.Repeat((byte)0x5A, 32).ToArray()
            );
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
                Notes: null,
                ConfirmedPreviewHash: previewMeta.PreviewHash
            )
        );
        Assert.True(confirmed.IsSuccess);
        Assert.True(confirmed.Value!.Cancelled);
        Assert.False(confirmed.Value.RequiresUsageReviewConfirmation);
        Assert.Null(confirmed.Value.CancellationPreview);
        Assert.Equal("Cancelled", confirmed.Value.SessionStatus);
        Assert.Equal("Cancelled", confirmed.Value.PlanStatus);
        Assert.Single(confirmed.Value.ReleasedReservations);
        Assert.Equal(0m, uow.Reservations[0].ReservedAmount);
        Assert.Equal("Cancelled", uow.Reservations[0].Status);
        Assert.Null(uow.EquipmentUses[0].EndedAt);
        Assert.Contains(confirmed.Value.Warnings, w => w.Code == "OccupiedEquipmentRemains");
        Assert.True(uow.LastTransaction!.Committed);
    }

    private sealed class MutableCancellationConfirmationContext
        : BrewBotApp.Application.BrewSessions.IBrewSessionCancellationConfirmationContext
    {
        public BrewBotApp.Application.BrewSessions.BrewSessionCancellationConfirmation? Current { get; set; }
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
        uow.PackagingEntries.AddRange([
            new PackagingEntryRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                ContainerKind = "Bottle",
                FilledCount = 10,
                NominalVolumeMl = 500m,
                PackagedOn = new DateOnly(2026, 12, 13),
                OperationId = Guid.NewGuid(),
                CreatedAt = t0,
            },
            new PackagingEntryRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                ContainerKind = "Keg",
                FilledCount = 1,
                NominalVolumeMl = 19000m,
                PackagedOn = new DateOnly(2026, 12, 14),
                OperationId = Guid.NewGuid(),
                CreatedAt = t0.AddDays(1),
            },
        ]);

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
        var packagedVolumeWarning = Assert.Single(
            res.Value.Warnings,
            warning => warning.Code == "MissingPackagedVolume"
        );
        Assert.Equal(
            "Session completed without a selected packaged volume measurement.",
            packagedVolumeWarning.Message
        );
        Assert.Equal("Released", res.Value.ReleasedReservations[0].NewStatus);
        Assert.Equal(0m, uow.Reservations[0].ReservedAmount);
        Assert.Single(uow.ReservationEvents);
        Assert.Equal(-5000m, uow.ReservationEvents[0].ReservedDelta);

        uow.PackagingEntries.Add(
            new PackagingEntryRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                ContainerKind = "Can",
                FilledCount = 6,
                NominalVolumeMl = 330m,
                PackagedOn = new DateOnly(2026, 12, 20),
                OperationId = Guid.NewGuid(),
                CreatedAt = t0.AddDays(7),
            }
        );
        var replayed = await repo.CompleteSessionAsync(
            ownerId,
            new PreparedCompleteBrewSession("k-comp", hashA, sessionId, 1L, fixedNow, [], null)
        );
        Assert.True(replayed.IsSuccess);
        Assert.True(replayed.Value!.WasReplayed);
        var replayedPackagedVolumeWarning = Assert.Single(
            replayed.Value.Warnings,
            warning => warning.Code == "MissingPackagedVolume"
        );
        Assert.Equal(
            "Session completed without a selected packaged volume measurement.",
            replayedPackagedVolumeWarning.Message
        );

        var capturedAudit = Assert.Single(
            uow.Audits,
            audit => audit.Action == "BrewSessionCompleted"
        );
        using var replayAudit = BrewSessionPostBrewAuditSnapshots.CreateCompleteSessionAudit(
            replayed.Value
        );
        var legacyAuditDetails = replayAudit
            .RootElement.GetRawText()
            .Replace(
                "Session completed without a selected packaged volume measurement.",
                "Session completed without a packaged volume measurement or packaging entries.",
                StringComparison.Ordinal
            );
        capturedAudit.Details = JsonDocument.Parse(legacyAuditDetails);

        var legacyReplayed = await repo.CompleteSessionAsync(
            ownerId,
            new PreparedCompleteBrewSession("k-comp", hashA, sessionId, 1L, fixedNow, [], null)
        );
        Assert.True(legacyReplayed.IsSuccess);
        Assert.True(legacyReplayed.Value!.WasReplayed);
        var legacyPackagedVolumeWarning = Assert.Single(
            legacyReplayed.Value.Warnings,
            warning => warning.Code == "MissingPackagedVolume"
        );
        Assert.Equal(
            "Session completed without a packaged volume measurement or packaging entries.",
            legacyPackagedVolumeWarning.Message
        );
    }

    [Fact]
    public async Task RecordPackagingAsync_rejects_overprecision_for_a_new_direct_repository_command()
    {
        var uow = new PostBrewCapturingUnitOfWork();
        using var db = CreateDummyDbContext(fixedNow);
        SeedActiveSessionAndEquipment(uow);
        var repo = new BrewSessionPostBrewWriteRepository(
            uow,
            db,
            new NoOpAutoRecalculator(),
            new FixedTimeProvider(fixedNow)
        );

        var result = await repo.RecordPackagingAsync(
            ownerId,
            new PreparedRecordBrewPackaging(
                "new-overprecision",
                hashA,
                sessionId,
                1L,
                [new BrewPackagingEntryInput("Bottle", 1, 500.0000004m)],
                new DateOnly(2026, 12, 14),
                fixedNow,
                TransitionToPackaging: false,
                [],
                null
            )
        );

        Assert.False(result.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidRequest, result.Error!.Kind);
        Assert.Equal("Entries", result.Error.Field);
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });
    }

    [Fact]
    public void Packaging_audit_replay_accepts_a_legacy_int32_total()
    {
        var opId = Guid.NewGuid();
        var snapshot = CreateValidPackagingSnapshot(
            opId,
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
            ]
        );

        using var doc = BrewSessionPostBrewAuditSnapshots.CreatePackagingAudit(snapshot);
        Assert.True(
            doc.RootElement.GetProperty("totalFilledContainers").TryGetInt32(out var legacyTotal)
        );
        Assert.Equal(10, legacyTotal);
        Assert.True(
            BrewSessionPostBrewAuditSnapshots.TryParsePackagingAudit(
                doc,
                opId,
                fixedNow,
                out var replayed
            )
        );
        Assert.Equal(10L, (long)replayed!.TotalFilledContainers);
        Assert.True(replayed.WasReplayed);
    }

    [Fact]
    public async Task CompleteSessionAsync_does_not_warn_when_packaged_volume_is_selected()
    {
        var uow = new PostBrewCapturingUnitOfWork();
        using var db = CreateDummyDbContext(fixedNow);
        SeedActiveSessionAndEquipment(uow);
        uow.MeasurementSelections.Add(
            new BrewMeasurementSelectionRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                Role = "PackagedVolume",
                MeasurementId = Guid.NewGuid(),
                OperationId = Guid.NewGuid(),
                CreatedAt = fixedNow,
                UpdatedAt = fixedNow,
                ConcurrencyVersion = 1L,
            }
        );
        var repo = new BrewSessionPostBrewWriteRepository(
            uow,
            db,
            new NoOpAutoRecalculator(),
            new FixedTimeProvider(fixedNow)
        );

        var result = await repo.CompleteSessionAsync(
            ownerId,
            new PreparedCompleteBrewSession(
                "selected-packaged",
                hashA,
                sessionId,
                1L,
                fixedNow,
                [],
                null
            )
        );

        Assert.True(result.IsSuccess);
        Assert.DoesNotContain(result.Value!.Warnings, w => w.Code == "MissingPackagedVolume");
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
                    this.Audits.Add(
                        new DomainAuditRow
                        {
                            Id = audit.Id,
                            UserId = audit.UserId,
                            OperationId = audit.OperationId,
                            EntityKind = audit.EntityKind,
                            EntityId = audit.EntityId,
                            Action = audit.Action,
                            Details = audit.Details is null
                                ? null
                                : JsonDocument.Parse(audit.Details.RootElement.GetRawText()),
                            CreatedAt = audit.CreatedAt,
                        }
                    );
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

    private static BrewBotDbContext CreateDummyDbContext(
        DateTimeOffset now,
        SuppressLockInterceptor? lockInterceptor = null
    )
    {
        var conn = new SuppressDbConnection();
        var builder = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(conn)
            .AddInterceptors(lockInterceptor ?? new SuppressLockInterceptor());
        return OfflineAdvisoryLockTestFixture.AttachOfflineTransaction(
            new BrewBotDbContext(builder.Options, new FixedTimeProvider(now))
        );
    }

    private sealed class SuppressLockInterceptor : DbCommandInterceptor
    {
        public List<long> CapturedAdvisoryLockKeys { get; } = [];

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            if (
                command.CommandText.Contains("pg_advisory_xact_lock", StringComparison.Ordinal)
                && command.Parameters.Count > 0
                && command.Parameters[0].Value is long lockKey
            )
            {
                this.CapturedAdvisoryLockKeys.Add(lockKey);
            }

            return ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(0));
        }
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
        var validTerminalReleaseEvent = MakeEv("EquipmentReleased");
        var validTerminalRelease = new RecordBrewEquipmentTransferResult(
            opId,
            sessionId,
            "Completed",
            4L,
            "Release",
            new BrewSessionEquipmentUseSummary(
                useId1,
                equipmentId1,
                null,
                "Fermenter",
                "Primary #1",
                "Fermenter",
                "Serviceable",
                25000m,
                null,
                t0,
                fixedNow,
                validTerminalReleaseEvent.EventId,
                2L
            ),
            null,
            [],
            validTerminalReleaseEvent,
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

    private static JsonDocument CreateHistoricalPackagingAudit()
    {
        const decimal historicalVolumeMl = 500.0000004m;
        var snapshot = new RecordBrewPackagingResult(
            historicalPackagingOperationId,
            sessionId,
            "Fermenting",
            "Fermenting",
            2L,
            [
                new BrewSessionPackagingEntrySummary(
                    Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee01"),
                    "Bottle",
                    1,
                    historicalVolumeMl,
                    historicalVolumeMl,
                    new DateOnly(2026, 12, 14),
                    historicalPackagingOperationId,
                    fixedNow
                ),
            ],
            [],
            historicalVolumeMl,
            1,
            new BrewSessionEventSummary(
                Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee02"),
                historicalPackagingOperationId,
                "PackagingRecorded",
                fixedNow,
                "Packaged",
                null,
                fixedNow
            ),
            fixedNow,
            WasReplayed: false
        );
        return BrewSessionPostBrewAuditSnapshots.CreatePackagingAudit(snapshot);
    }

    private static (
        BrewSessionPostBrewCommands Commands,
        PostBrewCapturingUnitOfWork Uow
    ) CreateHistoricalPackagingCommands(BrewBotDbContext db, JsonDocument audit, string requestHash)
    {
        var (repo, uow) = CreateReplayRepo(
            db,
            historicalPackagingOperationId,
            "BrewSessionRecordPackaging",
            "BrewSessionPackagingRecorded",
            sessionId,
            audit,
            requestHash: requestHash
        );
        return (new BrewSessionPostBrewCommands(new FixedCommandAccessService(ownerId), repo), uow);
    }

    private static RecordBrewPackagingCommand CreateHistoricalPackagingRequest(
        string idempotencyKey = "k-c",
        decimal volumeMl = 500.0000004m
    ) =>
        new(
            idempotencyKey,
            sessionId,
            1L,
            [new BrewPackagingEntryInput("Bottle", 1, volumeMl)],
            PackagedOn: new DateOnly(2026, 12, 14),
            TransitionToPackaging: false
        );

    private sealed class FixedCommandAccessService(Guid userId) : ICommandAccessService
    {
        public (Guid UserId, CommandError? Error) CheckMutationAccess(
            CancellationToken cancellationToken = default
        ) => (userId, null);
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
        bool addCorruptDuplicate = false,
        Guid? operationTargetSessionId = null,
        Guid? operationTargetPlanId = null,
        bool useDefaultOperationTargets = true,
        DateTimeOffset? operationCommittedAt = null,
        DateTimeOffset? clockNow = null,
        string? requestHash = null
    )
    {
        var committedAt = operationCommittedAt ?? fixedNow;
        var uow = new PostBrewCapturingUnitOfWork();
        uow.Operations.Add(
            new DomainOperationRow
            {
                Id = opId,
                UserId = ownerId,
                Kind = opKind,
                IdempotencyKey = "k-c",
                RequestHash = requestHash ?? hashA,
                Status = "Committed",
                TargetPlanId = useDefaultOperationTargets ? planId : operationTargetPlanId,
                TargetSessionId = useDefaultOperationTargets ? sessionId : operationTargetSessionId,
                CommittedAt = committedAt,
                CreatedAt = committedAt,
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
                CreatedAt = committedAt,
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
                    CreatedAt = committedAt,
                }
            );
        }

        return (
            new BrewSessionPostBrewWriteRepository(
                uow,
                db,
                new NoOpAutoRecalculator(),
                new FixedTimeProvider(clockNow ?? fixedNow)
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

    // --- 81.1: Fill transfer replay ---

    [Fact]
    public async Task Replay_Fill_after_first_successful_write_returns_replayed_result_without_saving()
    {
        var uow = new PostBrewCapturingUnitOfWork();
        using var db = CreateDummyDbContext(fixedNow);
        SeedActiveSessionAndEquipment(uow);
        var repo = new BrewSessionPostBrewWriteRepository(
            uow,
            db,
            new NoOpAutoRecalculator(),
            new FixedTimeProvider(fixedNow)
        );
        var command = new PreparedRecordBrewEquipmentTransfer(
            "k-fill-1",
            hashA,
            sessionId,
            1L,
            "Fill",
            SourceEquipmentUseId: null,
            TargetEquipmentId: equipmentId1,
            TargetPlanEquipmentId: null,
            TargetRole: "Fermenter",
            TransferredVolumeMl: 20000m,
            OccurredAt: fixedNow,
            Notes: "Initial fill"
        );

        var first = await repo.RecordEquipmentTransferAsync(ownerId, command);
        Assert.True(first.IsSuccess);
        Assert.False(first.Value!.WasReplayed);
        Assert.Null(first.Value.EndedEquipmentUse);
        Assert.NotNull(first.Value.StartedEquipmentUse);
        Assert.Equal(2L, first.Value.SessionConcurrencyVersion);
        Assert.Equal(1, uow.SaveChangesCallCount);
        Assert.Single(uow.EquipmentUses);

        var replayRepo = new BrewSessionPostBrewWriteRepository(
            uow,
            db,
            new NoOpAutoRecalculator(),
            new FixedTimeProvider(fixedNow.AddHours(2))
        );
        var replayed = await replayRepo.RecordEquipmentTransferAsync(ownerId, command);

        Assert.True(replayed.IsSuccess);
        Assert.True(replayed.Value!.WasReplayed);
        Assert.Equal(first.Value.OperationId, replayed.Value.OperationId);
        Assert.Equal(first.Value.RecordedEvent.EventId, replayed.Value.RecordedEvent.EventId);
        Assert.Equal(
            first.Value.StartedEquipmentUse!.EquipmentUseId,
            replayed.Value.StartedEquipmentUse!.EquipmentUseId
        );
        Assert.Equal(2L, replayed.Value.SessionConcurrencyVersion);
        Assert.Equal(1, uow.SaveChangesCallCount);
        Assert.Single(uow.EquipmentUses);
        Assert.Single(uow.Events);
        Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });
    }

    [Fact]
    public async Task Replay_Fill_from_independent_historical_v1_audit_succeeds()
    {
        var opId = Guid.NewGuid();
        var startedUseId = Guid.NewGuid();
        var ev = new BrewSessionEventSummary(
            Guid.NewGuid(),
            opId,
            "EquipmentTransfer",
            fixedNow,
            "Filled 'Primary #1'.",
            null,
            fixedNow
        );
        var startedUse = new BrewSessionEquipmentUseSummary(
            startedUseId,
            equipmentId1,
            null,
            "Fermenter",
            "Primary #1",
            "Fermenter",
            "Serviceable",
            25000m,
            null,
            fixedNow,
            null,
            null,
            1L
        );
        var snapshot = new RecordBrewEquipmentTransferResult(
            opId,
            sessionId,
            "Brewing",
            2L,
            "Fill",
            EndedEquipmentUse: null,
            StartedEquipmentUse: startedUse,
            [],
            ev,
            fixedNow,
            WasReplayed: false
        );

        using var db = CreateDummyDbContext(fixedNow.AddHours(3));
        var (repo, uow) = CreateReplayRepo(
            db,
            opId,
            "BrewSessionRecordEquipmentTransfer",
            "BrewSessionEquipmentTransferRecorded",
            sessionId,
            BrewSessionPostBrewAuditSnapshots.CreateEquipmentTransferAudit(snapshot),
            clockNow: fixedNow.AddHours(3)
        );
        var res = await repo.RecordEquipmentTransferAsync(
            ownerId,
            new PreparedRecordBrewEquipmentTransfer(
                "k-c",
                hashA,
                sessionId,
                1L,
                "Fill",
                SourceEquipmentUseId: null,
                TargetEquipmentId: equipmentId1,
                TargetPlanEquipmentId: null,
                TargetRole: "Fermenter",
                TransferredVolumeMl: 18000m,
                OccurredAt: fixedNow,
                Notes: null
            )
        );

        Assert.True(res.IsSuccess);
        Assert.True(res.Value!.WasReplayed);
        Assert.Equal("Fill", res.Value.TransferKind);
        Assert.Equal(startedUseId, res.Value.StartedEquipmentUse!.EquipmentUseId);
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });
    }

    [Fact]
    public async Task Replay_Transfer_succeeds_for_FullTransfer_and_PartialTransfer_and_rejects_unknown_kind()
    {
        var fullOpId = Guid.NewGuid();
        var fullEv = new BrewSessionEventSummary(
            Guid.NewGuid(),
            fullOpId,
            "EquipmentTransfer",
            fixedNow,
            "FullTransfer",
            null,
            fixedNow
        );
        var fullSnapshot = new RecordBrewEquipmentTransferResult(
            fullOpId,
            sessionId,
            "Fermenting",
            3L,
            "FullTransfer",
            new BrewSessionEquipmentUseSummary(
                useId1,
                equipmentId1,
                null,
                "Fermenter",
                "Primary #1",
                "Fermenter",
                "Serviceable",
                25000m,
                null,
                t0,
                fixedNow,
                fullEv.EventId,
                2L
            ),
            new BrewSessionEquipmentUseSummary(
                Guid.NewGuid(),
                equipmentId2,
                null,
                "Secondary",
                "Secondary #2",
                "Fermenter",
                "Faulty",
                25000m,
                null,
                fixedNow,
                null,
                null,
                1L
            ),
            [],
            fullEv,
            fixedNow,
            WasReplayed: false
        );
        using (var db = CreateDummyDbContext(fixedNow))
        {
            var (repo, uow) = CreateReplayRepo(
                db,
                fullOpId,
                "BrewSessionRecordEquipmentTransfer",
                "BrewSessionEquipmentTransferRecorded",
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreateEquipmentTransferAudit(fullSnapshot)
            );
            var fullRes = await repo.RecordEquipmentTransferAsync(
                ownerId,
                new PreparedRecordBrewEquipmentTransfer(
                    "k-c",
                    hashA,
                    sessionId,
                    2L,
                    "FullTransfer",
                    useId1,
                    equipmentId2,
                    null,
                    "Secondary",
                    20000m,
                    fixedNow,
                    null
                )
            );
            Assert.True(fullRes.IsSuccess);
            Assert.True(fullRes.Value!.WasReplayed);
            Assert.Equal(0, uow.SaveChangesCallCount);
            Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });
        }

        var partialOpId = Guid.NewGuid();
        var partialEv = new BrewSessionEventSummary(
            Guid.NewGuid(),
            partialOpId,
            "EquipmentTransfer",
            fixedNow,
            "PartialTransfer",
            null,
            fixedNow
        );
        var partialSnapshot = fullSnapshot with
        {
            OperationId = partialOpId,
            TransferKind = "PartialTransfer",
            EndedEquipmentUse = null,
            RecordedEvent = partialEv,
        };
        using (var db = CreateDummyDbContext(fixedNow))
        {
            var (repo, uow) = CreateReplayRepo(
                db,
                partialOpId,
                "BrewSessionRecordEquipmentTransfer",
                "BrewSessionEquipmentTransferRecorded",
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreateEquipmentTransferAudit(partialSnapshot)
            );
            var partialRes = await repo.RecordEquipmentTransferAsync(
                ownerId,
                new PreparedRecordBrewEquipmentTransfer(
                    "k-c",
                    hashA,
                    sessionId,
                    2L,
                    "PartialTransfer",
                    useId1,
                    equipmentId2,
                    null,
                    "Secondary",
                    10000m,
                    fixedNow,
                    null
                )
            );
            Assert.True(partialRes.IsSuccess);
            Assert.True(partialRes.Value!.WasReplayed);
            Assert.Equal(0, uow.SaveChangesCallCount);
            Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });
        }

        var unknownOpId = Guid.NewGuid();
        var unknownEv = new BrewSessionEventSummary(
            Guid.NewGuid(),
            unknownOpId,
            "EquipmentTransfer",
            fixedNow,
            "Unknown",
            null,
            fixedNow
        );
        var unknownSnapshot = partialSnapshot with
        {
            OperationId = unknownOpId,
            TransferKind = "UnknownKind",
            RecordedEvent = unknownEv,
        };
        using (var db = CreateDummyDbContext(fixedNow))
        {
            var (repo, uow) = CreateReplayRepo(
                db,
                unknownOpId,
                "BrewSessionRecordEquipmentTransfer",
                "BrewSessionEquipmentTransferRecorded",
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreateEquipmentTransferAudit(unknownSnapshot)
            );
            var unknownRes = await repo.RecordEquipmentTransferAsync(
                ownerId,
                new PreparedRecordBrewEquipmentTransfer(
                    "k-c",
                    hashA,
                    sessionId,
                    2L,
                    "UnknownKind",
                    useId1,
                    equipmentId2,
                    null,
                    "Secondary",
                    10000m,
                    fixedNow,
                    null
                )
            );
            Assert.False(unknownRes.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidData, unknownRes.Error!.Kind);
            Assert.Equal("IdempotencyKey", unknownRes.Error.Field);
            Assert.Equal(0, uow.SaveChangesCallCount);
            Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });
        }
    }

    // --- 81.2: Operation TargetSessionId and TargetPlanId verification ---

    [Fact]
    public async Task Replay_TransitionStage_rejects_contradictory_operation_TargetSessionId()
    {
        var opId = Guid.NewGuid();
        var otherSessionId = Guid.NewGuid();
        var snapshot = new TransitionBrewSessionStageResult(
            opId,
            sessionId,
            "Brewing",
            "Fermenting",
            2L,
            null,
            null,
            null,
            [],
            new BrewSessionEventSummary(
                Guid.NewGuid(),
                opId,
                "StageTransitioned",
                fixedNow,
                "Transitioned",
                null,
                fixedNow
            ),
            fixedNow,
            WasReplayed: false
        );

        using var db = CreateDummyDbContext(fixedNow);
        var (repo, uow) = CreateReplayRepo(
            db,
            opId,
            "BrewSessionTransitionStage",
            "BrewSessionStageTransitioned",
            sessionId,
            BrewSessionPostBrewAuditSnapshots.CreateTransitionStageAudit(snapshot),
            operationTargetSessionId: otherSessionId,
            operationTargetPlanId: planId,
            useDefaultOperationTargets: false
        );
        var res = await repo.TransitionStageAsync(
            ownerId,
            new PreparedTransitionBrewSessionStage(
                "k-c",
                hashA,
                sessionId,
                1L,
                "Fermenting",
                null,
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

        Assert.False(res.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, res.Error!.Kind);
        Assert.Equal("IdempotencyKey", res.Error.Field);
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });
    }

    [Fact]
    public async Task Replay_TransitionStage_rejects_null_operation_TargetSessionId()
    {
        var opId = Guid.NewGuid();
        var snapshot = new TransitionBrewSessionStageResult(
            opId,
            sessionId,
            "Brewing",
            "Fermenting",
            2L,
            null,
            null,
            null,
            [],
            new BrewSessionEventSummary(
                Guid.NewGuid(),
                opId,
                "StageTransitioned",
                fixedNow,
                "Transitioned",
                null,
                fixedNow
            ),
            fixedNow,
            WasReplayed: false
        );

        using var db = CreateDummyDbContext(fixedNow);
        var (repo, uow) = CreateReplayRepo(
            db,
            opId,
            "BrewSessionTransitionStage",
            "BrewSessionStageTransitioned",
            sessionId,
            BrewSessionPostBrewAuditSnapshots.CreateTransitionStageAudit(snapshot),
            operationTargetSessionId: null,
            operationTargetPlanId: planId,
            useDefaultOperationTargets: false
        );
        var res = await repo.TransitionStageAsync(
            ownerId,
            new PreparedTransitionBrewSessionStage(
                "k-c",
                hashA,
                sessionId,
                1L,
                "Fermenting",
                null,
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

        Assert.False(res.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, res.Error!.Kind);
        Assert.Equal("IdempotencyKey", res.Error.Field);
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });
    }

    [Fact]
    public async Task Replay_RecordEquipmentTransfer_rejects_contradictory_operation_TargetSessionId()
    {
        var opId = Guid.NewGuid();
        var otherSessionId = Guid.NewGuid();
        var ev = new BrewSessionEventSummary(
            Guid.NewGuid(),
            opId,
            "EquipmentReleased",
            fixedNow,
            "Released",
            null,
            fixedNow
        );
        var snapshot = new RecordBrewEquipmentTransferResult(
            opId,
            sessionId,
            "Fermenting",
            3L,
            "Release",
            new BrewSessionEquipmentUseSummary(
                useId1,
                equipmentId1,
                null,
                "Fermenter",
                "Primary #1",
                "Fermenter",
                "Serviceable",
                25000m,
                null,
                t0,
                fixedNow,
                ev.EventId,
                2L
            ),
            null,
            [],
            ev,
            fixedNow,
            WasReplayed: false
        );

        using var db = CreateDummyDbContext(fixedNow);
        var (repo, uow) = CreateReplayRepo(
            db,
            opId,
            "BrewSessionRecordEquipmentTransfer",
            "BrewSessionEquipmentTransferRecorded",
            sessionId,
            BrewSessionPostBrewAuditSnapshots.CreateEquipmentTransferAudit(snapshot),
            operationTargetSessionId: otherSessionId,
            operationTargetPlanId: planId,
            useDefaultOperationTargets: false
        );
        var res = await repo.RecordEquipmentTransferAsync(
            ownerId,
            new PreparedRecordBrewEquipmentTransfer(
                "k-c",
                hashA,
                sessionId,
                2L,
                "Release",
                useId1,
                null,
                null,
                null,
                null,
                fixedNow,
                null
            )
        );

        Assert.False(res.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, res.Error!.Kind);
        Assert.Equal("IdempotencyKey", res.Error.Field);
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });
    }

    [Fact]
    public async Task Replay_RecordPackaging_rejects_contradictory_operation_TargetSessionId()
    {
        var opId = Guid.NewGuid();
        var otherSessionId = Guid.NewGuid();
        var snapshot = new RecordBrewPackagingResult(
            opId,
            sessionId,
            "Fermenting",
            "Packaging",
            4L,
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
            new BrewSessionEventSummary(
                Guid.NewGuid(),
                opId,
                "PackagingRecorded",
                fixedNow,
                "Packaged",
                null,
                fixedNow
            ),
            fixedNow,
            WasReplayed: false
        );

        using var db = CreateDummyDbContext(fixedNow);
        var (repo, uow) = CreateReplayRepo(
            db,
            opId,
            "BrewSessionRecordPackaging",
            "BrewSessionPackagingRecorded",
            sessionId,
            BrewSessionPostBrewAuditSnapshots.CreatePackagingAudit(snapshot),
            operationTargetSessionId: otherSessionId,
            operationTargetPlanId: planId,
            useDefaultOperationTargets: false
        );
        var res = await repo.RecordPackagingAsync(
            ownerId,
            new PreparedRecordBrewPackaging(
                "k-c",
                hashA,
                sessionId,
                3L,
                [new BrewPackagingEntryInput("Bottle", 10, 500m)],
                new DateOnly(2026, 12, 14),
                fixedNow,
                TransitionToPackaging: true,
                [],
                null
            )
        );

        Assert.False(res.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, res.Error!.Kind);
        Assert.Equal("IdempotencyKey", res.Error.Field);
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });
    }

    [Fact]
    public async Task Replay_CompleteSession_rejects_contradictory_operation_TargetSessionId()
    {
        var opId = Guid.NewGuid();
        var otherSessionId = Guid.NewGuid();
        var snapshot = CreateValidCompleteSnapshot(opId, fixedNow, fixedNow);

        using var db = CreateDummyDbContext(fixedNow);
        var (repo, uow) = CreateReplayRepo(
            db,
            opId,
            "BrewSessionComplete",
            "BrewSessionCompleted",
            sessionId,
            BrewSessionPostBrewAuditSnapshots.CreateCompleteSessionAudit(snapshot),
            operationTargetSessionId: otherSessionId,
            operationTargetPlanId: planId,
            useDefaultOperationTargets: false
        );
        var res = await repo.CompleteSessionAsync(
            ownerId,
            new PreparedCompleteBrewSession("k-c", hashA, sessionId, 4L, fixedNow, [], null)
        );

        Assert.False(res.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, res.Error!.Kind);
        Assert.Equal("IdempotencyKey", res.Error.Field);
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });
    }

    [Fact]
    public async Task Replay_CompleteSession_rejects_contradictory_and_null_operation_TargetPlanId()
    {
        var opId = Guid.NewGuid();
        var otherPlanId = Guid.NewGuid();
        var snapshot = CreateValidCompleteSnapshot(opId, fixedNow, fixedNow);

        using (var db = CreateDummyDbContext(fixedNow))
        {
            var (repo, uow) = CreateReplayRepo(
                db,
                opId,
                "BrewSessionComplete",
                "BrewSessionCompleted",
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreateCompleteSessionAudit(snapshot),
                operationTargetSessionId: sessionId,
                operationTargetPlanId: otherPlanId,
                useDefaultOperationTargets: false
            );
            var res = await repo.CompleteSessionAsync(
                ownerId,
                new PreparedCompleteBrewSession("k-c", hashA, sessionId, 4L, fixedNow, [], null)
            );
            Assert.False(res.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidData, res.Error!.Kind);
            Assert.Equal("IdempotencyKey", res.Error.Field);
            Assert.Equal(0, uow.SaveChangesCallCount);
            Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });
        }

        using (var db = CreateDummyDbContext(fixedNow))
        {
            var (repo, uow) = CreateReplayRepo(
                db,
                opId,
                "BrewSessionComplete",
                "BrewSessionCompleted",
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreateCompleteSessionAudit(snapshot),
                operationTargetSessionId: sessionId,
                operationTargetPlanId: null,
                useDefaultOperationTargets: false
            );
            var res = await repo.CompleteSessionAsync(
                ownerId,
                new PreparedCompleteBrewSession("k-c", hashA, sessionId, 4L, fixedNow, [], null)
            );
            Assert.False(res.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidData, res.Error!.Kind);
            Assert.Equal("IdempotencyKey", res.Error.Field);
            Assert.Equal(0, uow.SaveChangesCallCount);
            Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });
        }
    }

    [Fact]
    public async Task Replay_CancelSession_rejects_contradictory_operation_TargetSessionId()
    {
        var opId = Guid.NewGuid();
        var otherSessionId = Guid.NewGuid();
        var snapshot = CreateValidCancelSnapshot(opId, fixedNow, fixedNow);

        using var db = CreateDummyDbContext(fixedNow);
        var (repo, uow) = CreateReplayRepo(
            db,
            opId,
            "BrewSessionCancel",
            "BrewSessionCancelled",
            sessionId,
            BrewSessionPostBrewAuditSnapshots.CreateCancelSessionAudit(snapshot),
            operationTargetSessionId: otherSessionId,
            operationTargetPlanId: planId,
            useDefaultOperationTargets: false
        );
        var res = await repo.CancelSessionAsync(
            ownerId,
            new PreparedCancelBrewSession(
                "k-c",
                hashA,
                sessionId,
                1L,
                ConfirmCancellation: true,
                fixedNow,
                "Cancelled",
                null
            )
        );

        Assert.False(res.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, res.Error!.Kind);
        Assert.Equal("IdempotencyKey", res.Error.Field);
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });
    }

    [Fact]
    public async Task Replay_CancelSession_rejects_contradictory_and_null_operation_TargetPlanId()
    {
        var opId = Guid.NewGuid();
        var otherPlanId = Guid.NewGuid();
        var snapshot = CreateValidCancelSnapshot(opId, fixedNow, fixedNow);

        using (var db = CreateDummyDbContext(fixedNow))
        {
            var (repo, uow) = CreateReplayRepo(
                db,
                opId,
                "BrewSessionCancel",
                "BrewSessionCancelled",
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreateCancelSessionAudit(snapshot),
                operationTargetSessionId: sessionId,
                operationTargetPlanId: otherPlanId,
                useDefaultOperationTargets: false
            );
            var res = await repo.CancelSessionAsync(
                ownerId,
                new PreparedCancelBrewSession(
                    "k-c",
                    hashA,
                    sessionId,
                    1L,
                    ConfirmCancellation: true,
                    fixedNow,
                    "Cancelled",
                    null
                )
            );
            Assert.False(res.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidData, res.Error!.Kind);
            Assert.Equal("IdempotencyKey", res.Error.Field);
            Assert.Equal(0, uow.SaveChangesCallCount);
            Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });
        }

        using (var db = CreateDummyDbContext(fixedNow))
        {
            var (repo, uow) = CreateReplayRepo(
                db,
                opId,
                "BrewSessionCancel",
                "BrewSessionCancelled",
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreateCancelSessionAudit(snapshot),
                operationTargetSessionId: sessionId,
                operationTargetPlanId: null,
                useDefaultOperationTargets: false
            );
            var res = await repo.CancelSessionAsync(
                ownerId,
                new PreparedCancelBrewSession(
                    "k-c",
                    hashA,
                    sessionId,
                    1L,
                    ConfirmCancellation: true,
                    fixedNow,
                    "Cancelled",
                    null
                )
            );
            Assert.False(res.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidData, res.Error!.Kind);
            Assert.Equal("IdempotencyKey", res.Error.Field);
            Assert.Equal(0, uow.SaveChangesCallCount);
            Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });
        }
    }

    [Fact]
    public async Task Replay_preserves_idempotency_key_conflict_and_owner_isolation()
    {
        var opId = Guid.NewGuid();
        var otherSessionId = Guid.NewGuid();
        var otherOwnerId = Guid.NewGuid();
        var snapshot = CreateValidCompleteSnapshot(opId, fixedNow, fixedNow);

        using var db = CreateDummyDbContext(fixedNow);
        var (repo, uow) = CreateReplayRepo(
            db,
            opId,
            "BrewSessionComplete",
            "BrewSessionCompleted",
            sessionId,
            BrewSessionPostBrewAuditSnapshots.CreateCompleteSessionAudit(snapshot)
        );
        SeedActiveSessionAndEquipment(uow);

        // Key conflict (different hash on another session) must still return Conflict, not InvalidData.
        var conflict = await repo.CompleteSessionAsync(
            ownerId,
            new PreparedCompleteBrewSession("k-c", hashB, otherSessionId, 4L, fixedNow, [], null)
        );
        Assert.False(conflict.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, conflict.Error!.Kind);
        Assert.Equal("IdempotencyKey", conflict.Error.Field);
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });

        // Different owner must never replay ownerId's operation.
        var foreignOwner = await repo.CompleteSessionAsync(
            otherOwnerId,
            new PreparedCompleteBrewSession("k-c", hashA, sessionId, 4L, fixedNow, [], null)
        );
        Assert.False(foreignOwner.IsSuccess);
        Assert.Equal(CommandFailureKind.NotFound, foreignOwner.Error!.Kind);
        Assert.Equal("BrewSessionId", foreignOwner.Error.Field);
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });
    }

    // --- 81.3: Release transfer replay ---

    [Fact]
    public async Task Replay_Release_rejects_missing_ended_equipment_use()
    {
        var opId = Guid.NewGuid();
        var ev = new BrewSessionEventSummary(
            Guid.NewGuid(),
            opId,
            "EquipmentReleased",
            fixedNow,
            "Released",
            null,
            fixedNow
        );
        var snapshot = new RecordBrewEquipmentTransferResult(
            opId,
            sessionId,
            "Completed",
            4L,
            "Release",
            EndedEquipmentUse: null,
            StartedEquipmentUse: null,
            [],
            ev,
            fixedNow,
            WasReplayed: false
        );

        await AssertReplayInvalidAsync(() =>
            ReplayTransferAsync(
                opId,
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreateEquipmentTransferAudit(snapshot),
                3L,
                "Release"
            )
        );
    }

    [Fact]
    public async Task Replay_Release_rejects_wrong_ended_equipment_use_id()
    {
        var opId = Guid.NewGuid();
        var otherUseId = Guid.NewGuid();
        var ev = new BrewSessionEventSummary(
            Guid.NewGuid(),
            opId,
            "EquipmentReleased",
            fixedNow,
            "Released",
            null,
            fixedNow
        );
        var snapshot = new RecordBrewEquipmentTransferResult(
            opId,
            sessionId,
            "Fermenting",
            4L,
            "Release",
            new BrewSessionEquipmentUseSummary(
                otherUseId,
                equipmentId1,
                null,
                "Fermenter",
                "Primary #1",
                "Fermenter",
                "Serviceable",
                25000m,
                null,
                t0,
                fixedNow,
                ev.EventId,
                2L
            ),
            StartedEquipmentUse: null,
            [],
            ev,
            fixedNow,
            WasReplayed: false
        );

        await AssertReplayInvalidAsync(() =>
            ReplayTransferAsync(
                opId,
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreateEquipmentTransferAudit(snapshot),
                3L,
                "Release"
            )
        );
    }

    [Fact]
    public async Task Replay_Release_rejects_inconsistent_end_event_id()
    {
        var opId = Guid.NewGuid();
        var ev = new BrewSessionEventSummary(
            Guid.NewGuid(),
            opId,
            "EquipmentReleased",
            fixedNow,
            "Released",
            null,
            fixedNow
        );
        var snapshot = new RecordBrewEquipmentTransferResult(
            opId,
            sessionId,
            "Fermenting",
            4L,
            "Release",
            new BrewSessionEquipmentUseSummary(
                useId1,
                equipmentId1,
                null,
                "Fermenter",
                "Primary #1",
                "Fermenter",
                "Serviceable",
                25000m,
                null,
                t0,
                fixedNow,
                EndEventId: Guid.NewGuid(),
                2L
            ),
            StartedEquipmentUse: null,
            [],
            ev,
            fixedNow,
            WasReplayed: false
        );

        await AssertReplayInvalidAsync(() =>
            ReplayTransferAsync(
                opId,
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreateEquipmentTransferAudit(snapshot),
                3L,
                "Release"
            )
        );
    }

    [Fact]
    public async Task Replay_Release_rejects_inconsistent_ended_at_vs_event_occurred_at()
    {
        var opId = Guid.NewGuid();
        var ev = new BrewSessionEventSummary(
            Guid.NewGuid(),
            opId,
            "EquipmentReleased",
            fixedNow,
            "Released",
            null,
            fixedNow
        );
        var snapshot = new RecordBrewEquipmentTransferResult(
            opId,
            sessionId,
            "Fermenting",
            4L,
            "Release",
            new BrewSessionEquipmentUseSummary(
                useId1,
                equipmentId1,
                null,
                "Fermenter",
                "Primary #1",
                "Fermenter",
                "Serviceable",
                25000m,
                null,
                t0,
                EndedAt: fixedNow.AddMinutes(-5),
                EndEventId: ev.EventId,
                2L
            ),
            StartedEquipmentUse: null,
            [],
            ev,
            fixedNow,
            WasReplayed: false
        );

        await AssertReplayInvalidAsync(() =>
            ReplayTransferAsync(
                opId,
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreateEquipmentTransferAudit(snapshot),
                3L,
                "Release"
            )
        );
    }

    [Fact]
    public async Task Replay_Release_rejects_spurious_started_equipment_use()
    {
        var opId = Guid.NewGuid();
        var ev = new BrewSessionEventSummary(
            Guid.NewGuid(),
            opId,
            "EquipmentReleased",
            fixedNow,
            "Released",
            null,
            fixedNow
        );
        var snapshot = new RecordBrewEquipmentTransferResult(
            opId,
            sessionId,
            "Fermenting",
            4L,
            "Release",
            new BrewSessionEquipmentUseSummary(
                useId1,
                equipmentId1,
                null,
                "Fermenter",
                "Primary #1",
                "Fermenter",
                "Serviceable",
                25000m,
                null,
                t0,
                fixedNow,
                ev.EventId,
                2L
            ),
            StartedEquipmentUse: new BrewSessionEquipmentUseSummary(
                Guid.NewGuid(),
                equipmentId2,
                null,
                "Secondary",
                "Secondary #2",
                "Fermenter",
                "Faulty",
                25000m,
                null,
                fixedNow,
                null,
                null,
                1L
            ),
            [],
            ev,
            fixedNow,
            WasReplayed: false
        );

        await AssertReplayInvalidAsync(() =>
            ReplayTransferAsync(
                opId,
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreateEquipmentTransferAudit(snapshot),
                3L,
                "Release"
            )
        );
    }

    [Fact]
    public async Task Replay_Release_succeeds_for_valid_active_and_terminal_sessions()
    {
        var uow = new PostBrewCapturingUnitOfWork();
        using var db = CreateDummyDbContext(fixedNow);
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
        var command = new PreparedRecordBrewEquipmentTransfer(
            "k-rel-active",
            hashA,
            sessionId,
            1L,
            "Release",
            useId1,
            null,
            null,
            null,
            null,
            fixedNow,
            "Emptied"
        );

        var first = await repo.RecordEquipmentTransferAsync(ownerId, command);
        Assert.True(first.IsSuccess);
        Assert.Equal(2, uow.SaveChangesCallCount);

        var replayedActive = await repo.RecordEquipmentTransferAsync(ownerId, command);
        Assert.True(replayedActive.IsSuccess);
        Assert.True(replayedActive.Value!.WasReplayed);
        Assert.Equal(useId1, replayedActive.Value.EndedEquipmentUse!.EquipmentUseId);
        Assert.Null(replayedActive.Value.StartedEquipmentUse);
        Assert.Equal(2, uow.SaveChangesCallCount);
        Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });

        var cancelledOpId = Guid.NewGuid();
        var cancelledEv = new BrewSessionEventSummary(
            Guid.NewGuid(),
            cancelledOpId,
            "EquipmentReleased",
            fixedNow,
            "Released",
            null,
            fixedNow
        );
        var cancelledRelease = new RecordBrewEquipmentTransferResult(
            cancelledOpId,
            sessionId,
            "Cancelled",
            5L,
            "Release",
            new BrewSessionEquipmentUseSummary(
                useId1,
                equipmentId1,
                null,
                "Fermenter",
                "Primary #1",
                "Fermenter",
                "Serviceable",
                25000m,
                null,
                t0,
                fixedNow,
                cancelledEv.EventId,
                2L
            ),
            null,
            [],
            cancelledEv,
            fixedNow,
            WasReplayed: false
        );
        var replayedCancelled = await ReplayTransferAsync(
            cancelledOpId,
            sessionId,
            BrewSessionPostBrewAuditSnapshots.CreateEquipmentTransferAudit(cancelledRelease),
            4L,
            "Release"
        );
        Assert.True(replayedCancelled.IsSuccess);
        Assert.True(replayedCancelled.Value!.WasReplayed);
        Assert.Equal("Cancelled", replayedCancelled.Value.SessionStatus);
    }

    // --- 81.4: Packaging replay AddedEntries validation ---

    [Fact]
    public async Task Replay_Packaging_rejects_empty_added_entries()
    {
        var opId = Guid.NewGuid();
        var snapshot = CreateValidPackagingSnapshot(opId, []);

        await AssertReplayInvalidAsync(() =>
            ReplayPackagingAsync(
                opId,
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreatePackagingAudit(snapshot),
                4L,
                transitionToPackaging: false
            )
        );
    }

    [Fact]
    public async Task Replay_Packaging_rejects_substituted_container_kind()
    {
        var opId = Guid.NewGuid();
        var snapshot = CreateValidPackagingSnapshot(
            opId,
            [
                new BrewSessionPackagingEntrySummary(
                    Guid.NewGuid(),
                    "Keg",
                    10,
                    500m,
                    5000m,
                    new DateOnly(2026, 12, 14),
                    opId,
                    fixedNow
                ),
            ]
        );

        await AssertReplayInvalidAsync(() =>
            ReplayPackagingAsync(
                opId,
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreatePackagingAudit(snapshot),
                4L,
                transitionToPackaging: false
            )
        );
    }

    [Fact]
    public async Task Replay_Packaging_rejects_substituted_filled_count()
    {
        var opId = Guid.NewGuid();
        var snapshot = CreateValidPackagingSnapshot(
            opId,
            [
                new BrewSessionPackagingEntrySummary(
                    Guid.NewGuid(),
                    "Bottle",
                    9,
                    500m,
                    4500m,
                    new DateOnly(2026, 12, 14),
                    opId,
                    fixedNow
                ),
            ]
        );

        await AssertReplayInvalidAsync(() =>
            ReplayPackagingAsync(
                opId,
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreatePackagingAudit(snapshot),
                4L,
                transitionToPackaging: false
            )
        );
    }

    [Fact]
    public async Task Replay_Packaging_rejects_substituted_nominal_volume()
    {
        var opId = Guid.NewGuid();
        var snapshot = CreateValidPackagingSnapshot(
            opId,
            [
                new BrewSessionPackagingEntrySummary(
                    Guid.NewGuid(),
                    "Bottle",
                    10,
                    330m,
                    3300m,
                    new DateOnly(2026, 12, 14),
                    opId,
                    fixedNow
                ),
            ]
        );

        await AssertReplayInvalidAsync(() =>
            ReplayPackagingAsync(
                opId,
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreatePackagingAudit(snapshot),
                4L,
                transitionToPackaging: false
            )
        );
    }

    [Fact]
    public async Task Replay_Packaging_rejects_reordered_entries()
    {
        var opId = Guid.NewGuid();
        var snapshot = CreateValidPackagingSnapshot(
            opId,
            [
                new BrewSessionPackagingEntrySummary(
                    Guid.NewGuid(),
                    "Keg",
                    1,
                    19000m,
                    19000m,
                    new DateOnly(2026, 12, 14),
                    opId,
                    fixedNow
                ),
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
            ]
        );

        using var db = CreateDummyDbContext(fixedNow);
        var (repo, uow) = CreateReplayRepo(
            db,
            opId,
            "BrewSessionRecordPackaging",
            "BrewSessionPackagingRecorded",
            sessionId,
            BrewSessionPostBrewAuditSnapshots.CreatePackagingAudit(snapshot)
        );
        var res = await repo.RecordPackagingAsync(
            ownerId,
            new PreparedRecordBrewPackaging(
                "k-c",
                hashA,
                sessionId,
                4L,
                [
                    new BrewPackagingEntryInput("Bottle", 10, 500m),
                    new BrewPackagingEntryInput("Keg", 1, 19000m),
                ],
                new DateOnly(2026, 12, 14),
                fixedNow,
                TransitionToPackaging: false,
                [],
                null
            )
        );

        Assert.False(res.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, res.Error!.Kind);
        Assert.Equal("IdempotencyKey", res.Error.Field);
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });
    }

    [Fact]
    public async Task Replay_Packaging_succeeds_for_multi_entry_with_duplicates_and_prior_cumulative_totals()
    {
        var uow = new PostBrewCapturingUnitOfWork();
        using var db = CreateDummyDbContext(fixedNow);
        SeedActiveSessionAndEquipment(uow);
        uow.PackagingEntries.Add(
            new PackagingEntryRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                ContainerKind = "Can",
                FilledCount = 6,
                NominalVolumeMl = 330m,
                PackagedOn = new DateOnly(2026, 12, 13),
                OperationId = Guid.NewGuid(),
                CreatedAt = t0,
            }
        );

        var repo = new BrewSessionPostBrewWriteRepository(
            uow,
            db,
            new NoOpAutoRecalculator(),
            new FixedTimeProvider(fixedNow)
        );
        var command = new PreparedRecordBrewPackaging(
            "k-pkg-multi",
            hashA,
            sessionId,
            1L,
            [
                new BrewPackagingEntryInput("Bottle", 10, 500m),
                new BrewPackagingEntryInput("Bottle", 10, 500m),
                new BrewPackagingEntryInput("Keg", 1, 19000m),
            ],
            new DateOnly(2026, 12, 14),
            fixedNow,
            TransitionToPackaging: true,
            [],
            "Multi-batch"
        );

        var first = await repo.RecordPackagingAsync(ownerId, command);
        Assert.True(first.IsSuccess);
        Assert.Equal(3, first.Value!.AddedEntries.Count);
        Assert.Equal(30980m, first.Value.TotalPackagedVolumeMl);
        Assert.Equal(27, first.Value.TotalFilledContainers);
        Assert.Equal(1, uow.SaveChangesCallCount);

        var replayed = await repo.RecordPackagingAsync(ownerId, command);
        Assert.True(replayed.IsSuccess);
        Assert.True(replayed.Value!.WasReplayed);
        Assert.Equal(3, replayed.Value.AddedEntries.Count);
        Assert.Equal(30980m, replayed.Value.TotalPackagedVolumeMl);
        Assert.Equal(27, replayed.Value.TotalFilledContainers);
        Assert.Equal(1, uow.SaveChangesCallCount);
        Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });
    }

    [Theory]
    [InlineData(int.MaxValue)]
    [InlineData(int.MaxValue - 1)]
    public async Task RecordPackagingAsync_preserves_long_container_totals_across_write_replay_and_accumulation(
        int bottles
    )
    {
        var uow = new PostBrewCapturingUnitOfWork();
        using var db = CreateDummyDbContext(fixedNow);
        SeedActiveSessionAndEquipment(uow);
        var repo = new BrewSessionPostBrewWriteRepository(
            uow,
            db,
            new NoOpAutoRecalculator(),
            new FixedTimeProvider(fixedNow)
        );
        var firstCommand = new PreparedRecordBrewPackaging(
            "k-pkg-long-total-first",
            hashA,
            sessionId,
            1L,
            [
                new BrewPackagingEntryInput("Bottle", bottles, 500m),
                new BrewPackagingEntryInput("Can", 1, 330m),
            ],
            new DateOnly(2026, 12, 14),
            fixedNow,
            TransitionToPackaging: true,
            [],
            "Large packaging total"
        );

        var first = await repo.RecordPackagingAsync(ownerId, firstCommand);
        Assert.True(first.IsSuccess);
        Assert.Equal(2, first.Value!.AddedEntries.Count);
        Assert.Equal(bottles, first.Value.AddedEntries[0].FilledCount);
        Assert.Equal(1, first.Value.AddedEntries[1].FilledCount);
        var firstExpectedTotal = (long)bottles + 1L;
        Assert.Equal(firstExpectedTotal, (long)first.Value.TotalFilledContainers);
        Assert.Equal(bottles * 500m + 330m, first.Value.TotalPackagedVolumeMl);
        Assert.Equal(2, uow.PackagingEntries.Count);
        Assert.Equal(1, uow.SaveChangesCallCount);
        var firstSessionVersion = uow.Sessions.Single().ConcurrencyVersion;
        var firstEventCount = uow.Events.Count;
        var firstAuditCount = uow.Audits.Count;
        var firstOperationCount = uow.Operations.Count;

        var replayed = await repo.RecordPackagingAsync(ownerId, firstCommand);
        Assert.True(replayed.IsSuccess);
        Assert.True(replayed.Value!.WasReplayed);
        Assert.Equal(firstExpectedTotal, (long)replayed.Value.TotalFilledContainers);
        Assert.Equal(1, uow.SaveChangesCallCount);
        Assert.Equal(firstSessionVersion, uow.Sessions.Single().ConcurrencyVersion);
        Assert.Equal(2, uow.PackagingEntries.Count);
        Assert.Equal(firstEventCount, uow.Events.Count);
        Assert.Equal(firstAuditCount, uow.Audits.Count);
        Assert.Equal(firstOperationCount, uow.Operations.Count);

        var second = await repo.RecordPackagingAsync(
            ownerId,
            new PreparedRecordBrewPackaging(
                "k-pkg-long-total-second",
                hashB,
                sessionId,
                firstSessionVersion,
                [new BrewPackagingEntryInput("Bottle", 2, 500m)],
                new DateOnly(2026, 12, 14),
                fixedNow,
                TransitionToPackaging: false,
                [],
                null
            )
        );
        Assert.True(second.IsSuccess);
        Assert.Equal(firstExpectedTotal + 2L, (long)second.Value!.TotalFilledContainers);
        Assert.Equal(bottles * 500m + 330m + 1000m, second.Value.TotalPackagedVolumeMl);
        Assert.Equal(2, uow.SaveChangesCallCount);

        var third = await repo.RecordPackagingAsync(
            ownerId,
            new PreparedRecordBrewPackaging(
                "k-pkg-long-total-third",
                new string('c', 64),
                sessionId,
                firstSessionVersion + 1L,
                [new BrewPackagingEntryInput("Can", 1, 330m)],
                new DateOnly(2026, 12, 14),
                fixedNow,
                TransitionToPackaging: false,
                [],
                null
            )
        );
        Assert.True(third.IsSuccess);
        Assert.Equal(firstExpectedTotal + 3L, (long)third.Value!.TotalFilledContainers);
        Assert.Equal(bottles * 500m + 330m + 1330m, third.Value.TotalPackagedVolumeMl);
        Assert.Equal(4, uow.PackagingEntries.Count);
        Assert.Equal(3, uow.SaveChangesCallCount);
    }

    [Fact]
    public void Prepared_packaging_without_historical_precision_is_not_replay_only()
    {
        var command = new PreparedRecordBrewPackaging(
            "key",
            "hash",
            Guid.NewGuid(),
            1,
            [new BrewPackagingEntryInput("Bottle", 1, 500m)],
            null,
            null,
            false,
            [],
            null
        );
        Assert.False(command.RequiresHistoricalPrecisionReplay);
    }

    [Fact]
    public void Prepared_packaging_with_historical_precision_is_replay_only()
    {
        var command = new PreparedRecordBrewPackaging(
            "key",
            "hash",
            Guid.NewGuid(),
            1,
            [new BrewPackagingEntryInput("Bottle", 1, 500.0000004m)],
            null,
            null,
            false,
            [],
            null
        );
        Assert.True(command.RequiresHistoricalPrecisionReplay);
    }

    [Fact]
    public async Task Public_command_replays_historical_precision_through_real_repository_with_pinned_hash()
    {
        using var audit = CreateHistoricalPackagingAudit();
        using var db = CreateDummyDbContext(fixedNow);
        var (commands, uow) = CreateHistoricalPackagingCommands(
            db,
            audit,
            historicalPackagingRequestHash
        );
        var replayed = await commands.RecordPackagingAsync(CreateHistoricalPackagingRequest());

        Assert.True(replayed.IsSuccess);
        Assert.True(replayed.Value!.WasReplayed);
        Assert.Equal(500.0000004m, replayed.Value.AddedEntries[0].NominalVolumeMl);
        Assert.Equal(500.0000004m, replayed.Value.TotalPackagedVolumeMl);
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });
    }

    [Fact]
    public async Task Public_command_changed_decimal_with_same_key_does_not_replay_historical_operation()
    {
        using var audit = CreateHistoricalPackagingAudit();
        using var db = CreateDummyDbContext(fixedNow);
        var (commands, uow) = CreateHistoricalPackagingCommands(
            db,
            audit,
            historicalPackagingRequestHash
        );

        var result = await commands.RecordPackagingAsync(
            CreateHistoricalPackagingRequest(volumeMl: 500.0000005m)
        );

        Assert.False(result.IsSuccess);
        Assert.Equal("IdempotencyKey", result.Error!.Field);
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });
    }

    [Fact]
    public async Task Public_command_new_key_with_historical_precision_is_rejected_without_write()
    {
        using var audit = CreateHistoricalPackagingAudit();
        using var db = CreateDummyDbContext(fixedNow);
        var (commands, uow) = CreateHistoricalPackagingCommands(
            db,
            audit,
            historicalPackagingRequestHash
        );

        var result = await commands.RecordPackagingAsync(
            CreateHistoricalPackagingRequest(idempotencyKey: "new-key")
        );

        Assert.False(result.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidRequest, result.Error!.Kind);
        Assert.Equal("Entries", result.Error.Field);
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });
    }

    [Fact]
    public async Task Public_command_historical_replay_fails_closed_for_malformed_audit()
    {
        using var audit = JsonDocument.Parse("{\"schemaVersion\":999}");
        using var db = CreateDummyDbContext(fixedNow);
        var (commands, uow) = CreateHistoricalPackagingCommands(
            db,
            audit,
            historicalPackagingRequestHash
        );

        var result = await commands.RecordPackagingAsync(CreateHistoricalPackagingRequest());

        Assert.False(result.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, result.Error!.Kind);
        Assert.Equal("IdempotencyKey", result.Error.Field);
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });
    }

    // --- 81.5: Complete/Cancel terminal timestamp and RecordedEvent.OccurredAt ---

    [Fact]
    public async Task Replay_CompleteSession_rejects_mismatched_completed_at()
    {
        var opId = Guid.NewGuid();
        var explicitTime = t0.AddHours(1);
        var snapshot = CreateValidCompleteSnapshot(
            opId,
            completedAt: explicitTime.AddMinutes(5),
            eventOccurredAt: explicitTime
        );

        using var db = CreateDummyDbContext(fixedNow.AddHours(4));
        var (repo, uow) = CreateReplayRepo(
            db,
            opId,
            "BrewSessionComplete",
            "BrewSessionCompleted",
            sessionId,
            BrewSessionPostBrewAuditSnapshots.CreateCompleteSessionAudit(snapshot),
            operationCommittedAt: fixedNow,
            clockNow: fixedNow.AddHours(4)
        );
        var res = await repo.CompleteSessionAsync(
            ownerId,
            new PreparedCompleteBrewSession("k-c", hashA, sessionId, 4L, explicitTime, [], null)
        );

        Assert.False(res.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, res.Error!.Kind);
        Assert.Equal("IdempotencyKey", res.Error.Field);
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });
    }

    [Fact]
    public async Task Replay_CompleteSession_rejects_missing_event_occurred_at()
    {
        var opId = Guid.NewGuid();
        var snapshot = CreateValidCompleteSnapshot(
            opId,
            completedAt: fixedNow,
            eventOccurredAt: null
        );

        await AssertReplayInvalidAsync(() =>
            ReplayCompleteAsync(
                opId,
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreateCompleteSessionAudit(snapshot),
                4L
            )
        );
    }

    [Fact]
    public async Task Replay_CompleteSession_rejects_changed_event_occurred_at()
    {
        var opId = Guid.NewGuid();
        var snapshot = CreateValidCompleteSnapshot(
            opId,
            completedAt: fixedNow,
            eventOccurredAt: fixedNow.AddMinutes(-10)
        );

        await AssertReplayInvalidAsync(() =>
            ReplayCompleteAsync(
                opId,
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreateCompleteSessionAudit(snapshot),
                4L
            )
        );
    }

    [Fact]
    public async Task Replay_CancelSession_rejects_mismatched_cancelled_at()
    {
        var opId = Guid.NewGuid();
        var explicitTime = t0.AddHours(1);
        var snapshot = CreateValidCancelSnapshot(
            opId,
            cancelledAt: explicitTime.AddMinutes(5),
            eventOccurredAt: explicitTime
        );

        using var db = CreateDummyDbContext(fixedNow.AddHours(4));
        var (repo, uow) = CreateReplayRepo(
            db,
            opId,
            "BrewSessionCancel",
            "BrewSessionCancelled",
            sessionId,
            BrewSessionPostBrewAuditSnapshots.CreateCancelSessionAudit(snapshot),
            operationCommittedAt: fixedNow,
            clockNow: fixedNow.AddHours(4)
        );
        var res = await repo.CancelSessionAsync(
            ownerId,
            new PreparedCancelBrewSession(
                "k-c",
                hashA,
                sessionId,
                1L,
                ConfirmCancellation: true,
                explicitTime,
                "Cancelled",
                null
            )
        );

        Assert.False(res.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, res.Error!.Kind);
        Assert.Equal("IdempotencyKey", res.Error.Field);
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });
    }

    [Fact]
    public async Task Replay_CancelSession_rejects_missing_event_occurred_at()
    {
        var opId = Guid.NewGuid();
        var snapshot = CreateValidCancelSnapshot(
            opId,
            cancelledAt: fixedNow,
            eventOccurredAt: null
        );

        await AssertReplayInvalidAsync(() =>
            ReplayCancelAsync(
                opId,
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreateCancelSessionAudit(snapshot),
                1L
            )
        );
    }

    [Fact]
    public async Task Replay_CancelSession_rejects_changed_event_occurred_at()
    {
        var opId = Guid.NewGuid();
        var snapshot = CreateValidCancelSnapshot(
            opId,
            cancelledAt: fixedNow,
            eventOccurredAt: fixedNow.AddMinutes(-10)
        );

        await AssertReplayInvalidAsync(() =>
            ReplayCancelAsync(
                opId,
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreateCancelSessionAudit(snapshot),
                1L
            )
        );
    }

    [Fact]
    public async Task Replay_CompleteSession_succeeds_for_explicit_backdate_and_implicit_committed_time_with_moved_clock()
    {
        var explicitBackdate = t0.AddMinutes(30);
        var opId1 = Guid.NewGuid();
        var backdatedSnapshot = CreateValidCompleteSnapshot(
            opId1,
            completedAt: explicitBackdate,
            eventOccurredAt: explicitBackdate
        );
        using (var db = CreateDummyDbContext(fixedNow.AddHours(5)))
        {
            var (repo, uow) = CreateReplayRepo(
                db,
                opId1,
                "BrewSessionComplete",
                "BrewSessionCompleted",
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreateCompleteSessionAudit(backdatedSnapshot),
                operationCommittedAt: fixedNow,
                clockNow: fixedNow.AddHours(5)
            );
            var res = await repo.CompleteSessionAsync(
                ownerId,
                new PreparedCompleteBrewSession(
                    "k-c",
                    hashA,
                    sessionId,
                    4L,
                    explicitBackdate,
                    [],
                    null
                )
            );
            Assert.True(res.IsSuccess);
            Assert.True(res.Value!.WasReplayed);
            Assert.Equal(explicitBackdate, res.Value.CompletedAt);
            Assert.Equal(explicitBackdate, res.Value.RecordedEvent.OccurredAt);
            Assert.Equal(0, uow.SaveChangesCallCount);
            Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });
        }

        var opId2 = Guid.NewGuid();
        var implicitSnapshot = CreateValidCompleteSnapshot(
            opId2,
            completedAt: fixedNow,
            eventOccurredAt: fixedNow
        );
        using (var db = CreateDummyDbContext(fixedNow.AddHours(5)))
        {
            var (repo, uow) = CreateReplayRepo(
                db,
                opId2,
                "BrewSessionComplete",
                "BrewSessionCompleted",
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreateCompleteSessionAudit(implicitSnapshot),
                operationCommittedAt: fixedNow,
                clockNow: fixedNow.AddHours(5)
            );
            var res = await repo.CompleteSessionAsync(
                ownerId,
                new PreparedCompleteBrewSession(
                    "k-c",
                    hashA,
                    sessionId,
                    4L,
                    CompletedAt: null,
                    [],
                    null
                )
            );
            Assert.True(res.IsSuccess);
            Assert.True(res.Value!.WasReplayed);
            Assert.Equal(fixedNow, res.Value.CompletedAt);
            Assert.Equal(fixedNow, res.Value.RecordedEvent.OccurredAt);
            Assert.Equal(0, uow.SaveChangesCallCount);
            Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });
        }
    }

    [Fact]
    public async Task Replay_CancelSession_succeeds_for_explicit_backdate_and_implicit_committed_time_with_moved_clock()
    {
        var explicitBackdate = t0.AddMinutes(30);
        var opId1 = Guid.NewGuid();
        var backdatedSnapshot = CreateValidCancelSnapshot(
            opId1,
            cancelledAt: explicitBackdate,
            eventOccurredAt: explicitBackdate
        );
        using (var db = CreateDummyDbContext(fixedNow.AddHours(5)))
        {
            var (repo, uow) = CreateReplayRepo(
                db,
                opId1,
                "BrewSessionCancel",
                "BrewSessionCancelled",
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreateCancelSessionAudit(backdatedSnapshot),
                operationCommittedAt: fixedNow,
                clockNow: fixedNow.AddHours(5)
            );
            var res = await repo.CancelSessionAsync(
                ownerId,
                new PreparedCancelBrewSession(
                    "k-c",
                    hashA,
                    sessionId,
                    1L,
                    ConfirmCancellation: true,
                    explicitBackdate,
                    "Cancelled",
                    null
                )
            );
            Assert.True(res.IsSuccess);
            Assert.True(res.Value!.WasReplayed);
            Assert.Equal(explicitBackdate, res.Value.CancelledAt);
            Assert.Equal(explicitBackdate, res.Value.RecordedEvent!.OccurredAt);
            Assert.Equal(0, uow.SaveChangesCallCount);
            Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });
        }

        var opId2 = Guid.NewGuid();
        var implicitSnapshot = CreateValidCancelSnapshot(
            opId2,
            cancelledAt: fixedNow,
            eventOccurredAt: fixedNow
        );
        using (var db = CreateDummyDbContext(fixedNow.AddHours(5)))
        {
            var (repo, uow) = CreateReplayRepo(
                db,
                opId2,
                "BrewSessionCancel",
                "BrewSessionCancelled",
                sessionId,
                BrewSessionPostBrewAuditSnapshots.CreateCancelSessionAudit(implicitSnapshot),
                operationCommittedAt: fixedNow,
                clockNow: fixedNow.AddHours(5)
            );
            var res = await repo.CancelSessionAsync(
                ownerId,
                new PreparedCancelBrewSession(
                    "k-c",
                    hashA,
                    sessionId,
                    1L,
                    ConfirmCancellation: true,
                    CancelledAt: null,
                    "Cancelled",
                    null
                )
            );
            Assert.True(res.IsSuccess);
            Assert.True(res.Value!.WasReplayed);
            Assert.Equal(fixedNow, res.Value.CancelledAt);
            Assert.Equal(fixedNow, res.Value.RecordedEvent!.OccurredAt);
            Assert.Equal(0, uow.SaveChangesCallCount);
            Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });
        }
    }

    private static RecordBrewPackagingResult CreateValidPackagingSnapshot(
        Guid opId,
        IReadOnlyList<BrewSessionPackagingEntrySummary> addedEntries
    ) =>
        new(
            opId,
            sessionId,
            "Completed",
            "Completed",
            5L,
            addedEntries,
            [],
            5000m,
            10,
            new BrewSessionEventSummary(
                Guid.NewGuid(),
                opId,
                "PackagingRecorded",
                fixedNow,
                "Packaged",
                null,
                fixedNow
            ),
            fixedNow,
            WasReplayed: false
        );

    private static CompleteBrewSessionResult CreateValidCompleteSnapshot(
        Guid opId,
        DateTimeOffset completedAt,
        DateTimeOffset? eventOccurredAt
    ) =>
        new(
            opId,
            sessionId,
            planId,
            "Packaging",
            "Completed",
            5L,
            "Completed",
            2L,
            completedAt,
            [],
            [],
            [],
            [],
            new BrewSessionEventSummary(
                Guid.NewGuid(),
                opId,
                "SessionCompleted",
                eventOccurredAt,
                "Brew session completed.",
                null,
                fixedNow
            ),
            fixedNow,
            WasReplayed: false
        );

    private static CancelBrewSessionResult CreateValidCancelSnapshot(
        Guid opId,
        DateTimeOffset cancelledAt,
        DateTimeOffset? eventOccurredAt
    ) =>
        new(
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
            cancelledAt,
            [],
            [],
            [],
            [],
            new BrewSessionEventSummary(
                Guid.NewGuid(),
                opId,
                "SessionCancelled",
                eventOccurredAt,
                "Brew session cancelled.",
                null,
                fixedNow
            ),
            fixedNow,
            WasReplayed: false
        );

    [Fact]
    public async Task RecordEquipmentTransfer_with_target_acquires_owner_equipment_lock_before_owner_session_lock()
    {
        var (ownerEquipmentKey, ownerSessionKey, _, _) = await CaptureOwnerLockKeysAsync();

        // 1. Direct Fill
        var fillUow = new PostBrewCapturingUnitOfWork();
        SeedActiveSessionAndEquipment(fillUow);
        var fillInterceptor = new SuppressLockInterceptor();
        await using var fillDb = CreateDummyDbContext(fixedNow, fillInterceptor);
        var fillRepo = CreateRepo(fillUow, fillDb);
        var fillIdemKey = await CaptureIdempotencyLockKeyAsync("lock-fill-1");

        var fillCmd = new PreparedRecordBrewEquipmentTransfer(
            "lock-fill-1",
            hashA,
            sessionId,
            1L,
            "Fill",
            null,
            equipmentId1,
            null,
            "Primary",
            20000m,
            fixedNow,
            null
        );
        var fillRes = await fillRepo.RecordEquipmentTransferAsync(ownerId, fillCmd);
        Assert.True(fillRes.IsSuccess, $"Unexpected error: {fillRes.Error}");
        Assert.Equal(
            new[] { fillIdemKey, ownerEquipmentKey, ownerSessionKey },
            fillInterceptor.CapturedAdvisoryLockKeys
        );

        // Replay of Fill must acquire only Idempotency lock (no OwnerEquipment, no OwnerSession)
        fillInterceptor.CapturedAdvisoryLockKeys.Clear();
        var fillReplay = await fillRepo.RecordEquipmentTransferAsync(ownerId, fillCmd);
        Assert.True(fillReplay.IsSuccess, $"Unexpected replay error: {fillReplay.Error}");
        Assert.True(fillReplay.Value!.WasReplayed);
        Assert.Equal(new[] { fillIdemKey }, fillInterceptor.CapturedAdvisoryLockKeys);

        // 2. FullTransfer (source -> target)
        var startedUseId = fillRes.Value!.StartedEquipmentUse!.EquipmentUseId;
        fillInterceptor.CapturedAdvisoryLockKeys.Clear();
        var fullIdemKey = await CaptureIdempotencyLockKeyAsync("lock-full-1");
        var fullRes = await fillRepo.RecordEquipmentTransferAsync(
            ownerId,
            new PreparedRecordBrewEquipmentTransfer(
                "lock-full-1",
                hashB,
                sessionId,
                2L,
                "FullTransfer",
                startedUseId,
                equipmentId2,
                null,
                "Secondary",
                19000m,
                fixedNow.AddHours(1),
                null
            )
        );
        Assert.True(fullRes.IsSuccess, $"Unexpected error: {fullRes.Error}");
        Assert.Equal(
            new[] { fullIdemKey, ownerEquipmentKey, ownerSessionKey },
            fillInterceptor.CapturedAdvisoryLockKeys
        );

        // 3. PartialTransfer (source -> target)
        var secondaryUseId = fullRes.Value!.StartedEquipmentUse!.EquipmentUseId;
        fillInterceptor.CapturedAdvisoryLockKeys.Clear();
        var partialIdemKey = await CaptureIdempotencyLockKeyAsync("lock-partial-1");
        var partialRes = await fillRepo.RecordEquipmentTransferAsync(
            ownerId,
            new PreparedRecordBrewEquipmentTransfer(
                "lock-partial-1",
                new string('c', 64),
                sessionId,
                3L,
                "PartialTransfer",
                secondaryUseId,
                equipmentId1,
                null,
                "Conditioning",
                5000m,
                fixedNow.AddHours(2),
                null
            )
        );
        Assert.True(partialRes.IsSuccess, $"Unexpected error: {partialRes.Error}");
        Assert.Equal(
            new[] { partialIdemKey, ownerEquipmentKey, ownerSessionKey },
            fillInterceptor.CapturedAdvisoryLockKeys
        );
    }

    [Fact]
    public async Task TransitionStage_with_fill_acquires_owner_equipment_lock_before_owner_session_lock_and_non_fill_skips_it()
    {
        var (ownerEquipmentKey, ownerSessionKey, _, _) = await CaptureOwnerLockKeysAsync();

        // Transition WITH FillEquipmentId
        var uow = new PostBrewCapturingUnitOfWork();
        SeedActiveSessionAndEquipment(uow);
        var interceptor = new SuppressLockInterceptor();
        await using var db = CreateDummyDbContext(fixedNow, interceptor);
        var repo = CreateRepo(uow, db);
        var fillIdemKey = await CaptureIdempotencyLockKeyAsync("lock-tr-fill-1");

        var fillTransition = new PreparedTransitionBrewSessionStage(
            "lock-tr-fill-1",
            hashA,
            sessionId,
            1L,
            "Fermenting",
            "PrimaryFermentation",
            StageName: null,
            OccurredAt: fixedNow,
            TargetTemperatureMinC: 18m,
            TargetTemperatureMaxC: 20m,
            StartStepId: null,
            CompleteStepId: null,
            FillEquipmentId: equipmentId1,
            FillPlanEquipmentId: null,
            FillRole: "Fermenter",
            Notes: null
        );
        var res = await repo.TransitionStageAsync(ownerId, fillTransition);
        Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
        Assert.Equal(
            new[] { fillIdemKey, ownerEquipmentKey, ownerSessionKey },
            interceptor.CapturedAdvisoryLockKeys
        );

        // Replay of transition with fill must acquire ONLY Idempotency lock
        interceptor.CapturedAdvisoryLockKeys.Clear();
        var replay = await repo.TransitionStageAsync(ownerId, fillTransition);
        Assert.True(replay.IsSuccess, $"Unexpected replay error: {replay.Error}");
        Assert.True(replay.Value!.WasReplayed);
        Assert.Equal(new[] { fillIdemKey }, interceptor.CapturedAdvisoryLockKeys);

        // Transition WITHOUT FillEquipmentId must skip OwnerEquipment lock
        interceptor.CapturedAdvisoryLockKeys.Clear();
        var noFillIdemKey = await CaptureIdempotencyLockKeyAsync("lock-tr-nofill-1");
        var noFillRes = await repo.TransitionStageAsync(
            ownerId,
            new PreparedTransitionBrewSessionStage(
                "lock-tr-nofill-1",
                hashB,
                sessionId,
                2L,
                "Packaging",
                StageKind: null,
                StageName: null,
                OccurredAt: fixedNow.AddHours(1),
                TargetTemperatureMinC: null,
                TargetTemperatureMaxC: null,
                StartStepId: null,
                CompleteStepId: null,
                FillEquipmentId: null,
                FillPlanEquipmentId: null,
                FillRole: null,
                Notes: null
            )
        );
        Assert.True(noFillRes.IsSuccess, $"Unexpected error: {noFillRes.Error}");
        Assert.Equal(
            new[] { noFillIdemKey, ownerSessionKey },
            interceptor.CapturedAdvisoryLockKeys
        );
    }

    [Fact]
    public async Task Release_of_archived_equipment_and_non_fill_operations_preserve_lock_order()
    {
        var (_, ownerSessionKey, ownerStockKey, ownerPlanKey) = await CaptureOwnerLockKeysAsync();

        var uow = new PostBrewCapturingUnitOfWork();
        SeedActiveSessionAndEquipment(uow);
        uow.Equipment.Single(e => e.Id == equipmentId1).ArchivedAt = fixedNow.AddMinutes(-5);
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
                CreatedAt = t0,
                UpdatedAt = t0,
                ConcurrencyVersion = 1L,
            }
        );

        var interceptor = new SuppressLockInterceptor();
        await using var db = CreateDummyDbContext(fixedNow, interceptor);
        var repo = CreateRepo(uow, db);

        // Release of previously archived equipment succeeds without OwnerEquipment lock
        var releaseIdemKey = await CaptureIdempotencyLockKeyAsync("lock-release-archived-1");
        var releaseRes = await repo.RecordEquipmentTransferAsync(
            ownerId,
            new PreparedRecordBrewEquipmentTransfer(
                "lock-release-archived-1",
                hashA,
                sessionId,
                1L,
                "Release",
                useId1,
                null,
                null,
                null,
                null,
                fixedNow,
                null
            )
        );
        Assert.True(releaseRes.IsSuccess, $"Unexpected release error: {releaseRes.Error}");
        Assert.NotNull(releaseRes.Value!.EndedEquipmentUse);
        Assert.Equal(fixedNow, releaseRes.Value.EndedEquipmentUse!.EndedAt);
        Assert.Equal(
            new[] { releaseIdemKey, ownerSessionKey },
            interceptor.CapturedAdvisoryLockKeys
        );

        // Packaging preserves Idempotency -> OwnerSession
        interceptor.CapturedAdvisoryLockKeys.Clear();
        var pkgIdemKey = await CaptureIdempotencyLockKeyAsync("lock-pkg-1");
        var pkgRes = await repo.RecordPackagingAsync(
            ownerId,
            new PreparedRecordBrewPackaging(
                "lock-pkg-1",
                hashB,
                sessionId,
                2L,
                [new BrewPackagingEntryInput("Bottle", 10, 500m)],
                PackagedOn: null,
                OccurredAt: fixedNow.AddMinutes(10),
                TransitionToPackaging: true,
                ReleaseEquipmentUseIds: [],
                Notes: null
            )
        );
        Assert.True(pkgRes.IsSuccess, $"Unexpected packaging error: {pkgRes.Error}");
        Assert.Equal(new[] { pkgIdemKey, ownerSessionKey }, interceptor.CapturedAdvisoryLockKeys);

        // CompleteSession preserves Idempotency -> OwnerStock -> OwnerPlan -> OwnerSession
        interceptor.CapturedAdvisoryLockKeys.Clear();
        var completeIdemKey = await CaptureIdempotencyLockKeyAsync("lock-complete-1");
        var completeRes = await repo.CompleteSessionAsync(
            ownerId,
            new PreparedCompleteBrewSession(
                "lock-complete-1",
                new string('c', 64),
                sessionId,
                3L,
                fixedNow.AddMinutes(20),
                ReleaseEquipmentUseIds: [],
                Notes: null
            )
        );
        Assert.True(completeRes.IsSuccess, $"Unexpected complete error: {completeRes.Error}");
        Assert.Equal(
            new[] { completeIdemKey, ownerStockKey, ownerPlanKey, ownerSessionKey },
            interceptor.CapturedAdvisoryLockKeys
        );
    }

    [Fact]
    public async Task Archive_first_rejects_new_fill_and_transition_with_fill()
    {
        var uow = new PostBrewCapturingUnitOfWork();
        SeedActiveSessionAndEquipment(uow);
        uow.Equipment.Single(e => e.Id == equipmentId1).ArchivedAt = fixedNow.AddMinutes(-1);

        var interceptor = new SuppressLockInterceptor();
        await using var db = CreateDummyDbContext(fixedNow, interceptor);
        var repo = CreateRepo(uow, db);

        var fillRes = await repo.RecordEquipmentTransferAsync(
            ownerId,
            new PreparedRecordBrewEquipmentTransfer(
                "arch-first-fill-1",
                hashA,
                sessionId,
                1L,
                "Fill",
                null,
                equipmentId1,
                null,
                "Primary",
                20000m,
                fixedNow,
                null
            )
        );
        Assert.False(fillRes.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, fillRes.Error!.Kind);
        Assert.Equal("TargetEquipmentId", fillRes.Error.Field);
        Assert.Empty(uow.EquipmentUses);

        var trRes = await repo.TransitionStageAsync(
            ownerId,
            new PreparedTransitionBrewSessionStage(
                "arch-first-tr-1",
                hashB,
                sessionId,
                1L,
                "Fermenting",
                "PrimaryFermentation",
                StageName: null,
                OccurredAt: fixedNow,
                TargetTemperatureMinC: null,
                TargetTemperatureMaxC: null,
                StartStepId: null,
                CompleteStepId: null,
                FillEquipmentId: equipmentId1,
                FillPlanEquipmentId: null,
                FillRole: "Fermenter",
                Notes: null
            )
        );
        Assert.False(trRes.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, trRes.Error!.Kind);
        Assert.Equal("FillEquipmentId", trRes.Error.Field);
        Assert.Empty(uow.EquipmentUses);
    }

    private static async Task<(
        long OwnerEquipmentKey,
        long OwnerSessionKey,
        long OwnerStockKey,
        long OwnerPlanKey
    )> CaptureOwnerLockKeysAsync()
    {
        var interceptor = new SuppressLockInterceptor();
        await using var db = CreateDummyDbContext(fixedNow, interceptor);
        await EquipmentWriteLocks.AcquireOwnerEquipmentLockAsync(
            db,
            ownerId,
            CancellationToken.None
        );
        await BrewSessionWriteLocks.AcquireOwnerSessionLockAsync(
            db,
            ownerId,
            CancellationToken.None
        );
        await InventoryWriteLocks.AcquireOwnerStockLockAsync(db, ownerId, CancellationToken.None);
        await BrewPlanWriteLocks.AcquireOwnerPlanLockAsync(db, ownerId, CancellationToken.None);
        Assert.Equal(4, interceptor.CapturedAdvisoryLockKeys.Count);
        return (
            interceptor.CapturedAdvisoryLockKeys[0],
            interceptor.CapturedAdvisoryLockKeys[1],
            interceptor.CapturedAdvisoryLockKeys[2],
            interceptor.CapturedAdvisoryLockKeys[3]
        );
    }

    private static BrewSessionPostBrewWriteRepository CreateRepo(
        PostBrewCapturingUnitOfWork uow,
        BrewBotDbContext db
    ) => new(uow, db, new NoOpAutoRecalculator(), new FixedTimeProvider(fixedNow));

    private static async Task<long> CaptureIdempotencyLockKeyAsync(string idempotencyKey)
    {
        var interceptor = new SuppressLockInterceptor();
        await using var db = CreateDummyDbContext(fixedNow, interceptor);
        await InventoryWriteLocks.AcquireIdempotencyLockAsync(
            db,
            ownerId,
            idempotencyKey,
            CancellationToken.None
        );
        return Assert.Single(interceptor.CapturedAdvisoryLockKeys);
    }
}
