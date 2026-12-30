using System.Text.Json;
using System.Text.Json.Serialization;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

internal sealed class TelegramInboxReceiver : ITelegramInboxReceiver
{
    private const long postgresMicrosecondTicks = 10L;

    private readonly IUnitOfWork unitOfWork;
    private readonly BrewBotDbContext dbContext;
    private readonly TimeProvider timeProvider;

    public TelegramInboxReceiver(
        IUnitOfWork unitOfWork,
        BrewBotDbContext dbContext,
        TimeProvider timeProvider
    )
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        this.dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        this.timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public async Task<TelegramInboxReceiveReceipt> ReceiveAsync(
        TelegramInboxReceiveRequest request,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        TelegramInboxReceiver.ValidateRequest(request);
        cancellationToken.ThrowIfCancellationRequested();

        if (this.dbContext.Database.CurrentTransaction is not null)
        {
            throw new InvalidOperationException(
                "Cannot receive a Telegram inbox update when a database transaction is already active on the scoped DbContext."
            );
        }

        this.dbContext.ChangeTracker.DetectChanges();
        if (this.dbContext.ChangeTracker.HasChanges())
        {
            throw new InvalidOperationException(
                "Cannot receive a Telegram inbox update when the scoped DbContext has pending unsaved changes."
            );
        }

        var candidateId = Guid.NewGuid();
        var nowUtc = TelegramInboxReceiver.TruncateToPostgresMicroseconds(
            this.timeProvider.GetUtcNow()
        );
        var rawUpdateJson = JsonSerializer.Serialize(
            new TelegramInboxReceivePayload(request.TelegramMessageId, request.Text)
        );

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );
        if (this.dbContext.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException(
                "Cannot receive a Telegram inbox update without an active database transaction on the issuing DbContext."
            );
        }

        var affectedRows = await this.dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO brew.telegram_inbox (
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
            )
            VALUES (
                {candidateId},
                {request.BotKey},
                {request.UpdateId},
                {request.TelegramUserId},
                NULL,
                {request.ChatId},
                {TelegramInboxLeaseTransitions.ReceivedStatus},
                CAST({rawUpdateJson} AS jsonb),
                NULL,
                NULL,
                {0},
                NULL,
                {nowUtc},
                {nowUtc},
                {1L}
            )
            ON CONFLICT (bot_key, update_id) DO NOTHING
            """,
            cancellationToken
        );

        if (affectedRows is not (0 or 1))
        {
            throw new InvalidOperationException(
                "Unexpected affected row count from idempotent Telegram inbox insert."
            );
        }

        var inserted = affectedRows == 1;
        var winningId = await this
            .dbContext.Set<TelegramInboxRow>()
            .AsNoTracking()
            .Where(row => row.BotKey == request.BotKey && row.UpdateId == request.UpdateId)
            .Select(row => (Guid?)row.Id)
            .SingleOrDefaultAsync(cancellationToken);

        if (!winningId.HasValue || winningId.Value == Guid.Empty)
        {
            throw new InvalidOperationException(
                "Unable to locate winning Telegram inbox row after idempotent insert."
            );
        }

        if (inserted && winningId.Value != candidateId)
        {
            throw new InvalidOperationException(
                "Inserted Telegram inbox row identifier did not match the candidate identifier."
            );
        }

        await transaction.CommitAsync(cancellationToken);
        return new TelegramInboxReceiveReceipt(winningId.Value, inserted);
    }

    private static void ValidateRequest(TelegramInboxReceiveRequest request)
    {
        if (
            string.IsNullOrWhiteSpace(request.BotKey)
            || !string.Equals(request.BotKey, request.BotKey.Trim(), StringComparison.Ordinal)
            || request.BotKey.Contains('\0', StringComparison.Ordinal)
        )
        {
            throw new ArgumentException(
                "BotKey must be non-blank, have no leading or trailing whitespace, and contain no embedded NUL characters.",
                nameof(request)
            );
        }

        if (request.UpdateId < 0L)
        {
            throw new ArgumentOutOfRangeException(
                nameof(request),
                "UpdateId must be non-negative."
            );
        }

        if (request.TelegramUserId <= 0L)
        {
            throw new ArgumentOutOfRangeException(
                nameof(request),
                "TelegramUserId must be positive."
            );
        }

        if (request.ChatId <= 0L || request.ChatId != request.TelegramUserId)
        {
            throw new ArgumentException(
                "ChatId must be positive and match TelegramUserId for private chats.",
                nameof(request)
            );
        }

        if (request.TelegramMessageId <= 0L)
        {
            throw new ArgumentOutOfRangeException(
                nameof(request),
                "TelegramMessageId must be positive."
            );
        }

        if (
            string.IsNullOrWhiteSpace(request.Text)
            || request.Text.Contains('\0', StringComparison.Ordinal)
        )
        {
            throw new ArgumentException(
                "Text must be non-blank and contain no embedded NUL characters.",
                nameof(request)
            );
        }
    }

    private static DateTimeOffset TruncateToPostgresMicroseconds(DateTimeOffset value)
    {
        var utcTicks = value.UtcTicks;
        var truncatedTicks = utcTicks - (utcTicks % TelegramInboxReceiver.postgresMicrosecondTicks);
        return new DateTimeOffset(truncatedTicks, TimeSpan.Zero);
    }

    private sealed record TelegramInboxReceivePayload(
        [property: JsonPropertyName("message_id")] long MessageId,
        [property: JsonPropertyName("text")] string Text
    );
}
