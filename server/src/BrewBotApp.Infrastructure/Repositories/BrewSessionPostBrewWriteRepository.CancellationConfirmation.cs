using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewSessionPostBrewWriteRepository
{
    private const string cancellationPreviewDomain = "BrewSessionCancelPreview:v1";
    private static readonly TimeSpan cancellationConfirmationLifetime = TimeSpan.FromMinutes(30);

    private sealed record VerifiedCancellationConfirmation(
        string PreviewHash,
        DateTimeOffset IssuedAtUtc,
        DateTimeOffset ExpiresAtUtc,
        DateTimeOffset ConfirmedAtUtc,
        Guid? SourceMessageId,
        byte[]? CallbackDigestCopy
    );

    private async Task<CommandError?> VerifyCancellationFactsNotStaleAsync(
        Guid ownerId,
        BrewSessionRow session,
        BrewPlanRow planRow,
        IReadOnlyList<InventoryReservationRow> activeReservations,
        CancellationToken cancellationToken
    )
    {
        var sessionEntry = this.dbContext.Entry(session);
        if (sessionEntry.State != EntityState.Detached)
        {
            if (sessionEntry.State != EntityState.Unchanged)
            {
                return new CommandError(
                    CommandFailureKind.Conflict,
                    "ExpectedSessionConcurrencyVersion"
                );
            }

            var freshSession = await this
                .unitOfWork.GetTable<BrewSessionRow>()
                .AsNoTracking()
                .Where(s => s.UserId == ownerId && s.Id == session.Id)
                .Select(s => new
                {
                    s.BrewPlanId,
                    s.PlanRevisionId,
                    s.Status,
                    s.StartedAt,
                    s.ArchivedAt,
                    s.ConcurrencyVersion,
                })
                .SingleOrDefaultAsync(cancellationToken);

            var sessionMatches =
                freshSession is not null
                && !freshSession.ArchivedAt.HasValue
                && freshSession.BrewPlanId == session.BrewPlanId
                && freshSession.PlanRevisionId == session.PlanRevisionId
                && string.Equals(freshSession.Status, session.Status, StringComparison.Ordinal)
                && InventoryAuditJson.TruncateToUtcMicroseconds(freshSession.StartedAt)
                    == InventoryAuditJson.TruncateToUtcMicroseconds(session.StartedAt)
                && freshSession.ConcurrencyVersion == session.ConcurrencyVersion
                && freshSession.ConcurrencyVersion < long.MaxValue;
            if (!sessionMatches)
            {
                return new CommandError(
                    CommandFailureKind.Conflict,
                    "ExpectedSessionConcurrencyVersion"
                );
            }
        }

        var planEntry = this.dbContext.Entry(planRow);
        if (planEntry.State != EntityState.Detached)
        {
            if (planEntry.State != EntityState.Unchanged)
            {
                return new CommandError(CommandFailureKind.Conflict, "ConfirmedPreviewHash");
            }

            var freshPlan = await this
                .unitOfWork.GetTable<BrewPlanRow>()
                .AsNoTracking()
                .Where(p => p.UserId == ownerId && p.Id == planRow.Id)
                .Select(p => new { p.Status, p.ConcurrencyVersion })
                .SingleOrDefaultAsync(cancellationToken);

            if (
                freshPlan is null
                || !string.Equals(freshPlan.Status, planRow.Status, StringComparison.Ordinal)
                || freshPlan.ConcurrencyVersion != planRow.ConcurrencyVersion
            )
            {
                return new CommandError(CommandFailureKind.Conflict, "ConfirmedPreviewHash");
            }
        }

        var hasTrackedReservation = activeReservations.Any(r =>
            this.dbContext.Entry(r).State != EntityState.Detached
        );
        if (hasTrackedReservation)
        {
            if (activeReservations.Any(r => this.dbContext.Entry(r).State != EntityState.Unchanged))
            {
                return new CommandError(CommandFailureKind.Conflict, "ConfirmedPreviewHash");
            }

            var freshReservations = await this
                .unitOfWork.GetTable<InventoryReservationRow>()
                .AsNoTracking()
                .Where(r =>
                    r.UserId == ownerId
                    && r.BrewPlanId == session.BrewPlanId
                    && r.Status == reservationStatusActive
                )
                .OrderBy(r => r.CreatedAt)
                .ThenBy(r => r.Id)
                .Select(r => new
                {
                    r.Id,
                    r.PlanIngredientId,
                    r.CanonicalIngredientId,
                    r.InventoryItemId,
                    r.RequiredAmount,
                    r.FulfilledAmount,
                    r.ReservedAmount,
                    r.RequiredUnit,
                    r.ConcurrencyVersion,
                })
                .ToListAsync(cancellationToken);

            if (freshReservations.Count != activeReservations.Count)
            {
                return new CommandError(CommandFailureKind.Conflict, "ConfirmedPreviewHash");
            }

            for (var i = 0; i < activeReservations.Count; i++)
            {
                var tracked = activeReservations[i];
                var fresh = freshReservations[i];
                if (
                    tracked.Id != fresh.Id
                    || tracked.PlanIngredientId != fresh.PlanIngredientId
                    || tracked.CanonicalIngredientId != fresh.CanonicalIngredientId
                    || tracked.InventoryItemId != fresh.InventoryItemId
                    || tracked.RequiredAmount != fresh.RequiredAmount
                    || tracked.FulfilledAmount != fresh.FulfilledAmount
                    || tracked.ReservedAmount != fresh.ReservedAmount
                    || !string.Equals(
                        tracked.RequiredUnit,
                        fresh.RequiredUnit,
                        StringComparison.Ordinal
                    )
                    || tracked.ConcurrencyVersion != fresh.ConcurrencyVersion
                )
                {
                    return new CommandError(CommandFailureKind.Conflict, "ConfirmedPreviewHash");
                }
            }
        }

        return null;
    }

    private async Task<(
        VerifiedCancellationConfirmation? Verified,
        CommandError? Error
    )> ValidateTrustedCancellationConfirmationAsync(
        Guid ownerId,
        PreparedCancelBrewSession command,
        BrewSessionRow session,
        BrewPlanRow planRow,
        IReadOnlyList<BrewSessionCancellationUsageItem> recordedUsages,
        IReadOnlyList<InventoryReservationRow> activeReservations,
        IReadOnlyList<BrewSessionEquipmentUseSummary> openUseSummaries,
        IReadOnlyList<BrewSessionPostBrewWarning> previewWarnings,
        CancellationToken cancellationToken
    )
    {
        var confirmation = this.cancellationConfirmationContext.Current;
        if (confirmation is null || confirmation.UserId != ownerId)
        {
            return (
                null,
                new CommandError(CommandFailureKind.PermissionDenied, "ConfirmedPreviewHash")
            );
        }

        var hasSourceMessage = confirmation.SourceMessageId.HasValue;
        var hasCallbackDigest = confirmation.CallbackDigest is not null;
        if (hasSourceMessage == hasCallbackDigest)
        {
            return (
                null,
                new CommandError(CommandFailureKind.PermissionDenied, "ConfirmedPreviewHash")
            );
        }

        Guid? verifiedSourceMessageId = null;
        byte[]? verifiedCallbackDigestCopy = null;

        if (hasSourceMessage)
        {
            var sourceMessageId = confirmation.SourceMessageId!.Value;
            if (sourceMessageId == Guid.Empty)
            {
                return (
                    null,
                    new CommandError(CommandFailureKind.PermissionDenied, "ConfirmedPreviewHash")
                );
            }

            var message = await this
                .unitOfWork.GetTable<ConversationMessageRow>()
                .AsNoTracking()
                .Where(m => m.UserId == ownerId && m.Id == sourceMessageId)
                .Select(m => new
                {
                    m.Role,
                    m.Kind,
                    m.BrewSessionId,
                })
                .SingleOrDefaultAsync(cancellationToken);

            var messageValid =
                message is not null
                && string.Equals(message.Role, "User", StringComparison.Ordinal)
                && (
                    string.Equals(message.Kind, "Text", StringComparison.Ordinal)
                    || string.Equals(message.Kind, "VoiceTranscript", StringComparison.Ordinal)
                )
                && message.BrewSessionId == session.Id;

            if (!messageValid)
            {
                return (
                    null,
                    new CommandError(CommandFailureKind.PermissionDenied, "ConfirmedPreviewHash")
                );
            }

            verifiedSourceMessageId = sourceMessageId;
        }
        else
        {
            var digest = confirmation.CallbackDigest!;
            if (digest.Length != 32)
            {
                return (
                    null,
                    new CommandError(CommandFailureKind.PermissionDenied, "ConfirmedPreviewHash")
                );
            }

            verifiedCallbackDigestCopy = digest.ToArray();
        }

        var clientHash = command.ConfirmedPreviewHash;
        if (
            clientHash is null
            || !BrewSessionBoilStepValidation.IsLowerHex64(clientHash)
            || !string.Equals(
                confirmation.OperationKind,
                cancelOperationKind,
                StringComparison.Ordinal
            )
            || !string.Equals(
                confirmation.IdempotencyKey,
                command.IdempotencyKey,
                StringComparison.Ordinal
            )
            || confirmation.BrewSessionId != command.BrewSessionId
            || !string.Equals(confirmation.PreviewHash, clientHash, StringComparison.Ordinal)
        )
        {
            return (null, new CommandError(CommandFailureKind.Conflict, "ConfirmedPreviewHash"));
        }

        // Read TimeProvider UTC AFTER async DB checks on facts and confirmation source message.
        var nowUtc = InventoryAuditJson.TruncateToUtcMicroseconds(this.timeProvider.GetUtcNow());
        var issuedAtUtc = confirmation.IssuedAtUtc.ToUniversalTime();
        var expiresAtUtc = confirmation.ExpiresAtUtc.ToUniversalTime();
        var confirmedAtUtc = confirmation.ConfirmedAtUtc.ToUniversalTime();

        if (
            issuedAtUtc.UtcTicks % 10L != 0L
            || expiresAtUtc.UtcTicks % 10L != 0L
            || confirmedAtUtc.UtcTicks % 10L != 0L
            || issuedAtUtc > DateTimeOffset.MaxValue - cancellationConfirmationLifetime
            || issuedAtUtc + cancellationConfirmationLifetime != expiresAtUtc
            || confirmedAtUtc < issuedAtUtc
            || confirmedAtUtc > nowUtc
            || nowUtc >= expiresAtUtc
        )
        {
            return (null, new CommandError(CommandFailureKind.Conflict, "ConfirmedPreviewHash"));
        }

        var expectedPreview = BuildCancellationPreview(
            ownerId,
            command,
            session,
            planRow,
            recordedUsages,
            activeReservations,
            openUseSummaries,
            previewWarnings,
            issuedAtUtc,
            expiresAtUtc
        );
        if (!string.Equals(clientHash, expectedPreview.PreviewHash, StringComparison.Ordinal))
        {
            return (null, new CommandError(CommandFailureKind.Conflict, "ConfirmedPreviewHash"));
        }

        return (
            new VerifiedCancellationConfirmation(
                expectedPreview.PreviewHash,
                issuedAtUtc,
                expiresAtUtc,
                confirmedAtUtc,
                verifiedSourceMessageId,
                verifiedCallbackDigestCopy
            ),
            null
        );
    }

    private static BrewSessionCancellationPreview BuildCancellationPreview(
        Guid ownerId,
        PreparedCancelBrewSession command,
        BrewSessionRow session,
        BrewPlanRow planRow,
        IReadOnlyList<BrewSessionCancellationUsageItem> recordedUsages,
        IReadOnlyList<InventoryReservationRow> activeReservations,
        IReadOnlyList<BrewSessionEquipmentUseSummary> openUseSummaries,
        IReadOnlyList<BrewSessionPostBrewWarning> previewWarnings,
        DateTimeOffset issuedAtUtc,
        DateTimeOffset expiresAtUtc
    )
    {
        using var stream = new MemoryStream();
        WriteString(stream, cancellationPreviewDomain);
        WriteGuid(stream, ownerId);
        WriteGuid(stream, session.Id);
        WriteNullableString(stream, session.Status);
        WriteInt64(stream, session.ConcurrencyVersion);
        WriteUtcTimestamp(stream, session.StartedAt);
        WriteGuid(stream, planRow.Id);
        WriteNullableString(stream, planRow.Status);
        WriteInt64(stream, planRow.ConcurrencyVersion);
        WriteNullableString(stream, command.Reason);
        WriteNullableString(stream, command.Notes);
        WriteNullableUtcTimestamp(stream, command.CancelledAt);
        WriteUtcTimestamp(stream, issuedAtUtc);
        WriteUtcTimestamp(stream, expiresAtUtc);

        WriteInt32(stream, recordedUsages.Count);
        foreach (var usage in recordedUsages)
        {
            WriteGuid(stream, usage.UsageId);
            WriteGuid(stream, usage.CurrentRevisionId);
            WriteNullableGuid(stream, usage.InventoryItemId);
            WriteNullableGuid(stream, usage.CanonicalIngredientId);
            WriteNullableString(stream, usage.StockMode);
            WriteNullableString(stream, usage.OriginalName);
            WriteDecimal(stream, usage.Amount);
            WriteNullableString(stream, usage.Unit);
        }

        WriteInt32(stream, activeReservations.Count);
        foreach (var res in activeReservations)
        {
            WriteGuid(stream, res.Id);
            WriteGuid(stream, res.PlanIngredientId);
            WriteNullableGuid(stream, res.CanonicalIngredientId);
            WriteNullableGuid(stream, res.InventoryItemId);
            WriteDecimal(stream, res.RequiredAmount);
            WriteDecimal(stream, res.FulfilledAmount);
            WriteDecimal(stream, res.ReservedAmount);
            WriteNullableString(stream, res.RequiredUnit);
            WriteInt64(stream, res.ConcurrencyVersion);
        }

        WriteInt32(stream, openUseSummaries.Count);
        foreach (var use in openUseSummaries)
        {
            WriteGuid(stream, use.EquipmentUseId);
            WriteGuid(stream, use.EquipmentId);
            WriteNullableGuid(stream, use.PlanEquipmentId);
            WriteNullableString(stream, use.Role);
            WriteNullableString(stream, use.NameSnapshot);
            WriteNullableString(stream, use.EquipmentKind);
            WriteNullableString(stream, use.OperationalStatus);
            WriteNullableDecimal(stream, use.CapacityMl);
            WriteNullableInt32(stream, use.Watts);
            WriteUtcTimestamp(stream, use.StartedAt);
            WriteInt64(stream, use.ConcurrencyVersion);
        }

        WriteInt32(stream, previewWarnings.Count);
        foreach (var warning in previewWarnings)
        {
            WriteNullableString(stream, warning.Code);
            WriteNullableString(stream, warning.Message);
            WriteNullableGuid(stream, warning.EquipmentId);
            WriteNullableGuid(stream, warning.EquipmentUseId);
            WriteNullableGuid(stream, warning.ConflictingSessionId);
        }

        var hashBytes = SHA256.HashData(stream.ToArray());
        var previewHash = Convert.ToHexString(hashBytes).ToLowerInvariant();
        return new BrewSessionCancellationPreview(previewHash, issuedAtUtc, expiresAtUtc);
    }

    private static void WriteInt32(Stream stream, int value)
    {
        Span<byte> buf = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(buf, value);
        stream.Write(buf);
    }

    private static void WriteNullableInt32(Stream stream, int? value)
    {
        if (!value.HasValue)
        {
            stream.WriteByte(0);
            return;
        }

        stream.WriteByte(1);
        WriteInt32(stream, value.Value);
    }

    private static void WriteInt64(Stream stream, long value)
    {
        Span<byte> buf = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(buf, value);
        stream.Write(buf);
    }

    private static void WriteGuid(Stream stream, Guid value)
    {
        Span<byte> buf = stackalloc byte[16];
        value.TryWriteBytes(buf, bigEndian: true, out _);
        stream.Write(buf);
    }

    private static void WriteNullableGuid(Stream stream, Guid? value)
    {
        if (!value.HasValue)
        {
            stream.WriteByte(0);
            return;
        }

        stream.WriteByte(1);
        WriteGuid(stream, value.Value);
    }

    private static void WriteString(Stream stream, string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        WriteInt32(stream, bytes.Length);
        stream.Write(bytes);
    }

    private static void WriteNullableString(Stream stream, string? value)
    {
        if (value is null)
        {
            stream.WriteByte(0);
            return;
        }

        stream.WriteByte(1);
        WriteString(stream, value);
    }

    private static void WriteDecimal(Stream stream, decimal value)
    {
        var normalized = value == 0m ? 0m : value / 1.000000000000000000000000000000m;
        WriteString(stream, normalized.ToString(CultureInfo.InvariantCulture));
    }

    private static void WriteNullableDecimal(Stream stream, decimal? value)
    {
        if (!value.HasValue)
        {
            stream.WriteByte(0);
            return;
        }

        stream.WriteByte(1);
        WriteDecimal(stream, value.Value);
    }

    private static void WriteUtcTimestamp(Stream stream, DateTimeOffset value)
    {
        var truncated = InventoryAuditJson.TruncateToUtcMicroseconds(value);
        WriteInt64(stream, truncated.UtcTicks);
    }

    private static void WriteNullableUtcTimestamp(Stream stream, DateTimeOffset? value)
    {
        if (!value.HasValue)
        {
            stream.WriteByte(0);
            return;
        }

        stream.WriteByte(1);
        WriteUtcTimestamp(stream, value.Value);
    }
}
