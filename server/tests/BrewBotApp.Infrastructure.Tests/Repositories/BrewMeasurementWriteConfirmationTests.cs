using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Repositories;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewMeasurementWriteConfirmationTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid otherOwnerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2");
    private static readonly Guid sessionId = Guid.Parse("88888888-8888-8888-8888-888888888801");
    private static readonly Guid otherSessionId = Guid.Parse(
        "88888888-8888-8888-8888-888888888802"
    );
    private static readonly DateTimeOffset baseNow = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly observedDate = new(2026, 12, 13);

    [Fact]
    public async Task ReviseAsync_selected_OG_with_preview_hash_but_without_trusted_confirmation_context_fails_closed_with_PermissionDenied()
    {
        var (uow, repo, _, mId, r1Id, revObs) = await SeedSelectedOgAsync();

        var preview = await repo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "conf-rev-1",
                sessionId,
                5,
                mId,
                r1Id,
                revObs
            )
        );
        Assert.True(preview.IsSuccess);
        Assert.False(preview.Value!.Committed);
        var previewHash = preview.Value.Preview!.PreviewHash;

        // Sending client previewHash WITHOUT trusted confirmation evidence must return PermissionDenied with 0 writes
        var unverifiedConfirm = await repo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "conf-rev-1",
                sessionId,
                5,
                mId,
                r1Id,
                revObs,
                previewHash
            )
        );

        Assert.False(unverifiedConfirm.IsSuccess);
        Assert.Equal(CommandFailureKind.PermissionDenied, unverifiedConfirm.Error?.Kind);
        Assert.Single(uow.Revisions);
        Assert.Single(uow.Operations);
    }

    [Theory]
    [InlineData("Text", true)]
    [InlineData("VoiceTranscript", false)]
    public async Task ReviseAsync_accepts_source_message_evidence_persists_operation_fields_and_redacts_evidence_from_json_audit(
        string messageKind,
        bool bindSessionOnMessage
    )
    {
        var confirmationContext = new TestBrewMeasurementConfirmationContext();
        var clock = new AdjustableTimeProvider(baseNow);
        var (uow, repo, _, mId, r1Id, revObs) = await SeedSelectedOgAsync(
            confirmationContext,
            clock
        );

        var messageId = Guid.NewGuid();
        uow.Messages.Add(
            new ConversationMessageRow
            {
                Id = messageId,
                UserId = ownerId,
                ConversationId = Guid.NewGuid(),
                Role = "User",
                Kind = messageKind,
                Text = "Confirm OG revision",
                BrewSessionId = bindSessionOnMessage ? sessionId : null,
                CreatedAt = baseNow,
            }
        );

        var preview = await repo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "conf-msg-1",
                sessionId,
                5,
                mId,
                r1Id,
                revObs
            )
        );
        Assert.True(preview.IsSuccess);
        var p = preview.Value!.Preview!;
        Assert.Equal(baseNow, p.IssuedAtUtc);
        Assert.Equal(baseNow.AddMinutes(30), p.ExpiresAtUtc);

        // Confirm at 29:59.999999 after issue -> still valid
        var confirmTime = baseNow.AddMinutes(30).AddMicroseconds(-1);
        clock.UtcNow = confirmTime;
        confirmationContext.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementRevise",
            "conf-msg-1",
            sessionId,
            mId,
            p.PreviewHash,
            p.IssuedAtUtc,
            p.ExpiresAtUtc,
            confirmTime,
            SourceMessageId: messageId,
            CallbackDigest: null
        );

        var confirmed = await repo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "conf-msg-1",
                sessionId,
                5,
                mId,
                r1Id,
                revObs,
                p.PreviewHash
            )
        );
        Assert.True(confirmed.IsSuccess, $"Unexpected error: {confirmed.Error}");
        Assert.True(confirmed.Value!.Committed);
        Assert.Equal(2, confirmed.Value.RevisionNumber);

        var op = uow.Operations[^1];
        Assert.Equal(confirmTime, op.ConfirmedAt);
        Assert.Equal(p.PreviewHash, op.ConfirmedPreviewHash);
        Assert.Equal(messageId, op.ConfirmationSourceMessageId);
        Assert.Null(op.ConfirmationCallbackDigest);

        var auditText = uow
            .Audits.Single(a =>
                a.OperationId == confirmed.Value!.OperationId && a.EntityKind == "BrewMeasurement"
            )
            .Details!.RootElement.GetRawText();
        Assert.DoesNotContain(
            messageId.ToString("D"),
            auditText,
            StringComparison.OrdinalIgnoreCase
        );
        Assert.DoesNotContain("callbackDigest", auditText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("sourceMessageId", auditText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ReviseAsync_accepts_32_byte_callback_digest_copies_array_and_replays_after_expiry_while_revoking_write_access_blocks_replay()
    {
        var confirmationContext = new TestBrewMeasurementConfirmationContext();
        var clock = new AdjustableTimeProvider(baseNow);
        var (uow, repo, _, mId, r1Id, revObs) = await SeedSelectedOgAsync(
            confirmationContext,
            clock
        );

        var preview = await repo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "conf-cb-1",
                sessionId,
                5,
                mId,
                r1Id,
                revObs
            )
        );
        var p = preview.Value!.Preview!;

        var digest = Enumerable.Range(1, 32).Select(i => (byte)i).ToArray();
        var originalDigestCopy = digest.ToArray();
        confirmationContext.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementRevise",
            "conf-cb-1",
            sessionId,
            mId,
            p.PreviewHash,
            p.IssuedAtUtc,
            p.ExpiresAtUtc,
            baseNow.AddMinutes(5),
            SourceMessageId: null,
            CallbackDigest: digest
        );
        clock.UtcNow = baseNow.AddMinutes(5);

        var confirmCmd = BrewMeasurementWriteRepositoryTests.PrepareRevise(
            "conf-cb-1",
            sessionId,
            5,
            mId,
            r1Id,
            revObs,
            p.PreviewHash
        );
        var confirmed = await repo.ReviseAsync(ownerId, confirmCmd);
        Assert.True(confirmed.IsSuccess, $"Unexpected error: {confirmed.Error}");

        // Mutate caller's array to verify defensive copy
        digest[0] = 0xFF;
        var op = uow.Operations[^1];
        Assert.Equal(originalDigestCopy, op.ConfirmationCallbackDigest);
        Assert.Null(op.ConfirmationSourceMessageId);
        Assert.Equal(baseNow.AddMinutes(5), op.ConfirmedAt);
        Assert.Equal(p.PreviewHash, op.ConfirmedPreviewHash);

        var auditText = uow
            .Audits.Single(a =>
                a.OperationId == confirmed.Value!.OperationId && a.EntityKind == "BrewMeasurement"
            )
            .Details!.RootElement.GetRawText();
        Assert.DoesNotContain(
            Convert.ToHexStringLower(originalDigestCopy),
            auditText,
            StringComparison.OrdinalIgnoreCase
        );

        // Advance clock past expiry (+2 hours) and clear confirmation context -> replay still succeeds without modifying operation evidence
        clock.UtcNow = baseNow.AddHours(2);
        confirmationContext.Current = null;
        var replay = await repo.ReviseAsync(ownerId, confirmCmd);
        Assert.True(replay.IsSuccess, $"Unexpected error: {replay.Error}");
        Assert.True(replay.Value!.WasReplayed);
        Assert.Equal(confirmed.Value!.RevisionId, replay.Value.RevisionId);
        Assert.Equal(originalDigestCopy, uow.Operations[^1].ConfirmationCallbackDigest);
        Assert.Equal(baseNow.AddMinutes(5), uow.Operations[^1].ConfirmedAt);

        // Revoking write permission before replay blocks with PermissionDenied via Application command service
        var deniedCommands = new BrewMeasurementCommands(
            new StaticCommandAccessService(
                Guid.Empty,
                new CommandError(CommandFailureKind.PermissionDenied, null)
            ),
            repo
        );
        var deniedReplay = await deniedCommands.ReviseAsync(confirmCmd.Command);
        Assert.False(deniedReplay.IsSuccess);
        Assert.Equal(CommandFailureKind.PermissionDenied, deniedReplay.Error?.Kind);
    }

    [Fact]
    public async Task ReviseAsync_rejects_invalid_evidence_wrong_subject_wrong_target_and_timing_boundaries_with_exact_error_kinds()
    {
        var confirmationContext = new TestBrewMeasurementConfirmationContext();
        var clock = new AdjustableTimeProvider(baseNow);
        var (uow, repo, _, mId, r1Id, revObs) = await SeedSelectedOgAsync(
            confirmationContext,
            clock
        );

        var otherOwnerMsgId = Guid.NewGuid();
        var assistantMsgId = Guid.NewGuid();
        var toolResultMsgId = Guid.NewGuid();
        var wrongSessionMsgId = Guid.NewGuid();
        var validMsgId = Guid.NewGuid();
        uow.Messages.AddRange([
            new ConversationMessageRow
            {
                Id = otherOwnerMsgId,
                UserId = otherOwnerId,
                ConversationId = Guid.NewGuid(),
                Role = "User",
                Kind = "Text",
                Text = "Other user",
                CreatedAt = baseNow,
            },
            new ConversationMessageRow
            {
                Id = assistantMsgId,
                UserId = ownerId,
                ConversationId = Guid.NewGuid(),
                Role = "Assistant",
                Kind = "Text",
                Text = "Assistant",
                CreatedAt = baseNow,
            },
            new ConversationMessageRow
            {
                Id = toolResultMsgId,
                UserId = ownerId,
                ConversationId = Guid.NewGuid(),
                Role = "User",
                Kind = "ToolResult",
                Text = "Tool",
                CreatedAt = baseNow,
            },
            new ConversationMessageRow
            {
                Id = wrongSessionMsgId,
                UserId = ownerId,
                ConversationId = Guid.NewGuid(),
                Role = "User",
                Kind = "Text",
                Text = "Other session",
                BrewSessionId = otherSessionId,
                CreatedAt = baseNow,
            },
            new ConversationMessageRow
            {
                Id = validMsgId,
                UserId = ownerId,
                ConversationId = Guid.NewGuid(),
                Role = "User",
                Kind = "Text",
                Text = "Yes confirm",
                BrewSessionId = sessionId,
                CreatedAt = baseNow,
            },
        ]);

        var preview = await repo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "conf-neg-1",
                sessionId,
                5,
                mId,
                r1Id,
                revObs
            )
        );
        var p = preview.Value!.Preview!;
        var validDigest = Enumerable.Repeat((byte)0x42, 32).ToArray();
        var validConfirm = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementRevise",
            "conf-neg-1",
            sessionId,
            mId,
            p.PreviewHash,
            p.IssuedAtUtc,
            p.ExpiresAtUtc,
            baseNow,
            SourceMessageId: null,
            CallbackDigest: validDigest
        );
        var confirmCmd = BrewMeasurementWriteRepositoryTests.PrepareRevise(
            "conf-neg-1",
            sessionId,
            5,
            mId,
            r1Id,
            revObs,
            p.PreviewHash
        );

        // PermissionDenied cases:
        // 1. Neither evidence
        confirmationContext.Current = validConfirm with
        {
            CallbackDigest = null,
        };
        Assert.Equal(
            CommandFailureKind.PermissionDenied,
            (await repo.ReviseAsync(ownerId, confirmCmd)).Error?.Kind
        );

        // 2. Both evidences simultaneously
        confirmationContext.Current = validConfirm with
        {
            SourceMessageId = validMsgId,
        };
        Assert.Equal(
            CommandFailureKind.PermissionDenied,
            (await repo.ReviseAsync(ownerId, confirmCmd)).Error?.Kind
        );

        // 3. 31-byte and 33-byte callback digests
        confirmationContext.Current = validConfirm with
        {
            CallbackDigest = new byte[31],
        };
        Assert.Equal(
            CommandFailureKind.PermissionDenied,
            (await repo.ReviseAsync(ownerId, confirmCmd)).Error?.Kind
        );
        confirmationContext.Current = validConfirm with { CallbackDigest = new byte[33] };
        Assert.Equal(
            CommandFailureKind.PermissionDenied,
            (await repo.ReviseAsync(ownerId, confirmCmd)).Error?.Kind
        );

        // 4. Wrong subject (UserId)
        confirmationContext.Current = validConfirm with
        {
            UserId = otherOwnerId,
        };
        Assert.Equal(
            CommandFailureKind.PermissionDenied,
            (await repo.ReviseAsync(ownerId, confirmCmd)).Error?.Kind
        );

        // 5. Foreign, assistant, tool-result, or wrong-session SourceMessageId
        foreach (
            var badMsgId in new[]
            {
                otherOwnerMsgId,
                assistantMsgId,
                toolResultMsgId,
                wrongSessionMsgId,
                Guid.NewGuid(),
            }
        )
        {
            confirmationContext.Current = validConfirm with
            {
                SourceMessageId = badMsgId,
                CallbackDigest = null,
            };
            Assert.Equal(
                CommandFailureKind.PermissionDenied,
                (await repo.ReviseAsync(ownerId, confirmCmd)).Error?.Kind
            );
        }

        // Conflict(ConfirmedPreviewHash) cases:
        // 6. Wrong target measurement / session / key / operation kind
        foreach (
            var mismatch in new[]
            {
                validConfirm with
                {
                    MeasurementId = Guid.NewGuid(),
                },
                validConfirm with
                {
                    BrewSessionId = otherSessionId,
                },
                validConfirm with
                {
                    IdempotencyKey = "other-key",
                },
                validConfirm with
                {
                    OperationKind = "BrewMeasurementRecord",
                },
            }
        )
        {
            confirmationContext.Current = mismatch;
            var res = await repo.ReviseAsync(ownerId, confirmCmd);
            Assert.Equal(CommandFailureKind.Conflict, res.Error?.Kind);
            Assert.Equal("ConfirmedPreviewHash", res.Error?.Field);
        }

        // 7. Future ConfirmedAtUtc (> now)
        confirmationContext.Current = validConfirm with
        {
            ConfirmedAtUtc = baseNow.AddSeconds(1),
        };
        var futureRes = await repo.ReviseAsync(ownerId, confirmCmd);
        Assert.Equal(CommandFailureKind.Conflict, futureRes.Error?.Kind);
        Assert.Equal("ConfirmedPreviewHash", futureRes.Error?.Field);

        // 8. Wrong lifetime (29 minutes instead of 30)
        confirmationContext.Current = validConfirm with
        {
            ExpiresAtUtc = p.IssuedAtUtc.AddMinutes(29),
        };
        var wrongLifetime = await repo.ReviseAsync(ownerId, confirmCmd);
        Assert.Equal(CommandFailureKind.Conflict, wrongLifetime.Error?.Kind);
        Assert.Equal("ConfirmedPreviewHash", wrongLifetime.Error?.Field);

        // 9. Exact 30:00.000000 boundary -> expired Conflict(ConfirmedPreviewHash), and requesting preview again issues fresh preview
        clock.UtcNow = baseNow.AddMinutes(30);
        confirmationContext.Current = validConfirm;
        var expired = await repo.ReviseAsync(ownerId, confirmCmd);
        Assert.Equal(CommandFailureKind.Conflict, expired.Error?.Kind);
        Assert.Equal("ConfirmedPreviewHash", expired.Error?.Field);
        Assert.Single(uow.Revisions);

        confirmationContext.Current = null;
        var freshPreview = await repo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "conf-neg-1",
                sessionId,
                5,
                mId,
                r1Id,
                revObs
            )
        );
        Assert.True(freshPreview.IsSuccess);
        Assert.Equal(baseNow.AddMinutes(30), freshPreview.Value!.Preview!.IssuedAtUtc);
        Assert.Equal(baseNow.AddMinutes(60), freshPreview.Value.Preview.ExpiresAtUtc);
        Assert.NotEqual(p.PreviewHash, freshPreview.Value.Preview.PreviewHash);
    }

    private static async Task<(
        BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork Uow,
        BrewMeasurementWriteRepository Repo,
        Guid OperationId,
        Guid MeasurementId,
        Guid Revision1Id,
        BrewObservationReplacement ReviseObs
    )> SeedSelectedOgAsync(
        IBrewMeasurementConfirmationContext? confirmationContext = null,
        TimeProvider? timeProvider = null
    )
    {
        var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
        BrewMeasurementWriteRepositoryTests.SeedSession(uow, "Fermenting", version: 4);
        var clock =
            timeProvider ?? new BrewMeasurementWriteRepositoryTests.FixedTimeProvider(baseNow);
        var db = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(baseNow);
        var repo = new BrewMeasurementWriteRepository(
            uow,
            db,
            confirmationContext ?? new UnavailableBrewMeasurementConfirmationContext(),
            BrewMeasurementWriteRepositoryTests.CreateRealCorrectionService(),
            BrewMeasurementWriteRepositoryTests.CreateRealAutoRecalculator(uow, db),
            clock
        );

        var obs1 = new BrewObservationInput(
            "Density",
            1.052m,
            observedDate,
            "SG",
            "Hydrometer",
            ObservedTimeZone: "Europe/Minsk",
            Stage: "PostBoil",
            FermentationContext: "BeforeAlcohol"
        );
        var rec = await repo.RecordAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRecord("conf-rec-1", sessionId, 4, obs1)
        );
        Assert.True(rec.IsSuccess);
        var mId = rec.Value!.MeasurementId;
        var r1Id = rec.Value.RevisionId!.Value;
        var opId = rec.Value.OperationId!.Value;

        uow.Selections.Add(
            new BrewMeasurementSelectionRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                Role = "OG",
                MeasurementId = mId,
                OperationId = opId,
                CreatedAt = baseNow,
                UpdatedAt = baseNow,
                ConcurrencyVersion = 1L,
            }
        );

        var revObs = BrewMeasurementWriteRepositoryTests.ToReplacement(
            obs1 with
            {
                RawValue = 1.050m,
            }
        );
        return (uow, repo, opId, mId, r1Id, revObs);
    }

    private sealed class AdjustableTimeProvider(DateTimeOffset initialUtcNow) : TimeProvider
    {
        public DateTimeOffset UtcNow { get; set; } = initialUtcNow;

        public override DateTimeOffset GetUtcNow() => this.UtcNow;
    }

    private sealed class StaticCommandAccessService(Guid userId, CommandError? error)
        : ICommandAccessService
    {
        public (Guid UserId, CommandError? Error) CheckMutationAccess(
            CancellationToken cancellationToken = default
        ) => (userId, error);
    }
}
