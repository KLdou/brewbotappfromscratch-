using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Repositories;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewSessionBoilStepConfirmationTests
{
    private static (
        BrewSessionBoilStepTestSession Session,
        BrewSessionBoilStepTestData.TestBoilStepConfirmationContext Context,
        BrewSessionBoilStepTestData.AdjustableTimeProvider Clock,
        BrewSessionBoilStepWriteRepository Repo
    ) CreateSeededForReplace()
    {
        var session = new BrewSessionBoilStepTestSession();
        var context = new BrewSessionBoilStepTestData.TestBoilStepConfirmationContext();
        var clock = new BrewSessionBoilStepTestData.AdjustableTimeProvider(
            BrewSessionBoilStepTestData.BaseNow
        );
        var uow = new EfUnitOfWork(session, clock);
        var db = BrewSessionBoilStepTestData.CreateDummyDbContext(
            BrewSessionBoilStepTestData.BaseNow
        );
        var repo = new BrewSessionBoilStepWriteRepository(
            uow,
            db,
            context,
            BrewSessionBoilStepTestData.CreateRealAutoRecalculator(uow, db),
            clock
        );

        session.Sessions.Add(
            BrewSessionBoilStepTestData.CreateSession(
                status: "Fermenting",
                concurrencyVersion: 5L,
                boilStepId: BrewSessionBoilStepTestData.StepAId,
                currentCalculationId: BrewSessionBoilStepTestData.CalcId
            )
        );
        session.Steps.Add(
            BrewSessionBoilStepTestData.CreateStep(
                BrewSessionBoilStepTestData.StepAId,
                kind: "Timed",
                nameSnapshot: "Boil 60m",
                status: "Completed",
                concurrencyVersion: 2L,
                actualStartAt: BrewSessionBoilStepTestData.BaseNow.AddHours(-2),
                actualEndAt: BrewSessionBoilStepTestData.BaseNow.AddHours(-1)
            )
        );
        session.Steps.Add(
            BrewSessionBoilStepTestData.CreateStep(
                BrewSessionBoilStepTestData.StepBId,
                kind: "Timed",
                nameSnapshot: "Boil 90m",
                status: "Completed",
                concurrencyVersion: 3L,
                actualStartAt: BrewSessionBoilStepTestData.BaseNow.AddHours(-3),
                actualEndAt: BrewSessionBoilStepTestData.BaseNow.AddHours(-1).AddMinutes(-30)
            )
        );

        return (session, context, clock, repo);
    }

    [Theory]
    [InlineData("Text", true)]
    [InlineData("VoiceTranscript", false)]
    public async Task ChangeBoilStepAsync_accepts_source_message_evidence_commits_before_expiry_boundary_and_redacts_evidence_from_audit_and_events(
        string messageKind,
        bool bindSessionOnMessage
    )
    {
        var (session, context, clock, repo) = CreateSeededForReplace();
        var msgId = Guid.NewGuid();
        session.Messages.Add(
            BrewSessionBoilStepTestData.CreateUserMessage(
                msgId,
                BrewSessionBoilStepTestData.OwnerId,
                bindSessionOnMessage ? BrewSessionBoilStepTestData.SessionId : null,
                role: "User",
                kind: messageKind
            )
        );

        var previewRes = await repo.ChangeBoilStepAsync(
            BrewSessionBoilStepTestData.OwnerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "conf-msg",
                BrewSessionBoilStepTestData.SessionId,
                5L,
                "Set",
                BrewSessionBoilStepTestData.StepBId,
                3L
            )
        );
        Assert.True(previewRes.IsSuccess);
        var p = previewRes.Value!.Preview!;
        Assert.Equal(BrewSessionBoilStepTestData.BaseNow, p.IssuedAtUtc);
        Assert.Equal(BrewSessionBoilStepTestData.BaseNow.AddMinutes(30), p.ExpiresAtUtc);

        // Confirm at 10m, commit at 29:59.999999 (1us before expiry) -> CommittedAt == commitNow != ConfirmedAt
        var confirmedAt = BrewSessionBoilStepTestData.BaseNow.AddMinutes(10);
        var commitNow = p.ExpiresAtUtc.AddMicroseconds(-1);
        clock.UtcNow = commitNow;
        context.Current = BrewSessionBoilStepTestData.CreateConfirmation(
            BrewSessionBoilStepTestData.OwnerId,
            "conf-msg",
            BrewSessionBoilStepTestData.SessionId,
            BrewSessionBoilStepTestData.StepBId,
            p.PreviewHash,
            p.IssuedAtUtc,
            p.ExpiresAtUtc,
            confirmedAt,
            sourceMessageId: msgId
        );

        var res = await repo.ChangeBoilStepAsync(
            BrewSessionBoilStepTestData.OwnerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "conf-msg",
                BrewSessionBoilStepTestData.SessionId,
                5L,
                "Set",
                BrewSessionBoilStepTestData.StepBId,
                3L,
                p.PreviewHash
            )
        );

        Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
        Assert.True(res.Value!.Committed);
        Assert.Equal(commitNow, res.Value.CommittedAt);
        var op = Assert.Single(session.Operations);
        Assert.Equal(confirmedAt, op.ConfirmedAt);
        Assert.Equal(commitNow, op.CommittedAt);
        Assert.Equal(msgId, op.ConfirmationSourceMessageId);
        Assert.Null(op.ConfirmationCallbackDigest);

        var auditText = session.Audits[0].Details!.RootElement.GetRawText();
        Assert.DoesNotContain(msgId.ToString("D"), auditText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("sourceMessageId", auditText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("callbackDigest", auditText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(
            msgId.ToString("D"),
            session.Events[0].Description,
            StringComparison.OrdinalIgnoreCase
        );
    }

    [Fact]
    public async Task ChangeBoilStepAsync_copies_32_byte_callback_digest_and_rejects_untrusted_or_invalid_sources_with_PermissionDenied()
    {
        var (session, context, clock, repo) = CreateSeededForReplace();
        var otherUserMsgId = Guid.NewGuid();
        var assistantMsgId = Guid.NewGuid();
        var wrongKindMsgId = Guid.NewGuid();
        var otherSessionMsgId = Guid.NewGuid();
        session.Messages.Add(
            BrewSessionBoilStepTestData.CreateUserMessage(
                otherUserMsgId,
                BrewSessionBoilStepTestData.OtherOwnerId
            )
        );
        session.Messages.Add(
            BrewSessionBoilStepTestData.CreateUserMessage(assistantMsgId, role: "Assistant")
        );
        session.Messages.Add(
            BrewSessionBoilStepTestData.CreateUserMessage(wrongKindMsgId, kind: "System")
        );
        session.Messages.Add(
            BrewSessionBoilStepTestData.CreateUserMessage(
                otherSessionMsgId,
                brewSessionId: BrewSessionBoilStepTestData.OtherSessionId
            )
        );

        var previewRes = await repo.ChangeBoilStepAsync(
            BrewSessionBoilStepTestData.OwnerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "conf-src",
                BrewSessionBoilStepTestData.SessionId,
                5L,
                "Set",
                BrewSessionBoilStepTestData.StepBId,
                3L
            )
        );
        var p = previewRes.Value!.Preview!;
        var cmdWithHash = BrewSessionBoilStepTestData.PrepareChange(
            "conf-src",
            BrewSessionBoilStepTestData.SessionId,
            5L,
            "Set",
            BrewSessionBoilStepTestData.StepBId,
            3L,
            p.PreviewHash
        );

        var deniedCases = new BrewSessionBoilStepConfirmation?[]
        {
            null,
            BrewSessionBoilStepTestData.CreateConfirmation(
                BrewSessionBoilStepTestData.OtherOwnerId,
                "conf-src",
                BrewSessionBoilStepTestData.SessionId,
                BrewSessionBoilStepTestData.StepBId,
                p.PreviewHash,
                p.IssuedAtUtc,
                p.ExpiresAtUtc,
                p.IssuedAtUtc,
                callbackDigest: new byte[32]
            ),
            BrewSessionBoilStepTestData.CreateConfirmation(
                BrewSessionBoilStepTestData.OwnerId,
                "conf-src",
                BrewSessionBoilStepTestData.SessionId,
                BrewSessionBoilStepTestData.StepBId,
                p.PreviewHash,
                p.IssuedAtUtc,
                p.ExpiresAtUtc,
                p.IssuedAtUtc,
                sourceMessageId: null,
                callbackDigest: null
            ),
            BrewSessionBoilStepTestData.CreateConfirmation(
                BrewSessionBoilStepTestData.OwnerId,
                "conf-src",
                BrewSessionBoilStepTestData.SessionId,
                BrewSessionBoilStepTestData.StepBId,
                p.PreviewHash,
                p.IssuedAtUtc,
                p.ExpiresAtUtc,
                p.IssuedAtUtc,
                sourceMessageId: Guid.NewGuid(),
                callbackDigest: new byte[32]
            ),
            BrewSessionBoilStepTestData.CreateConfirmation(
                BrewSessionBoilStepTestData.OwnerId,
                "conf-src",
                BrewSessionBoilStepTestData.SessionId,
                BrewSessionBoilStepTestData.StepBId,
                p.PreviewHash,
                p.IssuedAtUtc,
                p.ExpiresAtUtc,
                p.IssuedAtUtc,
                sourceMessageId: Guid.Empty
            ),
            BrewSessionBoilStepTestData.CreateConfirmation(
                BrewSessionBoilStepTestData.OwnerId,
                "conf-src",
                BrewSessionBoilStepTestData.SessionId,
                BrewSessionBoilStepTestData.StepBId,
                p.PreviewHash,
                p.IssuedAtUtc,
                p.ExpiresAtUtc,
                p.IssuedAtUtc,
                sourceMessageId: otherUserMsgId
            ),
            BrewSessionBoilStepTestData.CreateConfirmation(
                BrewSessionBoilStepTestData.OwnerId,
                "conf-src",
                BrewSessionBoilStepTestData.SessionId,
                BrewSessionBoilStepTestData.StepBId,
                p.PreviewHash,
                p.IssuedAtUtc,
                p.ExpiresAtUtc,
                p.IssuedAtUtc,
                sourceMessageId: assistantMsgId
            ),
            BrewSessionBoilStepTestData.CreateConfirmation(
                BrewSessionBoilStepTestData.OwnerId,
                "conf-src",
                BrewSessionBoilStepTestData.SessionId,
                BrewSessionBoilStepTestData.StepBId,
                p.PreviewHash,
                p.IssuedAtUtc,
                p.ExpiresAtUtc,
                p.IssuedAtUtc,
                sourceMessageId: wrongKindMsgId
            ),
            BrewSessionBoilStepTestData.CreateConfirmation(
                BrewSessionBoilStepTestData.OwnerId,
                "conf-src",
                BrewSessionBoilStepTestData.SessionId,
                BrewSessionBoilStepTestData.StepBId,
                p.PreviewHash,
                p.IssuedAtUtc,
                p.ExpiresAtUtc,
                p.IssuedAtUtc,
                sourceMessageId: otherSessionMsgId
            ),
            BrewSessionBoilStepTestData.CreateConfirmation(
                BrewSessionBoilStepTestData.OwnerId,
                "conf-src",
                BrewSessionBoilStepTestData.SessionId,
                BrewSessionBoilStepTestData.StepBId,
                p.PreviewHash,
                p.IssuedAtUtc,
                p.ExpiresAtUtc,
                p.IssuedAtUtc,
                callbackDigest: new byte[31]
            ),
        };

        foreach (var bad in deniedCases)
        {
            context.Current = bad;
            var res = await repo.ChangeBoilStepAsync(
                BrewSessionBoilStepTestData.OwnerId,
                cmdWithHash
            );
            Assert.False(res.IsSuccess);
            Assert.Equal(CommandFailureKind.PermissionDenied, res.Error?.Kind);
            Assert.Equal("ConfirmedPreviewHash", res.Error?.Field);
        }

        // Valid 32-byte callback digest is defensively copied
        var digest = Enumerable.Range(1, 32).Select(i => (byte)i).ToArray();
        var originalDigest = digest.ToArray();
        clock.UtcNow = p.IssuedAtUtc.AddMinutes(1);
        context.Current = BrewSessionBoilStepTestData.CreateConfirmation(
            BrewSessionBoilStepTestData.OwnerId,
            "conf-src",
            BrewSessionBoilStepTestData.SessionId,
            BrewSessionBoilStepTestData.StepBId,
            p.PreviewHash,
            p.IssuedAtUtc,
            p.ExpiresAtUtc,
            clock.UtcNow,
            callbackDigest: digest
        );

        var ok = await repo.ChangeBoilStepAsync(BrewSessionBoilStepTestData.OwnerId, cmdWithHash);
        Array.Clear(digest);
        Assert.True(ok.IsSuccess, $"Unexpected error: {ok.Error}");
        Assert.Equal(originalDigest, session.Operations[0].ConfirmationCallbackDigest);
        Assert.DoesNotContain(
            Convert.ToHexStringLower(originalDigest),
            session.Audits[0].Details!.RootElement.GetRawText(),
            StringComparison.OrdinalIgnoreCase
        );
    }

    [Fact]
    public async Task ChangeBoilStepAsync_rejects_boundary_expiry_during_message_read_sub_microsecond_overflow_and_changed_facts_with_Conflict()
    {
        var (session, context, clock, repo) = CreateSeededForReplace();
        var msgId = Guid.NewGuid();
        session.Messages.Add(
            BrewSessionBoilStepTestData.CreateUserMessage(
                msgId,
                BrewSessionBoilStepTestData.OwnerId
            )
        );

        var previewRes = await repo.ChangeBoilStepAsync(
            BrewSessionBoilStepTestData.OwnerId,
            BrewSessionBoilStepTestData.PrepareChange(
                "conf-edge",
                BrewSessionBoilStepTestData.SessionId,
                5L,
                "Set",
                BrewSessionBoilStepTestData.StepBId,
                3L
            )
        );
        var p = previewRes.Value!.Preview!;
        var cmdWithHash = BrewSessionBoilStepTestData.PrepareChange(
            "conf-edge",
            BrewSessionBoilStepTestData.SessionId,
            5L,
            "Set",
            BrewSessionBoilStepTestData.StepBId,
            3L,
            p.PreviewHash
        );

        // 1. Exact right boundary (now == expiresAtUtc) -> Conflict
        clock.UtcNow = p.ExpiresAtUtc;
        context.Current = BrewSessionBoilStepTestData.CreateConfirmation(
            BrewSessionBoilStepTestData.OwnerId,
            "conf-edge",
            BrewSessionBoilStepTestData.SessionId,
            BrewSessionBoilStepTestData.StepBId,
            p.PreviewHash,
            p.IssuedAtUtc,
            p.ExpiresAtUtc,
            p.IssuedAtUtc,
            callbackDigest: new byte[32]
        );
        var atBoundary = await repo.ChangeBoilStepAsync(
            BrewSessionBoilStepTestData.OwnerId,
            cmdWithHash
        );
        Assert.Equal(CommandFailureKind.Conflict, atBoundary.Error?.Kind);
        Assert.Equal("ConfirmedPreviewHash", atBoundary.Error?.Field);

        // 2. Clock starts valid before message read, then expires AT reading message -> Conflict!
        clock.UtcNow = p.ExpiresAtUtc.AddMicroseconds(-1);
        session.OnMessageTableAccess = () => clock.UtcNow = p.ExpiresAtUtc;
        context.Current = BrewSessionBoilStepTestData.CreateConfirmation(
            BrewSessionBoilStepTestData.OwnerId,
            "conf-edge",
            BrewSessionBoilStepTestData.SessionId,
            BrewSessionBoilStepTestData.StepBId,
            p.PreviewHash,
            p.IssuedAtUtc,
            p.ExpiresAtUtc,
            p.IssuedAtUtc.AddMinutes(1),
            sourceMessageId: msgId
        );
        var expiredDuringRead = await repo.ChangeBoilStepAsync(
            BrewSessionBoilStepTestData.OwnerId,
            cmdWithHash
        );
        Assert.Equal(CommandFailureKind.Conflict, expiredDuringRead.Error?.Kind);
        Assert.Equal("ConfirmedPreviewHash", expiredDuringRead.Error?.Field);
        session.OnMessageTableAccess = null;

        // 3. Intent mismatch, sub-microsecond ticks, DateTimeOffset overflow, confirmed < issued, confirmed > now
        clock.UtcNow = p.IssuedAtUtc.AddMinutes(5);
        var conflictCases = new BrewSessionBoilStepConfirmation[]
        {
            BrewSessionBoilStepTestData.CreateConfirmation(
                BrewSessionBoilStepTestData.OwnerId,
                "conf-edge",
                BrewSessionBoilStepTestData.SessionId,
                BrewSessionBoilStepTestData.StepBId,
                p.PreviewHash,
                p.IssuedAtUtc,
                p.ExpiresAtUtc,
                p.IssuedAtUtc.AddMinutes(1),
                callbackDigest: new byte[32],
                operationKind: "BrewMeasurementSelectionChange"
            ),
            BrewSessionBoilStepTestData.CreateConfirmation(
                BrewSessionBoilStepTestData.OwnerId,
                "other-key",
                BrewSessionBoilStepTestData.SessionId,
                BrewSessionBoilStepTestData.StepBId,
                p.PreviewHash,
                p.IssuedAtUtc,
                p.ExpiresAtUtc,
                p.IssuedAtUtc.AddMinutes(1),
                callbackDigest: new byte[32]
            ),
            BrewSessionBoilStepTestData.CreateConfirmation(
                BrewSessionBoilStepTestData.OwnerId,
                "conf-edge",
                BrewSessionBoilStepTestData.OtherSessionId,
                BrewSessionBoilStepTestData.StepBId,
                p.PreviewHash,
                p.IssuedAtUtc,
                p.ExpiresAtUtc,
                p.IssuedAtUtc.AddMinutes(1),
                callbackDigest: new byte[32]
            ),
            BrewSessionBoilStepTestData.CreateConfirmation(
                BrewSessionBoilStepTestData.OwnerId,
                "conf-edge",
                BrewSessionBoilStepTestData.SessionId,
                BrewSessionBoilStepTestData.StepAId,
                p.PreviewHash,
                p.IssuedAtUtc,
                p.ExpiresAtUtc,
                p.IssuedAtUtc.AddMinutes(1),
                callbackDigest: new byte[32]
            ),
            BrewSessionBoilStepTestData.CreateConfirmation(
                BrewSessionBoilStepTestData.OwnerId,
                "conf-edge",
                BrewSessionBoilStepTestData.SessionId,
                BrewSessionBoilStepTestData.StepBId,
                new string('f', 64),
                p.IssuedAtUtc,
                p.ExpiresAtUtc,
                p.IssuedAtUtc.AddMinutes(1),
                callbackDigest: new byte[32]
            ),
            BrewSessionBoilStepTestData.CreateConfirmation(
                BrewSessionBoilStepTestData.OwnerId,
                "conf-edge",
                BrewSessionBoilStepTestData.SessionId,
                BrewSessionBoilStepTestData.StepBId,
                p.PreviewHash,
                p.IssuedAtUtc,
                p.ExpiresAtUtc,
                p.IssuedAtUtc.AddTicks(1),
                callbackDigest: new byte[32]
            ),
            BrewSessionBoilStepTestData.CreateConfirmation(
                BrewSessionBoilStepTestData.OwnerId,
                "conf-edge",
                BrewSessionBoilStepTestData.SessionId,
                BrewSessionBoilStepTestData.StepBId,
                p.PreviewHash,
                DateTimeOffset.MaxValue.AddMinutes(-10),
                DateTimeOffset.MaxValue,
                p.IssuedAtUtc,
                callbackDigest: new byte[32]
            ),
            BrewSessionBoilStepTestData.CreateConfirmation(
                BrewSessionBoilStepTestData.OwnerId,
                "conf-edge",
                BrewSessionBoilStepTestData.SessionId,
                BrewSessionBoilStepTestData.StepBId,
                p.PreviewHash,
                p.IssuedAtUtc,
                p.ExpiresAtUtc,
                p.IssuedAtUtc.AddMicroseconds(-1),
                callbackDigest: new byte[32]
            ),
            BrewSessionBoilStepTestData.CreateConfirmation(
                BrewSessionBoilStepTestData.OwnerId,
                "conf-edge",
                BrewSessionBoilStepTestData.SessionId,
                BrewSessionBoilStepTestData.StepBId,
                p.PreviewHash,
                p.IssuedAtUtc,
                p.ExpiresAtUtc,
                clock.UtcNow.AddMicroseconds(1),
                callbackDigest: new byte[32]
            ),
        };

        foreach (var bad in conflictCases)
        {
            context.Current = bad;
            var res = await repo.ChangeBoilStepAsync(
                BrewSessionBoilStepTestData.OwnerId,
                cmdWithHash
            );
            Assert.Equal(CommandFailureKind.Conflict, res.Error?.Kind);
            Assert.Equal("ConfirmedPreviewHash", res.Error?.Field);
        }

        // 4. Previous step bounds / status changed after preview -> Conflict(ConfirmedPreviewHash)
        context.Current = BrewSessionBoilStepTestData.CreateConfirmation(
            BrewSessionBoilStepTestData.OwnerId,
            "conf-edge",
            BrewSessionBoilStepTestData.SessionId,
            BrewSessionBoilStepTestData.StepBId,
            p.PreviewHash,
            p.IssuedAtUtc,
            p.ExpiresAtUtc,
            clock.UtcNow,
            callbackDigest: new byte[32]
        );
        var prevStep = session.Steps.Single(s => s.Id == BrewSessionBoilStepTestData.StepAId);
        prevStep.ActualEndAt = prevStep.ActualEndAt!.Value.AddMinutes(5);
        var stalePrevBounds = await repo.ChangeBoilStepAsync(
            BrewSessionBoilStepTestData.OwnerId,
            cmdWithHash
        );
        Assert.Equal(CommandFailureKind.Conflict, stalePrevBounds.Error?.Kind);
        Assert.Equal("ConfirmedPreviewHash", stalePrevBounds.Error?.Field);

        prevStep.ActualEndAt = prevStep.ActualEndAt!.Value.AddMinutes(-5);
        prevStep.ConcurrencyVersion = 9L;
        var stalePrevVer = await repo.ChangeBoilStepAsync(
            BrewSessionBoilStepTestData.OwnerId,
            cmdWithHash
        );
        Assert.Equal(CommandFailureKind.Conflict, stalePrevVer.Error?.Kind);
        Assert.Equal("ConfirmedPreviewHash", stalePrevVer.Error?.Field);

        prevStep.ConcurrencyVersion = 2L;
        session.Sessions[0].CurrentCalculationId = null;
        var staleCalc = await repo.ChangeBoilStepAsync(
            BrewSessionBoilStepTestData.OwnerId,
            cmdWithHash
        );
        Assert.Equal(CommandFailureKind.Conflict, staleCalc.Error?.Kind);
        Assert.Equal("ConfirmedPreviewHash", staleCalc.Error?.Field);
        Assert.Empty(session.Operations);
    }
}
