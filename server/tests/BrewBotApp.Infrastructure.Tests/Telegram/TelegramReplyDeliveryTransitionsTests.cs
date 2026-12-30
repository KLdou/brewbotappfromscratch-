using BrewBotApp.Infrastructure.Telegram;

namespace BrewBotApp.Infrastructure.Tests.Telegram;

public sealed class TelegramReplyDeliveryTransitionsTests
{
    private const long postgresMicrosecondTicks = 10L;
    private const long telegramOutputMessageId = 70001L;

    private static readonly Guid messageId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid otherMessageId = Guid.Parse(
        "22222222-2222-2222-2222-222222222222"
    );
    private static readonly Guid leaseToken1 = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid leaseToken2 = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly DateTimeOffset baseUtc = new(2026, 12, 30, 15, 0, 0, TimeSpan.Zero);

    [Fact]
    public void TryCreatePending_ValidInputs_NormalizesToPostgresMicroseconds()
    {
        var createdAt = TelegramReplyDeliveryTransitionsTests.baseUtc.AddTicks(7L);

        var created = TelegramReplyDeliveryTransitions.TryCreatePending(
            TelegramReplyDeliveryTransitionsTests.messageId,
            createdAt,
            out var state
        );

        Assert.True(created);
        Assert.NotNull(state);
        Assert.Equal(TelegramReplyDeliveryTransitionsTests.messageId, state.MessageId);
        Assert.Equal(TelegramReplyDeliveryStatus.Pending, state.Status);
        Assert.Equal(1L, state.Version);
        Assert.Equal(0, state.Attempts);
        Assert.Equal(TelegramReplyDeliveryTransitionsTests.baseUtc, state.CreatedAt);
        Assert.Equal(TelegramReplyDeliveryTransitionsTests.baseUtc, state.UpdatedAt);
        Assert.Equal(TimeSpan.Zero, state.CreatedAt.Offset);
        Assert.Equal(TimeSpan.Zero, state.UpdatedAt.Offset);
        Assert.Null(state.LeaseToken);
        Assert.Null(state.LeaseUntil);
        Assert.Null(state.SentTelegramMessageId);
    }

    [Fact]
    public void TryCreatePending_EmptyMessageIdOrNonUtcTimestamp_ReturnsFalseWithNull()
    {
        var nonUtc = new DateTimeOffset(2026, 12, 30, 18, 0, 0, TimeSpan.FromHours(3));

        Assert.False(
            TelegramReplyDeliveryTransitions.TryCreatePending(
                Guid.Empty,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                out var emptyIdState
            )
        );
        Assert.Null(emptyIdState);

        Assert.False(
            TelegramReplyDeliveryTransitions.TryCreatePending(
                TelegramReplyDeliveryTransitionsTests.messageId,
                nonUtc,
                out var nonUtcState
            )
        );
        Assert.Null(nonUtcState);
    }

    [Fact]
    public void TryClaimReleaseReclaimAndMarkSent_SucceedsAndLeavesOriginalUnchanged()
    {
        var pending = TelegramReplyDeliveryTransitionsTests.CreatePending();
        var claimAt1 = TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(1).AddTicks(4L);
        var leaseUntil1 = TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(31).AddTicks(9L);

        Assert.True(
            TelegramReplyDeliveryTransitions.TryClaim(
                pending,
                TelegramReplyDeliveryTransitionsTests.leaseToken1,
                claimAt1,
                leaseUntil1,
                out var claimed1,
                out var fence1
            )
        );
        Assert.Equal(TelegramReplyDeliveryStatus.Pending, pending.Status);
        Assert.Equal(1L, pending.Version);
        Assert.Equal(0, pending.Attempts);
        Assert.Null(pending.LeaseToken);
        Assert.Null(pending.LeaseUntil);

        var expectedClaimAt1 = TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(1);
        var expectedLeaseUntil1 = TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(31);
        Assert.Equal(TelegramReplyDeliveryStatus.Claimed, claimed1.Status);
        Assert.Equal(2L, claimed1.Version);
        Assert.Equal(1, claimed1.Attempts);
        Assert.Equal(TelegramReplyDeliveryTransitionsTests.baseUtc, claimed1.CreatedAt);
        Assert.Equal(expectedClaimAt1, claimed1.UpdatedAt);
        Assert.Equal(TelegramReplyDeliveryTransitionsTests.leaseToken1, claimed1.LeaseToken);
        Assert.Equal(expectedLeaseUntil1, claimed1.LeaseUntil);
        Assert.Null(claimed1.SentTelegramMessageId);
        Assert.Equal(
            new TelegramReplyDeliveryLeaseFence(
                TelegramReplyDeliveryTransitionsTests.messageId,
                2L,
                TelegramReplyDeliveryTransitionsTests.leaseToken1,
                expectedLeaseUntil1
            ),
            fence1
        );

        var releaseAt = TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(5).AddTicks(6L);
        Assert.True(
            TelegramReplyDeliveryTransitions.TryReleaseForRetry(
                claimed1,
                fence1,
                releaseAt,
                out var released
            )
        );
        Assert.Equal(TelegramReplyDeliveryStatus.Claimed, claimed1.Status);
        Assert.Equal(TelegramReplyDeliveryStatus.Pending, released.Status);
        Assert.Equal(3L, released.Version);
        Assert.Equal(1, released.Attempts);
        Assert.Equal(
            TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(5),
            released.UpdatedAt
        );
        Assert.Null(released.LeaseToken);
        Assert.Null(released.LeaseUntil);
        Assert.Null(released.SentTelegramMessageId);

        var claimAt2 = TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(10);
        var leaseUntil2 = TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(40);
        Assert.True(
            TelegramReplyDeliveryTransitions.TryClaim(
                released,
                TelegramReplyDeliveryTransitionsTests.leaseToken2,
                claimAt2,
                leaseUntil2,
                out var claimed2,
                out var fence2
            )
        );
        Assert.Equal(4L, claimed2.Version);
        Assert.Equal(2, claimed2.Attempts);
        Assert.Equal(TelegramReplyDeliveryTransitionsTests.leaseToken2, claimed2.LeaseToken);
        Assert.Equal(leaseUntil2, claimed2.LeaseUntil);

        var sentAt = TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(12).AddTicks(3L);
        Assert.True(
            TelegramReplyDeliveryTransitions.TryMarkSent(
                claimed2,
                fence2,
                TelegramReplyDeliveryTransitionsTests.telegramOutputMessageId,
                sentAt,
                out var sent
            )
        );
        Assert.Equal(TelegramReplyDeliveryStatus.Claimed, claimed2.Status);
        Assert.Equal(TelegramReplyDeliveryStatus.Sent, sent.Status);
        Assert.Equal(5L, sent.Version);
        Assert.Equal(2, sent.Attempts);
        Assert.Equal(TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(12), sent.UpdatedAt);
        Assert.Null(sent.LeaseToken);
        Assert.Null(sent.LeaseUntil);
        Assert.Equal(
            TelegramReplyDeliveryTransitionsTests.telegramOutputMessageId,
            sent.SentTelegramMessageId
        );
    }

    [Fact]
    public void TrySuppress_LiveMatchingFence_TransitionsToSuppressedAndPreservesAttempts()
    {
        var (claimed, fence) = TelegramReplyDeliveryTransitionsTests.CreateClaimed();
        var suppressAt = TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(10).AddTicks(8L);

        Assert.True(
            TelegramReplyDeliveryTransitions.TrySuppress(
                claimed,
                fence,
                suppressAt,
                out var suppressed
            )
        );
        Assert.Equal(TelegramReplyDeliveryStatus.Suppressed, suppressed.Status);
        Assert.Equal(3L, suppressed.Version);
        Assert.Equal(1, suppressed.Attempts);
        Assert.Equal(
            TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(10),
            suppressed.UpdatedAt
        );
        Assert.Null(suppressed.LeaseToken);
        Assert.Null(suppressed.LeaseUntil);
        Assert.Null(suppressed.SentTelegramMessageId);
    }

    [Fact]
    public void ToString_RedactsLeaseTokenInStateAndFence()
    {
        var (claimed, fence) = TelegramReplyDeliveryTransitionsTests.CreateClaimed();
        var tokenText = TelegramReplyDeliveryTransitionsTests.leaseToken1.ToString();

        var stateText = claimed.ToString();
        var fenceText = fence.ToString();

        Assert.DoesNotContain(tokenText, stateText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(tokenText, fenceText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("[redacted]", stateText, StringComparison.Ordinal);
        Assert.Contains("[redacted]", fenceText, StringComparison.Ordinal);
    }

    [Fact]
    public void ExpiryBoundaries_OneMicrosecondBeforeAllowsCompletionAndDeniesReclaim()
    {
        var leaseUntil = TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(30);
        var (claimed, fence) = TelegramReplyDeliveryTransitionsTests.CreateClaimed(
            leaseUntil: leaseUntil
        );
        var oneUsBefore = leaseUntil.AddTicks(
            -TelegramReplyDeliveryTransitionsTests.postgresMicrosecondTicks
        );
        var nextDeadline = leaseUntil.AddSeconds(30);

        Assert.False(
            TelegramReplyDeliveryTransitions.TryClaim(
                claimed,
                TelegramReplyDeliveryTransitionsTests.leaseToken2,
                oneUsBefore,
                nextDeadline,
                out var reclaimed,
                out var newFence
            )
        );
        Assert.Null(reclaimed);
        Assert.Null(newFence);

        Assert.True(
            TelegramReplyDeliveryTransitions.TryMarkSent(
                claimed,
                fence,
                TelegramReplyDeliveryTransitionsTests.telegramOutputMessageId,
                oneUsBefore,
                out var sent
            )
        );
        Assert.Equal(TelegramReplyDeliveryStatus.Sent, sent.Status);

        Assert.True(
            TelegramReplyDeliveryTransitions.TryReleaseForRetry(
                claimed,
                fence,
                oneUsBefore,
                out var released
            )
        );
        Assert.Equal(TelegramReplyDeliveryStatus.Pending, released.Status);

        Assert.True(
            TelegramReplyDeliveryTransitions.TrySuppress(
                claimed,
                fence,
                oneUsBefore,
                out var suppressed
            )
        );
        Assert.Equal(TelegramReplyDeliveryStatus.Suppressed, suppressed.Status);
    }

    [Fact]
    public void ExpiryBoundaries_ExactDeadlineAllowsReclaimAndDeniesCompletion()
    {
        var leaseUntil = TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(30);
        var (claimed, fence) = TelegramReplyDeliveryTransitionsTests.CreateClaimed(
            leaseUntil: leaseUntil
        );

        Assert.False(
            TelegramReplyDeliveryTransitions.TryMarkSent(
                claimed,
                fence,
                TelegramReplyDeliveryTransitionsTests.telegramOutputMessageId,
                leaseUntil,
                out var sent
            )
        );
        Assert.Null(sent);
        Assert.False(
            TelegramReplyDeliveryTransitions.TryReleaseForRetry(
                claimed,
                fence,
                leaseUntil,
                out var released
            )
        );
        Assert.Null(released);
        Assert.False(
            TelegramReplyDeliveryTransitions.TrySuppress(
                claimed,
                fence,
                leaseUntil,
                out var suppressed
            )
        );
        Assert.Null(suppressed);

        Assert.False(
            TelegramReplyDeliveryTransitions.TryClaim(
                claimed,
                TelegramReplyDeliveryTransitionsTests.leaseToken1,
                leaseUntil,
                leaseUntil.AddSeconds(30),
                out var sameTokenState,
                out var sameTokenFence
            )
        );
        Assert.Null(sameTokenState);
        Assert.Null(sameTokenFence);

        Assert.True(
            TelegramReplyDeliveryTransitions.TryClaim(
                claimed,
                TelegramReplyDeliveryTransitionsTests.leaseToken2,
                leaseUntil,
                leaseUntil.AddSeconds(30),
                out var reclaimed,
                out var newFence
            )
        );
        Assert.Equal(TelegramReplyDeliveryStatus.Claimed, reclaimed.Status);
        Assert.Equal(3L, reclaimed.Version);
        Assert.Equal(2, reclaimed.Attempts);
        Assert.Equal(TelegramReplyDeliveryTransitionsTests.leaseToken2, reclaimed.LeaseToken);
        Assert.Equal(leaseUntil.AddSeconds(30), reclaimed.LeaseUntil);
        Assert.Equal(leaseUntil, reclaimed.UpdatedAt);
        Assert.Equal(TelegramReplyDeliveryTransitionsTests.leaseToken2, newFence.LeaseToken);

        Assert.False(
            TelegramReplyDeliveryTransitions.TryMarkSent(
                reclaimed,
                fence,
                TelegramReplyDeliveryTransitionsTests.telegramOutputMessageId,
                leaseUntil.AddSeconds(1),
                out var staleSent
            )
        );
        Assert.Null(staleSent);
        Assert.False(
            TelegramReplyDeliveryTransitions.TryReleaseForRetry(
                reclaimed,
                fence,
                leaseUntil.AddSeconds(1),
                out var staleReleased
            )
        );
        Assert.Null(staleReleased);
        Assert.False(
            TelegramReplyDeliveryTransitions.TrySuppress(
                reclaimed,
                fence,
                leaseUntil.AddSeconds(1),
                out var staleSuppressed
            )
        );
        Assert.Null(staleSuppressed);

        Assert.True(
            TelegramReplyDeliveryTransitions.TryMarkSent(
                reclaimed,
                newFence,
                TelegramReplyDeliveryTransitionsTests.telegramOutputMessageId,
                leaseUntil.AddSeconds(1),
                out var freshSent
            )
        );
        Assert.Equal(TelegramReplyDeliveryStatus.Sent, freshSent.Status);
        Assert.Equal(4L, freshSent.Version);
        Assert.Equal(2, freshSent.Attempts);
    }

    [Fact]
    public void ExpiryBoundaries_SubMicrosecondTruncationControlsExpiry()
    {
        var rawLeaseUntil = TelegramReplyDeliveryTransitionsTests
            .baseUtc.AddSeconds(30)
            .AddTicks(5L);
        var (claimed, fence) = TelegramReplyDeliveryTransitionsTests.CreateClaimed(
            leaseUntil: rawLeaseUntil
        );
        var truncatedLeaseUntil = TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(30);
        var sameMicrosecondEarlierTick = truncatedLeaseUntil.AddTicks(1L);

        Assert.Equal(truncatedLeaseUntil, claimed.LeaseUntil);
        Assert.Equal(truncatedLeaseUntil, fence.LeaseUntil);

        Assert.False(
            TelegramReplyDeliveryTransitions.TryMarkSent(
                claimed,
                fence,
                TelegramReplyDeliveryTransitionsTests.telegramOutputMessageId,
                sameMicrosecondEarlierTick,
                out var sent
            )
        );
        Assert.Null(sent);

        Assert.True(
            TelegramReplyDeliveryTransitions.TryClaim(
                claimed,
                TelegramReplyDeliveryTransitionsTests.leaseToken2,
                sameMicrosecondEarlierTick,
                truncatedLeaseUntil.AddSeconds(10),
                out var reclaimed,
                out var reclaimedFence
            )
        );
        Assert.Equal(TelegramReplyDeliveryTransitionsTests.leaseToken2, reclaimedFence.LeaseToken);
        Assert.Equal(truncatedLeaseUntil, reclaimed.UpdatedAt);

        var nineTicksBeforeNext = truncatedLeaseUntil.AddSeconds(10).AddTicks(-1L);
        Assert.False(
            TelegramReplyDeliveryTransitions.TryClaim(
                reclaimed,
                TelegramReplyDeliveryTransitionsTests.leaseToken1,
                nineTicksBeforeNext,
                truncatedLeaseUntil.AddSeconds(20),
                out var premature,
                out var prematureFence
            )
        );
        Assert.Null(premature);
        Assert.Null(prematureFence);

        Assert.True(
            TelegramReplyDeliveryTransitions.TryReleaseForRetry(
                reclaimed,
                reclaimedFence,
                nineTicksBeforeNext,
                out var released
            )
        );
        Assert.Equal(TelegramReplyDeliveryStatus.Pending, released.Status);

        var stateWithRawDeadline = reclaimed with
        {
            UpdatedAt = truncatedLeaseUntil.AddSeconds(-1),
            LeaseUntil = rawLeaseUntil,
        };
        var fenceWithRawDeadline = reclaimedFence with { LeaseUntil = rawLeaseUntil };
        Assert.False(
            TelegramReplyDeliveryTransitions.TryMarkSent(
                stateWithRawDeadline,
                fenceWithRawDeadline,
                TelegramReplyDeliveryTransitionsTests.telegramOutputMessageId,
                truncatedLeaseUntil.AddTicks(1L),
                out var rawExpiredSent
            )
        );
        Assert.Null(rawExpiredSent);

        Assert.True(
            TelegramReplyDeliveryTransitions.TryClaim(
                stateWithRawDeadline,
                TelegramReplyDeliveryTransitionsTests.leaseToken1,
                truncatedLeaseUntil.AddTicks(1L),
                truncatedLeaseUntil.AddSeconds(15),
                out var rawReclaimed,
                out _
            )
        );
        Assert.Equal(TelegramReplyDeliveryStatus.Claimed, rawReclaimed.Status);
    }

    [Fact]
    public void TryClaim_NonFutureOrSubMicrosecondDeadline_ReturnsFalseWithNull()
    {
        var pending = TelegramReplyDeliveryTransitionsTests.CreatePending();
        var now = TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(2).AddTicks(1L);

        foreach (var deadline in new[] { now.AddTicks(-10L), now, now.AddTicks(8L) })
        {
            Assert.False(
                TelegramReplyDeliveryTransitions.TryClaim(
                    pending,
                    TelegramReplyDeliveryTransitionsTests.leaseToken1,
                    now,
                    deadline,
                    out var updated,
                    out var fence
                )
            );
            Assert.Null(updated);
            Assert.Null(fence);
        }
    }

    [Theory]
    [InlineData("null")]
    [InlineData("messageId")]
    [InlineData("version")]
    [InlineData("token")]
    [InlineData("leaseUntil")]
    [InlineData("nonUtcLeaseUntil")]
    [InlineData("emptyMessageId")]
    [InlineData("emptyToken")]
    [InlineData("zeroVersion")]
    public void CompletionTransitions_EachFenceComponentMismatch_IsDenied(string mismatch)
    {
        var (claimed, validFence) = TelegramReplyDeliveryTransitionsTests.CreateClaimed();
        var badFence = mismatch switch
        {
            "null" => null,
            "messageId" => validFence with
            {
                MessageId = TelegramReplyDeliveryTransitionsTests.otherMessageId,
            },
            "version" => validFence with { Version = validFence.Version + 1L },
            "token" => validFence with
            {
                LeaseToken = TelegramReplyDeliveryTransitionsTests.leaseToken2,
            },
            "leaseUntil" => validFence with
            {
                LeaseUntil = validFence.LeaseUntil.AddTicks(
                    TelegramReplyDeliveryTransitionsTests.postgresMicrosecondTicks
                ),
            },
            "nonUtcLeaseUntil" => validFence with
            {
                LeaseUntil = validFence.LeaseUntil.ToOffset(TimeSpan.FromHours(2)),
            },
            "emptyMessageId" => validFence with { MessageId = Guid.Empty },
            "emptyToken" => validFence with { LeaseToken = Guid.Empty },
            "zeroVersion" => validFence with { Version = 0L },
            _ => throw new ArgumentOutOfRangeException(nameof(mismatch)),
        };
        var now = TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(5);

        Assert.False(
            TelegramReplyDeliveryTransitions.TryMarkSent(
                claimed,
                badFence,
                TelegramReplyDeliveryTransitionsTests.telegramOutputMessageId,
                now,
                out var sent
            )
        );
        Assert.Null(sent);

        Assert.False(
            TelegramReplyDeliveryTransitions.TryReleaseForRetry(
                claimed,
                badFence,
                now,
                out var released
            )
        );
        Assert.Null(released);

        Assert.False(
            TelegramReplyDeliveryTransitions.TrySuppress(claimed, badFence, now, out var suppressed)
        );
        Assert.Null(suppressed);
    }

    [Fact]
    public void Transitions_InvalidOrCorruptedStates_AreRejected()
    {
        var leaseUntil = TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(30);
        var invalidStates = new TelegramReplyDeliveryState?[]
        {
            null,
            new(
                Guid.Empty,
                TelegramReplyDeliveryStatus.Pending,
                1L,
                0,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                null,
                null,
                null
            ),
            new(
                TelegramReplyDeliveryTransitionsTests.messageId,
                TelegramReplyDeliveryStatus.Pending,
                0L,
                0,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                null,
                null,
                null
            ),
            new(
                TelegramReplyDeliveryTransitionsTests.messageId,
                TelegramReplyDeliveryStatus.Pending,
                1L,
                -1,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                null,
                null,
                null
            ),
            new(
                TelegramReplyDeliveryTransitionsTests.messageId,
                TelegramReplyDeliveryStatus.Pending,
                1L,
                0,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                TelegramReplyDeliveryTransitionsTests.leaseToken1,
                null,
                null
            ),
            new(
                TelegramReplyDeliveryTransitionsTests.messageId,
                TelegramReplyDeliveryStatus.Pending,
                1L,
                0,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                null,
                leaseUntil,
                null
            ),
            new(
                TelegramReplyDeliveryTransitionsTests.messageId,
                TelegramReplyDeliveryStatus.Pending,
                1L,
                0,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                null,
                null,
                1L
            ),
            new(
                TelegramReplyDeliveryTransitionsTests.messageId,
                TelegramReplyDeliveryStatus.Claimed,
                2L,
                0,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                TelegramReplyDeliveryTransitionsTests.leaseToken1,
                leaseUntil,
                null
            ),
            new(
                TelegramReplyDeliveryTransitionsTests.messageId,
                TelegramReplyDeliveryStatus.Claimed,
                2L,
                1,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                null,
                leaseUntil,
                null
            ),
            new(
                TelegramReplyDeliveryTransitionsTests.messageId,
                TelegramReplyDeliveryStatus.Claimed,
                2L,
                1,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                Guid.Empty,
                leaseUntil,
                null
            ),
            new(
                TelegramReplyDeliveryTransitionsTests.messageId,
                TelegramReplyDeliveryStatus.Claimed,
                2L,
                1,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                TelegramReplyDeliveryTransitionsTests.leaseToken1,
                null,
                null
            ),
            new(
                TelegramReplyDeliveryTransitionsTests.messageId,
                TelegramReplyDeliveryStatus.Claimed,
                2L,
                1,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                TelegramReplyDeliveryTransitionsTests.leaseToken1,
                leaseUntil.ToOffset(TimeSpan.FromHours(1)),
                null
            ),
            new(
                TelegramReplyDeliveryTransitionsTests.messageId,
                TelegramReplyDeliveryStatus.Claimed,
                2L,
                1,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                TelegramReplyDeliveryTransitionsTests.leaseToken1,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                null
            ),
            new(
                TelegramReplyDeliveryTransitionsTests.messageId,
                TelegramReplyDeliveryStatus.Claimed,
                2L,
                1,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                TelegramReplyDeliveryTransitionsTests.leaseToken1,
                TelegramReplyDeliveryTransitionsTests.baseUtc.AddTicks(5L),
                null
            ),
            new(
                TelegramReplyDeliveryTransitionsTests.messageId,
                TelegramReplyDeliveryStatus.Claimed,
                2L,
                1,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                TelegramReplyDeliveryTransitionsTests.leaseToken1,
                leaseUntil,
                TelegramReplyDeliveryTransitionsTests.telegramOutputMessageId
            ),
            new(
                TelegramReplyDeliveryTransitionsTests.messageId,
                TelegramReplyDeliveryStatus.Sent,
                3L,
                0,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                null,
                null,
                TelegramReplyDeliveryTransitionsTests.telegramOutputMessageId
            ),
            new(
                TelegramReplyDeliveryTransitionsTests.messageId,
                TelegramReplyDeliveryStatus.Sent,
                3L,
                1,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                null,
                null,
                null
            ),
            new(
                TelegramReplyDeliveryTransitionsTests.messageId,
                TelegramReplyDeliveryStatus.Sent,
                3L,
                1,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                null,
                null,
                0L
            ),
            new(
                TelegramReplyDeliveryTransitionsTests.messageId,
                TelegramReplyDeliveryStatus.Sent,
                3L,
                1,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                null,
                null,
                -5L
            ),
            new(
                TelegramReplyDeliveryTransitionsTests.messageId,
                TelegramReplyDeliveryStatus.Sent,
                3L,
                1,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                TelegramReplyDeliveryTransitionsTests.leaseToken1,
                leaseUntil,
                TelegramReplyDeliveryTransitionsTests.telegramOutputMessageId
            ),
            new(
                TelegramReplyDeliveryTransitionsTests.messageId,
                TelegramReplyDeliveryStatus.Suppressed,
                3L,
                0,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                null,
                null,
                null
            ),
            new(
                TelegramReplyDeliveryTransitionsTests.messageId,
                TelegramReplyDeliveryStatus.Suppressed,
                3L,
                1,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                null,
                leaseUntil,
                null
            ),
            new(
                TelegramReplyDeliveryTransitionsTests.messageId,
                TelegramReplyDeliveryStatus.Suppressed,
                3L,
                1,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                null,
                null,
                TelegramReplyDeliveryTransitionsTests.telegramOutputMessageId
            ),
            new(
                TelegramReplyDeliveryTransitionsTests.messageId,
                (TelegramReplyDeliveryStatus)99,
                1L,
                1,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                null,
                null,
                null
            ),
            new(
                TelegramReplyDeliveryTransitionsTests.messageId,
                TelegramReplyDeliveryStatus.Pending,
                1L,
                0,
                TelegramReplyDeliveryTransitionsTests.baseUtc.ToOffset(TimeSpan.FromHours(1)),
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                null,
                null,
                null
            ),
            new(
                TelegramReplyDeliveryTransitionsTests.messageId,
                TelegramReplyDeliveryStatus.Pending,
                1L,
                0,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                TelegramReplyDeliveryTransitionsTests.baseUtc.ToOffset(TimeSpan.FromHours(-1)),
                null,
                null,
                null
            ),
            new(
                TelegramReplyDeliveryTransitionsTests.messageId,
                TelegramReplyDeliveryStatus.Pending,
                1L,
                0,
                TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(5),
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                null,
                null,
                null
            ),
        };

        foreach (var invalid in invalidStates)
        {
            var matchingFence = new TelegramReplyDeliveryLeaseFence(
                invalid?.MessageId ?? TelegramReplyDeliveryTransitionsTests.messageId,
                invalid?.Version ?? 1L,
                invalid?.LeaseToken ?? TelegramReplyDeliveryTransitionsTests.leaseToken1,
                invalid?.LeaseUntil ?? leaseUntil
            );

            Assert.False(
                TelegramReplyDeliveryTransitions.TryClaim(
                    invalid,
                    TelegramReplyDeliveryTransitionsTests.leaseToken2,
                    leaseUntil.AddSeconds(5),
                    leaseUntil.AddSeconds(35),
                    out var claimed,
                    out var fence
                )
            );
            Assert.Null(claimed);
            Assert.Null(fence);

            Assert.False(
                TelegramReplyDeliveryTransitions.TryMarkSent(
                    invalid,
                    matchingFence,
                    TelegramReplyDeliveryTransitionsTests.telegramOutputMessageId,
                    TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(1),
                    out var sent
                )
            );
            Assert.Null(sent);

            Assert.False(
                TelegramReplyDeliveryTransitions.TryReleaseForRetry(
                    invalid,
                    matchingFence,
                    TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(1),
                    out var released
                )
            );
            Assert.Null(released);

            Assert.False(
                TelegramReplyDeliveryTransitions.TrySuppress(
                    invalid,
                    matchingFence,
                    TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(1),
                    out var suppressed
                )
            );
            Assert.Null(suppressed);
        }
    }

    [Fact]
    public void Transitions_BadTimestampsAndBackwardsClocks_AreDenied()
    {
        var pending = TelegramReplyDeliveryTransitionsTests.CreatePending();
        var (claimed, fence) = TelegramReplyDeliveryTransitionsTests.CreateClaimed(
            claimedAt: TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(10),
            leaseUntil: TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(40)
        );
        var nonUtc = TelegramReplyDeliveryTransitionsTests
            .baseUtc.AddSeconds(12)
            .ToOffset(TimeSpan.FromHours(3));
        var backwardsFromPending = TelegramReplyDeliveryTransitionsTests.baseUtc.AddTicks(
            -TelegramReplyDeliveryTransitionsTests.postgresMicrosecondTicks
        );
        var backwardsFromClaimed = TelegramReplyDeliveryTransitionsTests
            .baseUtc.AddSeconds(10)
            .AddTicks(-TelegramReplyDeliveryTransitionsTests.postgresMicrosecondTicks);

        Assert.False(
            TelegramReplyDeliveryTransitions.TryClaim(
                pending,
                TelegramReplyDeliveryTransitionsTests.leaseToken1,
                nonUtc,
                TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(30),
                out var c1,
                out var f1
            )
        );
        Assert.Null(c1);
        Assert.Null(f1);

        Assert.False(
            TelegramReplyDeliveryTransitions.TryClaim(
                pending,
                TelegramReplyDeliveryTransitionsTests.leaseToken1,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                nonUtc.AddSeconds(30),
                out var c2,
                out var f2
            )
        );
        Assert.Null(c2);
        Assert.Null(f2);

        Assert.False(
            TelegramReplyDeliveryTransitions.TryClaim(
                pending,
                TelegramReplyDeliveryTransitionsTests.leaseToken1,
                backwardsFromPending,
                TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(30),
                out var c3,
                out var f3
            )
        );
        Assert.Null(c3);
        Assert.Null(f3);

        Assert.False(
            TelegramReplyDeliveryTransitions.TryMarkSent(
                claimed,
                fence,
                TelegramReplyDeliveryTransitionsTests.telegramOutputMessageId,
                nonUtc,
                out var s1
            )
        );
        Assert.Null(s1);
        Assert.False(
            TelegramReplyDeliveryTransitions.TryMarkSent(
                claimed,
                fence,
                TelegramReplyDeliveryTransitionsTests.telegramOutputMessageId,
                backwardsFromClaimed,
                out var s2
            )
        );
        Assert.Null(s2);

        Assert.False(
            TelegramReplyDeliveryTransitions.TryReleaseForRetry(
                claimed,
                fence,
                backwardsFromClaimed,
                out var r1
            )
        );
        Assert.Null(r1);
        Assert.False(
            TelegramReplyDeliveryTransitions.TrySuppress(
                claimed,
                fence,
                backwardsFromClaimed,
                out var p1
            )
        );
        Assert.Null(p1);
    }

    [Fact]
    public void VersionBoundaries_MaxMinusTwoAllowsClaimAndCompletion_MaxMinusOneDeniesClaim()
    {
        var pendingMaxMinusTwo = new TelegramReplyDeliveryState(
            TelegramReplyDeliveryTransitionsTests.messageId,
            TelegramReplyDeliveryStatus.Pending,
            long.MaxValue - 2L,
            1,
            TelegramReplyDeliveryTransitionsTests.baseUtc,
            TelegramReplyDeliveryTransitionsTests.baseUtc,
            null,
            null,
            null
        );

        Assert.True(
            TelegramReplyDeliveryTransitions.TryClaim(
                pendingMaxMinusTwo,
                TelegramReplyDeliveryTransitionsTests.leaseToken1,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(30),
                out var claimed,
                out var fence
            )
        );
        Assert.Equal(long.MaxValue - 1L, claimed.Version);
        Assert.Equal(long.MaxValue - 1L, fence.Version);

        Assert.True(
            TelegramReplyDeliveryTransitions.TryMarkSent(
                claimed,
                fence,
                TelegramReplyDeliveryTransitionsTests.telegramOutputMessageId,
                TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(1),
                out var sent
            )
        );
        Assert.Equal(long.MaxValue, sent.Version);

        var pendingMaxMinusOne = pendingMaxMinusTwo with { Version = long.MaxValue - 1L };
        Assert.False(
            TelegramReplyDeliveryTransitions.TryClaim(
                pendingMaxMinusOne,
                TelegramReplyDeliveryTransitionsTests.leaseToken1,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(30),
                out var deniedClaim,
                out var deniedFence
            )
        );
        Assert.Null(deniedClaim);
        Assert.Null(deniedFence);

        var claimedAtMax = claimed with { Version = long.MaxValue };
        var fenceAtMax = fence with { Version = long.MaxValue };
        Assert.False(
            TelegramReplyDeliveryTransitions.TryMarkSent(
                claimedAtMax,
                fenceAtMax,
                TelegramReplyDeliveryTransitionsTests.telegramOutputMessageId,
                TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(1),
                out var deniedSent
            )
        );
        Assert.Null(deniedSent);
        Assert.False(
            TelegramReplyDeliveryTransitions.TryReleaseForRetry(
                claimedAtMax,
                fenceAtMax,
                TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(1),
                out var deniedRelease
            )
        );
        Assert.Null(deniedRelease);
        Assert.False(
            TelegramReplyDeliveryTransitions.TrySuppress(
                claimedAtMax,
                fenceAtMax,
                TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(1),
                out var deniedSuppress
            )
        );
        Assert.Null(deniedSuppress);
    }

    [Fact]
    public void AttemptsBoundaries_MaxMinusOneClaims_MaxDeniesClaimButAllowsCompletion()
    {
        var pendingAtLimit = new TelegramReplyDeliveryState(
            TelegramReplyDeliveryTransitionsTests.messageId,
            TelegramReplyDeliveryStatus.Pending,
            10L,
            int.MaxValue - 1,
            TelegramReplyDeliveryTransitionsTests.baseUtc,
            TelegramReplyDeliveryTransitionsTests.baseUtc,
            null,
            null,
            null
        );

        Assert.True(
            TelegramReplyDeliveryTransitions.TryClaim(
                pendingAtLimit,
                TelegramReplyDeliveryTransitionsTests.leaseToken1,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(30),
                out var claimed,
                out var fence
            )
        );
        Assert.Equal(int.MaxValue, claimed.Attempts);

        var pendingOverflow = pendingAtLimit with { Attempts = int.MaxValue };
        Assert.False(
            TelegramReplyDeliveryTransitions.TryClaim(
                pendingOverflow,
                TelegramReplyDeliveryTransitionsTests.leaseToken1,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(30),
                out var deniedClaim,
                out var deniedFence
            )
        );
        Assert.Null(deniedClaim);
        Assert.Null(deniedFence);

        Assert.True(
            TelegramReplyDeliveryTransitions.TryMarkSent(
                claimed,
                fence,
                TelegramReplyDeliveryTransitionsTests.telegramOutputMessageId,
                TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(1),
                out var sent
            )
        );
        Assert.Equal(int.MaxValue, sent.Attempts);
    }

    [Fact]
    public void InvalidIds_EmptyLeaseTokenAndNonPositiveTelegramMessageId_AreDenied()
    {
        var pending = TelegramReplyDeliveryTransitionsTests.CreatePending();
        var (claimed, fence) = TelegramReplyDeliveryTransitionsTests.CreateClaimed();

        Assert.False(
            TelegramReplyDeliveryTransitions.TryClaim(
                pending,
                Guid.Empty,
                TelegramReplyDeliveryTransitionsTests.baseUtc,
                TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(30),
                out var c,
                out var f
            )
        );
        Assert.Null(c);
        Assert.Null(f);

        foreach (var badOutputId in new[] { 0L, -1L, long.MinValue })
        {
            Assert.False(
                TelegramReplyDeliveryTransitions.TryMarkSent(
                    claimed,
                    fence,
                    badOutputId,
                    TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(5),
                    out var s
                )
            );
            Assert.Null(s);
        }
    }

    [Fact]
    public void TerminalStates_SentAndSuppressed_RejectAllTransitions()
    {
        var (claimed, fence) = TelegramReplyDeliveryTransitionsTests.CreateClaimed();
        Assert.True(
            TelegramReplyDeliveryTransitions.TryMarkSent(
                claimed,
                fence,
                TelegramReplyDeliveryTransitionsTests.telegramOutputMessageId,
                TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(5),
                out var sent
            )
        );
        Assert.True(
            TelegramReplyDeliveryTransitions.TrySuppress(
                claimed,
                fence,
                TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(5),
                out var suppressed
            )
        );

        foreach (var terminal in new[] { sent, suppressed })
        {
            var terminalFence = new TelegramReplyDeliveryLeaseFence(
                terminal.MessageId,
                terminal.Version,
                TelegramReplyDeliveryTransitionsTests.leaseToken1,
                TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(30)
            );
            var now = TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(10);

            Assert.False(
                TelegramReplyDeliveryTransitions.TryClaim(
                    terminal,
                    TelegramReplyDeliveryTransitionsTests.leaseToken2,
                    now,
                    now.AddSeconds(30),
                    out var c,
                    out var f
                )
            );
            Assert.Null(c);
            Assert.Null(f);

            Assert.False(
                TelegramReplyDeliveryTransitions.TryMarkSent(
                    terminal,
                    terminalFence,
                    TelegramReplyDeliveryTransitionsTests.telegramOutputMessageId + 1L,
                    now,
                    out var s
                )
            );
            Assert.Null(s);

            Assert.False(
                TelegramReplyDeliveryTransitions.TryReleaseForRetry(
                    terminal,
                    terminalFence,
                    now,
                    out var r
                )
            );
            Assert.Null(r);

            Assert.False(
                TelegramReplyDeliveryTransitions.TrySuppress(
                    terminal,
                    terminalFence,
                    now,
                    out var p
                )
            );
            Assert.Null(p);
        }
    }

    [Fact]
    public void CompletionTransitions_WrongStatusPending_IsDenied()
    {
        var pending = TelegramReplyDeliveryTransitionsTests.CreatePending();
        var fence = new TelegramReplyDeliveryLeaseFence(
            pending.MessageId,
            pending.Version,
            TelegramReplyDeliveryTransitionsTests.leaseToken1,
            TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(30)
        );
        var now = TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(1);

        Assert.False(
            TelegramReplyDeliveryTransitions.TryMarkSent(
                pending,
                fence,
                TelegramReplyDeliveryTransitionsTests.telegramOutputMessageId,
                now,
                out var sent
            )
        );
        Assert.Null(sent);
        Assert.False(
            TelegramReplyDeliveryTransitions.TryReleaseForRetry(
                pending,
                fence,
                now,
                out var released
            )
        );
        Assert.Null(released);
        Assert.False(
            TelegramReplyDeliveryTransitions.TrySuppress(pending, fence, now, out var suppressed)
        );
        Assert.Null(suppressed);
    }

    private static TelegramReplyDeliveryState CreatePending()
    {
        var created = TelegramReplyDeliveryTransitions.TryCreatePending(
            TelegramReplyDeliveryTransitionsTests.messageId,
            TelegramReplyDeliveryTransitionsTests.baseUtc,
            out var state
        );
        Assert.True(created);
        Assert.NotNull(state);
        return state;
    }

    private static (
        TelegramReplyDeliveryState State,
        TelegramReplyDeliveryLeaseFence Fence
    ) CreateClaimed(DateTimeOffset? claimedAt = null, DateTimeOffset? leaseUntil = null)
    {
        var pending = TelegramReplyDeliveryTransitionsTests.CreatePending();
        var effectiveClaimedAt = claimedAt ?? TelegramReplyDeliveryTransitionsTests.baseUtc;
        var effectiveLeaseUntil =
            leaseUntil ?? TelegramReplyDeliveryTransitionsTests.baseUtc.AddSeconds(30);

        var claimed = TelegramReplyDeliveryTransitions.TryClaim(
            pending,
            TelegramReplyDeliveryTransitionsTests.leaseToken1,
            effectiveClaimedAt,
            effectiveLeaseUntil,
            out var updatedState,
            out var fence
        );
        Assert.True(claimed);
        Assert.NotNull(updatedState);
        Assert.NotNull(fence);
        return (updatedState, fence);
    }
}
