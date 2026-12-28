using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewSessionPostBrewCancellationConfirmationTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaa11");
    private static readonly Guid otherOwnerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaa99");
    private static readonly Guid planId = Guid.Parse("77777777-7777-7777-7777-777777777711");
    private static readonly Guid revisionId = Guid.Parse("77777777-7777-7777-7777-777777777712");
    private static readonly Guid sessionId = Guid.Parse("88888888-8888-8888-8888-888888888811");
    private static readonly Guid otherSessionId = Guid.Parse(
        "88888888-8888-8888-8888-888888888899"
    );
    private static readonly Guid equipmentId = Guid.Parse("99999999-9999-9999-9999-999999999911");
    private static readonly Guid useId = Guid.Parse("66666666-6666-6666-6666-666666666611");
    private static readonly Guid planIngId = Guid.Parse("55555555-5555-5555-5555-555555555511");
    private static readonly Guid reservationId = Guid.Parse("44444444-4444-4444-4444-444444444411");
    private static readonly Guid usageId = Guid.Parse("33333333-3333-3333-3333-333333333311");
    private static readonly Guid usageRevId = Guid.Parse("33333333-3333-3333-3333-333333333312");
    private static readonly Guid messageId = Guid.Parse("22222222-2222-2222-2222-222222222211");
    private static readonly DateTimeOffset t0 = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset fixedNow = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);
    private static readonly string hashA = new('a', 64);
    private static readonly string hashB = new('b', 64);

    [Fact]
    public async Task CancelSessionAsync_direct_confirm_true_without_trusted_proof_is_rejected_without_writes()
    {
        var uow = new CancelConfirmationUnitOfWork();
        SeedActiveSessionAndReservation(uow);
        using var db = CreateDummyDbContext(fixedNow);
        var repo = new BrewSessionPostBrewWriteRepository(
            uow,
            db,
            new NoOpAutoRecalculator(),
            new MutableTimeProvider(fixedNow)
        );

        var res = await repo.CancelSessionAsync(
            ownerId,
            new PreparedCancelBrewSession(
                "k-direct-confirm",
                hashA,
                sessionId,
                1L,
                ConfirmCancellation: true,
                CancelledAt: fixedNow,
                Reason: "Direct confirm without proof",
                Notes: null
            )
        );

        Assert.False(res.IsSuccess);
        Assert.Equal(CommandFailureKind.PermissionDenied, res.Error!.Kind);
        Assert.Equal("ConfirmedPreviewHash", res.Error.Field);
        Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.Equal("Brewing", uow.Sessions[0].Status);
        Assert.Equal(1L, uow.Sessions[0].ConcurrencyVersion);
    }

    [Fact]
    public async Task CancelSessionAsync_valid_preview_confirm_with_message_and_callback_persists_evidence_and_replays_without_live_context()
    {
        var uow = new CancelConfirmationUnitOfWork();
        SeedActiveSessionAndReservation(uow);
        uow.Messages.Add(
            new ConversationMessageRow
            {
                Id = messageId,
                UserId = ownerId,
                BrewSessionId = sessionId,
                Role = "User",
                Kind = "Text",
                CreatedAt = fixedNow,
            }
        );

        var clock = new MutableTimeProvider(fixedNow);
        var ctx = new MutableConfirmationContext();
        using var db = CreateDummyDbContext(fixedNow);
        var repo = new BrewSessionPostBrewWriteRepository(
            uow,
            db,
            new NoOpAutoRecalculator(),
            clock,
            ctx
        );

        // Preview with implicit CancelledAt (null) must not track entities and must return 30m preview metadata.
        var preview = await repo.CancelSessionAsync(
            ownerId,
            new PreparedCancelBrewSession(
                "k-preview-msg",
                hashA,
                sessionId,
                1L,
                ConfirmCancellation: false,
                CancelledAt: null,
                Reason: "Stuck fermentation",
                Notes: "Confirmed by brewer"
            )
        );
        Assert.True(preview.IsSuccess);
        Assert.NotNull(preview.Value!.CancellationPreview);
        Assert.Equal(fixedNow, preview.Value.CancellationPreview!.IssuedAtUtc);
        Assert.Equal(fixedNow.AddMinutes(30), preview.Value.CancellationPreview.ExpiresAtUtc);
        Assert.Empty(db.ChangeTracker.Entries());

        // Advance clock by 5 minutes (still within 30m); implicit CancelledAt remains stable in digest!
        var confirmTime = fixedNow.AddMinutes(5);
        clock.UtcNow = confirmTime;
        var meta = preview.Value.CancellationPreview;
        ctx.Current = new BrewSessionCancellationConfirmation(
            ownerId,
            "BrewSessionCancel",
            "k-confirm-msg",
            sessionId,
            meta.PreviewHash,
            meta.IssuedAtUtc,
            meta.ExpiresAtUtc,
            confirmTime,
            SourceMessageId: messageId,
            CallbackDigest: null
        );

        var commitCmd = new PreparedCancelBrewSession(
            "k-confirm-msg",
            hashB,
            sessionId,
            1L,
            ConfirmCancellation: true,
            CancelledAt: null,
            Reason: "Stuck fermentation",
            Notes: "Confirmed by brewer",
            ConfirmedPreviewHash: meta.PreviewHash
        );
        var committed = await repo.CancelSessionAsync(ownerId, commitCmd);
        Assert.True(committed.IsSuccess, $"Unexpected error: {committed.Error}");
        Assert.True(committed.Value!.Cancelled);
        Assert.Null(committed.Value.CancellationPreview);
        Assert.Equal(1, uow.SaveChangesCallCount);

        var op = Assert.Single(uow.Operations);
        Assert.Equal(meta.PreviewHash, op.ConfirmedPreviewHash);
        Assert.Equal(confirmTime, op.ConfirmedAt);
        Assert.Equal(messageId, op.ConfirmationSourceMessageId);
        Assert.Null(op.ConfirmationCallbackDigest);

        // Same-key replay succeeds WITHOUT live confirmation context and even after expiry!
        ctx.Current = null;
        clock.UtcNow = fixedNow.AddHours(2);
        var replayed = await repo.CancelSessionAsync(ownerId, commitCmd);
        Assert.True(replayed.IsSuccess, $"Unexpected replay error: {replayed.Error}");
        Assert.True(replayed.Value!.WasReplayed);
        Assert.Null(replayed.Value.CancellationPreview);
        Assert.Equal(committed.Value.OperationId, replayed.Value.OperationId);
        Assert.Equal(1, uow.SaveChangesCallCount);
        Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });
    }

    [Fact]
    public async Task CancelSessionAsync_callback_digest_is_copied_and_legacy_v1_replay_works_without_context()
    {
        var uow = new CancelConfirmationUnitOfWork();
        SeedActiveSessionAndReservation(uow);
        var clock = new MutableTimeProvider(fixedNow);
        var ctx = new MutableConfirmationContext();
        using var db = CreateDummyDbContext(fixedNow);
        var repo = new BrewSessionPostBrewWriteRepository(
            uow,
            db,
            new NoOpAutoRecalculator(),
            clock,
            ctx
        );

        var preview = await repo.CancelSessionAsync(
            ownerId,
            new PreparedCancelBrewSession(
                "k-prev-cb",
                hashA,
                sessionId,
                1L,
                ConfirmCancellation: false,
                CancelledAt: fixedNow,
                Reason: "Callback confirm",
                Notes: null
            )
        );
        var meta = preview.Value!.CancellationPreview!;
        var callerDigest = Enumerable.Repeat((byte)0x7A, 32).ToArray();
        ctx.Current = new BrewSessionCancellationConfirmation(
            ownerId,
            "BrewSessionCancel",
            "k-conf-cb",
            sessionId,
            meta.PreviewHash,
            meta.IssuedAtUtc,
            meta.ExpiresAtUtc,
            fixedNow,
            SourceMessageId: null,
            CallbackDigest: callerDigest
        );
        var committed = await repo.CancelSessionAsync(
            ownerId,
            new PreparedCancelBrewSession(
                "k-conf-cb",
                hashB,
                sessionId,
                1L,
                ConfirmCancellation: true,
                CancelledAt: fixedNow,
                Reason: "Callback confirm",
                Notes: null,
                ConfirmedPreviewHash: meta.PreviewHash
            )
        );
        Assert.True(committed.IsSuccess);
        callerDigest[0] = 0x00; // Mutate caller buffer after call -> persisted copy must be unaffected.
        Assert.Equal((byte)0x7A, uow.Operations[0].ConfirmationCallbackDigest![0]);

        // Legacy v1 committed replay (ConfirmedPreviewHash == null, no live context) still succeeds.
        ctx.Current = null;
        var legacyOpId = Guid.NewGuid();
        var legacyEv = new BrewSessionEventSummary(
            Guid.NewGuid(),
            legacyOpId,
            "SessionCancelled",
            fixedNow,
            "Brew session cancelled.",
            null,
            fixedNow
        );
        var legacyResult = new CancelBrewSessionResult(
            Cancelled: true,
            RequiresUsageReviewConfirmation: false,
            legacyOpId,
            sessionId,
            planId,
            "Brewing",
            "Cancelled",
            2L,
            "Cancelled",
            3L,
            fixedNow,
            [],
            [],
            [],
            [],
            legacyEv,
            fixedNow,
            WasReplayed: false
        );
        uow.Operations.Add(
            new DomainOperationRow
            {
                Id = legacyOpId,
                UserId = ownerId,
                Kind = "BrewSessionCancel",
                IdempotencyKey = "k-legacy-v1",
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
                OperationId = legacyOpId,
                EntityKind = "BrewSession",
                EntityId = sessionId,
                Action = "BrewSessionCancelled",
                Details = BrewSessionPostBrewAuditSnapshots.CreateCancelSessionAudit(legacyResult),
                CreatedAt = fixedNow,
            }
        );

        var legacyReplay = await repo.CancelSessionAsync(
            ownerId,
            new PreparedCancelBrewSession(
                "k-legacy-v1",
                hashA,
                sessionId,
                1L,
                ConfirmCancellation: true,
                CancelledAt: fixedNow,
                Reason: null,
                Notes: null,
                ConfirmedPreviewHash: null
            )
        );
        Assert.True(legacyReplay.IsSuccess, $"Legacy replay failed: {legacyReplay.Error}");
        Assert.True(legacyReplay.Value!.WasReplayed);
        Assert.Null(legacyReplay.Value.CancellationPreview);
        Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });
    }

    [Theory]
    [InlineData("hash-alone-no-context", CommandFailureKind.PermissionDenied)]
    [InlineData("wrong-owner", CommandFailureKind.PermissionDenied)]
    [InlineData("no-source", CommandFailureKind.PermissionDenied)]
    [InlineData("both-sources", CommandFailureKind.PermissionDenied)]
    [InlineData("foreign-message", CommandFailureKind.PermissionDenied)]
    [InlineData("assistant-message", CommandFailureKind.PermissionDenied)]
    [InlineData("wrong-session-message", CommandFailureKind.PermissionDenied)]
    [InlineData("short-digest", CommandFailureKind.PermissionDenied)]
    [InlineData("wrong-op-kind", CommandFailureKind.Conflict)]
    [InlineData("wrong-commit-key", CommandFailureKind.Conflict)]
    [InlineData("wrong-session-id", CommandFailureKind.Conflict)]
    [InlineData("wrong-preview-hash", CommandFailureKind.Conflict)]
    [InlineData("expired", CommandFailureKind.Conflict)]
    [InlineData("future-confirmed-at", CommandFailureKind.Conflict)]
    public async Task CancelSessionAsync_rejects_untrusted_or_invalid_confirmation_without_writes(
        string scenario,
        CommandFailureKind expectedKind
    )
    {
        var uow = new CancelConfirmationUnitOfWork();
        SeedActiveSessionAndReservation(uow);
        uow.Messages.Add(
            new ConversationMessageRow
            {
                Id = messageId,
                UserId = scenario == "foreign-message" ? otherOwnerId : ownerId,
                BrewSessionId = scenario == "wrong-session-message" ? otherSessionId : sessionId,
                Role = scenario == "assistant-message" ? "Assistant" : "User",
                Kind = "Text",
                CreatedAt = fixedNow,
            }
        );

        var clock = new MutableTimeProvider(fixedNow);
        var ctx = new MutableConfirmationContext();
        using var db = CreateDummyDbContext(fixedNow);
        var repo = new BrewSessionPostBrewWriteRepository(
            uow,
            db,
            new NoOpAutoRecalculator(),
            clock,
            ctx
        );

        var preview = await repo.CancelSessionAsync(
            ownerId,
            new PreparedCancelBrewSession(
                "k-prev",
                hashA,
                sessionId,
                1L,
                ConfirmCancellation: false,
                CancelledAt: fixedNow,
                Reason: "Test",
                Notes: null
            )
        );
        var meta = preview.Value!.CancellationPreview!;
        var validDigest = Enumerable.Repeat((byte)0x33, 32).ToArray();

        if (scenario == "expired")
        {
            clock.UtcNow = meta.ExpiresAtUtc;
        }

        ctx.Current = scenario switch
        {
            "hash-alone-no-context" => null,
            "wrong-owner" => new BrewSessionCancellationConfirmation(
                otherOwnerId,
                "BrewSessionCancel",
                "k-conf",
                sessionId,
                meta.PreviewHash,
                meta.IssuedAtUtc,
                meta.ExpiresAtUtc,
                fixedNow,
                null,
                validDigest
            ),
            "no-source" => new BrewSessionCancellationConfirmation(
                ownerId,
                "BrewSessionCancel",
                "k-conf",
                sessionId,
                meta.PreviewHash,
                meta.IssuedAtUtc,
                meta.ExpiresAtUtc,
                fixedNow,
                null,
                null
            ),
            "both-sources" => new BrewSessionCancellationConfirmation(
                ownerId,
                "BrewSessionCancel",
                "k-conf",
                sessionId,
                meta.PreviewHash,
                meta.IssuedAtUtc,
                meta.ExpiresAtUtc,
                fixedNow,
                messageId,
                validDigest
            ),
            "foreign-message" or "assistant-message" or "wrong-session-message" =>
                new BrewSessionCancellationConfirmation(
                    ownerId,
                    "BrewSessionCancel",
                    "k-conf",
                    sessionId,
                    meta.PreviewHash,
                    meta.IssuedAtUtc,
                    meta.ExpiresAtUtc,
                    fixedNow,
                    messageId,
                    null
                ),
            "short-digest" => new BrewSessionCancellationConfirmation(
                ownerId,
                "BrewSessionCancel",
                "k-conf",
                sessionId,
                meta.PreviewHash,
                meta.IssuedAtUtc,
                meta.ExpiresAtUtc,
                fixedNow,
                null,
                new byte[16]
            ),
            "wrong-op-kind" => new BrewSessionCancellationConfirmation(
                ownerId,
                "BrewSessionComplete",
                "k-conf",
                sessionId,
                meta.PreviewHash,
                meta.IssuedAtUtc,
                meta.ExpiresAtUtc,
                fixedNow,
                null,
                validDigest
            ),
            "wrong-commit-key" => new BrewSessionCancellationConfirmation(
                ownerId,
                "BrewSessionCancel",
                "k-other-key",
                sessionId,
                meta.PreviewHash,
                meta.IssuedAtUtc,
                meta.ExpiresAtUtc,
                fixedNow,
                null,
                validDigest
            ),
            "wrong-session-id" => new BrewSessionCancellationConfirmation(
                ownerId,
                "BrewSessionCancel",
                "k-conf",
                otherSessionId,
                meta.PreviewHash,
                meta.IssuedAtUtc,
                meta.ExpiresAtUtc,
                fixedNow,
                null,
                validDigest
            ),
            "wrong-preview-hash" => new BrewSessionCancellationConfirmation(
                ownerId,
                "BrewSessionCancel",
                "k-conf",
                sessionId,
                new string('f', 64),
                meta.IssuedAtUtc,
                meta.ExpiresAtUtc,
                fixedNow,
                null,
                validDigest
            ),
            "future-confirmed-at" => new BrewSessionCancellationConfirmation(
                ownerId,
                "BrewSessionCancel",
                "k-conf",
                sessionId,
                meta.PreviewHash,
                meta.IssuedAtUtc,
                meta.ExpiresAtUtc,
                fixedNow.AddSeconds(5),
                null,
                validDigest
            ),
            _ => new BrewSessionCancellationConfirmation(
                ownerId,
                "BrewSessionCancel",
                "k-conf",
                sessionId,
                meta.PreviewHash,
                meta.IssuedAtUtc,
                meta.ExpiresAtUtc,
                fixedNow,
                null,
                validDigest
            ),
        };

        var confirm = await repo.CancelSessionAsync(
            ownerId,
            new PreparedCancelBrewSession(
                "k-conf",
                hashB,
                sessionId,
                1L,
                ConfirmCancellation: true,
                CancelledAt: fixedNow,
                Reason: "Test",
                Notes: null,
                ConfirmedPreviewHash: meta.PreviewHash
            )
        );

        Assert.False(confirm.IsSuccess);
        Assert.Equal(expectedKind, confirm.Error!.Kind);
        Assert.Equal("ConfirmedPreviewHash", confirm.Error.Field);
        Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.Equal("Brewing", uow.Sessions[0].Status);
    }

    [Theory]
    [InlineData("reservation-drift")]
    [InlineData("usage-revision-drift")]
    [InlineData("equipment-use-drift")]
    [InlineData("reason-drift")]
    public async Task CancelSessionAsync_rejects_when_displayed_consequences_drift_after_preview(
        string driftKind
    )
    {
        var uow = new CancelConfirmationUnitOfWork();
        SeedActiveSessionAndReservation(uow);
        uow.Equipment.Add(
            new EquipmentRow
            {
                Id = equipmentId,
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

        var clock = new MutableTimeProvider(fixedNow);
        var ctx = new MutableConfirmationContext();
        using var db = CreateDummyDbContext(fixedNow);
        var repo = new BrewSessionPostBrewWriteRepository(
            uow,
            db,
            new NoOpAutoRecalculator(),
            clock,
            ctx
        );

        var preview = await repo.CancelSessionAsync(
            ownerId,
            new PreparedCancelBrewSession(
                "k-preview-drift",
                hashA,
                sessionId,
                1L,
                ConfirmCancellation: false,
                CancelledAt: null,
                Reason: "Stuck fermentation",
                Notes: null
            )
        );
        Assert.True(preview.IsSuccess);
        var meta = preview.Value!.CancellationPreview!;

        // Mutate underlying facts WITHOUT changing session.ConcurrencyVersion (still 1L).
        switch (driftKind)
        {
            case "reservation-drift":
                uow.Reservations[0].ReservedAmount = 50m;
                uow.Reservations[0].ConcurrencyVersion = 2L;
                break;
            case "usage-revision-drift":
                uow.Usages.Add(
                    new BrewIngredientUsageRow
                    {
                        Id = usageId,
                        UserId = ownerId,
                        BrewSessionId = sessionId,
                        BrewPlanId = planId,
                        PlanRevisionId = revisionId,
                        StockMode = "Tracked",
                        CurrentRevisionId = usageRevId,
                        CreatedAt = t0,
                        UpdatedAt = t0,
                        ConcurrencyVersion = 1L,
                    }
                );
                uow.UsageRevisions.Add(
                    new BrewUsageRevisionRow
                    {
                        Id = usageRevId,
                        UserId = ownerId,
                        UsageId = usageId,
                        BrewSessionId = sessionId,
                        RevisionNumber = 1,
                        OperationId = Guid.NewGuid(),
                        OriginalName = "Cascade",
                        Amount = 50m,
                        Unit = "g",
                        IsVoid = false,
                        CreatedAt = t0,
                    }
                );
                break;
            case "equipment-use-drift":
                uow.EquipmentUses.Add(
                    new BrewEquipmentUseRow
                    {
                        Id = useId,
                        UserId = ownerId,
                        BrewSessionId = sessionId,
                        BrewPlanId = planId,
                        PlanRevisionId = revisionId,
                        EquipmentId = equipmentId,
                        Role = "Fermenter",
                        NameSnapshot = "Primary #1",
                        CapacityMl = 25000m,
                        StartedAt = t0,
                        CreatedAt = t0,
                        UpdatedAt = t0,
                        ConcurrencyVersion = 1L,
                    }
                );
                break;
        }

        ctx.Current = new BrewSessionCancellationConfirmation(
            ownerId,
            "BrewSessionCancel",
            "k-confirm-drift",
            sessionId,
            meta.PreviewHash,
            meta.IssuedAtUtc,
            meta.ExpiresAtUtc,
            fixedNow,
            SourceMessageId: null,
            CallbackDigest: Enumerable.Repeat((byte)0x44, 32).ToArray()
        );

        var confirm = await repo.CancelSessionAsync(
            ownerId,
            new PreparedCancelBrewSession(
                "k-confirm-drift",
                hashB,
                sessionId,
                1L,
                ConfirmCancellation: true,
                CancelledAt: null,
                Reason: driftKind == "reason-drift" ? "Changed reason" : "Stuck fermentation",
                Notes: null,
                ConfirmedPreviewHash: meta.PreviewHash
            )
        );

        Assert.False(confirm.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, confirm.Error!.Kind);
        Assert.Equal("ConfirmedPreviewHash", confirm.Error.Field);
        Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.Equal("Brewing", uow.Sessions[0].Status);
    }

    [Fact]
    public async Task CancelSessionAsync_rolls_back_without_clean_rollback_when_confirmation_expires_during_save()
    {
        var clock = new MutableTimeProvider(fixedNow);
        var uow = new CancelConfirmationUnitOfWork
        {
            OnSaveChanges = () => clock.UtcNow = fixedNow.AddMinutes(30),
        };
        SeedActiveSessionAndReservation(uow);
        var ctx = new MutableConfirmationContext();
        using var db = CreateDummyDbContext(fixedNow);
        var repo = new BrewSessionPostBrewWriteRepository(
            uow,
            db,
            new NoOpAutoRecalculator(),
            clock,
            ctx
        );

        var preview = await repo.CancelSessionAsync(
            ownerId,
            new PreparedCancelBrewSession(
                "k-prev-exp-save",
                hashA,
                sessionId,
                1L,
                ConfirmCancellation: false,
                CancelledAt: fixedNow,
                Reason: "Expiring during save",
                Notes: null
            )
        );
        var meta = preview.Value!.CancellationPreview!;
        ctx.Current = new BrewSessionCancellationConfirmation(
            ownerId,
            "BrewSessionCancel",
            "k-conf-exp-save",
            sessionId,
            meta.PreviewHash,
            meta.IssuedAtUtc,
            meta.ExpiresAtUtc,
            fixedNow,
            SourceMessageId: null,
            CallbackDigest: Enumerable.Repeat((byte)0x88, 32).ToArray()
        );

        var confirm = await repo.CancelSessionAsync(
            ownerId,
            new PreparedCancelBrewSession(
                "k-conf-exp-save",
                hashB,
                sessionId,
                1L,
                ConfirmCancellation: true,
                CancelledAt: fixedNow,
                Reason: "Expiring during save",
                Notes: null,
                ConfirmedPreviewHash: meta.PreviewHash
            )
        );

        Assert.False(confirm.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, confirm.Error!.Kind);
        Assert.Equal("ConfirmedPreviewHash", confirm.Error.Field);
        Assert.Equal(1, uow.SaveChangesCallCount);
        Assert.False(uow.LastTransaction!.Committed);
        Assert.False(uow.LastTransaction.RolledBackCleanly);
        Assert.True(uow.LastTransaction.Disposed);
    }

    [Fact]
    public async Task CancelSessionAsync_rejects_stale_tracked_reservation_without_writes()
    {
        var uow = new CancelConfirmationUnitOfWork();
        SeedActiveSessionAndReservation(uow);
        var staleTrackedReservation = uow.Reservations[0];
        var freshReservation = new InventoryReservationRow
        {
            Id = reservationId,
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = revisionId,
            PlanIngredientId = planIngId,
            RequiredAmount = 5000m,
            RequiredUnit = "g",
            FulfilledAmount = 4800m,
            ReservedAmount = 50m,
            Status = "Active",
            CreatedAt = t0,
            UpdatedAt = t0,
            ConcurrencyVersion = 2L,
        };
        uow.FreshReservationsOverride = [freshReservation];

        var clock = new MutableTimeProvider(fixedNow);
        var ctx = new MutableConfirmationContext();
        using var db = CreateDummyDbContext(fixedNow);
        db.Attach(staleTrackedReservation);

        var repo = new BrewSessionPostBrewWriteRepository(
            uow,
            db,
            new NoOpAutoRecalculator(),
            clock,
            ctx
        );

        var preview = await repo.CancelSessionAsync(
            ownerId,
            new PreparedCancelBrewSession(
                "k-prev-stale",
                hashA,
                sessionId,
                1L,
                ConfirmCancellation: false,
                CancelledAt: fixedNow,
                Reason: "Stale check",
                Notes: null
            )
        );
        var meta = preview.Value!.CancellationPreview!;
        ctx.Current = new BrewSessionCancellationConfirmation(
            ownerId,
            "BrewSessionCancel",
            "k-conf-stale",
            sessionId,
            meta.PreviewHash,
            meta.IssuedAtUtc,
            meta.ExpiresAtUtc,
            fixedNow,
            SourceMessageId: null,
            CallbackDigest: Enumerable.Repeat((byte)0x99, 32).ToArray()
        );

        var confirm = await repo.CancelSessionAsync(
            ownerId,
            new PreparedCancelBrewSession(
                "k-conf-stale",
                hashB,
                sessionId,
                1L,
                ConfirmCancellation: true,
                CancelledAt: fixedNow,
                Reason: "Stale check",
                Notes: null,
                ConfirmedPreviewHash: meta.PreviewHash
            )
        );

        Assert.False(confirm.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, confirm.Error!.Kind);
        Assert.Equal("ConfirmedPreviewHash", confirm.Error.Field);
        Assert.True(uow.LastTransaction is { RolledBackCleanly: true, Committed: false });
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.Equal("Brewing", uow.Sessions[0].Status);
    }

    [Fact]
    public async Task CancelSessionAsync_with_real_EfUnitOfWork_aborts_before_provider_commit_when_clock_expires_during_implicit_final_flush()
    {
        var clock = new MutableTimeProvider(fixedNow);
        var session = new CancelEfUnitOfWorkSession();
        SeedSessionData(session);
        var ctx = new MutableConfirmationContext();
        using var db = CreateDummyDbContext(fixedNow);

        var previewUow = new EfUnitOfWork(session, clock);
        var previewRepo = new BrewSessionPostBrewWriteRepository(
            previewUow,
            db,
            new NoOpAutoRecalculator(),
            clock,
            ctx
        );
        var preview = await previewRepo.CancelSessionAsync(
            ownerId,
            new PreparedCancelBrewSession(
                "k-prev-ef-flush",
                hashA,
                sessionId,
                1L,
                ConfirmCancellation: false,
                CancelledAt: fixedNow,
                Reason: "EF implicit flush expiry",
                Notes: null
            )
        );
        Assert.True(preview.IsSuccess);
        var meta = preview.Value!.CancellationPreview!;

        // Advance clock to exact expiry ONLY during the 2nd flush (the implicit final flush inside EfUnitOfWork commit).
        session.ResetCounters();
        session.OnFlush = flushNum =>
        {
            if (flushNum == 2)
            {
                clock.UtcNow = meta.ExpiresAtUtc;
            }
        };

        var confirmUow = new EfUnitOfWork(session, clock);
        ctx.Current = new BrewSessionCancellationConfirmation(
            ownerId,
            "BrewSessionCancel",
            "k-conf-ef-flush",
            sessionId,
            meta.PreviewHash,
            meta.IssuedAtUtc,
            meta.ExpiresAtUtc,
            fixedNow,
            SourceMessageId: null,
            CallbackDigest: Enumerable.Repeat((byte)0x77, 32).ToArray()
        );
        var confirmRepo = new BrewSessionPostBrewWriteRepository(
            confirmUow,
            db,
            new NoOpAutoRecalculator(),
            clock,
            ctx
        );

        var confirm = await confirmRepo.CancelSessionAsync(
            ownerId,
            new PreparedCancelBrewSession(
                "k-conf-ef-flush",
                hashB,
                sessionId,
                1L,
                ConfirmCancellation: true,
                CancelledAt: fixedNow,
                Reason: "EF implicit flush expiry",
                Notes: null,
                ConfirmedPreviewHash: meta.PreviewHash
            )
        );

        Assert.False(confirm.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, confirm.Error!.Kind);
        Assert.Equal("ConfirmedPreviewHash", confirm.Error.Field);
        Assert.Equal(2, session.FlushCount);
        Assert.Equal(0, session.CommitCount);
        Assert.Equal(1, session.RollbackCount);
        Assert.Equal(1, session.DisposeTransactionCount);
        await Assert.ThrowsAsync<InvalidOperationException>(() => confirmUow.SaveChangesAsync());
    }

    private static void SeedSessionData(CancelEfUnitOfWorkSession session)
    {
        session.Plans.Add(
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
        session.Sessions.Add(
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
        session.Reservations.Add(
            new InventoryReservationRow
            {
                Id = reservationId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                PlanIngredientId = planIngId,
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
    }

    private sealed class CancelEfUnitOfWorkSession : IUnitOfWorkSession
    {
        public List<DomainOperationRow> Operations { get; } = [];
        public List<DomainAuditRow> Audits { get; } = [];
        public List<BrewPlanRow> Plans { get; } = [];
        public List<BrewSessionRow> Sessions { get; } = [];
        public List<EquipmentRow> Equipment { get; } = [];
        public List<BrewEquipmentUseRow> EquipmentUses { get; } = [];
        public List<BrewEventRow> Events { get; } = [];
        public List<BrewIngredientUsageRow> Usages { get; } = [];
        public List<BrewUsageRevisionRow> UsageRevisions { get; } = [];
        public List<InventoryReservationRow> Reservations { get; } = [];
        public List<ReservationEventRow> ReservationEvents { get; } = [];
        public List<ConversationMessageRow> Messages { get; } = [];

        public Action<int>? OnFlush { get; set; }
        public int FlushCount { get; private set; }
        public int CommitCount { get; private set; }
        public int RollbackCount { get; private set; }
        public int DisposeTransactionCount { get; private set; }
        public bool HasQueryFault => false;
        public bool HasPendingChanges => false;

        public void ResetCounters()
        {
            this.FlushCount = 0;
            this.CommitCount = 0;
            this.RollbackCount = 0;
            this.DisposeTransactionCount = 0;
        }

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
                var t when t == typeof(EquipmentRow) => this.Equipment,
                var t when t == typeof(BrewEquipmentUseRow) => this.EquipmentUses,
                var t when t == typeof(BrewEventRow) => this.Events,
                var t when t == typeof(BrewIngredientUsageRow) => this.Usages,
                var t when t == typeof(BrewUsageRevisionRow) => this.UsageRevisions,
                var t when t == typeof(InventoryReservationRow) => this.Reservations,
                var t when t == typeof(ReservationEventRow) => this.ReservationEvents,
                var t when t == typeof(ConversationMessageRow) => this.Messages,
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
                case BrewEventRow ev:
                    this.Events.Add(ev);
                    break;
                case ReservationEventRow resEv:
                    this.ReservationEvents.Add(resEv);
                    break;
            }
        }

        public void AddRange<TEntity>(IReadOnlyCollection<TEntity> entities)
            where TEntity : class
        {
            foreach (var e in entities)
            {
                this.Add(e);
            }
        }

        public void Remove<TEntity>(TEntity entity)
            where TEntity : class { }

        public void RemoveRange<TEntity>(IReadOnlyCollection<TEntity> entities)
            where TEntity : class { }

        public Task BeginAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task FlushAsync(CancellationToken cancellationToken)
        {
            this.FlushCount++;
            this.OnFlush?.Invoke(this.FlushCount);
            return Task.CompletedTask;
        }

        public Task CommitAsync(CancellationToken cancellationToken)
        {
            this.CommitCount++;
            return Task.CompletedTask;
        }

        public Task RollbackAsync(CancellationToken cancellationToken)
        {
            this.RollbackCount++;
            return Task.CompletedTask;
        }

        public Task DisposeTransactionAsync(CancellationToken cancellationToken)
        {
            this.DisposeTransactionCount++;
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private static void SeedActiveSessionAndReservation(CancelConfirmationUnitOfWork uow)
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
        uow.Reservations.Add(
            new InventoryReservationRow
            {
                Id = reservationId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = revisionId,
                PlanIngredientId = planIngId,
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
    }

    private sealed class MutableConfirmationContext : IBrewSessionCancellationConfirmationContext
    {
        public BrewSessionCancellationConfirmation? Current { get; set; }
    }

    private sealed class MutableTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public DateTimeOffset UtcNow { get; set; } = utcNow;

        public override DateTimeOffset GetUtcNow() => this.UtcNow;
    }

    private sealed class CancelConfirmationUnitOfWork : IUnitOfWork
    {
        public List<DomainOperationRow> Operations { get; } = [];
        public List<DomainAuditRow> Audits { get; } = [];
        public List<BrewPlanRow> Plans { get; } = [];
        public List<BrewSessionRow> Sessions { get; } = [];
        public List<EquipmentRow> Equipment { get; } = [];
        public List<BrewEquipmentUseRow> EquipmentUses { get; } = [];
        public List<BrewEventRow> Events { get; } = [];
        public List<BrewIngredientUsageRow> Usages { get; } = [];
        public List<BrewUsageRevisionRow> UsageRevisions { get; } = [];
        public List<InventoryReservationRow> Reservations { get; } = [];
        public List<InventoryReservationRow>? FreshReservationsOverride { get; set; }
        public List<ReservationEventRow> ReservationEvents { get; } = [];
        public List<ConversationMessageRow> Messages { get; } = [];

        public Action? OnSaveChanges { get; set; }
        public CapturingTransaction? LastTransaction { get; private set; }
        public int SaveChangesCallCount { get; private set; }
        private int reservationTableReadCount;

        public IRepository<T> GetRepository<T>()
            where T : class => throw new NotSupportedException();

        public IQueryable<TEntity> GetTable<TEntity>()
            where TEntity : class
        {
            if (
                typeof(TEntity) == typeof(InventoryReservationRow)
                && this.FreshReservationsOverride is not null
            )
            {
                this.reservationTableReadCount++;
                // Read 1: preview (stale), Read 2: confirm tracking load (stale), Read 3: stale verification AsNoTracking (fresh).
                var source =
                    this.reservationTableReadCount >= 3
                        ? this.FreshReservationsOverride
                        : this.Reservations;
                return new TestAsyncEnumerable<TEntity>((IEnumerable<TEntity>)source);
            }

            object table = typeof(TEntity) switch
            {
                var t when t == typeof(DomainOperationRow) => this.Operations,
                var t when t == typeof(DomainAuditRow) => this.Audits,
                var t when t == typeof(BrewPlanRow) => this.Plans,
                var t when t == typeof(BrewSessionRow) => this.Sessions,
                var t when t == typeof(EquipmentRow) => this.Equipment,
                var t when t == typeof(BrewEquipmentUseRow) => this.EquipmentUses,
                var t when t == typeof(BrewEventRow) => this.Events,
                var t when t == typeof(BrewIngredientUsageRow) => this.Usages,
                var t when t == typeof(BrewUsageRevisionRow) => this.UsageRevisions,
                var t when t == typeof(InventoryReservationRow) => this.Reservations,
                var t when t == typeof(ReservationEventRow) => this.ReservationEvents,
                var t when t == typeof(ConversationMessageRow) => this.Messages,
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
            this.OnSaveChanges?.Invoke();
            return Task.FromResult(1);
        }

        Task IUnitOfWork.SaveChangesAsync(CancellationToken cancellationToken)
        {
            this.SaveChangesCallCount++;
            this.OnSaveChanges?.Invoke();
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
        public bool Disposed { get; private set; }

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

        public ValueTask DisposeAsync()
        {
            this.Disposed = true;
            return ValueTask.CompletedTask;
        }
    }

    private static BrewBotDbContext CreateDummyDbContext(DateTimeOffset now)
    {
        var conn = new SuppressDbConnection();
        var builder = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(conn)
            .AddInterceptors(new SuppressLockInterceptor());
        return OfflineAdvisoryLockTestFixture.AttachOfflineTransaction(
            new BrewBotDbContext(builder.Options, new MutableTimeProvider(now))
        );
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
}
