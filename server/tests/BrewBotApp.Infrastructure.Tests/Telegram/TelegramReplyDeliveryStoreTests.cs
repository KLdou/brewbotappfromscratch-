using BrewBotApp.Application.Communication.Telegram;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.Infrastructure.Telegram;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests.Telegram;

public sealed class TelegramReplyDeliveryStoreTests
{
    private const string botKey = "brew-bot";
    private const long senderUserId = 880001L;
    private const long telegramMessageId = 92001L;
    private const string exactInputText = "  /status 🍺\nnow  ";
    private const string validReplyText = "Brew session selection required.";
    private const string unusedConnectionString =
        "Host=127.0.0.1;Port=1;Database=unused_delivery_test;Username=unused";

    private static readonly DateTimeOffset baseTime = new(2026, 12, 31, 0, 0, 0, TimeSpan.Zero);
    private static readonly Guid userA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid userB = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid identityA = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid identityB = Guid.Parse("34343434-3434-3434-3434-343434343434");
    private static readonly Guid inboxA = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid leaseToken = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private static readonly Guid conversationId = Guid.Parse(
        "77777777-7777-7777-7777-777777777777"
    );
    private static readonly Guid messageId = Guid.Parse("88888888-8888-8888-8888-888888888888");
    private static readonly Guid outboxId = Guid.Parse("99999999-9999-9999-9999-999999999999");

    [Fact]
    public async Task AddTelegramSlashReads_registers_scoped_delivery_store_only_for_opt_in_slash_scopes_and_no_sender_or_worker()
    {
        var defaultServices = new ServiceCollection();
        defaultServices.AddBrewBotApplication();
        defaultServices.AddBrewBotPersistence(unusedConnectionString);

        Assert.DoesNotContain(
            defaultServices,
            d => d.ServiceType == typeof(ITelegramReplyDeliveryStore)
        );
        Assert.DoesNotContain(
            defaultServices,
            d => d.ServiceType == typeof(ITelegramPlainTextSender)
        );
        Assert.DoesNotContain(
            defaultServices,
            d => d.ServiceType == typeof(TelegramReplyDeliveryWorker)
        );

        var slashServices = new ServiceCollection();
        slashServices.AddBrewBotApplication();
        slashServices.AddBrewBotPersistence(unusedConnectionString);
        slashServices.AddTelegramSlashReads();

        var descriptor = Assert.Single(
            slashServices,
            d => d.ServiceType == typeof(ITelegramReplyDeliveryStore)
        );
        Assert.Equal(ServiceLifetime.Scoped, descriptor.Lifetime);
        Assert.Equal(typeof(TelegramReplyDeliveryStore), descriptor.ImplementationType);
        Assert.DoesNotContain(
            slashServices,
            d => d.ServiceType == typeof(ITelegramPlainTextSender)
        );
        Assert.DoesNotContain(
            slashServices,
            d => d.ServiceType == typeof(TelegramReplyDeliveryWorker)
        );

        await using var provider = slashServices.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
        await using var scope1 = provider.CreateAsyncScope();
        await using var scope2 = provider.CreateAsyncScope();
        var s1a = scope1.ServiceProvider.GetRequiredService<ITelegramReplyDeliveryStore>();
        var s1b = scope1.ServiceProvider.GetRequiredService<ITelegramReplyDeliveryStore>();
        var s2 = scope2.ServiceProvider.GetRequiredService<ITelegramReplyDeliveryStore>();
        Assert.IsType<TelegramReplyDeliveryStore>(s1a);
        Assert.Same(s1a, s1b);
        Assert.NotSame(s1a, s2);
    }

    [Fact]
    public async Task AddTelegramSlashReads_uses_TryAddScoped_and_preserves_custom_delivery_store()
    {
        var custom = new NoopDeliveryStore();
        var services = new ServiceCollection();
        services.AddBrewBotApplication();
        services.AddBrewBotPersistence(unusedConnectionString);
        services.AddScoped<ITelegramReplyDeliveryStore>(_ => custom);
        services.AddTelegramSlashReads();

        await using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
        await using var scope = provider.CreateAsyncScope();
        Assert.Same(
            custom,
            scope.ServiceProvider.GetRequiredService<ITelegramReplyDeliveryStore>()
        );
    }

    [Fact]
    public async Task Store_validates_arguments_and_cancellation_before_opening_transaction_without_leaking_botKey()
    {
        var unitOfWork = new FailingUnitOfWork();
        await using var db = CreateUnconnectedContext();
        var clock = new FixedTimeProvider(baseTime);
        var store = new TelegramReplyDeliveryStore(unitOfWork, db, clock, new UnusedResolver());
        var validFence = CreateFence();

        foreach (var badBotKey in new[] { "", " ", " bot", "bot ", "bot\0key" })
        {
            var exClaim = await Assert.ThrowsAsync<ArgumentException>(() =>
                store.TryClaimAsync(badBotKey, messageId, TimeSpan.FromMinutes(1))
            );
            var exRead = await Assert.ThrowsAsync<ArgumentException>(() =>
                store.ReadForSendAsync(badBotKey, validFence)
            );
            var exSuppress = await Assert.ThrowsAsync<ArgumentException>(() =>
                store.TrySuppressAsync(badBotKey, validFence)
            );
            var exSent = await Assert.ThrowsAsync<ArgumentException>(() =>
                store.TryMarkSentAsync(badBotKey, validFence, 100L)
            );
            var exRelease = await Assert.ThrowsAsync<ArgumentException>(() =>
                store.TryReleaseForRetryAsync(badBotKey, validFence)
            );

            if (!string.IsNullOrWhiteSpace(badBotKey))
            {
                foreach (var ex in new[] { exClaim, exRead, exSuppress, exSent, exRelease })
                {
                    Assert.DoesNotContain(badBotKey, ex.Message, StringComparison.Ordinal);
                }
            }
        }

        await Assert.ThrowsAsync<ArgumentException>(() =>
            store.TryClaimAsync(botKey, Guid.Empty, TimeSpan.FromMinutes(1))
        );
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            store.TryClaimAsync(botKey, messageId, TimeSpan.Zero)
        );
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            store.TryClaimAsync(botKey, messageId, TimeSpan.FromTicks(9L))
        );
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            store.TryClaimAsync(botKey, messageId, TimeSpan.FromSeconds(-1))
        );

        var maxClockStore = new TelegramReplyDeliveryStore(
            unitOfWork,
            db,
            new FixedTimeProvider(DateTimeOffset.MaxValue.AddSeconds(-5)),
            new UnusedResolver()
        );
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            maxClockStore.TryClaimAsync(botKey, messageId, TimeSpan.FromSeconds(30))
        );

        using (var cts = new CancellationTokenSource())
        {
            cts.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                store.TryClaimAsync(botKey, messageId, TimeSpan.FromMinutes(1), cts.Token)
            );
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                store.ReadForSendAsync(botKey, validFence, cts.Token)
            );
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                store.TrySuppressAsync(botKey, validFence, cts.Token)
            );
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                store.TryMarkSentAsync(botKey, validFence, 100L, cts.Token)
            );
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                store.TryReleaseForRetryAsync(botKey, validFence, cts.Token)
            );
        }

        Assert.Equal(0, unitOfWork.BeginCalls);
    }

    [Fact]
    public async Task Store_rejects_invalid_fences_non_positive_telegram_id_and_non_utc_clock_before_opening_transaction()
    {
        var unitOfWork = new FailingUnitOfWork();
        await using var db = CreateUnconnectedContext();
        var store = new TelegramReplyDeliveryStore(
            unitOfWork,
            db,
            new FixedTimeProvider(baseTime),
            new UnusedResolver()
        );
        var invalidFence = CreateFence() with { Version = 0L };

        Assert.Equal(
            TelegramReplyDeliveryReadStatus.Unavailable,
            (await store.ReadForSendAsync(botKey, invalidFence)).Status
        );
        Assert.Null((await store.ReadForSendAsync(botKey, invalidFence)).Snapshot);
        Assert.False(await store.TrySuppressAsync(botKey, invalidFence));
        Assert.False(await store.TryReleaseForRetryAsync(botKey, invalidFence));
        Assert.False(await store.TryMarkSentAsync(botKey, invalidFence, 100L));
        Assert.False(await store.TryMarkSentAsync(botKey, CreateFence(), 0L));
        Assert.False(await store.TryMarkSentAsync(botKey, CreateFence(), -5L));

        var nonUtcStore = new TelegramReplyDeliveryStore(
            unitOfWork,
            db,
            new FixedTimeProvider(new DateTimeOffset(baseTime.DateTime, TimeSpan.FromHours(3))),
            new UnusedResolver()
        );
        Assert.Null(await nonUtcStore.TryClaimAsync(botKey, messageId, TimeSpan.FromMinutes(1)));
        Assert.Equal(0, unitOfWork.BeginCalls);
    }

    [Theory]
    [InlineData(1L)]
    [InlineData(9L)]
    public async Task Store_rejects_non_microsecond_aligned_fences_without_transaction_snapshot_or_effects(
        long extraTicks
    )
    {
        var unitOfWork = new FailingUnitOfWork();
        await using var db = CreateUnconnectedContext();
        var store = new TelegramReplyDeliveryStore(
            unitOfWork,
            db,
            new FixedTimeProvider(baseTime),
            new UnusedResolver()
        );
        var unalignedFence = CreateFence() with
        {
            LeaseUntil = CreateFence().LeaseUntil.AddTicks(extraTicks),
        };

        var read = await store.ReadForSendAsync(botKey, unalignedFence);
        Assert.Equal(TelegramReplyDeliveryReadStatus.Unavailable, read.Status);
        Assert.Null(read.Snapshot);
        Assert.False(await store.TrySuppressAsync(botKey, unalignedFence));
        Assert.False(await store.TryReleaseForRetryAsync(botKey, unalignedFence));
        Assert.False(await store.TryMarkSentAsync(botKey, unalignedFence, 100L));
        Assert.Equal(0, unitOfWork.BeginCalls);
        Assert.Empty(db.ChangeTracker.Entries());
    }

    [Fact]
    public async Task Store_refuses_dirty_or_already_tracked_scope_without_opening_transaction_or_leaking_payload()
    {
        var unitOfWork = new FailingUnitOfWork();
        await using var db = CreateUnconnectedContext();
        var store = new TelegramReplyDeliveryStore(
            unitOfWork,
            db,
            new FixedTimeProvider(baseTime),
            new UnusedResolver()
        );
        const string sensitiveReply = "secret-delivery-reply-sentinel";
        var validFence = CreateFence();

        db.Set<TelegramReplyOutboxRow>().Add(CreateOutboxRow(plainText: sensitiveReply));

        var exClaim = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.TryClaimAsync(botKey, messageId, TimeSpan.FromMinutes(1))
        );
        var exRead = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.ReadForSendAsync(botKey, validFence)
        );
        var exSuppress = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.TrySuppressAsync(botKey, validFence)
        );
        var exSent = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.TryMarkSentAsync(botKey, validFence, 100L)
        );
        var exRelease = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.TryReleaseForRetryAsync(botKey, validFence)
        );

        foreach (var ex in new[] { exClaim, exRead, exSuppress, exSent, exRelease })
        {
            Assert.DoesNotContain(sensitiveReply, ex.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(userA.ToString(), ex.Message, StringComparison.Ordinal);
        }

        db.ChangeTracker.Clear();
        db.Set<TelegramReplyOutboxRow>().Attach(CreateOutboxRow(plainText: sensitiveReply));

        var exTracked = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.TryMarkSentAsync(botKey, validFence, 100L)
        );
        Assert.DoesNotContain(sensitiveReply, exTracked.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(userA.ToString(), exTracked.Message, StringComparison.Ordinal);
        Assert.Equal(0, unitOfWork.BeginCalls);
    }

    [Theory]
    [InlineData("Pending", true, (int)TelegramReplyDeliveryStatus.Pending)]
    [InlineData("Claimed", true, (int)TelegramReplyDeliveryStatus.Claimed)]
    [InlineData("Sent", true, (int)TelegramReplyDeliveryStatus.Sent)]
    [InlineData("Suppressed", true, (int)TelegramReplyDeliveryStatus.Suppressed)]
    [InlineData("pending", false, -1)]
    [InlineData("Unknown", false, -1)]
    [InlineData("", false, -1)]
    [InlineData(null, false, -1)]
    public void TryParseOutboxStatus_matches_exact_ordinal_values(
        string? rawStatus,
        bool expected,
        int expectedParsedValue
    )
    {
        var ok = TelegramReplySourceValidation.TryParseOutboxStatus(rawStatus, out var parsed);
        Assert.Equal(expected, ok);
        if (expected)
        {
            Assert.Equal((TelegramReplyDeliveryStatus)expectedParsedValue, parsed);
        }
    }

    [Fact]
    public void IsValidDeliveryFence_enforces_message_version_token_and_utc_offset()
    {
        Assert.True(TelegramReplySourceValidation.IsValidDeliveryFence(CreateFence()));
        Assert.False(TelegramReplySourceValidation.IsValidDeliveryFence(null));
        Assert.False(
            TelegramReplySourceValidation.IsValidDeliveryFence(
                CreateFence() with
                {
                    MessageId = Guid.Empty,
                }
            )
        );
        Assert.False(
            TelegramReplySourceValidation.IsValidDeliveryFence(CreateFence() with { Version = 0L })
        );
        Assert.False(
            TelegramReplySourceValidation.IsValidDeliveryFence(
                CreateFence() with
                {
                    Version = long.MaxValue,
                }
            )
        );
        Assert.False(
            TelegramReplySourceValidation.IsValidDeliveryFence(
                CreateFence() with
                {
                    LeaseToken = Guid.Empty,
                }
            )
        );
        Assert.False(
            TelegramReplySourceValidation.IsValidDeliveryFence(
                CreateFence() with
                {
                    LeaseUntil = new DateTimeOffset(baseTime.DateTime, TimeSpan.FromHours(3)),
                }
            )
        );
        Assert.False(
            TelegramReplySourceValidation.IsValidDeliveryFence(
                CreateFence() with
                {
                    LeaseUntil = CreateFence().LeaseUntil.AddTicks(1L),
                }
            )
        );
        Assert.False(
            TelegramReplySourceValidation.IsValidDeliveryFence(
                CreateFence() with
                {
                    LeaseUntil = CreateFence().LeaseUntil.AddTicks(9L),
                }
            )
        );
    }

    [Fact]
    public void TryMapOutboxState_accepts_coherent_states_and_rejects_corrupt_or_mismatched_rows()
    {
        Assert.True(
            TelegramReplySourceValidation.TryMapOutboxState(
                CreateOutboxRow(status: "Pending", attempts: 0),
                userA,
                messageId,
                out var pending
            )
        );
        Assert.Equal(TelegramReplyDeliveryStatus.Pending, pending.Status);
        Assert.Equal(1L, pending.Version);

        var claimedRow = CreateOutboxRow(
            status: "Claimed",
            attempts: 1,
            token: leaseToken,
            leaseUntil: baseTime.AddMinutes(2),
            version: 2L
        );
        Assert.True(
            TelegramReplySourceValidation.TryMapOutboxState(
                claimedRow,
                userA,
                messageId,
                out var claimed
            )
        );
        Assert.Equal(TelegramReplyDeliveryStatus.Claimed, claimed.Status);
        Assert.Equal(leaseToken, claimed.LeaseToken);

        var sentRow = CreateOutboxRow(status: "Sent", attempts: 2, sentId: 54321L, version: 3L);
        Assert.True(
            TelegramReplySourceValidation.TryMapOutboxState(sentRow, userA, messageId, out var sent)
        );
        Assert.Equal(TelegramReplyDeliveryStatus.Sent, sent.Status);
        Assert.Equal(54321L, sent.SentTelegramMessageId);

        var suppressedRow = CreateOutboxRow(status: "Suppressed", attempts: 1, version: 3L);
        Assert.True(
            TelegramReplySourceValidation.TryMapOutboxState(
                suppressedRow,
                userA,
                messageId,
                out var suppressed
            )
        );
        Assert.Equal(TelegramReplyDeliveryStatus.Suppressed, suppressed.Status);

        var invalidRows = new[]
        {
            null!,
            CreateOutboxRow(idOverride: Guid.Empty),
            CreateOutboxRow(userIdOverride: userB),
            CreateOutboxRow(messageIdOverride: Guid.NewGuid()),
            CreateOutboxRow(plainText: "bad\0reply"),
            CreateOutboxRow(plainText: "lone\uD800high"),
            CreateOutboxRow(plainText: "   "),
            CreateOutboxRow(
                plainText: new string('a', TelegramSlashReplyFormatter.MaxMessageUtf16Length + 1)
            ),
            CreateOutboxRow(status: "Unknown"),
            CreateOutboxRow(
                status: "Claimed",
                attempts: 0,
                token: leaseToken,
                leaseUntil: baseTime.AddMinutes(1)
            ),
            CreateOutboxRow(
                status: "Claimed",
                attempts: 1,
                token: leaseToken,
                leaseUntil: baseTime
            ),
            CreateOutboxRow(status: "Sent", attempts: 1, sentId: null),
            CreateOutboxRow(status: "Suppressed", attempts: 0),
            CreateOutboxRow(
                status: "Pending",
                attempts: 0,
                token: leaseToken,
                leaseUntil: baseTime.AddMinutes(1)
            ),
            CreateOutboxRow(updatedAt: baseTime.AddSeconds(-1)),
            CreateOutboxRow(version: 0L),
            CreateOutboxRow(
                createdAt: new DateTimeOffset(baseTime.DateTime, TimeSpan.FromHours(1)),
                updatedAt: new DateTimeOffset(baseTime.DateTime, TimeSpan.FromHours(1))
            ),
        };

        foreach (var bad in invalidRows)
        {
            Assert.False(
                TelegramReplySourceValidation.TryMapOutboxState(bad, userA, messageId, out _)
            );
        }
    }

    [Fact]
    public void IsValidSourceInboxRow_and_IsMatchingDeliverySourceMessage_verify_immutable_source()
    {
        var validInbox = CreateInboxRow();
        Assert.True(
            TelegramReplySourceValidation.IsValidSourceInboxRow(
                botKey,
                inboxA,
                validInbox,
                out var decodedTgMsgId,
                out var decodedText
            )
        );
        Assert.Equal(telegramMessageId, decodedTgMsgId);
        Assert.Equal(exactInputText, decodedText);

        var badInboxes = new[]
        {
            null!,
            CreateInboxRow(idOverride: Guid.NewGuid()),
            CreateInboxRow(botKeyOverride: "other-bot"),
            CreateInboxRow(status: TelegramInboxLeaseTransitions.ClaimedStatus),
            CreateInboxRow(leaseOwner: leaseToken),
            CreateInboxRow(leaseUntil: baseTime.AddMinutes(1)),
            CreateInboxRow(errorCode: "access_denied"),
            CreateInboxRow(attempts: 0),
            CreateInboxRow(version: 0L),
            CreateInboxRow(telegramUserId: 0L),
            CreateInboxRow(chatId: senderUserId + 1L),
            CreateInboxRow(verifiedUserId: Guid.Empty),
            CreateInboxRow(rawUpdateJson: "not-json"),
            CreateInboxRow(rawUpdateJson: null),
        };
        foreach (var bad in badInboxes)
        {
            Assert.False(
                TelegramReplySourceValidation.IsValidSourceInboxRow(
                    botKey,
                    inboxA,
                    bad,
                    out _,
                    out _
                )
            );
        }

        var validMessage = CreateSourceMessage();
        Assert.True(
            TelegramReplySourceValidation.IsMatchingDeliverySourceMessage(
                botKey,
                messageId,
                inboxA,
                userA,
                senderUserId,
                telegramMessageId,
                exactInputText,
                validMessage
            )
        );

        var badMessages = new[]
        {
            null!,
            CreateSourceMessage(messageIdOverride: Guid.NewGuid()),
            CreateSourceMessage(inboxIdOverride: Guid.NewGuid()),
            CreateSourceMessage(userIdOverride: userB),
            CreateSourceMessage(conversationIdOverride: Guid.Empty),
            CreateSourceMessage(role: "Assistant"),
            CreateSourceMessage(kind: "VoiceTranscript"),
            CreateSourceMessage(botKeyOverride: "other-bot"),
            CreateSourceMessage(chatId: senderUserId + 1L),
            CreateSourceMessage(telegramMessageIdOverride: telegramMessageId + 1L),
            CreateSourceMessage(text: exactInputText.Trim()),
        };
        foreach (var bad in badMessages)
        {
            Assert.False(
                TelegramReplySourceValidation.IsMatchingDeliverySourceMessage(
                    botKey,
                    messageId,
                    inboxA,
                    userA,
                    senderUserId,
                    telegramMessageId,
                    exactInputText,
                    bad
                )
            );
        }
    }

    [Fact]
    public void ClassifyDeliveryAccess_distinguishes_allowed_permanent_denial_and_unavailable_ambiguity()
    {
        var activeUser = new TelegramReplyUserLockRow { UserId = userA, ArchivedAt = null };
        var archivedUser = new TelegramReplyUserLockRow { UserId = userA, ArchivedAt = baseTime };
        var ownerIdentity = new TelegramReplyIdentityLockRow
        {
            IdentityId = identityA,
            UserId = userA,
        };
        var otherIdentity = new TelegramReplyIdentityLockRow
        {
            IdentityId = identityB,
            UserId = userB,
        };
        var allowedAccess = new TelegramReplyAccessLockRow
        {
            AccessId = Guid.NewGuid(),
            Allowed = true,
        };
        var revokedAccess = new TelegramReplyAccessLockRow
        {
            AccessId = Guid.NewGuid(),
            Allowed = false,
        };

        Assert.Equal(
            TelegramReplyDeliveryAccessStatus.Allowed,
            TelegramReplySourceValidation.ClassifyDeliveryAccess(
                userA,
                [activeUser],
                [ownerIdentity],
                [allowedAccess],
                out var resolvedIdentityId
            )
        );
        Assert.Equal(identityA, resolvedIdentityId);

        // Explicit permanent denials.
        Assert.Equal(
            TelegramReplyDeliveryAccessStatus.PermanentDenial,
            TelegramReplySourceValidation.ClassifyDeliveryAccess(
                userA,
                [activeUser],
                [ownerIdentity],
                [revokedAccess],
                out _
            )
        );
        Assert.Equal(
            TelegramReplyDeliveryAccessStatus.PermanentDenial,
            TelegramReplySourceValidation.ClassifyDeliveryAccess(
                userA,
                [activeUser],
                [otherIdentity],
                [allowedAccess],
                out _
            )
        );
        Assert.Equal(
            TelegramReplyDeliveryAccessStatus.PermanentDenial,
            TelegramReplySourceValidation.ClassifyDeliveryAccess(
                userA,
                [archivedUser],
                [ownerIdentity],
                [allowedAccess],
                out _
            )
        );

        // Missing or ambiguous rows must be Unavailable, never PermanentDenial.
        Assert.Equal(
            TelegramReplyDeliveryAccessStatus.Unavailable,
            TelegramReplySourceValidation.ClassifyDeliveryAccess(
                userA,
                [],
                [ownerIdentity],
                [allowedAccess],
                out _
            )
        );
        Assert.Equal(
            TelegramReplyDeliveryAccessStatus.Unavailable,
            TelegramReplySourceValidation.ClassifyDeliveryAccess(
                userA,
                [activeUser],
                [],
                [allowedAccess],
                out _
            )
        );
        Assert.Equal(
            TelegramReplyDeliveryAccessStatus.Unavailable,
            TelegramReplySourceValidation.ClassifyDeliveryAccess(
                userA,
                [activeUser],
                [ownerIdentity],
                [],
                out _
            )
        );
        Assert.Equal(
            TelegramReplyDeliveryAccessStatus.Unavailable,
            TelegramReplySourceValidation.ClassifyDeliveryAccess(
                userA,
                [activeUser],
                [ownerIdentity, otherIdentity],
                [allowedAccess],
                out _
            )
        );
        Assert.Equal(
            TelegramReplyDeliveryAccessStatus.Unavailable,
            TelegramReplySourceValidation.ClassifyDeliveryAccess(
                userA,
                [activeUser],
                [ownerIdentity],
                [allowedAccess, revokedAccess],
                out _
            )
        );
        Assert.Equal(
            TelegramReplyDeliveryAccessStatus.Unavailable,
            TelegramReplySourceValidation.ClassifyDeliveryAccess(
                userA,
                [activeUser],
                [otherIdentity],
                [allowedAccess, revokedAccess],
                out _
            )
        );

        // Malformed identifiers or missing/mismatched/ambiguous owner rows must fail closed as Unavailable.
        var otherUser = new TelegramReplyUserLockRow { UserId = userB, ArchivedAt = null };
        var archivedOtherUser = new TelegramReplyUserLockRow
        {
            UserId = userB,
            ArchivedAt = baseTime,
        };
        var emptyIdRevokedAccess = new TelegramReplyAccessLockRow
        {
            AccessId = Guid.Empty,
            Allowed = false,
        };
        var emptyIdAllowedAccess = new TelegramReplyAccessLockRow
        {
            AccessId = Guid.Empty,
            Allowed = true,
        };
        var emptyIdentityId = new TelegramReplyIdentityLockRow
        {
            IdentityId = Guid.Empty,
            UserId = userA,
        };
        var emptyIdentityOwner = new TelegramReplyIdentityLockRow
        {
            IdentityId = identityA,
            UserId = Guid.Empty,
        };

        // Revoked row with Guid.Empty AccessId.
        Assert.Equal(
            TelegramReplyDeliveryAccessStatus.Unavailable,
            TelegramReplySourceValidation.ClassifyDeliveryAccess(
                userA,
                [activeUser],
                [ownerIdentity],
                [emptyIdRevokedAccess],
                out _
            )
        );
        // Allowed row with Guid.Empty AccessId alongside reassignment or owner archival.
        Assert.Equal(
            TelegramReplyDeliveryAccessStatus.Unavailable,
            TelegramReplySourceValidation.ClassifyDeliveryAccess(
                userA,
                [activeUser],
                [otherIdentity],
                [emptyIdAllowedAccess],
                out _
            )
        );
        Assert.Equal(
            TelegramReplyDeliveryAccessStatus.Unavailable,
            TelegramReplySourceValidation.ClassifyDeliveryAccess(
                userA,
                [archivedUser],
                [ownerIdentity],
                [emptyIdAllowedAccess],
                out _
            )
        );
        // Missing owner row with revocation or reassignment.
        Assert.Equal(
            TelegramReplyDeliveryAccessStatus.Unavailable,
            TelegramReplySourceValidation.ClassifyDeliveryAccess(
                userA,
                [],
                [ownerIdentity],
                [revokedAccess],
                out _
            )
        );
        Assert.Equal(
            TelegramReplyDeliveryAccessStatus.Unavailable,
            TelegramReplySourceValidation.ClassifyDeliveryAccess(
                userA,
                [],
                [otherIdentity],
                [allowedAccess],
                out _
            )
        );
        // Mismatched owner row with revocation, reassignment, or archival.
        Assert.Equal(
            TelegramReplyDeliveryAccessStatus.Unavailable,
            TelegramReplySourceValidation.ClassifyDeliveryAccess(
                userA,
                [otherUser],
                [ownerIdentity],
                [revokedAccess],
                out _
            )
        );
        Assert.Equal(
            TelegramReplyDeliveryAccessStatus.Unavailable,
            TelegramReplySourceValidation.ClassifyDeliveryAccess(
                userA,
                [otherUser],
                [otherIdentity],
                [allowedAccess],
                out _
            )
        );
        Assert.Equal(
            TelegramReplyDeliveryAccessStatus.Unavailable,
            TelegramReplySourceValidation.ClassifyDeliveryAccess(
                userA,
                [archivedOtherUser],
                [ownerIdentity],
                [allowedAccess],
                out _
            )
        );
        // Ambiguous owner rows with denial.
        Assert.Equal(
            TelegramReplyDeliveryAccessStatus.Unavailable,
            TelegramReplySourceValidation.ClassifyDeliveryAccess(
                userA,
                [archivedUser, otherUser],
                [ownerIdentity],
                [revokedAccess],
                out _
            )
        );
        // Malformed identity row alongside revocation or archival.
        Assert.Equal(
            TelegramReplyDeliveryAccessStatus.Unavailable,
            TelegramReplySourceValidation.ClassifyDeliveryAccess(
                userA,
                [activeUser],
                [emptyIdentityId],
                [revokedAccess],
                out _
            )
        );
        Assert.Equal(
            TelegramReplyDeliveryAccessStatus.Unavailable,
            TelegramReplySourceValidation.ClassifyDeliveryAccess(
                userA,
                [activeUser],
                [emptyIdentityOwner],
                [revokedAccess],
                out _
            )
        );
        Assert.Equal(
            TelegramReplyDeliveryAccessStatus.Unavailable,
            TelegramReplySourceValidation.ClassifyDeliveryAccess(
                userA,
                [archivedUser],
                [emptyIdentityId],
                [allowedAccess],
                out _
            )
        );
        Assert.Equal(
            TelegramReplyDeliveryAccessStatus.Unavailable,
            TelegramReplySourceValidation.ClassifyDeliveryAccess(
                userA,
                [archivedUser],
                [emptyIdentityOwner],
                [allowedAccess],
                out _
            )
        );
    }

    private static BrewBotDbContext CreateUnconnectedContext()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(unusedConnectionString)
            .Options;
        return new BrewBotDbContext(options);
    }

    private static TelegramReplyDeliveryLeaseFence CreateFence() =>
        new(messageId, 2L, leaseToken, baseTime.AddMinutes(2));

    private static TelegramReplyOutboxRow CreateOutboxRow(
        Guid? idOverride = null,
        Guid? userIdOverride = null,
        Guid? messageIdOverride = null,
        string plainText = validReplyText,
        string status = "Pending",
        int attempts = 0,
        Guid? token = null,
        DateTimeOffset? leaseUntil = null,
        long? sentId = null,
        DateTimeOffset? createdAt = null,
        DateTimeOffset? updatedAt = null,
        long version = 1L
    ) =>
        new()
        {
            Id = idOverride ?? outboxId,
            UserId = userIdOverride ?? userA,
            MessageId = messageIdOverride ?? messageId,
            PlainText = plainText,
            Status = status,
            Attempts = attempts,
            LeaseToken = token,
            LeaseUntil = leaseUntil,
            SentTelegramMessageId = sentId,
            CreatedAt = createdAt ?? baseTime,
            UpdatedAt = updatedAt ?? baseTime,
            ConcurrencyVersion = version,
        };

    private static TelegramReplySourceInboxRow CreateInboxRow(
        Guid? idOverride = null,
        string botKeyOverride = botKey,
        long? telegramUserId = senderUserId,
        Guid? verifiedUserId = null,
        long? chatId = senderUserId,
        string status = TelegramInboxLeaseTransitions.ProcessedStatus,
        string? rawUpdateJson = """{"message_id":92001,"text":"  /status \uD83C\uDF7A\nnow  "}""",
        Guid? leaseOwner = null,
        DateTimeOffset? leaseUntil = null,
        int attempts = 1,
        string? errorCode = null,
        long version = 4L
    ) =>
        new()
        {
            InboxId = idOverride ?? inboxA,
            BotKey = botKeyOverride,
            TelegramUserId = telegramUserId,
            VerifiedUserId = verifiedUserId ?? userA,
            ChatId = chatId,
            Status = status,
            RawUpdateJson = rawUpdateJson,
            LeaseOwner = leaseOwner,
            LeaseUntil = leaseUntil,
            Attempts = attempts,
            ErrorCode = errorCode,
            ConcurrencyVersion = version,
        };

    private static TelegramReplySourceMessageRow CreateSourceMessage(
        Guid? messageIdOverride = null,
        Guid? conversationIdOverride = null,
        Guid? userIdOverride = null,
        Guid? inboxIdOverride = null,
        string role = "User",
        string kind = "Text",
        string? botKeyOverride = botKey,
        long? chatId = senderUserId,
        long? telegramMessageIdOverride = telegramMessageId,
        string text = exactInputText
    ) =>
        new()
        {
            MessageId = messageIdOverride ?? messageId,
            ConversationId = conversationIdOverride ?? conversationId,
            UserId = userIdOverride ?? userA,
            InboxId = inboxIdOverride ?? inboxA,
            Role = role,
            Kind = kind,
            BotKey = botKeyOverride,
            ChatId = chatId,
            TelegramMessageId = telegramMessageIdOverride,
            Text = text,
        };

    private sealed class FixedTimeProvider(DateTimeOffset nowUtc) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => nowUtc;
    }

    private sealed class NoopDeliveryStore : ITelegramReplyDeliveryStore
    {
        public Task<TelegramReplyDeliveryLeaseFence?> TryClaimAsync(
            string botKey,
            Guid messageId,
            TimeSpan leaseDuration,
            CancellationToken cancellationToken = default
        ) => Task.FromResult<TelegramReplyDeliveryLeaseFence?>(null);

        public Task<TelegramReplyDeliveryReadResult> ReadForSendAsync(
            string botKey,
            TelegramReplyDeliveryLeaseFence fence,
            CancellationToken cancellationToken = default
        ) =>
            Task.FromResult(
                new TelegramReplyDeliveryReadResult(
                    TelegramReplyDeliveryReadStatus.Unavailable,
                    Snapshot: null
                )
            );

        public Task<bool> TrySuppressAsync(
            string botKey,
            TelegramReplyDeliveryLeaseFence fence,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(false);

        public Task<bool> TryMarkSentAsync(
            string botKey,
            TelegramReplyDeliveryLeaseFence fence,
            long telegramMessageId,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(false);

        public Task<bool> TryReleaseForRetryAsync(
            string botKey,
            TelegramReplyDeliveryLeaseFence fence,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(false);
    }

    private sealed class UnusedResolver : ITelegramIdentityResolver
    {
        public Task<TelegramIdentityLink?> ResolveAsync(
            long telegramUserId,
            CancellationToken cancellationToken = default
        ) => throw new InvalidOperationException("Resolver must not be invoked.");
    }

    private sealed class FailingUnitOfWork : IUnitOfWork
    {
        public int BeginCalls { get; private set; }

        public Task<IUnitOfWorkTransaction> BeginTransactionAsync(
            CancellationToken cancellationToken = default
        )
        {
            this.BeginCalls++;
            throw new InvalidOperationException("Transaction must not be opened.");
        }

        public IRepository<TEntity> GetRepository<TEntity>()
            where TEntity : class => throw new NotSupportedException();

        public IQueryable<TEntity> GetTable<TEntity>()
            where TEntity : class => throw new NotSupportedException();

        public void Add<TEntity>(TEntity entity)
            where TEntity : class => throw new NotSupportedException();

        public void AddRange<TEntity>(IEnumerable<TEntity> entities)
            where TEntity : class => throw new NotSupportedException();

        public void Remove<TEntity>(TEntity entity)
            where TEntity : class => throw new NotSupportedException();

        public void RemoveRange<TEntity>(IEnumerable<TEntity> entities)
            where TEntity : class => throw new NotSupportedException();

        public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<TResult> ExecuteAsync<TResult>(
            Func<IUnitOfWorkScope, CancellationToken, Task<TResult>> action,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
