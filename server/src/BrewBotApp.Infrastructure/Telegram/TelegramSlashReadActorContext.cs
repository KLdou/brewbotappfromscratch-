using BrewBotApp.Application.Common.Identity;

namespace BrewBotApp.Infrastructure.Telegram;

/// <summary>
/// Scoped read-only actor context initialized once from a verified bound Telegram message.
/// </summary>
internal sealed class TelegramSlashReadActorContext : IApplicationActorContext
{
    private readonly object syncRoot = new();
    private Guid userId;
    private bool initialized;

    public Guid UserId
    {
        get
        {
            lock (this.syncRoot)
            {
                return this.userId;
            }
        }
    }

    public bool CanMutateDomain => false;

    internal void Initialize(Guid userId)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("Actor user ID must be non-empty.", nameof(userId));
        }

        lock (this.syncRoot)
        {
            if (this.initialized)
            {
                throw new InvalidOperationException(
                    "Telegram slash read actor context has already been initialized."
                );
            }

            this.userId = userId;
            this.initialized = true;
        }
    }
}
