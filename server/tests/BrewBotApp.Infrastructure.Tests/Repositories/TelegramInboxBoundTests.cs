using System.Text.Json;
using BrewBotApp.Application.Communication.Telegram;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.Infrastructure.Telegram;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class TelegramInboxBoundTests
{
    private static readonly DateTimeOffset baseTime = new(2026, 12, 30, 16, 0, 0, TimeSpan.Zero);

    private static BrewBotDbContext CreateUnconnectedContext()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=127.0.0.1;Port=1;Database=unused;Username=unused;Password=unused")
            .Options;
        return new BrewBotDbContext(options);
    }

    private static TelegramInboxBindReceipt CreateValidReceipt(Guid? inboxId = null) =>
        new(
            new TelegramInboxLeaseFence(
                inboxId ?? Guid.NewGuid(),
                Guid.NewGuid(),
                3L,
                TelegramInboxBoundTests.baseTime.AddMinutes(1)
            ),
            Guid.NewGuid(),
            Guid.NewGuid()
        );

    public static TheoryData<string, long, string> ValidPayloads() =>
        new()
        {
            { """{"message_id":1,"text":"hello"}""", 1L, "hello" },
            {
                """{"text":"/status","message_id":9007199254740993}""",
                9007199254740993L,
                "/status"
            },
            { """{"message_id":42,"text":"  /brew  \n\t "}""", 42L, "  /brew  \n\t " },
            {
                """{"message_id":9223372036854775807,"text":"🍺 привет"}""",
                long.MaxValue,
                "🍺 привет"
            },
        };

    public static TheoryData<string?> InvalidPayloads() =>
        new()
        {
            null,
            "[]",
            """ "str" """,
            "123",
            "true",
            "null",
            "{}",
            """{"text":"hi"}""",
            """{"message_id":1}""",
            """{"Message_Id":1,"text":"hi"}""",
            """{"message_id":1,"TEXT":"hi"}""",
            """{"message_id":1,"Text":"hi"}""",
            """{"message_id":1,"text":"hi","extra":1}""",
            """{"message_id":1,"message_id":2,"text":"hi"}""",
            """{"message_id":1,"text":"a","text":"b"}""",
            """{"message_id":0,"text":"hi"}""",
            """{"message_id":-1,"text":"hi"}""",
            """{"message_id":1.5,"text":"hi"}""",
            """{"message_id":1.0,"text":"hi"}""",
            """{"message_id":1e2,"text":"hi"}""",
            """{"message_id":9223372036854775808,"text":"hi"}""",
            """{"message_id":"1","text":"hi"}""",
            """{"message_id":true,"text":"hi"}""",
            """{"message_id":null,"text":"hi"}""",
            """{"message_id":[],"text":"hi"}""",
            """{"message_id":{},"text":"hi"}""",
            """{"message_id":1,"text":""}""",
            """{"message_id":1,"text":"   "}""",
            """{"message_id":1,"text":"\t\n"}""",
            """{"message_id":1,"text":"a\u0000b"}""",
            """{"message_id":1,"text":123}""",
            """{"message_id":1,"text":true}""",
            """{"message_id":1,"text":null}""",
            """{"message_id":1,"text":[]}""",
            """{"message_id":1,"text":{}}""",
        };

    [Theory]
    [MemberData(nameof(ValidPayloads))]
    public void TryDecode_accepts_exact_receiver_shape_and_preserves_whitespace(
        string json,
        long expectedMessageId,
        string expectedText
    )
    {
        using var document = JsonDocument.Parse(json);

        var ok = TelegramInboxBoundPayloadCodec.TryDecode(
            document,
            out var actualMessageId,
            out var actualText
        );

        Assert.True(ok);
        Assert.Equal(expectedMessageId, actualMessageId);
        Assert.Equal(expectedText, actualText);
    }

    [Theory]
    [MemberData(nameof(InvalidPayloads))]
    public void TryDecode_rejects_invalid_shapes_kinds_cases_duplicates_and_text(string? json)
    {
        using var document = json is not null ? JsonDocument.Parse(json) : null;

        var ok = TelegramInboxBoundPayloadCodec.TryDecode(
            document,
            out var actualMessageId,
            out var actualText
        );

        Assert.False(ok);
        Assert.Equal(0L, actualMessageId);
        Assert.Null(actualText);
    }

    [Theory]
    [InlineData("null_receipt")]
    [InlineData("null_fence")]
    [InlineData("empty_inbox_id")]
    [InlineData("empty_lease_token")]
    [InlineData("zero_version")]
    [InlineData("negative_version")]
    [InlineData("non_utc_lease_until")]
    [InlineData("empty_owner_id")]
    [InlineData("empty_identity_id")]
    public async Task TryReadAsync_returns_null_for_malformed_receipt_before_io(string caseName)
    {
        var receipt = TelegramInboxBoundTests.BuildMalformedReceipt(caseName);
        await using var db = TelegramInboxBoundTests.CreateUnconnectedContext();
        var uow = new RecordingUnitOfWork();
        var resolver = new RecordingIdentityResolver();
        var reader = new TelegramInboxBoundReader(
            uow,
            db,
            new FixedTimeProvider(TelegramInboxBoundTests.baseTime),
            resolver
        );

        var result = await reader.TryReadAsync("primary-bot", receipt!);

        Assert.Null(result);
        Assert.Equal(0, uow.BeginTransactionCalls);
        Assert.Equal(0, resolver.ResolveCalls);
    }

    private static TelegramInboxBindReceipt? BuildMalformedReceipt(string caseName)
    {
        var validLeaseUntil = TelegramInboxBoundTests.baseTime.AddMinutes(1);
        return caseName switch
        {
            "null_receipt" => null,
            "null_fence" => new TelegramInboxBindReceipt(null!, Guid.NewGuid(), Guid.NewGuid()),
            "empty_inbox_id" => new TelegramInboxBindReceipt(
                new TelegramInboxLeaseFence(Guid.Empty, Guid.NewGuid(), 3L, validLeaseUntil),
                Guid.NewGuid(),
                Guid.NewGuid()
            ),
            "empty_lease_token" => new TelegramInboxBindReceipt(
                new TelegramInboxLeaseFence(Guid.NewGuid(), Guid.Empty, 3L, validLeaseUntil),
                Guid.NewGuid(),
                Guid.NewGuid()
            ),
            "zero_version" => new TelegramInboxBindReceipt(
                new TelegramInboxLeaseFence(Guid.NewGuid(), Guid.NewGuid(), 0L, validLeaseUntil),
                Guid.NewGuid(),
                Guid.NewGuid()
            ),
            "negative_version" => new TelegramInboxBindReceipt(
                new TelegramInboxLeaseFence(Guid.NewGuid(), Guid.NewGuid(), -3L, validLeaseUntil),
                Guid.NewGuid(),
                Guid.NewGuid()
            ),
            "non_utc_lease_until" => new TelegramInboxBindReceipt(
                new TelegramInboxLeaseFence(
                    Guid.NewGuid(),
                    Guid.NewGuid(),
                    3L,
                    new DateTimeOffset(2026, 12, 30, 19, 1, 0, TimeSpan.FromHours(3))
                ),
                Guid.NewGuid(),
                Guid.NewGuid()
            ),
            "empty_owner_id" => new TelegramInboxBindReceipt(
                new TelegramInboxLeaseFence(Guid.NewGuid(), Guid.NewGuid(), 3L, validLeaseUntil),
                Guid.Empty,
                Guid.NewGuid()
            ),
            "empty_identity_id" => new TelegramInboxBindReceipt(
                new TelegramInboxLeaseFence(Guid.NewGuid(), Guid.NewGuid(), 3L, validLeaseUntil),
                Guid.NewGuid(),
                Guid.Empty
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(caseName), caseName, null),
        };
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(" primary-bot")]
    [InlineData("primary-bot ")]
    [InlineData("primary\0bot")]
    public async Task TryReadAsync_rejects_invalid_bot_key_before_io(string? botKey)
    {
        await using var db = TelegramInboxBoundTests.CreateUnconnectedContext();
        var uow = new RecordingUnitOfWork();
        var resolver = new RecordingIdentityResolver();
        var reader = new TelegramInboxBoundReader(
            uow,
            db,
            new FixedTimeProvider(TelegramInboxBoundTests.baseTime),
            resolver
        );

        await Assert.ThrowsAnyAsync<ArgumentException>(() =>
            reader.TryReadAsync(botKey!, TelegramInboxBoundTests.CreateValidReceipt())
        );
        Assert.Equal(0, uow.BeginTransactionCalls);
        Assert.Equal(0, resolver.ResolveCalls);
    }

    [Fact]
    public async Task TryReadAsync_propagates_precanceled_token_before_io()
    {
        await using var db = TelegramInboxBoundTests.CreateUnconnectedContext();
        var uow = new RecordingUnitOfWork();
        var resolver = new RecordingIdentityResolver();
        var reader = new TelegramInboxBoundReader(
            uow,
            db,
            new FixedTimeProvider(TelegramInboxBoundTests.baseTime),
            resolver
        );

        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            reader.TryReadAsync(
                "primary-bot",
                TelegramInboxBoundTests.CreateValidReceipt(),
                cts.Token
            )
        );
        Assert.Equal(0, uow.BeginTransactionCalls);
        Assert.Equal(0, resolver.ResolveCalls);
    }

    [Fact]
    public async Task TryReadAsync_refuses_dirty_and_pretracked_contexts_without_disposing_caller_json()
    {
        await using var dirtyDb = TelegramInboxBoundTests.CreateUnconnectedContext();
        using var dirtyJson = JsonDocument.Parse("""{"message_id": 1, "text": "hi"}""");
        var unrelated = new TelegramInboxRow
        {
            Id = Guid.NewGuid(),
            BotKey = "primary-bot",
            UpdateId = 1L,
            Status = TelegramInboxLeaseTransitions.ReceivedStatus,
            RawUpdate = dirtyJson,
            CreatedAt = TelegramInboxBoundTests.baseTime,
            UpdatedAt = TelegramInboxBoundTests.baseTime,
            ConcurrencyVersion = 1L,
        };
        dirtyDb.Attach(unrelated);
        dirtyDb.ChangeTracker.AutoDetectChangesEnabled = false;
        unrelated.Attempts = 1;

        var dirtyUow = new RecordingUnitOfWork();
        var dirtyResolver = new RecordingIdentityResolver();
        var dirtyReader = new TelegramInboxBoundReader(
            dirtyUow,
            dirtyDb,
            new FixedTimeProvider(TelegramInboxBoundTests.baseTime),
            dirtyResolver
        );

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            dirtyReader.TryReadAsync("primary-bot", TelegramInboxBoundTests.CreateValidReceipt())
        );
        Assert.Equal(0, dirtyUow.BeginTransactionCalls);
        Assert.Equal(0, dirtyResolver.ResolveCalls);
        Assert.Equal(JsonValueKind.Object, dirtyJson.RootElement.ValueKind);

        await using var trackedDb = TelegramInboxBoundTests.CreateUnconnectedContext();
        using var targetJson = JsonDocument.Parse("""{"message_id": 2, "text": "hi"}""");
        var targetId = Guid.NewGuid();
        trackedDb.Attach(
            new TelegramInboxRow
            {
                Id = targetId,
                BotKey = "primary-bot",
                UpdateId = 2L,
                Status = TelegramInboxLeaseTransitions.ClaimedStatus,
                RawUpdate = targetJson,
                CreatedAt = TelegramInboxBoundTests.baseTime,
                UpdatedAt = TelegramInboxBoundTests.baseTime,
                ConcurrencyVersion = 3L,
            }
        );

        var trackedUow = new RecordingUnitOfWork();
        var trackedResolver = new RecordingIdentityResolver();
        var trackedReader = new TelegramInboxBoundReader(
            trackedUow,
            trackedDb,
            new FixedTimeProvider(TelegramInboxBoundTests.baseTime),
            trackedResolver
        );

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            trackedReader.TryReadAsync(
                "primary-bot",
                TelegramInboxBoundTests.CreateValidReceipt(targetId)
            )
        );
        Assert.Equal(0, trackedUow.BeginTransactionCalls);
        Assert.Equal(0, trackedResolver.ResolveCalls);
        Assert.Equal(JsonValueKind.Object, targetJson.RootElement.ValueKind);
    }

    [Fact]
    public async Task TryReadAsync_requires_active_transaction_and_propagates_uow_errors()
    {
        await using var db = TelegramInboxBoundTests.CreateUnconnectedContext();
        var uow = new RecordingUnitOfWork();
        var resolver = new RecordingIdentityResolver();
        var reader = new TelegramInboxBoundReader(
            uow,
            db,
            new FixedTimeProvider(TelegramInboxBoundTests.baseTime),
            resolver
        );

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            reader.TryReadAsync("primary-bot", TelegramInboxBoundTests.CreateValidReceipt())
        );
        Assert.Equal(1, uow.BeginTransactionCalls);
        Assert.Equal(0, resolver.ResolveCalls);

        var expected = new InvalidOperationException("simulated db failure");
        var failingUow = new RecordingUnitOfWork(beginException: expected);
        var failingReader = new TelegramInboxBoundReader(
            failingUow,
            db,
            new FixedTimeProvider(TelegramInboxBoundTests.baseTime),
            resolver
        );

        var actual = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            failingReader.TryReadAsync("primary-bot", TelegramInboxBoundTests.CreateValidReceipt())
        );
        Assert.Same(expected, actual);
        Assert.Equal(1, failingUow.BeginTransactionCalls);
        Assert.Equal(0, resolver.ResolveCalls);
    }

    [Theory]
    [InlineData(42L)]
    [InlineData(0L)]
    public async Task TryVerifyLockedAsync_populates_UpdateId_from_locked_row_and_allows_zero_for_reads(
        long persistedUpdateId
    )
    {
        const string botKey = "primary-bot";
        const long senderId = 555_001L;
        const long telegramMessageId = 777L;
        const string text = "hello brew";
        var ownerId = Guid.NewGuid();
        var identityId = Guid.NewGuid();
        var inboxId = Guid.NewGuid();
        var leaseToken = Guid.NewGuid();
        var leaseUntil = TelegramInboxBoundTests.baseTime.AddMinutes(1);
        var receipt = new TelegramInboxBindReceipt(
            new TelegramInboxLeaseFence(inboxId, leaseToken, 3L, leaseUntil),
            ownerId,
            identityId
        );
        using var payload = JsonDocument.Parse(
            $$"""{"message_id":{{telegramMessageId}},"text":"{{text}}"}"""
        );
        var row = new TelegramInboxRow
        {
            Id = inboxId,
            BotKey = botKey,
            UpdateId = persistedUpdateId,
            TelegramUserId = senderId,
            VerifiedUserId = ownerId,
            ChatId = senderId,
            Status = TelegramInboxLeaseTransitions.ClaimedStatus,
            RawUpdate = payload,
            LeaseOwner = leaseToken,
            LeaseUntil = leaseUntil,
            Attempts = 1,
            CreatedAt = TelegramInboxBoundTests.baseTime,
            UpdatedAt = TelegramInboxBoundTests.baseTime,
            ConcurrencyVersion = 3L,
        };
        var resolver = new StubIdentityResolver(new TelegramIdentityLink(ownerId, identityId));

        var verified = await TelegramInboxBoundVerification.TryVerifyLockedAsync(
            row,
            botKey,
            receipt,
            new FixedTimeProvider(TelegramInboxBoundTests.baseTime),
            resolver,
            CancellationToken.None
        );

        Assert.NotNull(verified);
        Assert.Equal(persistedUpdateId, verified!.BoundMessage.UpdateId);
        Assert.Equal(telegramMessageId, verified.BoundMessage.TelegramMessageId);
        Assert.Equal(text, verified.BoundMessage.Message.Text);
        Assert.Null(verified.BoundMessage.Message.VerifiedBotKey);
    }

    [Fact]
    public void Bound_message_comparisons_require_UpdateId_equality()
    {
        var receipt = TelegramInboxBoundTests.CreateValidReceipt();
        var initial = new TelegramInboxBoundMessage(
            new TelegramSlashMessage(
                receipt.Fence.InboxId,
                555_001L,
                555_001L,
                receipt.VerifiedOwnerUserId,
                "bought 2 kg pilsner malt"
            ),
            99L
        )
        {
            UpdateId = 1001L,
        };
        var same = initial with { UpdateId = 1001L };
        var differentUpdate = initial with { UpdateId = 1002L };
        var zeroUpdate = initial with { UpdateId = 0L };

        Assert.True(TelegramBoundTextValidation.MatchesOriginalBoundMessage(initial, same));
        Assert.True(
            TelegramBoundTextValidation.MatchesOriginalOrdinaryBoundMessage(
                initial,
                same,
                receipt,
                "primary-bot"
            )
        );
        Assert.False(
            TelegramBoundTextValidation.MatchesOriginalBoundMessage(initial, differentUpdate)
        );
        Assert.False(
            TelegramBoundTextValidation.MatchesOriginalOrdinaryBoundMessage(
                initial,
                differentUpdate,
                receipt,
                "primary-bot"
            )
        );
        Assert.False(TelegramBoundTextValidation.MatchesOriginalBoundMessage(initial, zeroUpdate));
        Assert.False(
            TelegramBoundTextValidation.MatchesOriginalOrdinaryBoundMessage(
                initial,
                zeroUpdate,
                receipt,
                "primary-bot"
            )
        );
    }

    private sealed class StubIdentityResolver(TelegramIdentityLink? link)
        : ITelegramIdentityResolver
    {
        public Task<TelegramIdentityLink?> ResolveAsync(
            long telegramUserId,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(link);
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class RecordingIdentityResolver : ITelegramIdentityResolver
    {
        public int ResolveCalls { get; private set; }

        public Task<TelegramIdentityLink?> ResolveAsync(
            long telegramUserId,
            CancellationToken cancellationToken = default
        )
        {
            this.ResolveCalls++;
            return Task.FromResult<TelegramIdentityLink?>(null);
        }
    }

    private sealed class RecordingUnitOfWork(Exception? beginException = null) : IUnitOfWork
    {
        public int BeginTransactionCalls { get; private set; }

        public Task<IUnitOfWorkTransaction> BeginTransactionAsync(
            CancellationToken cancellationToken = default
        )
        {
            this.BeginTransactionCalls++;
            if (beginException is not null)
            {
                return Task.FromException<IUnitOfWorkTransaction>(beginException);
            }

            return Task.FromResult<IUnitOfWorkTransaction>(new DummyTransaction());
        }

        public IRepository<T> GetRepository<T>()
            where T : class => throw new NotSupportedException();

        public IQueryable<T> GetTable<T>()
            where T : class => throw new NotSupportedException();

        public void Add<T>(T entity)
            where T : class => throw new NotSupportedException();

        public void AddRange<T>(IEnumerable<T> entities)
            where T : class => throw new NotSupportedException();

        public void Remove<T>(T entity)
            where T : class => throw new NotSupportedException();

        public void RemoveRange<T>(IEnumerable<T> entities)
            where T : class => throw new NotSupportedException();

        public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<T> ExecuteAsync<T>(
            Func<IUnitOfWorkScope, CancellationToken, Task<T>> action,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class DummyTransaction : IUnitOfWorkTransaction
    {
        public Task CommitAsync(CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task RollbackCleanAsync(CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
