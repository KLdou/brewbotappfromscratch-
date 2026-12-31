using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Telegram;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

/// <summary>
/// Scoped read-only EF/PostgreSQL candidate reader for bounded Telegram slash inbox, ordinary
/// private text inbox, and reply outbox recovery passes. Projects only internal identifiers and
/// timestamps without locks or tracking.
/// </summary>
internal sealed class TelegramDispatchCandidateReader
    : ITelegramDispatchCandidateReader,
        ITelegramOrdinaryTextCandidateReader
{
    internal const string DotNetWhitespaceChars =
        "\u0009\u000A\u000B\u000C\u000D\u0020\u0085\u00A0\u1680\u2000\u2001\u2002\u2003\u2004\u2005\u2006\u2007\u2008\u2009\u200A\u2028\u2029\u202F\u205F\u3000";

    private const string emptyUuidLiteral = "00000000-0000-0000-0000-000000000000";
    private const string pendingStatus = nameof(TelegramReplyDeliveryStatus.Pending);
    private const string claimedStatus = nameof(TelegramReplyDeliveryStatus.Claimed);

    private readonly BrewBotDbContext dbContext;

    public TelegramDispatchCandidateReader(BrewBotDbContext dbContext)
    {
        this.dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    }

    public Task<IReadOnlyList<TelegramDispatchCandidate>> ReadInboxCandidatesAsync(
        string botKey,
        DateTimeOffset nowUtc,
        int limit,
        TelegramDispatchCursor? after,
        CancellationToken cancellationToken = default
    ) =>
        this.ReadInboxCandidatesCoreAsync(
            botKey,
            nowUtc,
            limit,
            after,
            requireSlashPrefix: true,
            cancellationToken
        );

    public Task<IReadOnlyList<TelegramDispatchCandidate>> ReadOrdinaryInboxCandidatesAsync(
        string botKey,
        DateTimeOffset nowUtc,
        int limit,
        TelegramDispatchCursor? after,
        CancellationToken cancellationToken = default
    ) =>
        this.ReadInboxCandidatesCoreAsync(
            botKey,
            nowUtc,
            limit,
            after,
            requireSlashPrefix: false,
            cancellationToken
        );

    private async Task<IReadOnlyList<TelegramDispatchCandidate>> ReadInboxCandidatesCoreAsync(
        string botKey,
        DateTimeOffset nowUtc,
        int limit,
        TelegramDispatchCursor? after,
        bool requireSlashPrefix,
        CancellationToken cancellationToken
    )
    {
        var cutoffUtc = this.ValidateReadArguments(botKey, nowUtc, limit, after, cancellationToken);

        var rows = after is null
            ? await this
                .dbContext.Database.SqlQuery<CandidateRow>(
                    $"""
                    SELECT
                        i.id AS "QueueId",
                        i.id AS "WorkId",
                        i.created_at AS "CreatedAtUtc"
                    FROM brew.telegram_inbox AS i
                    WHERE i.bot_key = {botKey}
                      AND (
                          (
                              i.status = {TelegramInboxLeaseTransitions.ReceivedStatus}
                              AND i.lease_owner IS NULL
                              AND i.lease_until IS NULL
                          )
                          OR (
                              i.status = {TelegramInboxLeaseTransitions.ClaimedStatus}
                              AND i.lease_owner IS NOT NULL
                              AND i.lease_owner <> CAST({TelegramDispatchCandidateReader.emptyUuidLiteral} AS uuid)
                              AND i.lease_until IS NOT NULL
                              AND i.attempts >= 1
                              AND i.lease_until <= {cutoffUtc}
                          )
                      )
                      AND i.raw_update IS NOT NULL
                      AND jsonb_typeof(i.raw_update) = 'object'
                      AND jsonb_typeof(i.raw_update -> 'text') = 'string'
                      AND ltrim(i.raw_update ->> 'text', {TelegramDispatchCandidateReader.DotNetWhitespaceChars}) <> ''
                      AND starts_with(ltrim(i.raw_update ->> 'text', {TelegramDispatchCandidateReader.DotNetWhitespaceChars}), '/') = {requireSlashPrefix}
                    ORDER BY i.created_at ASC, i.id ASC
                    LIMIT {limit}
                    """
                )
                .ToListAsync(cancellationToken)
            : await this
                .dbContext.Database.SqlQuery<CandidateRow>(
                    $"""
                    SELECT
                        i.id AS "QueueId",
                        i.id AS "WorkId",
                        i.created_at AS "CreatedAtUtc"
                    FROM brew.telegram_inbox AS i
                    WHERE i.bot_key = {botKey}
                      AND (
                          (
                              i.status = {TelegramInboxLeaseTransitions.ReceivedStatus}
                              AND i.lease_owner IS NULL
                              AND i.lease_until IS NULL
                          )
                          OR (
                              i.status = {TelegramInboxLeaseTransitions.ClaimedStatus}
                              AND i.lease_owner IS NOT NULL
                              AND i.lease_owner <> CAST({TelegramDispatchCandidateReader.emptyUuidLiteral} AS uuid)
                              AND i.lease_until IS NOT NULL
                              AND i.attempts >= 1
                              AND i.lease_until <= {cutoffUtc}
                          )
                      )
                      AND i.raw_update IS NOT NULL
                      AND jsonb_typeof(i.raw_update) = 'object'
                      AND jsonb_typeof(i.raw_update -> 'text') = 'string'
                      AND ltrim(i.raw_update ->> 'text', {TelegramDispatchCandidateReader.DotNetWhitespaceChars}) <> ''
                      AND starts_with(ltrim(i.raw_update ->> 'text', {TelegramDispatchCandidateReader.DotNetWhitespaceChars}), '/') = {requireSlashPrefix}
                      AND (i.created_at, i.id) > ({after.CreatedAtUtc}, {after.QueueId})
                    ORDER BY i.created_at ASC, i.id ASC
                    LIMIT {limit}
                    """
                )
                .ToListAsync(cancellationToken);

        return TelegramDispatchCandidateReader.Project(rows);
    }

    public async Task<IReadOnlyList<TelegramDispatchCandidate>> ReadReplyCandidatesAsync(
        string botKey,
        DateTimeOffset nowUtc,
        int limit,
        TelegramDispatchCursor? after,
        CancellationToken cancellationToken = default
    )
    {
        var cutoffUtc = this.ValidateReadArguments(botKey, nowUtc, limit, after, cancellationToken);

        var rows = after is null
            ? await this
                .dbContext.Database.SqlQuery<CandidateRow>(
                    $"""
                    SELECT
                        o.id AS "QueueId",
                        o.message_id AS "WorkId",
                        o.created_at AS "CreatedAtUtc"
                    FROM brew.telegram_reply_outbox AS o
                    INNER JOIN brew.conversation_message AS m
                        ON m.id = o.message_id
                       AND m.user_id = o.user_id
                    INNER JOIN brew.telegram_inbox AS i
                        ON i.id = m.inbox_id
                    WHERE m.role = {TelegramReplySourceValidation.ExpectedUserRole}
                      AND m.kind = {TelegramReplySourceValidation.ExpectedTextKind}
                      AND m.bot_key = {botKey}
                      AND m.inbox_id IS NOT NULL
                      AND i.bot_key = {botKey}
                      AND i.status = {TelegramInboxLeaseTransitions.ProcessedStatus}
                      AND i.verified_user_id = o.user_id
                      AND i.telegram_user_id > 0
                      AND i.chat_id = i.telegram_user_id
                      AND m.chat_id = i.chat_id
                      AND i.lease_owner IS NULL
                      AND i.lease_until IS NULL
                      AND i.attempts >= 1
                      AND i.error_code IS NULL
                      AND (
                          (
                              o.status = {TelegramDispatchCandidateReader.pendingStatus}
                              AND o.lease_token IS NULL
                              AND o.lease_until IS NULL
                              AND o.sent_telegram_message_id IS NULL
                          )
                          OR (
                              o.status = {TelegramDispatchCandidateReader.claimedStatus}
                              AND o.lease_token IS NOT NULL
                              AND o.lease_token <> CAST({TelegramDispatchCandidateReader.emptyUuidLiteral} AS uuid)
                              AND o.lease_until IS NOT NULL
                              AND o.attempts >= 1
                              AND o.sent_telegram_message_id IS NULL
                              AND o.lease_until <= {cutoffUtc}
                          )
                      )
                    ORDER BY o.created_at ASC, o.id ASC
                    LIMIT {limit}
                    """
                )
                .ToListAsync(cancellationToken)
            : await this
                .dbContext.Database.SqlQuery<CandidateRow>(
                    $"""
                    SELECT
                        o.id AS "QueueId",
                        o.message_id AS "WorkId",
                        o.created_at AS "CreatedAtUtc"
                    FROM brew.telegram_reply_outbox AS o
                    INNER JOIN brew.conversation_message AS m
                        ON m.id = o.message_id
                       AND m.user_id = o.user_id
                    INNER JOIN brew.telegram_inbox AS i
                        ON i.id = m.inbox_id
                    WHERE m.role = {TelegramReplySourceValidation.ExpectedUserRole}
                      AND m.kind = {TelegramReplySourceValidation.ExpectedTextKind}
                      AND m.bot_key = {botKey}
                      AND m.inbox_id IS NOT NULL
                      AND i.bot_key = {botKey}
                      AND i.status = {TelegramInboxLeaseTransitions.ProcessedStatus}
                      AND i.verified_user_id = o.user_id
                      AND i.telegram_user_id > 0
                      AND i.chat_id = i.telegram_user_id
                      AND m.chat_id = i.chat_id
                      AND i.lease_owner IS NULL
                      AND i.lease_until IS NULL
                      AND i.attempts >= 1
                      AND i.error_code IS NULL
                      AND (
                          (
                              o.status = {TelegramDispatchCandidateReader.pendingStatus}
                              AND o.lease_token IS NULL
                              AND o.lease_until IS NULL
                              AND o.sent_telegram_message_id IS NULL
                          )
                          OR (
                              o.status = {TelegramDispatchCandidateReader.claimedStatus}
                              AND o.lease_token IS NOT NULL
                              AND o.lease_token <> CAST({TelegramDispatchCandidateReader.emptyUuidLiteral} AS uuid)
                              AND o.lease_until IS NOT NULL
                              AND o.attempts >= 1
                              AND o.sent_telegram_message_id IS NULL
                              AND o.lease_until <= {cutoffUtc}
                          )
                      )
                      AND (o.created_at, o.id) > ({after.CreatedAtUtc}, {after.QueueId})
                    ORDER BY o.created_at ASC, o.id ASC
                    LIMIT {limit}
                    """
                )
                .ToListAsync(cancellationToken);

        return TelegramDispatchCandidateReader.Project(rows);
    }

    private DateTimeOffset ValidateReadArguments(
        string botKey,
        DateTimeOffset nowUtc,
        int limit,
        TelegramDispatchCursor? after,
        CancellationToken cancellationToken
    )
    {
        TelegramInboxLockedRow.ValidateBotKey(botKey, nameof(botKey));
        if (nowUtc.Offset != TimeSpan.Zero)
        {
            throw new ArgumentException("Cutoff timestamp must use UTC offset.", nameof(nowUtc));
        }

        TelegramDispatchPassRunner.ValidateBatchSize(limit, nameof(limit));
        TelegramDispatchPassRunner.ValidateCursor(after, nameof(after));
        cancellationToken.ThrowIfCancellationRequested();

        if (this.dbContext.Database.CurrentTransaction is not null)
        {
            throw new InvalidOperationException(
                "Cannot discover Telegram dispatch candidates when a database transaction is already active on the scoped DbContext."
            );
        }

        return TelegramInboxLockedRow.TruncateToPostgresMicroseconds(nowUtc);
    }

    private static List<TelegramDispatchCandidate> Project(List<CandidateRow> rows)
    {
        var result = new List<TelegramDispatchCandidate>(rows.Count);
        foreach (var row in rows)
        {
            result.Add(new TelegramDispatchCandidate(row.QueueId, row.WorkId, row.CreatedAtUtc));
        }

        return result;
    }

    private sealed class CandidateRow
    {
        public Guid QueueId { get; init; }
        public Guid WorkId { get; init; }
        public DateTimeOffset CreatedAtUtc { get; init; }
    }
}
