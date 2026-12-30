using System.Globalization;
using System.Text.Json;
using BrewBotApp.Application.Communication.Telegram;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.Postgres.IntegrationTests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace BrewBotApp.Postgres.IntegrationTests.Commands;

internal sealed record SeededTelegramSender(
    Guid? UserId,
    Guid? IdentityId,
    Guid? AccessId,
    long TelegramUserId
);

internal sealed class TelegramResolverScope(ServiceProvider provider, AsyncServiceScope scope)
    : IAsyncDisposable
{
    public ITelegramIdentityResolver Resolver =>
        scope.ServiceProvider.GetRequiredService<ITelegramIdentityResolver>();

    public async ValueTask DisposeAsync()
    {
        await scope.DisposeAsync();
        await provider.DisposeAsync();
    }
}

internal static class TelegramInboxTestHarness
{
    private static long nextSenderId = 9_100_000_000L;
    private static long nextUpdateId = 800_000L;

    public static long NextSenderId() =>
        Interlocked.Increment(ref TelegramInboxTestHarness.nextSenderId);

    public static long NextUpdateId() =>
        Interlocked.Increment(ref TelegramInboxTestHarness.nextUpdateId);

    public static string UniqueBotKey(string prefix) => $"{prefix}-{Guid.NewGuid():N}";

    public static TelegramResolverScope CreateIdentityResolverScope(
        OwnedPersistenceFixture fixture,
        TimeProvider? clock = null
    )
    {
        ArgumentNullException.ThrowIfNull(fixture);

        var services = new ServiceCollection();
        services.AddSingleton(clock ?? TimeProvider.System);
        services.AddDbContext<BrewBotDbContext>(options =>
            options.UseNpgsql(fixture.Lease.RuntimeDataSource)
        );
        services.AddScoped<IUnitOfWork, EfUnitOfWork>();
        services.AddScoped<ITelegramIdentityResolver, TelegramIdentityReadRepository>();

        var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
        var scope = provider.CreateAsyncScope();
        return new TelegramResolverScope(provider, scope);
    }

    public static async Task<SeededTelegramSender> SeedSenderAsync(
        OwnedPersistenceFixture fixture,
        long telegramUserId,
        DateTimeOffset nowUtc,
        bool createUser = true,
        bool createIdentity = true,
        bool createAccess = true,
        bool allowed = true,
        DateTimeOffset? userArchivedAt = null,
        DateTimeOffset? identityArchivedAt = null
    )
    {
        ArgumentNullException.ThrowIfNull(fixture);

        Guid? userId = createUser ? Guid.NewGuid() : null;
        Guid? identityId = createIdentity ? Guid.NewGuid() : null;
        Guid? accessId = createAccess ? Guid.NewGuid() : null;

        await using var db = fixture.CreateRuntimeContext();

        if (userId.HasValue)
        {
            db.Set<AppUserRow>()
                .Add(
                    new AppUserRow
                    {
                        Id = userId.Value,
                        DisplayName = $"TgBrewer-{telegramUserId}",
                        IsAdmin = false,
                        CreatedAt = nowUtc,
                        UpdatedAt = nowUtc,
                        ConcurrencyVersion = 1L,
                        ArchivedAt = userArchivedAt,
                    }
                );
        }

        if (identityId.HasValue)
        {
            if (!userId.HasValue)
            {
                throw new InvalidOperationException(
                    "Cannot create UserIdentityRow without an AppUserRow."
                );
            }

            db.Set<UserIdentityRow>()
                .Add(
                    new UserIdentityRow
                    {
                        Id = identityId.Value,
                        UserId = userId.Value,
                        Provider = "Telegram",
                        ExternalUserId = telegramUserId.ToString(CultureInfo.InvariantCulture),
                        TelegramChatId = telegramUserId,
                        CreatedAt = nowUtc,
                        UpdatedAt = nowUtc,
                        ConcurrencyVersion = 1L,
                        ArchivedAt = identityArchivedAt,
                    }
                );
        }

        if (accessId.HasValue)
        {
            db.Set<TelegramAccessRow>()
                .Add(
                    new TelegramAccessRow
                    {
                        Id = accessId.Value,
                        TelegramUserId = telegramUserId,
                        Allowed = allowed,
                        CreatedAt = nowUtc,
                        UpdatedAt = nowUtc,
                        ConcurrencyVersion = 1L,
                    }
                );
        }

        await db.SaveChangesAsync();
        return new SeededTelegramSender(userId, identityId, accessId, telegramUserId);
    }

    public static TelegramInboxRow CreateReceivedInboxRow(
        Guid id,
        string botKey,
        long updateId,
        long? telegramUserId,
        long? chatId,
        DateTimeOffset nowUtc,
        JsonDocument? rawUpdate = null
    ) =>
        new()
        {
            Id = id,
            BotKey = botKey,
            UpdateId = updateId,
            TelegramUserId = telegramUserId,
            VerifiedUserId = null,
            ChatId = chatId,
            Status = TelegramInboxLeaseTransitions.ReceivedStatus,
            RawUpdate = rawUpdate,
            LeaseUntil = null,
            LeaseOwner = null,
            Attempts = 0,
            ErrorCode = null,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc,
            ConcurrencyVersion = 1L,
        };

    public static async Task<Guid> SeedReceivedInboxRowAsync(
        OwnedPersistenceFixture fixture,
        string botKey,
        long updateId,
        long? telegramUserId,
        long? chatId,
        DateTimeOffset nowUtc,
        string? rawUpdateJson = null
    )
    {
        ArgumentNullException.ThrowIfNull(fixture);

        var inboxId = Guid.NewGuid();
        using var payload = rawUpdateJson is not null ? JsonDocument.Parse(rawUpdateJson) : null;

        await using var db = fixture.CreateRuntimeContext();
        db.Set<TelegramInboxRow>()
            .Add(
                TelegramInboxTestHarness.CreateReceivedInboxRow(
                    inboxId,
                    botKey,
                    updateId,
                    telegramUserId,
                    chatId,
                    nowUtc,
                    payload
                )
            );
        await db.SaveChangesAsync();
        return inboxId;
    }

    public static async Task<TelegramInboxRow> ReloadInboxAsNoTrackingAsync(
        OwnedPersistenceFixture fixture,
        Guid inboxId
    )
    {
        ArgumentNullException.ThrowIfNull(fixture);

        await using var db = fixture.CreateRuntimeContext();
        return await db.Set<TelegramInboxRow>()
            .AsNoTracking()
            .SingleAsync(row => row.Id == inboxId);
    }

    public static void AssertSqlStateAndConstraint(
        Exception failure,
        string expectedSqlState,
        string expectedConstraintName
    )
    {
        ArgumentNullException.ThrowIfNull(failure);

        for (var current = failure; current is not null; current = current.InnerException)
        {
            if (current is not PostgresException postgres)
            {
                continue;
            }

            Assert.Equal(expectedSqlState, postgres.SqlState);
            Assert.Equal(expectedConstraintName, postgres.ConstraintName);
            return;
        }

        throw new Xunit.Sdk.XunitException(
            $"Expected SQLSTATE {expectedSqlState} and constraint {expectedConstraintName}; actual {failure.GetType().Name}: {failure.Message}"
        );
    }
}
