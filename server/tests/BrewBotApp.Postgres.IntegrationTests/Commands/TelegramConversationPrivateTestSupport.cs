using System.Data.Common;
using BrewBotApp.Application.Communication.Telegram;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.Postgres.IntegrationTests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Postgres.IntegrationTests.Commands;

internal static class TelegramConversationPrivateTestSupport
{
    public static readonly DateTimeOffset BaseTime = new(2026, 12, 30, 17, 0, 0, TimeSpan.Zero);
    public static readonly TimeSpan SyncTimeout = TimeSpan.FromSeconds(10);

    public static AppendScope CreateAppendScope(
        OwnedPersistenceFixture fixture,
        TimeProvider? clock = null,
        ITelegramIdentityResolver? resolverOverride = null,
        DbCommandInterceptor? interceptor = null,
        QueryTrackingBehavior trackingBehavior = QueryTrackingBehavior.TrackAll,
        bool autoDetectChanges = true
    )
    {
        var services = new ServiceCollection();
        services.AddSingleton(
            clock ?? new FixedTimeProvider(TelegramConversationPrivateTestSupport.BaseTime)
        );
        services.AddDbContext<BrewBotDbContext>(options =>
        {
            options.UseNpgsql(fixture.Lease.RuntimeDataSource);
            options.UseQueryTrackingBehavior(trackingBehavior);
            if (interceptor is not null)
            {
                options.AddInterceptors(interceptor);
            }
        });
        services.AddScoped<IUnitOfWork, EfUnitOfWork>();
        services.AddScoped<ITelegramInboxReceiver, TelegramInboxReceiver>();
        services.AddScoped<ITelegramInboxClaimRepository, TelegramInboxClaimRepository>();
        if (resolverOverride is not null)
        {
            services.AddSingleton(resolverOverride);
        }
        else
        {
            services.AddScoped<ITelegramIdentityResolver, TelegramIdentityReadRepository>();
        }

        services.AddScoped<ITelegramInboxBindRepository, TelegramInboxBindRepository>();
        services.AddScoped<
            ITelegramConversationAppendRepository,
            TelegramConversationAppendRepository
        >();

        var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
        var scope = provider.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<BrewBotDbContext>();
        dbContext.ChangeTracker.AutoDetectChangesEnabled = autoDetectChanges;
        return new AppendScope(provider, scope);
    }

    public static async Task<Guid> SeedConversationAsync(
        OwnedPersistenceFixture fixture,
        Guid userId,
        Guid identityId,
        DateTimeOffset nowUtc,
        DateTimeOffset? archivedAt = null
    )
    {
        var conversationId = Guid.NewGuid();
        await using var db = fixture.CreateRuntimeContext();
        db.Set<ConversationRow>()
            .Add(
                new ConversationRow
                {
                    Id = conversationId,
                    UserId = userId,
                    IdentityId = identityId,
                    Title = "Brew chat",
                    CreatedAt = nowUtc,
                    UpdatedAt = nowUtc,
                    ConcurrencyVersion = 1L,
                    ArchivedAt = archivedAt,
                }
            );
        await db.SaveChangesAsync();
        return conversationId;
    }

    public static async Task<Guid> SeedMessageAsync(
        OwnedPersistenceFixture fixture,
        Guid userId,
        Guid conversationId,
        Guid? inboxId,
        string role,
        string kind,
        string text,
        string? botKey,
        long? chatId,
        long? telegramMessageId,
        DateTimeOffset createdAt
    )
    {
        var messageId = Guid.NewGuid();
        await using var db = fixture.CreateRuntimeContext();
        db.Set<ConversationMessageRow>()
            .Add(
                new ConversationMessageRow
                {
                    Id = messageId,
                    UserId = userId,
                    ConversationId = conversationId,
                    InboxId = inboxId,
                    Role = role,
                    Kind = kind,
                    Text = text,
                    BotKey = botKey,
                    ChatId = chatId,
                    TelegramMessageId = telegramMessageId,
                    CreatedAt = createdAt,
                }
            );
        await db.SaveChangesAsync();
        return messageId;
    }

    public static async Task<(
        Guid InboxId,
        long UpdateId,
        TelegramInboxBindReceipt Receipt,
        DateTimeOffset BoundAt
    )> ReceiveClaimAndBindAsync(
        OwnedPersistenceFixture fixture,
        string botKey,
        long telegramUserId,
        long telegramMessageId,
        string text,
        TimeSpan? leaseDuration = null
    )
    {
        var updateId = TelegramInboxTestHarness.NextUpdateId();
        var receiveAt = TelegramConversationPrivateTestSupport.BaseTime.AddSeconds(1);
        var claimAt = TelegramConversationPrivateTestSupport.BaseTime.AddSeconds(5);
        var bindAt = TelegramConversationPrivateTestSupport.BaseTime.AddSeconds(10);

        TelegramInboxReceiveReceipt received;
        await using (
            var scope = TelegramConversationPrivateTestSupport.CreateAppendScope(
                fixture,
                new FixedTimeProvider(receiveAt)
            )
        )
        {
            received = await scope.Receiver.ReceiveAsync(
                new TelegramInboxReceiveRequest(
                    botKey,
                    updateId,
                    telegramUserId,
                    telegramUserId,
                    telegramMessageId,
                    text
                )
            );
        }

        Assert.True(received.Inserted);

        TelegramInboxLeaseFence? claimFence;
        await using (
            var scope = TelegramConversationPrivateTestSupport.CreateAppendScope(
                fixture,
                new FixedTimeProvider(claimAt)
            )
        )
        {
            claimFence = await scope.ClaimRepository.TryClaimAsync(
                botKey,
                received.InboxId,
                leaseDuration ?? TimeSpan.FromMinutes(2)
            );
        }

        Assert.NotNull(claimFence);

        TelegramInboxBindReceipt? bindReceipt;
        await using (
            var scope = TelegramConversationPrivateTestSupport.CreateAppendScope(
                fixture,
                new FixedTimeProvider(bindAt)
            )
        )
        {
            bindReceipt = await scope.BindRepository.TryBindAsync(botKey, claimFence!);
        }

        Assert.NotNull(bindReceipt);
        return (received.InboxId, updateId, bindReceipt!, bindAt);
    }

    public static async Task<List<ConversationRow>> LoadConversationsByUserAsync(
        OwnedPersistenceFixture fixture,
        Guid userId
    )
    {
        await using var db = fixture.CreateRuntimeContext();
        return await db.Set<ConversationRow>()
            .AsNoTracking()
            .Where(row => row.UserId == userId)
            .OrderBy(row => row.CreatedAt)
            .ThenBy(row => row.Id)
            .ToListAsync();
    }

    public static async Task<List<ConversationMessageRow>> LoadMessagesByBotAsync(
        OwnedPersistenceFixture fixture,
        string botKey
    )
    {
        await using var db = fixture.CreateRuntimeContext();
        return await db.Set<ConversationMessageRow>()
            .AsNoTracking()
            .Where(row => row.BotKey == botKey)
            .OrderBy(row => row.CreatedAt)
            .ThenBy(row => row.Id)
            .ToListAsync();
    }

    public static async Task<List<ConversationMessageRow>> LoadMessagesByConversationAsync(
        OwnedPersistenceFixture fixture,
        Guid conversationId
    )
    {
        await using var db = fixture.CreateRuntimeContext();
        return await db.Set<ConversationMessageRow>()
            .AsNoTracking()
            .Where(row => row.ConversationId == conversationId)
            .OrderBy(row => row.CreatedAt)
            .ThenBy(row => row.Id)
            .ToListAsync();
    }

    public static async Task ArchiveConversationAsync(
        OwnedPersistenceFixture fixture,
        Guid conversationId,
        DateTimeOffset nowUtc
    )
    {
        await using var db = fixture.CreateRuntimeContext();
        var conversation = await db.Set<ConversationRow>()
            .SingleAsync(row => row.Id == conversationId);
        conversation.ArchivedAt = nowUtc;
        conversation.UpdatedAt = nowUtc;
        conversation.ConcurrencyVersion += 1L;
        await db.SaveChangesAsync();
    }

    public static async Task RevokeSenderAccessAsync(
        OwnedPersistenceFixture fixture,
        Guid accessId,
        DateTimeOffset nowUtc
    )
    {
        await using var db = fixture.CreateRuntimeContext();
        var access = await db.Set<TelegramAccessRow>().SingleAsync(row => row.Id == accessId);
        access.Allowed = false;
        access.UpdatedAt = nowUtc;
        access.ConcurrencyVersion += 1L;
        await db.SaveChangesAsync();
    }

    internal sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    internal sealed class ScriptedTimeProvider(params DateTimeOffset[] timestamps) : TimeProvider
    {
        private int index = -1;

        public override DateTimeOffset GetUtcNow()
        {
            var next = Interlocked.Increment(ref this.index);
            return timestamps[Math.Min(next, timestamps.Length - 1)];
        }
    }

    internal sealed class ThrowingIdentityResolver(Exception exception) : ITelegramIdentityResolver
    {
        public Task<TelegramIdentityLink?> ResolveAsync(
            long telegramUserId,
            CancellationToken cancellationToken = default
        ) => Task.FromException<TelegramIdentityLink?>(exception);
    }

    internal sealed class SequenceIdentityResolver(params TelegramIdentityLink?[] responses)
        : ITelegramIdentityResolver
    {
        private int index = -1;

        public int ResolveCalls => Math.Max(0, Volatile.Read(ref this.index) + 1);

        public Task<TelegramIdentityLink?> ResolveAsync(
            long telegramUserId,
            CancellationToken cancellationToken = default
        )
        {
            var next = Interlocked.Increment(ref this.index);
            return Task.FromResult(responses[Math.Min(next, responses.Length - 1)]);
        }
    }

    internal sealed class BarrierOnceIdentityResolver(TelegramIdentityLink link, Barrier barrier)
        : ITelegramIdentityResolver
    {
        private int calls;

        public int ResolveCalls => Volatile.Read(ref this.calls);

        public Task<TelegramIdentityLink?> ResolveAsync(
            long telegramUserId,
            CancellationToken cancellationToken = default
        )
        {
            var current = Interlocked.Increment(ref this.calls);
            if (current == 1)
            {
                var reached = barrier.SignalAndWait(
                    TelegramConversationPrivateTestSupport.SyncTimeout,
                    cancellationToken
                );
                if (!reached)
                {
                    throw new TimeoutException(
                        "Timed out waiting for concurrent append workers at identity barrier."
                    );
                }
            }

            return Task.FromResult<TelegramIdentityLink?>(link);
        }
    }

    internal sealed class InsertCountInterceptor : DbCommandInterceptor
    {
        private int insertCount;

        public int InsertCount => Volatile.Read(ref this.insertCount);

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            if (
                command.CommandText.Contains(
                    "INSERT INTO brew.conversation_message",
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                Interlocked.Increment(ref this.insertCount);
            }

            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    internal sealed class SignalOnInsertInterceptor(TaskCompletionSource signal)
        : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            if (
                command.CommandText.Contains(
                    "INSERT INTO brew.conversation_message",
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                signal.TrySetResult();
            }

            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    internal sealed class AppendScope(ServiceProvider provider, AsyncServiceScope scope)
        : IAsyncDisposable
    {
        public ITelegramInboxReceiver Receiver =>
            scope.ServiceProvider.GetRequiredService<ITelegramInboxReceiver>();

        public ITelegramInboxClaimRepository ClaimRepository =>
            scope.ServiceProvider.GetRequiredService<ITelegramInboxClaimRepository>();

        public ITelegramInboxBindRepository BindRepository =>
            scope.ServiceProvider.GetRequiredService<ITelegramInboxBindRepository>();

        public ITelegramConversationAppendRepository AppendRepository =>
            scope.ServiceProvider.GetRequiredService<ITelegramConversationAppendRepository>();

        public BrewBotDbContext DbContext =>
            scope.ServiceProvider.GetRequiredService<BrewBotDbContext>();

        public async ValueTask DisposeAsync()
        {
            await scope.DisposeAsync();
            await provider.DisposeAsync();
        }
    }
}
