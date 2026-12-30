using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

internal sealed class TelegramInboxLockedRow : IDisposable
{
    internal const long PostgresMicrosecondTicks = 10L;

    private readonly BrewBotDbContext dbContext;
    private bool disposed;

    private TelegramInboxLockedRow(BrewBotDbContext dbContext, TelegramInboxRow row)
    {
        this.dbContext = dbContext;
        this.Row = row;
    }

    public TelegramInboxRow Row { get; }

    public static void ValidateBotKey(string botKey, string paramName)
    {
        if (
            string.IsNullOrWhiteSpace(botKey)
            || !string.Equals(botKey, botKey.Trim(), StringComparison.Ordinal)
            || botKey.Contains('\0', StringComparison.Ordinal)
        )
        {
            throw new ArgumentException(
                "BotKey must be non-blank, have no leading or trailing whitespace, and contain no embedded NUL characters.",
                paramName
            );
        }
    }

    public static DateTimeOffset TruncateToPostgresMicroseconds(DateTimeOffset value)
    {
        var utcTicks = value.UtcTicks;
        var truncatedTicks =
            utcTicks - (utcTicks % TelegramInboxLockedRow.PostgresMicrosecondTicks);
        return new DateTimeOffset(truncatedTicks, TimeSpan.Zero);
    }

    public static void EnsureCleanScope(
        BrewBotDbContext dbContext,
        Guid inboxId,
        string operationDescription
    )
    {
        if (dbContext.Database.CurrentTransaction is not null)
        {
            throw new InvalidOperationException(
                $"Cannot {operationDescription} a Telegram inbox update when a database transaction is already active on the scoped DbContext."
            );
        }

        dbContext.ChangeTracker.DetectChanges();
        if (dbContext.ChangeTracker.HasChanges())
        {
            throw new InvalidOperationException(
                $"Cannot {operationDescription} a Telegram inbox update when the scoped DbContext has pending unsaved changes."
            );
        }

        if (
            dbContext
                .ChangeTracker.Entries<TelegramInboxRow>()
                .Any(entry => entry.Entity.Id == inboxId)
        )
        {
            throw new InvalidOperationException(
                $"Cannot {operationDescription} a Telegram inbox update when the target row is already tracked by the scoped DbContext."
            );
        }
    }

    public static void EnsureActiveTransaction(
        BrewBotDbContext dbContext,
        string operationDescription
    )
    {
        if (dbContext.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException(
                $"Cannot {operationDescription} a Telegram inbox update without an active database transaction on the issuing DbContext."
            );
        }
    }

    public static async Task<TelegramInboxLockedRow?> LoadForUpdateAsync(
        BrewBotDbContext dbContext,
        string botKey,
        Guid inboxId,
        CancellationToken cancellationToken
    )
    {
        var rows = await dbContext
            .Set<TelegramInboxRow>()
            .FromSqlInterpolated(
                $"""
                SELECT
                    id,
                    bot_key,
                    update_id,
                    telegram_user_id,
                    verified_user_id,
                    chat_id,
                    status,
                    raw_update,
                    lease_until,
                    lease_owner,
                    attempts,
                    error_code,
                    created_at,
                    updated_at,
                    concurrency_version
                FROM brew.telegram_inbox
                WHERE id = {inboxId} AND bot_key = {botKey}
                FOR UPDATE
                """
            )
            .AsTracking()
            .ToListAsync(cancellationToken);

        if (rows.Count == 0)
        {
            return null;
        }

        if (rows.Count > 1)
        {
            foreach (var loadedRow in rows)
            {
                TelegramInboxLockedRow.DetachAndDisposeRow(dbContext, loadedRow);
            }

            throw new InvalidOperationException(
                "Unexpected multiple Telegram inbox rows matched the target identifier."
            );
        }

        return new TelegramInboxLockedRow(dbContext, rows[0]);
    }

    public void Dispose()
    {
        if (this.disposed)
        {
            return;
        }

        this.disposed = true;
        TelegramInboxLockedRow.DetachAndDisposeRow(this.dbContext, this.Row);
    }

    private static void DetachAndDisposeRow(BrewBotDbContext dbContext, TelegramInboxRow row)
    {
        var rawUpdate = row.RawUpdate;
        try
        {
            var entry = dbContext.Entry(row);
            if (entry.State != EntityState.Detached)
            {
                entry.State = EntityState.Detached;
            }
        }
        catch (ObjectDisposedException)
        {
            // Do not mask an in-flight exception if the DbContext was already disposed.
        }
        finally
        {
            rawUpdate?.Dispose();
        }
    }
}
