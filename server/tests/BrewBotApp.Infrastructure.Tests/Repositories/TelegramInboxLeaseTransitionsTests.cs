using System.Text.Json;
using BrewBotApp.Application.Communication.Telegram;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Repositories;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class TelegramInboxLeaseTransitionsTests
{
    private static readonly DateTimeOffset baseTime = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid inboxId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid tokenA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid tokenB = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid userA = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid userB = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid identityA = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly Guid identityB = Guid.Parse("66666666-6666-6666-6666-666666666666");

    [Fact]
    public void TryClaim_claims_clean_received_row_and_preserves_delivery_fields()
    {
        using var payload = JsonDocument.Parse("""{"update_id":42,"from":{"id":9001}}""");
        var row = CreateReceivedRow(rawUpdate: payload);
        var now = TelegramInboxLeaseTransitionsTests.baseTime.AddSeconds(5);
        var leaseUntil = now.AddSeconds(30);

        var claimed = TelegramInboxLeaseTransitions.TryClaim(
            row,
            TelegramInboxLeaseTransitionsTests.tokenA,
            now,
            leaseUntil,
            out var fence
        );

        Assert.True(claimed);
        Assert.NotNull(fence);
        Assert.Equal(
            new TelegramInboxLeaseFence(
                TelegramInboxLeaseTransitionsTests.inboxId,
                TelegramInboxLeaseTransitionsTests.tokenA,
                2L,
                leaseUntil
            ),
            fence
        );
        Assert.Equal(TelegramInboxLeaseTransitions.ClaimedStatus, row.Status);
        Assert.Equal(TelegramInboxLeaseTransitionsTests.tokenA, row.LeaseOwner);
        Assert.Equal(leaseUntil, row.LeaseUntil);
        Assert.Equal(1, row.Attempts);
        Assert.Equal(2L, row.ConcurrencyVersion);
        Assert.Equal(now, row.UpdatedAt);
        Assert.Equal(TelegramInboxLeaseTransitionsTests.inboxId, row.Id);
        Assert.Equal("primary-bot", row.BotKey);
        Assert.Equal(42L, row.UpdateId);
        Assert.Equal(9001L, row.TelegramUserId);
        Assert.Equal(7777L, row.ChatId);
        Assert.Null(row.VerifiedUserId);
        Assert.Same(payload, row.RawUpdate);
        Assert.Null(row.ErrorCode);
        Assert.Equal(TelegramInboxLeaseTransitionsTests.baseTime, row.CreatedAt);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    public void TryClaim_takes_over_expired_claimed_row_preserves_owner_and_blocks_stale_worker(
        int secondsPastExpiry
    )
    {
        var row = CreateReceivedRow();
        var claimTime = TelegramInboxLeaseTransitionsTests.baseTime.AddSeconds(1);
        var firstExpiry = claimTime.AddSeconds(30);

        Assert.True(
            TelegramInboxLeaseTransitions.TryClaim(
                row,
                TelegramInboxLeaseTransitionsTests.tokenA,
                claimTime,
                firstExpiry,
                out var fenceA
            )
        );
        Assert.True(
            TelegramInboxLeaseTransitions.TryBind(
                row,
                fenceA,
                9001L,
                new TelegramIdentityLink(
                    TelegramInboxLeaseTransitionsTests.userA,
                    TelegramInboxLeaseTransitionsTests.identityA
                ),
                claimTime.AddSeconds(2),
                out var boundFenceA
            )
        );

        var takeoverTime = firstExpiry.AddSeconds(secondsPastExpiry);
        var secondExpiry = takeoverTime.AddSeconds(30);

        var takenOver = TelegramInboxLeaseTransitions.TryClaim(
            row,
            TelegramInboxLeaseTransitionsTests.tokenB,
            takeoverTime,
            secondExpiry,
            out var fenceB
        );

        Assert.True(takenOver);
        Assert.NotNull(fenceB);
        Assert.Equal(
            new TelegramInboxLeaseFence(
                TelegramInboxLeaseTransitionsTests.inboxId,
                TelegramInboxLeaseTransitionsTests.tokenB,
                4L,
                secondExpiry
            ),
            fenceB
        );
        Assert.Equal(2, row.Attempts);
        Assert.Equal(4L, row.ConcurrencyVersion);
        Assert.Equal(TelegramInboxLeaseTransitionsTests.userA, row.VerifiedUserId);
        Assert.Equal(TelegramInboxLeaseTransitionsTests.tokenB, row.LeaseOwner);
        Assert.Equal(secondExpiry, row.LeaseUntil);
        Assert.Equal(takeoverTime, row.UpdatedAt);

        var snapshotAfterTakeover = RowSnapshot.Capture(row);
        Assert.False(
            TelegramInboxLeaseTransitions.TryBind(
                row,
                boundFenceA,
                9001L,
                new TelegramIdentityLink(
                    TelegramInboxLeaseTransitionsTests.userA,
                    TelegramInboxLeaseTransitionsTests.identityA
                ),
                takeoverTime.AddSeconds(1),
                out var staleRefreshed
            )
        );
        Assert.Null(staleRefreshed);
        Assert.False(
            TelegramInboxLeaseTransitions.TryReject(row, boundFenceA, takeoverTime.AddSeconds(1))
        );
        snapshotAfterTakeover.AssertEqual(row);
    }

    [Fact]
    public void TryBind_allows_legitimate_rebind_to_same_owner_and_refuses_different_owner_on_takeover()
    {
        var row = CreateReceivedRow();
        var t0 = TelegramInboxLeaseTransitionsTests.baseTime.AddSeconds(1);
        var expiry1 = t0.AddSeconds(10);

        Assert.True(
            TelegramInboxLeaseTransitions.TryClaim(
                row,
                TelegramInboxLeaseTransitionsTests.tokenA,
                t0,
                expiry1,
                out var fence1
            )
        );
        Assert.True(
            TelegramInboxLeaseTransitions.TryBind(
                row,
                fence1,
                9001L,
                new TelegramIdentityLink(
                    TelegramInboxLeaseTransitionsTests.userA,
                    TelegramInboxLeaseTransitionsTests.identityA
                ),
                t0.AddSeconds(1),
                out _
            )
        );

        var expiry2 = expiry1.AddSeconds(20);
        Assert.True(
            TelegramInboxLeaseTransitions.TryClaim(
                row,
                TelegramInboxLeaseTransitionsTests.tokenB,
                expiry1,
                expiry2,
                out var fence2
            )
        );

        var beforeMismatch = RowSnapshot.Capture(row);
        var mismatchBound = TelegramInboxLeaseTransitions.TryBind(
            row,
            fence2,
            9001L,
            new TelegramIdentityLink(
                TelegramInboxLeaseTransitionsTests.userB,
                TelegramInboxLeaseTransitionsTests.identityB
            ),
            expiry1.AddSeconds(1),
            out var mismatchFence
        );

        Assert.False(mismatchBound);
        Assert.Null(mismatchFence);
        beforeMismatch.AssertEqual(row);

        var rebindTime = expiry1.AddSeconds(2);
        var sameOwnerBound = TelegramInboxLeaseTransitions.TryBind(
            row,
            fence2,
            9001L,
            new TelegramIdentityLink(
                TelegramInboxLeaseTransitionsTests.userA,
                TelegramInboxLeaseTransitionsTests.identityA
            ),
            rebindTime,
            out var refreshedFence
        );

        Assert.True(sameOwnerBound);
        Assert.NotNull(refreshedFence);
        Assert.Equal(
            new TelegramInboxLeaseFence(
                TelegramInboxLeaseTransitionsTests.inboxId,
                TelegramInboxLeaseTransitionsTests.tokenB,
                5L,
                expiry2
            ),
            refreshedFence
        );
        Assert.Equal(TelegramInboxLeaseTransitionsTests.userA, row.VerifiedUserId);
        Assert.Equal(5L, row.ConcurrencyVersion);
        Assert.Equal(rebindTime, row.UpdatedAt);
    }

    [Fact]
    public void TryReject_clears_lease_and_sets_fixed_non_sensitive_reason_on_revocation()
    {
        var row = CreateReceivedRow();
        var t0 = TelegramInboxLeaseTransitionsTests.baseTime.AddSeconds(1);
        var expiry = t0.AddSeconds(30);

        Assert.True(
            TelegramInboxLeaseTransitions.TryClaim(
                row,
                TelegramInboxLeaseTransitionsTests.tokenA,
                t0,
                expiry,
                out var fence
            )
        );

        var rejectTime = t0.AddSeconds(5);
        var rejected = TelegramInboxLeaseTransitions.TryReject(row, fence, rejectTime);

        Assert.True(rejected);
        Assert.Equal(TelegramInboxLeaseTransitions.RejectedStatus, row.Status);
        Assert.Null(row.LeaseOwner);
        Assert.Null(row.LeaseUntil);
        Assert.Equal(TelegramInboxLeaseTransitions.AccessDeniedErrorCode, row.ErrorCode);
        Assert.Equal(3L, row.ConcurrencyVersion);
        Assert.Equal(rejectTime, row.UpdatedAt);
        Assert.Equal(1, row.Attempts);

        var snapshot = RowSnapshot.Capture(row);
        Assert.False(
            TelegramInboxLeaseTransitions.TryClaim(
                row,
                TelegramInboxLeaseTransitionsTests.tokenB,
                rejectTime.AddSeconds(1),
                rejectTime.AddSeconds(30),
                out var nextFence
            )
        );
        Assert.Null(nextFence);
        snapshot.AssertEqual(row);
    }

    [Theory]
    [MemberData(nameof(SubmicrosecondWindowCases))]
    public void Submicrosecond_windows_and_exact_expiry_use_postgres_microsecond_precision(
        string _,
        long nowTickOffset,
        long leaseUntilTickOffset,
        bool expectedClaimSuccess
    )
    {
        var row = CreateReceivedRow();
        var now = TelegramInboxLeaseTransitionsTests.baseTime.AddTicks(nowTickOffset);
        var leaseUntil = TelegramInboxLeaseTransitionsTests.baseTime.AddTicks(leaseUntilTickOffset);
        var before = RowSnapshot.Capture(row);

        var claimed = TelegramInboxLeaseTransitions.TryClaim(
            row,
            TelegramInboxLeaseTransitionsTests.tokenA,
            now,
            leaseUntil,
            out var fence
        );

        Assert.Equal(expectedClaimSuccess, claimed);
        if (!expectedClaimSuccess)
        {
            Assert.Null(fence);
            before.AssertEqual(row);
            return;
        }

        Assert.NotNull(fence);
        Assert.Equal(0L, fence.LeaseUntil.UtcTicks % 10L);
        Assert.Equal(0L, row.UpdatedAt.UtcTicks % 10L);
        Assert.Equal(fence.LeaseUntil, row.LeaseUntil);
    }

    public static IEnumerable<object[]> SubmicrosecondWindowCases()
    {
        yield return new object[] { "same_instant", 10L, 10L, false };
        yield return new object[] { "negative_window", 20L, 10L, false };
        yield return new object[] { "submicrosecond_same_bucket_9_ticks", 0L, 9L, false };
        yield return new object[] { "submicrosecond_same_bucket_5_ticks", 2L, 7L, false };
        yield return new object[] { "exact_one_microsecond_window", 0L, 10L, true };
        yield return new object[] { "cross_microsecond_boundary_1_tick", 9L, 10L, true };
    }

    [Theory]
    [InlineData(0L, false)]
    [InlineData(-1L, true)]
    [InlineData(9L, false)]
    [InlineData(-10L, true)]
    public void Exact_expiry_and_submicrosecond_fence_checks_control_live_vs_expired(
        long nowOffsetFromExpiryTicks,
        bool expectedLive
    )
    {
        var row = CreateReceivedRow();
        var claimAt = TelegramInboxLeaseTransitionsTests.baseTime;
        var expiry = claimAt.AddSeconds(10);

        Assert.True(
            TelegramInboxLeaseTransitions.TryClaim(
                row,
                TelegramInboxLeaseTransitionsTests.tokenA,
                claimAt,
                expiry,
                out var fence
            )
        );

        var checkAt = expiry.AddTicks(nowOffsetFromExpiryTicks);
        var before = RowSnapshot.Capture(row);

        var canTakeOver = TelegramInboxLeaseTransitions.TryClaim(
            row,
            TelegramInboxLeaseTransitionsTests.tokenB,
            checkAt,
            checkAt.AddSeconds(10),
            out var takeoverFence
        );

        Assert.Equal(!expectedLive, canTakeOver);
        if (expectedLive)
        {
            Assert.Null(takeoverFence);
            before.AssertEqual(row);
            Assert.True(
                TelegramInboxLeaseTransitions.TryBind(
                    row,
                    fence,
                    9001L,
                    new TelegramIdentityLink(
                        TelegramInboxLeaseTransitionsTests.userA,
                        TelegramInboxLeaseTransitionsTests.identityA
                    ),
                    checkAt,
                    out var refreshed
                )
            );
            Assert.NotNull(refreshed);
            Assert.True(TelegramInboxLeaseTransitions.TryReject(row, refreshed, checkAt));
        }
        else
        {
            Assert.NotNull(takeoverFence);
        }
    }

    [Fact]
    public void Exact_headroom_boundary_allows_claim_bind_and_reject_without_overflow()
    {
        var row = CreateReceivedRow(
            concurrencyVersion: long.MaxValue - 3L,
            attempts: int.MaxValue - 1
        );
        var t0 = TelegramInboxLeaseTransitionsTests.baseTime.AddSeconds(1);
        var expiry = t0.AddSeconds(30);

        Assert.True(
            TelegramInboxLeaseTransitions.TryClaim(
                row,
                TelegramInboxLeaseTransitionsTests.tokenA,
                t0,
                expiry,
                out var fence
            )
        );
        Assert.Equal(int.MaxValue, row.Attempts);
        Assert.Equal(long.MaxValue - 2L, row.ConcurrencyVersion);

        Assert.True(
            TelegramInboxLeaseTransitions.TryBind(
                row,
                fence,
                9001L,
                new TelegramIdentityLink(
                    TelegramInboxLeaseTransitionsTests.userA,
                    TelegramInboxLeaseTransitionsTests.identityA
                ),
                t0.AddSeconds(2),
                out var boundFence
            )
        );
        Assert.Equal(long.MaxValue - 1L, row.ConcurrencyVersion);

        Assert.True(TelegramInboxLeaseTransitions.TryReject(row, boundFence, t0.AddSeconds(3)));
        Assert.Equal(long.MaxValue, row.ConcurrencyVersion);
    }

    [Fact]
    public void TryProcess_transitions_bound_live_row_to_processed_clearing_lease_and_preserving_binding_and_attempts()
    {
        using var payload = JsonDocument.Parse("""{"message_id":77,"text":"/status"}""");
        var row = CreateReceivedRow(rawUpdate: payload, attempts: 1);
        var claimAt = TelegramInboxLeaseTransitionsTests.baseTime.AddSeconds(1);
        var expiry = claimAt.AddSeconds(30);

        Assert.True(
            TelegramInboxLeaseTransitions.TryClaim(
                row,
                TelegramInboxLeaseTransitionsTests.tokenA,
                claimAt,
                expiry,
                out var claimFence
            )
        );
        Assert.True(
            TelegramInboxLeaseTransitions.TryBind(
                row,
                claimFence,
                9001L,
                new TelegramIdentityLink(
                    TelegramInboxLeaseTransitionsTests.userA,
                    TelegramInboxLeaseTransitionsTests.identityA
                ),
                claimAt.AddSeconds(2),
                out var boundFence
            )
        );

        var processAt = claimAt.AddSeconds(5).AddTicks(9L);
        var processed = TelegramInboxLeaseTransitions.TryProcess(row, boundFence, processAt);

        Assert.True(processed);
        Assert.Equal(TelegramInboxLeaseTransitions.ProcessedStatus, row.Status);
        Assert.Null(row.LeaseOwner);
        Assert.Null(row.LeaseUntil);
        Assert.Null(row.ErrorCode);
        Assert.Equal(TelegramInboxLeaseTransitionsTests.userA, row.VerifiedUserId);
        Assert.Equal(2, row.Attempts);
        Assert.Equal(4L, row.ConcurrencyVersion);
        Assert.Equal(claimAt.AddSeconds(5), row.UpdatedAt);
        Assert.Equal(TelegramInboxLeaseTransitionsTests.inboxId, row.Id);
        Assert.Equal("primary-bot", row.BotKey);
        Assert.Equal(42L, row.UpdateId);
        Assert.Equal(9001L, row.TelegramUserId);
        Assert.Equal(7777L, row.ChatId);
        Assert.Same(payload, row.RawUpdate);
        Assert.Equal(TelegramInboxLeaseTransitionsTests.baseTime, row.CreatedAt);

        var snapshot = RowSnapshot.Capture(row);
        Assert.False(TelegramInboxLeaseTransitions.TryProcess(row, boundFence, processAt));
        Assert.False(
            TelegramInboxLeaseTransitions.TryClaim(
                row,
                TelegramInboxLeaseTransitionsTests.tokenB,
                processAt.AddSeconds(1),
                processAt.AddSeconds(30),
                out var nextFence
            )
        );
        Assert.Null(nextFence);
        snapshot.AssertEqual(row);
    }

    [Theory]
    [InlineData(-1L, true)]
    [InlineData(-10L, true)]
    [InlineData(0L, false)]
    [InlineData(9L, false)]
    public void TryProcess_honors_exact_expiry_cutoff_and_postgres_microseconds(
        long nowOffsetFromExpiryTicks,
        bool expectedSuccess
    )
    {
        var expiry = TelegramInboxLeaseTransitionsTests.baseTime.AddSeconds(20);
        var row = CreateClaimedRow(
            leaseUntil: expiry,
            verifiedUserId: TelegramInboxLeaseTransitionsTests.userA,
            concurrencyVersion: 3L
        );
        var fence = new TelegramInboxLeaseFence(
            TelegramInboxLeaseTransitionsTests.inboxId,
            TelegramInboxLeaseTransitionsTests.tokenA,
            3L,
            expiry
        );
        var before = RowSnapshot.Capture(row);

        var result = TelegramInboxLeaseTransitions.TryProcess(
            row,
            fence,
            expiry.AddTicks(nowOffsetFromExpiryTicks)
        );

        Assert.Equal(expectedSuccess, result);
        if (!expectedSuccess)
        {
            before.AssertEqual(row);
            return;
        }

        Assert.Equal(TelegramInboxLeaseTransitions.ProcessedStatus, row.Status);
        Assert.Null(row.LeaseOwner);
        Assert.Null(row.LeaseUntil);
        Assert.Equal(4L, row.ConcurrencyVersion);
        Assert.Equal(0L, row.UpdatedAt.UtcTicks % 10L);
    }

    [Fact]
    public void TryProcess_allows_exact_headroom_boundary_and_refuses_max_version()
    {
        var expiry = TelegramInboxLeaseTransitionsTests.baseTime.AddSeconds(30);
        var processAt = TelegramInboxLeaseTransitionsTests.baseTime.AddSeconds(5);

        var atHeadroom = CreateClaimedRow(
            leaseUntil: expiry,
            verifiedUserId: TelegramInboxLeaseTransitionsTests.userA,
            concurrencyVersion: long.MaxValue - 1L
        );
        var headroomFence = new TelegramInboxLeaseFence(
            TelegramInboxLeaseTransitionsTests.inboxId,
            TelegramInboxLeaseTransitionsTests.tokenA,
            long.MaxValue - 1L,
            expiry
        );
        Assert.True(TelegramInboxLeaseTransitions.TryProcess(atHeadroom, headroomFence, processAt));
        Assert.Equal(long.MaxValue, atHeadroom.ConcurrencyVersion);
        Assert.Equal(TelegramInboxLeaseTransitions.ProcessedStatus, atHeadroom.Status);

        var atMax = CreateClaimedRow(
            leaseUntil: expiry,
            verifiedUserId: TelegramInboxLeaseTransitionsTests.userA,
            concurrencyVersion: long.MaxValue
        );
        var maxFence = new TelegramInboxLeaseFence(
            TelegramInboxLeaseTransitionsTests.inboxId,
            TelegramInboxLeaseTransitionsTests.tokenA,
            long.MaxValue,
            expiry
        );
        var before = RowSnapshot.Capture(atMax);
        Assert.False(TelegramInboxLeaseTransitions.TryProcess(atMax, maxFence, processAt));
        before.AssertEqual(atMax);
    }

    [Theory]
    [MemberData(nameof(RefusedProcessCases))]
    public void TryProcess_refuses_unbound_stale_mismatched_invalid_or_terminal_rows_without_mutation(
        string _,
        Func<TelegramInboxRow> rowFactory,
        FenceSpec? fenceSpec,
        DateTimeOffset nowUtc
    )
    {
        var row = rowFactory();
        var fence = fenceSpec?.ToFence();
        var before = RowSnapshot.Capture(row);

        var result = TelegramInboxLeaseTransitions.TryProcess(row, fence, nowUtc);

        Assert.False(result);
        before.AssertEqual(row);
    }

    public static IEnumerable<object[]> RefusedProcessCases()
    {
        var t0 = TelegramInboxLeaseTransitionsTests.baseTime;
        var expiry = t0.AddSeconds(30);
        var liveNow = t0.AddSeconds(5);
        var validFence = new FenceSpec(
            TelegramInboxLeaseTransitionsTests.inboxId,
            TelegramInboxLeaseTransitionsTests.tokenA,
            3L,
            expiry
        );

        yield return new object[]
        {
            "unbound_null_verified_user",
            (Func<TelegramInboxRow>)(
                () =>
                    CreateClaimedRow(
                        leaseUntil: expiry,
                        verifiedUserId: null,
                        concurrencyVersion: 3L
                    )
            ),
            validFence,
            liveNow,
        };
        yield return new object[]
        {
            "empty_verified_user",
            (Func<TelegramInboxRow>)(
                () =>
                    CreateClaimedRow(
                        leaseUntil: expiry,
                        verifiedUserId: Guid.Empty,
                        concurrencyVersion: 3L
                    )
            ),
            validFence,
            liveNow,
        };
        yield return new object[]
        {
            "null_fence",
            (Func<TelegramInboxRow>)(
                () =>
                    CreateClaimedRow(
                        leaseUntil: expiry,
                        verifiedUserId: TelegramInboxLeaseTransitionsTests.userA,
                        concurrencyVersion: 3L
                    )
            ),
            null!,
            liveNow,
        };
        yield return new object[]
        {
            "wrong_inbox_id",
            (Func<TelegramInboxRow>)(
                () =>
                    CreateClaimedRow(
                        leaseUntil: expiry,
                        verifiedUserId: TelegramInboxLeaseTransitionsTests.userA,
                        concurrencyVersion: 3L
                    )
            ),
            validFence with
            {
                InboxId = Guid.NewGuid(),
            },
            liveNow,
        };
        yield return new object[]
        {
            "wrong_lease_token",
            (Func<TelegramInboxRow>)(
                () =>
                    CreateClaimedRow(
                        leaseUntil: expiry,
                        verifiedUserId: TelegramInboxLeaseTransitionsTests.userA,
                        concurrencyVersion: 3L
                    )
            ),
            validFence with
            {
                LeaseToken = TelegramInboxLeaseTransitionsTests.tokenB,
            },
            liveNow,
        };
        yield return new object[]
        {
            "stale_version",
            (Func<TelegramInboxRow>)(
                () =>
                    CreateClaimedRow(
                        leaseUntil: expiry,
                        verifiedUserId: TelegramInboxLeaseTransitionsTests.userA,
                        concurrencyVersion: 4L
                    )
            ),
            validFence,
            liveNow,
        };
        yield return new object[]
        {
            "mismatched_deadline",
            (Func<TelegramInboxRow>)(
                () =>
                    CreateClaimedRow(
                        leaseUntil: expiry.AddSeconds(1),
                        verifiedUserId: TelegramInboxLeaseTransitionsTests.userA,
                        concurrencyVersion: 3L
                    )
            ),
            validFence,
            liveNow,
        };
        yield return new object[]
        {
            "non_utc_now",
            (Func<TelegramInboxRow>)(
                () =>
                    CreateClaimedRow(
                        leaseUntil: expiry,
                        verifiedUserId: TelegramInboxLeaseTransitionsTests.userA,
                        concurrencyVersion: 3L
                    )
            ),
            validFence,
            liveNow.ToOffset(TimeSpan.FromHours(1)),
        };
        yield return new object[]
        {
            "moving_before_updated_at",
            (Func<TelegramInboxRow>)(
                () =>
                    CreateClaimedRow(
                        leaseUntil: expiry,
                        verifiedUserId: TelegramInboxLeaseTransitionsTests.userA,
                        updatedAt: liveNow.AddSeconds(1),
                        concurrencyVersion: 3L
                    )
            ),
            validFence,
            liveNow,
        };
        yield return new object[]
        {
            "with_error_code",
            (Func<TelegramInboxRow>)(
                () =>
                    CreateClaimedRow(
                        leaseUntil: expiry,
                        verifiedUserId: TelegramInboxLeaseTransitionsTests.userA,
                        errorCode: "access_denied",
                        concurrencyVersion: 3L
                    )
            ),
            validFence,
            liveNow,
        };
        yield return new object[]
        {
            "already_processed",
            (Func<TelegramInboxRow>)(
                () =>
                    CreateClaimedRow(
                        leaseUntil: expiry,
                        verifiedUserId: TelegramInboxLeaseTransitionsTests.userA,
                        status: TelegramInboxLeaseTransitions.ProcessedStatus,
                        concurrencyVersion: 3L
                    )
            ),
            validFence,
            liveNow,
        };
        yield return new object[]
        {
            "already_rejected",
            (Func<TelegramInboxRow>)(
                () =>
                    CreateClaimedRow(
                        leaseUntil: expiry,
                        verifiedUserId: TelegramInboxLeaseTransitionsTests.userA,
                        status: TelegramInboxLeaseTransitions.RejectedStatus,
                        concurrencyVersion: 3L
                    )
            ),
            validFence,
            liveNow,
        };
        yield return new object[]
        {
            "zero_attempts",
            (Func<TelegramInboxRow>)(
                () =>
                    CreateClaimedRow(
                        leaseUntil: expiry,
                        verifiedUserId: TelegramInboxLeaseTransitionsTests.userA,
                        attempts: 0,
                        concurrencyVersion: 3L
                    )
            ),
            validFence,
            liveNow,
        };
    }

    [Theory]
    [MemberData(nameof(RefusedClaimCases))]
    public void TryClaim_refuses_invalid_terminal_malformed_or_overflowing_rows_without_mutation(
        string _,
        Func<TelegramInboxRow> rowFactory,
        Guid token,
        DateTimeOffset nowUtc,
        DateTimeOffset leaseUntilUtc
    )
    {
        var row = rowFactory();
        var before = RowSnapshot.Capture(row);

        var result = TelegramInboxLeaseTransitions.TryClaim(
            row,
            token,
            nowUtc,
            leaseUntilUtc,
            out var fence
        );

        Assert.False(result);
        Assert.Null(fence);
        before.AssertEqual(row);
    }

    public static IEnumerable<object[]> RefusedClaimCases()
    {
        var t1 = TelegramInboxLeaseTransitionsTests.baseTime.AddSeconds(10);
        var t2 = t1.AddSeconds(30);

        yield return new object[]
        {
            "empty_lease_token",
            (Func<TelegramInboxRow>)(() => CreateReceivedRow()),
            Guid.Empty,
            t1,
            t2,
        };
        yield return new object[]
        {
            "non_utc_now",
            (Func<TelegramInboxRow>)(() => CreateReceivedRow()),
            TelegramInboxLeaseTransitionsTests.tokenA,
            new DateTimeOffset(2026, 12, 30, 14, 0, 10, TimeSpan.FromHours(2)),
            t2,
        };
        yield return new object[]
        {
            "non_utc_deadline",
            (Func<TelegramInboxRow>)(() => CreateReceivedRow()),
            TelegramInboxLeaseTransitionsTests.tokenA,
            t1,
            new DateTimeOffset(2026, 12, 30, 14, 0, 40, TimeSpan.FromHours(2)),
        };
        yield return new object[]
        {
            "moving_before_updated_at",
            (Func<TelegramInboxRow>)(() => CreateReceivedRow(updatedAt: t1)),
            TelegramInboxLeaseTransitionsTests.tokenA,
            t1.AddTicks(-10L),
            t2,
        };
        yield return new object[]
        {
            "live_claimed_row",
            (Func<TelegramInboxRow>)(() => CreateClaimedRow(leaseUntil: t1.AddSeconds(1))),
            TelegramInboxLeaseTransitionsTests.tokenB,
            t1,
            t2,
        };
        yield return new object[]
        {
            "expired_claimed_same_token",
            (Func<TelegramInboxRow>)(() => CreateClaimedRow(leaseUntil: t1)),
            TelegramInboxLeaseTransitionsTests.tokenA,
            t1,
            t2,
        };
        yield return new object[]
        {
            "terminal_processed",
            (Func<TelegramInboxRow>)(
                () => CreateReceivedRow(status: TelegramInboxLeaseTransitions.ProcessedStatus)
            ),
            TelegramInboxLeaseTransitionsTests.tokenA,
            t1,
            t2,
        };
        yield return new object[]
        {
            "terminal_rejected",
            (Func<TelegramInboxRow>)(
                () =>
                    CreateReceivedRow(
                        status: TelegramInboxLeaseTransitions.RejectedStatus,
                        errorCode: TelegramInboxLeaseTransitions.AccessDeniedErrorCode
                    )
            ),
            TelegramInboxLeaseTransitionsTests.tokenA,
            t1,
            t2,
        };
        yield return new object[]
        {
            "terminal_failed",
            (Func<TelegramInboxRow>)(
                () =>
                    CreateReceivedRow(
                        status: TelegramInboxLeaseTransitions.FailedStatus,
                        errorCode: "unexpected_failure"
                    )
            ),
            TelegramInboxLeaseTransitionsTests.tokenA,
            t1,
            t2,
        };
        yield return new object[]
        {
            "unknown_status",
            (Func<TelegramInboxRow>)(() => CreateReceivedRow(status: "Pending")),
            TelegramInboxLeaseTransitionsTests.tokenA,
            t1,
            t2,
        };
        yield return new object[]
        {
            "received_with_lease_owner",
            (Func<TelegramInboxRow>)(
                () => CreateReceivedRow(leaseOwner: TelegramInboxLeaseTransitionsTests.tokenA)
            ),
            TelegramInboxLeaseTransitionsTests.tokenB,
            t1,
            t2,
        };
        yield return new object[]
        {
            "received_with_lease_until",
            (Func<TelegramInboxRow>)(() => CreateReceivedRow(leaseUntil: t1)),
            TelegramInboxLeaseTransitionsTests.tokenA,
            t1,
            t2,
        };
        yield return new object[]
        {
            "received_with_error_code",
            (Func<TelegramInboxRow>)(() => CreateReceivedRow(errorCode: "stale_error")),
            TelegramInboxLeaseTransitionsTests.tokenA,
            t1,
            t2,
        };
        yield return new object[]
        {
            "claimed_missing_lease_owner",
            (Func<TelegramInboxRow>)(
                () => CreateClaimedRow(leaseUntil: t1, explicitNullLeaseOwner: true)
            ),
            TelegramInboxLeaseTransitionsTests.tokenB,
            t1,
            t2,
        };
        yield return new object[]
        {
            "claimed_empty_lease_owner",
            (Func<TelegramInboxRow>)(
                () => CreateClaimedRow(leaseUntil: t1, leaseOwner: Guid.Empty)
            ),
            TelegramInboxLeaseTransitionsTests.tokenB,
            t1,
            t2,
        };
        yield return new object[]
        {
            "claimed_with_error_code",
            (Func<TelegramInboxRow>)(
                () => CreateClaimedRow(leaseUntil: t1, errorCode: "stale_error")
            ),
            TelegramInboxLeaseTransitionsTests.tokenB,
            t1,
            t2,
        };
        yield return new object[]
        {
            "claimed_missing_lease_until",
            (Func<TelegramInboxRow>)(() => CreateClaimedRow(leaseUntil: null)),
            TelegramInboxLeaseTransitionsTests.tokenB,
            t1,
            t2,
        };
        yield return new object[]
        {
            "claimed_zero_attempts",
            (Func<TelegramInboxRow>)(() => CreateClaimedRow(leaseUntil: t1, attempts: 0)),
            TelegramInboxLeaseTransitionsTests.tokenB,
            t1,
            t2,
        };
        yield return new object[]
        {
            "empty_inbox_id",
            (Func<TelegramInboxRow>)(() => CreateReceivedRow(id: Guid.Empty)),
            TelegramInboxLeaseTransitionsTests.tokenA,
            t1,
            t2,
        };
        yield return new object[]
        {
            "blank_bot_key",
            (Func<TelegramInboxRow>)(() => CreateReceivedRow(botKey: "   ")),
            TelegramInboxLeaseTransitionsTests.tokenA,
            t1,
            t2,
        };
        yield return new object[]
        {
            "negative_attempts",
            (Func<TelegramInboxRow>)(() => CreateReceivedRow(attempts: -1)),
            TelegramInboxLeaseTransitionsTests.tokenA,
            t1,
            t2,
        };
        yield return new object[]
        {
            "non_positive_version",
            (Func<TelegramInboxRow>)(() => CreateReceivedRow(concurrencyVersion: 0L)),
            TelegramInboxLeaseTransitionsTests.tokenA,
            t1,
            t2,
        };
        yield return new object[]
        {
            "empty_verified_user_id",
            (Func<TelegramInboxRow>)(() => CreateReceivedRow(verifiedUserId: Guid.Empty)),
            TelegramInboxLeaseTransitionsTests.tokenA,
            t1,
            t2,
        };
        yield return new object[]
        {
            "attempts_overflow",
            (Func<TelegramInboxRow>)(() => CreateReceivedRow(attempts: int.MaxValue)),
            TelegramInboxLeaseTransitionsTests.tokenA,
            t1,
            t2,
        };
        yield return new object[]
        {
            "version_headroom_insufficient_max_minus_2",
            (Func<TelegramInboxRow>)(
                () => CreateReceivedRow(concurrencyVersion: long.MaxValue - 2L)
            ),
            TelegramInboxLeaseTransitionsTests.tokenA,
            t1,
            t2,
        };
        yield return new object[]
        {
            "version_headroom_insufficient_max",
            (Func<TelegramInboxRow>)(() => CreateReceivedRow(concurrencyVersion: long.MaxValue)),
            TelegramInboxLeaseTransitionsTests.tokenA,
            t1,
            t2,
        };
    }

    [Theory]
    [MemberData(nameof(RefusedBindCases))]
    public void TryBind_refuses_stale_mismatched_invalid_or_overflowing_transitions_without_mutation(
        string _,
        Func<TelegramInboxRow> rowFactory,
        FenceSpec? fenceSpec,
        long telegramUserId,
        TelegramIdentityLink? identityLink,
        DateTimeOffset nowUtc
    )
    {
        var row = rowFactory();
        var fence = fenceSpec?.ToFence();
        var before = RowSnapshot.Capture(row);

        var result = TelegramInboxLeaseTransitions.TryBind(
            row,
            fence,
            telegramUserId,
            identityLink,
            nowUtc,
            out var refreshedFence
        );

        Assert.False(result);
        Assert.Null(refreshedFence);
        before.AssertEqual(row);
    }

    public static IEnumerable<object[]> RefusedBindCases()
    {
        var t0 = TelegramInboxLeaseTransitionsTests.baseTime;
        var expiry = t0.AddSeconds(30);
        var liveNow = t0.AddSeconds(5);
        var validFence = new FenceSpec(
            TelegramInboxLeaseTransitionsTests.inboxId,
            TelegramInboxLeaseTransitionsTests.tokenA,
            2L,
            expiry
        );
        var validLink = new TelegramIdentityLink(
            TelegramInboxLeaseTransitionsTests.userA,
            TelegramInboxLeaseTransitionsTests.identityA
        );

        yield return new object[]
        {
            "null_fence",
            (Func<TelegramInboxRow>)(() => CreateClaimedRow(leaseUntil: expiry)),
            null!,
            9001L,
            validLink,
            liveNow,
        };
        yield return new object[]
        {
            "null_identity_link",
            (Func<TelegramInboxRow>)(() => CreateClaimedRow(leaseUntil: expiry)),
            validFence,
            9001L,
            null!,
            liveNow,
        };
        yield return new object[]
        {
            "empty_link_user_id",
            (Func<TelegramInboxRow>)(() => CreateClaimedRow(leaseUntil: expiry)),
            validFence,
            9001L,
            new TelegramIdentityLink(Guid.Empty, TelegramInboxLeaseTransitionsTests.identityA),
            liveNow,
        };
        yield return new object[]
        {
            "empty_link_identity_id",
            (Func<TelegramInboxRow>)(() => CreateClaimedRow(leaseUntil: expiry)),
            validFence,
            9001L,
            new TelegramIdentityLink(TelegramInboxLeaseTransitionsTests.userA, Guid.Empty),
            liveNow,
        };
        yield return new object[]
        {
            "sender_mismatch_even_matching_chat_id",
            (Func<TelegramInboxRow>)(
                () => CreateClaimedRow(leaseUntil: expiry, telegramUserId: 9001L, chatId: 7777L)
            ),
            validFence,
            7777L,
            validLink,
            liveNow,
        };
        yield return new object[]
        {
            "missing_row_telegram_user_id_with_chat_id_present",
            (Func<TelegramInboxRow>)(
                () => CreateClaimedRow(leaseUntil: expiry, telegramUserId: null, chatId: 7777L)
            ),
            validFence,
            7777L,
            validLink,
            liveNow,
        };
        yield return new object[]
        {
            "non_positive_telegram_user_id",
            (Func<TelegramInboxRow>)(
                () => CreateClaimedRow(leaseUntil: expiry, telegramUserId: 0L)
            ),
            validFence,
            0L,
            validLink,
            liveNow,
        };
        yield return new object[]
        {
            "wrong_fence_token",
            (Func<TelegramInboxRow>)(() => CreateClaimedRow(leaseUntil: expiry)),
            validFence with
            {
                LeaseToken = TelegramInboxLeaseTransitionsTests.tokenB,
            },
            9001L,
            validLink,
            liveNow,
        };
        yield return new object[]
        {
            "wrong_fence_version",
            (Func<TelegramInboxRow>)(() => CreateClaimedRow(leaseUntil: expiry)),
            validFence with
            {
                ConcurrencyVersion = 1L,
            },
            9001L,
            validLink,
            liveNow,
        };
        yield return new object[]
        {
            "wrong_fence_inbox_id",
            (Func<TelegramInboxRow>)(() => CreateClaimedRow(leaseUntil: expiry)),
            validFence with
            {
                InboxId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"),
            },
            9001L,
            validLink,
            liveNow,
        };
        yield return new object[]
        {
            "wrong_fence_expiry",
            (Func<TelegramInboxRow>)(() => CreateClaimedRow(leaseUntil: expiry)),
            validFence with
            {
                LeaseUntil = expiry.AddSeconds(1),
            },
            9001L,
            validLink,
            liveNow,
        };
        yield return new object[]
        {
            "expired_fence_exact_boundary",
            (Func<TelegramInboxRow>)(() => CreateClaimedRow(leaseUntil: expiry)),
            validFence,
            9001L,
            validLink,
            expiry,
        };
        yield return new object[]
        {
            "moving_before_updated_at",
            (Func<TelegramInboxRow>)(
                () => CreateClaimedRow(leaseUntil: expiry, updatedAt: liveNow.AddSeconds(1))
            ),
            validFence,
            9001L,
            validLink,
            liveNow,
        };
        yield return new object[]
        {
            "non_utc_now",
            (Func<TelegramInboxRow>)(() => CreateClaimedRow(leaseUntil: expiry)),
            validFence,
            9001L,
            validLink,
            new DateTimeOffset(2026, 12, 30, 14, 0, 5, TimeSpan.FromHours(2)),
        };
        yield return new object[]
        {
            "version_headroom_insufficient_max_minus_1",
            (Func<TelegramInboxRow>)(
                () => CreateClaimedRow(leaseUntil: expiry, concurrencyVersion: long.MaxValue - 1L)
            ),
            validFence with
            {
                ConcurrencyVersion = long.MaxValue - 1L,
            },
            9001L,
            validLink,
            liveNow,
        };
        yield return new object[]
        {
            "terminal_status_processed",
            (Func<TelegramInboxRow>)(
                () =>
                    CreateClaimedRow(
                        leaseUntil: expiry,
                        status: TelegramInboxLeaseTransitions.ProcessedStatus
                    )
            ),
            validFence,
            9001L,
            validLink,
            liveNow,
        };
    }

    [Theory]
    [MemberData(nameof(RefusedRejectCases))]
    public void TryReject_refuses_invalid_stale_expired_or_overflowing_transitions_without_mutation(
        string _,
        Func<TelegramInboxRow> rowFactory,
        FenceSpec? fenceSpec,
        DateTimeOffset nowUtc
    )
    {
        var row = rowFactory();
        var fence = fenceSpec?.ToFence();
        var before = RowSnapshot.Capture(row);

        var result = TelegramInboxLeaseTransitions.TryReject(row, fence, nowUtc);

        Assert.False(result);
        before.AssertEqual(row);
    }

    public static IEnumerable<object[]> RefusedRejectCases()
    {
        var t0 = TelegramInboxLeaseTransitionsTests.baseTime;
        var expiry = t0.AddSeconds(30);
        var liveNow = t0.AddSeconds(5);
        var validFence = new FenceSpec(
            TelegramInboxLeaseTransitionsTests.inboxId,
            TelegramInboxLeaseTransitionsTests.tokenA,
            2L,
            expiry
        );

        yield return new object[]
        {
            "null_fence",
            (Func<TelegramInboxRow>)(() => CreateClaimedRow(leaseUntil: expiry)),
            null!,
            liveNow,
        };
        yield return new object[]
        {
            "expired_fence",
            (Func<TelegramInboxRow>)(() => CreateClaimedRow(leaseUntil: expiry)),
            validFence,
            expiry,
        };
        yield return new object[]
        {
            "stale_token",
            (Func<TelegramInboxRow>)(() => CreateClaimedRow(leaseUntil: expiry)),
            validFence with
            {
                LeaseToken = TelegramInboxLeaseTransitionsTests.tokenB,
            },
            liveNow,
        };
        yield return new object[]
        {
            "stale_version",
            (Func<TelegramInboxRow>)(() => CreateClaimedRow(leaseUntil: expiry)),
            validFence with
            {
                ConcurrencyVersion = 1L,
            },
            liveNow,
        };
        yield return new object[]
        {
            "moving_before_updated_at",
            (Func<TelegramInboxRow>)(
                () => CreateClaimedRow(leaseUntil: expiry, updatedAt: liveNow.AddSeconds(1))
            ),
            validFence,
            liveNow,
        };
        yield return new object[]
        {
            "non_utc_now",
            (Func<TelegramInboxRow>)(() => CreateClaimedRow(leaseUntil: expiry)),
            validFence,
            new DateTimeOffset(2026, 12, 30, 14, 0, 5, TimeSpan.FromHours(2)),
        };
        yield return new object[]
        {
            "version_overflow",
            (Func<TelegramInboxRow>)(
                () => CreateClaimedRow(leaseUntil: expiry, concurrencyVersion: long.MaxValue)
            ),
            validFence with
            {
                ConcurrencyVersion = long.MaxValue,
            },
            liveNow,
        };
        yield return new object[]
        {
            "received_row_cannot_reject",
            (Func<TelegramInboxRow>)(() => CreateReceivedRow()),
            validFence with
            {
                ConcurrencyVersion = 1L,
            },
            liveNow,
        };
        yield return new object[]
        {
            "processed_row_cannot_reject",
            (Func<TelegramInboxRow>)(
                () =>
                    CreateClaimedRow(
                        leaseUntil: expiry,
                        status: TelegramInboxLeaseTransitions.ProcessedStatus
                    )
            ),
            validFence,
            liveNow,
        };
    }

    [Fact]
    public void Null_row_throws_argument_null_exception()
    {
        var fence = new TelegramInboxLeaseFence(
            TelegramInboxLeaseTransitionsTests.inboxId,
            TelegramInboxLeaseTransitionsTests.tokenA,
            2L,
            TelegramInboxLeaseTransitionsTests.baseTime.AddSeconds(30)
        );
        var link = new TelegramIdentityLink(
            TelegramInboxLeaseTransitionsTests.userA,
            TelegramInboxLeaseTransitionsTests.identityA
        );

        Assert.Throws<ArgumentNullException>(() =>
            TelegramInboxLeaseTransitions.TryClaim(
                null!,
                TelegramInboxLeaseTransitionsTests.tokenA,
                TelegramInboxLeaseTransitionsTests.baseTime,
                TelegramInboxLeaseTransitionsTests.baseTime.AddSeconds(30),
                out _
            )
        );
        Assert.Throws<ArgumentNullException>(() =>
            TelegramInboxLeaseTransitions.TryBind(
                null!,
                fence,
                9001L,
                link,
                TelegramInboxLeaseTransitionsTests.baseTime,
                out _
            )
        );
        Assert.Throws<ArgumentNullException>(() =>
            TelegramInboxLeaseTransitions.TryReject(
                null!,
                fence,
                TelegramInboxLeaseTransitionsTests.baseTime
            )
        );
    }

    private static TelegramInboxRow CreateReceivedRow(
        Guid? id = null,
        string botKey = "primary-bot",
        long updateId = 42L,
        long? telegramUserId = 9001L,
        Guid? verifiedUserId = null,
        long? chatId = 7777L,
        string status = TelegramInboxLeaseTransitions.ReceivedStatus,
        JsonDocument? rawUpdate = null,
        DateTimeOffset? leaseUntil = null,
        Guid? leaseOwner = null,
        int attempts = 0,
        string? errorCode = null,
        DateTimeOffset? updatedAt = null,
        long concurrencyVersion = 1L
    )
    {
        return new TelegramInboxRow
        {
            Id = id ?? TelegramInboxLeaseTransitionsTests.inboxId,
            BotKey = botKey,
            UpdateId = updateId,
            TelegramUserId = telegramUserId,
            VerifiedUserId = verifiedUserId,
            ChatId = chatId,
            Status = status,
            RawUpdate = rawUpdate,
            LeaseUntil = leaseUntil,
            LeaseOwner = leaseOwner,
            Attempts = attempts,
            ErrorCode = errorCode,
            CreatedAt = TelegramInboxLeaseTransitionsTests.baseTime,
            UpdatedAt = updatedAt ?? TelegramInboxLeaseTransitionsTests.baseTime,
            ConcurrencyVersion = concurrencyVersion,
        };
    }

    private static TelegramInboxRow CreateClaimedRow(
        DateTimeOffset? leaseUntil,
        Guid? leaseOwner = null,
        bool explicitNullLeaseOwner = false,
        long? telegramUserId = 9001L,
        long? chatId = 7777L,
        Guid? verifiedUserId = null,
        string status = TelegramInboxLeaseTransitions.ClaimedStatus,
        int attempts = 1,
        string? errorCode = null,
        DateTimeOffset? updatedAt = null,
        long concurrencyVersion = 2L
    )
    {
        return new TelegramInboxRow
        {
            Id = TelegramInboxLeaseTransitionsTests.inboxId,
            BotKey = "primary-bot",
            UpdateId = 42L,
            TelegramUserId = telegramUserId,
            VerifiedUserId = verifiedUserId,
            ChatId = chatId,
            Status = status,
            RawUpdate = null,
            LeaseUntil = leaseUntil,
            LeaseOwner = explicitNullLeaseOwner
                ? null
                : (leaseOwner ?? TelegramInboxLeaseTransitionsTests.tokenA),
            Attempts = attempts,
            ErrorCode = errorCode,
            CreatedAt = TelegramInboxLeaseTransitionsTests.baseTime,
            UpdatedAt = updatedAt ?? TelegramInboxLeaseTransitionsTests.baseTime,
            ConcurrencyVersion = concurrencyVersion,
        };
    }

    public sealed record FenceSpec(
        Guid InboxId,
        Guid LeaseToken,
        long ConcurrencyVersion,
        DateTimeOffset LeaseUntil
    )
    {
        internal TelegramInboxLeaseFence ToFence()
        {
            return new TelegramInboxLeaseFence(
                this.InboxId,
                this.LeaseToken,
                this.ConcurrencyVersion,
                this.LeaseUntil
            );
        }
    }

    private sealed record RowSnapshot(
        Guid Id,
        string BotKey,
        long UpdateId,
        long? TelegramUserId,
        Guid? VerifiedUserId,
        long? ChatId,
        string Status,
        JsonDocument? RawUpdate,
        DateTimeOffset? LeaseUntil,
        Guid? LeaseOwner,
        int Attempts,
        string? ErrorCode,
        DateTimeOffset CreatedAt,
        DateTimeOffset UpdatedAt,
        long ConcurrencyVersion
    )
    {
        public static RowSnapshot Capture(TelegramInboxRow row)
        {
            return new RowSnapshot(
                row.Id,
                row.BotKey,
                row.UpdateId,
                row.TelegramUserId,
                row.VerifiedUserId,
                row.ChatId,
                row.Status,
                row.RawUpdate,
                row.LeaseUntil,
                row.LeaseOwner,
                row.Attempts,
                row.ErrorCode,
                row.CreatedAt,
                row.UpdatedAt,
                row.ConcurrencyVersion
            );
        }

        public void AssertEqual(TelegramInboxRow row)
        {
            Assert.Equal(this.Id, row.Id);
            Assert.Equal(this.BotKey, row.BotKey);
            Assert.Equal(this.UpdateId, row.UpdateId);
            Assert.Equal(this.TelegramUserId, row.TelegramUserId);
            Assert.Equal(this.VerifiedUserId, row.VerifiedUserId);
            Assert.Equal(this.ChatId, row.ChatId);
            Assert.Equal(this.Status, row.Status);
            Assert.Same(this.RawUpdate, row.RawUpdate);
            Assert.Equal(this.LeaseUntil, row.LeaseUntil);
            Assert.Equal(this.LeaseOwner, row.LeaseOwner);
            Assert.Equal(this.Attempts, row.Attempts);
            Assert.Equal(this.ErrorCode, row.ErrorCode);
            Assert.Equal(this.CreatedAt, row.CreatedAt);
            Assert.Equal(this.UpdatedAt, row.UpdatedAt);
            Assert.Equal(this.ConcurrencyVersion, row.ConcurrencyVersion);
        }
    }
}
