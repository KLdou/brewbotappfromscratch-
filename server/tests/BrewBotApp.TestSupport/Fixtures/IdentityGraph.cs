using BrewBotApp.Infrastructure.Persistence.Models.Identity;

namespace BrewBotApp.TestSupport.Fixtures;

public sealed class IdentityGraph
{
    private IdentityGraph(
        AppUserRow user,
        UserIdentityRow identity,
        TelegramAccessRow[] telegramAccess,
        ApiSessionRow apiSession,
        UserSettingsRow settings
    )
    {
        User = user;
        Identity = identity;
        TelegramAccess = telegramAccess;
        ApiSession = apiSession;
        Settings = settings;
    }

    public AppUserRow User { get; }
    public UserIdentityRow Identity { get; }
    public TelegramAccessRow[] TelegramAccess { get; }
    public ApiSessionRow ApiSession { get; }
    public UserSettingsRow Settings { get; }

    public static IdentityGraph Create()
    {
        var userId = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 10, 8, 12, 0, 0, TimeSpan.Zero);
        var user = new AppUserRow
        {
            Id = userId,
            DisplayName = null,
            IsAdmin = false,
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var identity = new UserIdentityRow
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Provider = "Telegram",
            ExternalUserId = "roundtrip-telegram-user",
            TelegramChatId = 7_345_678_901,
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var telegramAccess = new[]
        {
            new TelegramAccessRow
            {
                Id = Guid.NewGuid(),
                TelegramUserId = 7_345_678_901,
                ChangedByUserId = userId,
                Note = "fixture default allowed",
            },
            new TelegramAccessRow
            {
                Id = Guid.NewGuid(),
                TelegramUserId = 7_345_678_902,
                Allowed = false,
                ChangedByUserId = userId,
                Note = "fixture explicitly denied",
            },
        };
        var apiSession = new ApiSessionRow
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            TokenDigest = Enumerable.Range(0, 32).Select(value => (byte)value).ToArray(),
            Permission = "Viewer",
            ExpiresAt = now.AddHours(1),
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };
        var settings = new UserSettingsRow
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            TimeZone = "Europe/Minsk",
            Language = "en",
            UnitSystem = "Metric",
            DensityUnit = "Brix",
            RemindersEnabled = true,
            RepeatSeconds = 300,
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1,
        };

        return new IdentityGraph(user, identity, telegramAccess, apiSession, settings);
    }
}
