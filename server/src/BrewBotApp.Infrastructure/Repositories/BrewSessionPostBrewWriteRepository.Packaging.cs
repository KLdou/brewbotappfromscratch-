using System.Globalization;
using System.Text.Json;
using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewSessionPostBrewWriteRepository
{
    public async Task<CommandResult<RecordBrewPackagingResult>> RecordPackagingAsync(
        Guid ownerId,
        PreparedRecordBrewPackaging command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateOwner(ownerId);
        ArgumentNullException.ThrowIfNull(command);

        await using var transaction = await BrewSessionTransactionGuard.BeginCleanTransactionAsync(
            this.dbContext,
            this.unitOfWork,
            cancellationToken
        );

        var (replayDoc, replayOp, earlyError) = await this.TryBeginOperationAsync(
            ownerId,
            command.BrewSessionId,
            command.IdempotencyKey,
            packagingOperationKind,
            command.RequestHash,
            command.ExpectedSessionConcurrencyVersion,
            packagingAuditAction,
            acquireStockLock: false,
            acquirePlanLock: false,
            acquireSessionLock: true,
            transaction,
            cancellationToken
        );
        if (earlyError is not null)
        {
            return CommandResult<RecordBrewPackagingResult>.Failure(earlyError);
        }

        if (replayDoc is not null && replayOp is not null)
        {
            using (replayDoc)
            {
                if (
                    !BrewSessionPostBrewAuditSnapshots.TryParsePackagingAudit(
                        replayDoc,
                        replayOp.Id,
                        replayOp.CommittedAt!.Value,
                        out var replayResult
                    )
                    || replayResult is null
                    || !IsValidPackagingReplay(replayResult, command, replayOp.Id)
                )
                {
                    await transaction.RollbackCleanAsync(cancellationToken);
                    return CommandResult<RecordBrewPackagingResult>.Failure(
                        new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey")
                    );
                }

                await transaction.RollbackCleanAsync(cancellationToken);
                return CommandResult<RecordBrewPackagingResult>.Success(replayResult);
            }
        }

        if (
            command.Entries is null
            || command.Entries.Any(entry => entry is null)
            || command.RequiresHistoricalPrecisionReplay
        )
        {
            return await RollbackCleanAndFailAsync<RecordBrewPackagingResult>(
                transaction,
                new CommandError(CommandFailureKind.InvalidRequest, "Entries"),
                cancellationToken
            );
        }

        var (session, sessionErr) = await this.LoadOwnedSessionForUpdateAsync(
            ownerId,
            command.BrewSessionId,
            command.ExpectedSessionConcurrencyVersion,
            requireActiveStatus: false,
            cancellationToken
        );
        if (sessionErr is not null)
        {
            return await RollbackCleanAndFailAsync<RecordBrewPackagingResult>(
                transaction,
                sessionErr,
                cancellationToken
            );
        }

        var previousStatus = session!.Status;
        if (string.Equals(previousStatus, statusCancelled, StringComparison.Ordinal))
        {
            return await RollbackCleanAndFailAsync<RecordBrewPackagingResult>(
                transaction,
                new CommandError(CommandFailureKind.Conflict, "Status"),
                cancellationToken
            );
        }

        if (
            string.Equals(previousStatus, statusCompleted, StringComparison.Ordinal)
            && command.TransitionToPackaging
        )
        {
            return await RollbackCleanAndFailAsync<RecordBrewPackagingResult>(
                transaction,
                new CommandError(CommandFailureKind.Conflict, "Status"),
                cancellationToken
            );
        }

        var now = InventoryAuditJson.TruncateToUtcMicroseconds(this.timeProvider.GetUtcNow());
        var effectiveOccurredAt = command.OccurredAt ?? now;
        if (effectiveOccurredAt < session.StartedAt)
        {
            return await RollbackCleanAndFailAsync<RecordBrewPackagingResult>(
                transaction,
                new CommandError(CommandFailureKind.InvalidRequest, "OccurredAt"),
                cancellationToken
            );
        }

        List<BrewEquipmentUseRow> releaseUses = [];
        Dictionary<Guid, EquipmentRow> equipmentMap = new();
        if (command.ReleaseEquipmentUseIds.Count > 0)
        {
            var (loadedUses, loadedEqMap, releaseErr) = await this.LoadUsesForReleaseAsync(
                ownerId,
                session.Id,
                command.ReleaseEquipmentUseIds,
                effectiveOccurredAt,
                "OccurredAt",
                cancellationToken
            );
            if (releaseErr is not null)
            {
                return await RollbackCleanAndFailAsync<RecordBrewPackagingResult>(
                    transaction,
                    releaseErr,
                    cancellationToken
                );
            }

            releaseUses = loadedUses;
            equipmentMap = loadedEqMap;
        }

        var packagedOn =
            command.PackagedOn
            ?? await this.DeriveUserLocalDateAsync(ownerId, effectiveOccurredAt, cancellationToken);

        var existingTotals = await this
            .unitOfWork.GetTable<PackagingEntryRow>()
            .AsNoTracking()
            .Where(p => p.UserId == ownerId && p.BrewSessionId == session.Id)
            .Select(p => new { p.FilledCount, p.NominalVolumeMl })
            .ToListAsync(cancellationToken);

        var existingVolumeMl = 0m;
        long existingContainers = 0;
        foreach (var existing in existingTotals)
        {
            existingVolumeMl += existing.FilledCount * existing.NominalVolumeMl;
            existingContainers += existing.FilledCount;
        }

        if (
            command.TransitionToPackaging
            && (
                string.Equals(previousStatus, statusBrewing, StringComparison.Ordinal)
                || string.Equals(previousStatus, statusFermenting, StringComparison.Ordinal)
            )
        )
        {
            session.Status = statusPackaging;
        }

        session.UpdatedAt = now;
        var nextSessionVersion = this.AdvanceSessionRowVersion(
            session,
            command.ExpectedSessionConcurrencyVersion
        );

        var operationId = Guid.NewGuid();
        var opRow = InventoryOperationPersistence.CreateOperationRow(
            operationId,
            ownerId,
            packagingOperationKind,
            command.IdempotencyKey,
            command.RequestHash,
            now
        );
        opRow.TargetPlanId = session.BrewPlanId;
        opRow.TargetSessionId = session.Id;
        this.unitOfWork.Add(opRow);

        var addedSummaries = new List<BrewSessionPackagingEntrySummary>(command.Entries.Count);
        var addedVolumeMl = 0m;
        long addedContainers = 0;
        foreach (var entryInput in command.Entries)
        {
            var entryRow = new PackagingEntryRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = session.Id,
                ContainerKind = entryInput.ContainerKind,
                FilledCount = entryInput.FilledCount,
                NominalVolumeMl = entryInput.NominalVolumeMl,
                PackagedOn = packagedOn,
                OperationId = operationId,
                CreatedAt = now,
            };
            this.unitOfWork.Add(entryRow);

            var lineTotal = entryInput.FilledCount * entryInput.NominalVolumeMl;
            addedVolumeMl += lineTotal;
            addedContainers += entryInput.FilledCount;
            addedSummaries.Add(
                new BrewSessionPackagingEntrySummary(
                    entryRow.Id,
                    entryRow.ContainerKind,
                    entryRow.FilledCount,
                    entryRow.NominalVolumeMl,
                    lineTotal,
                    entryRow.PackagedOn,
                    operationId,
                    now
                )
            );
        }

        var eventId = Guid.NewGuid();
        using var eventMetadata = BuildPackagingEventMetadata(
            addedSummaries,
            command.ReleaseEquipmentUseIds,
            command.Notes
        );
        var eventRow = new BrewEventRow
        {
            Id = eventId,
            UserId = ownerId,
            BrewSessionId = session.Id,
            OperationId = operationId,
            Kind = "PackagingRecorded",
            OccurredAt = effectiveOccurredAt,
            Description =
                $"Recorded {addedContainers} packaged containers ({addedVolumeMl.ToString("0.##", CultureInfo.InvariantCulture)} ml).",
            Metadata = eventMetadata,
            CreatedAt = now,
        };
        this.unitOfWork.Add(eventRow);

        var releasedSummaries = releaseUses
            .Select(u =>
            {
                equipmentMap.TryGetValue(u.EquipmentId, out var eq);
                return new BrewSessionEquipmentUseSummary(
                    u.Id,
                    u.EquipmentId,
                    u.PlanEquipmentId,
                    u.Role,
                    u.NameSnapshot,
                    eq?.Kind,
                    eq?.OperationalStatus,
                    u.CapacityMl,
                    u.Watts,
                    u.StartedAt,
                    effectiveOccurredAt,
                    eventId,
                    u.ConcurrencyVersion + 1
                );
            })
            .ToArray();

        var result = new RecordBrewPackagingResult(
            operationId,
            session.Id,
            previousStatus,
            session.Status,
            nextSessionVersion,
            addedSummaries,
            releasedSummaries,
            existingVolumeMl + addedVolumeMl,
            existingContainers + addedContainers,
            ToEventSummary(eventRow),
            now,
            WasReplayed: false
        );

        using var auditDoc = BrewSessionPostBrewAuditSnapshots.CreatePackagingAudit(result);
        var auditRow = CreateAuditRow(
            ownerId,
            operationId,
            session.Id,
            packagingAuditAction,
            auditDoc,
            now
        );
        this.unitOfWork.Add(auditRow);

        // Phase 1: flush BrewEventRow + PackagingEntryRows before setting end_event_id.
        var saveErr1 = await this.SaveWithExceptionMappingAsync(cancellationToken);
        if (saveErr1 is not null)
        {
            return CommandResult<RecordBrewPackagingResult>.Failure(saveErr1);
        }

        if (releaseUses.Count > 0)
        {
            foreach (var use in releaseUses)
            {
                use.EndedAt = effectiveOccurredAt;
                use.EndEventId = eventId;
                use.UpdatedAt = now;
                this.AdvanceEquipmentUseRowVersion(use);
            }

            var saveErr2 = await this.SaveWithExceptionMappingAsync(cancellationToken);
            if (saveErr2 is not null)
            {
                return CommandResult<RecordBrewPackagingResult>.Failure(saveErr2);
            }
        }

        await transaction.CommitAsync(cancellationToken);
        this.DetachIfTracked(auditRow);
        this.DetachIfTracked(eventRow);

        return CommandResult<RecordBrewPackagingResult>.Success(result);
    }

    private async Task<(
        List<BrewEquipmentUseRow> Uses,
        Dictionary<Guid, EquipmentRow> EquipmentMap,
        CommandError? Error
    )> LoadUsesForReleaseAsync(
        Guid ownerId,
        Guid brewSessionId,
        IReadOnlyList<Guid> releaseEquipmentUseIds,
        DateTimeOffset effectiveEndedAt,
        string timestampErrorField,
        CancellationToken cancellationToken
    )
    {
        var uses = await this
            .unitOfWork.GetTable<BrewEquipmentUseRow>()
            .Where(u =>
                u.UserId == ownerId
                && u.BrewSessionId == brewSessionId
                && releaseEquipmentUseIds.Contains(u.Id)
            )
            .ToListAsync(cancellationToken);

        if (uses.Count != releaseEquipmentUseIds.Count)
        {
            return (
                [],
                new Dictionary<Guid, EquipmentRow>(),
                new CommandError(CommandFailureKind.NotFound, "ReleaseEquipmentUseIds")
            );
        }

        foreach (var use in uses)
        {
            if (use.EndedAt.HasValue || use.ConcurrencyVersion == long.MaxValue)
            {
                return (
                    [],
                    new Dictionary<Guid, EquipmentRow>(),
                    new CommandError(CommandFailureKind.Conflict, "ReleaseEquipmentUseIds")
                );
            }

            if (effectiveEndedAt < use.StartedAt)
            {
                return (
                    [],
                    new Dictionary<Guid, EquipmentRow>(),
                    new CommandError(CommandFailureKind.InvalidRequest, timestampErrorField)
                );
            }
        }

        var eqIds = uses.Select(u => u.EquipmentId).Distinct().ToArray();
        var eqMap = await this
            .unitOfWork.GetTable<EquipmentRow>()
            .AsNoTracking()
            .Where(e => e.UserId == ownerId && eqIds.Contains(e.Id))
            .ToDictionaryAsync(e => e.Id, cancellationToken);

        var byId = uses.ToDictionary(u => u.Id);
        var ordered = releaseEquipmentUseIds.Select(id => byId[id]).ToList();
        return (ordered, eqMap, null);
    }

    private async Task<DateOnly> DeriveUserLocalDateAsync(
        Guid ownerId,
        DateTimeOffset utcInstant,
        CancellationToken cancellationToken
    )
    {
        var timeZoneId = await this
            .unitOfWork.GetTable<UserSettingsRow>()
            .AsNoTracking()
            .Where(s => s.UserId == ownerId)
            .Select(s => s.TimeZone)
            .SingleOrDefaultAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(timeZoneId))
        {
            try
            {
                var tz = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
                var local = TimeZoneInfo.ConvertTime(utcInstant, tz);
                return DateOnly.FromDateTime(local.DateTime);
            }
            catch (TimeZoneNotFoundException) { }
            catch (InvalidTimeZoneException) { }
        }

        return DateOnly.FromDateTime(utcInstant.UtcDateTime);
    }

    private static JsonDocument BuildPackagingEventMetadata(
        IReadOnlyList<BrewSessionPackagingEntrySummary> addedEntries,
        IReadOnlyList<Guid> releaseEquipmentUseIds,
        string? notes
    )
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("entryCount", addedEntries.Count);
            if (releaseEquipmentUseIds.Count > 0)
            {
                writer.WritePropertyName("releasedEquipmentUseIds");
                writer.WriteStartArray();
                foreach (var id in releaseEquipmentUseIds)
                {
                    writer.WriteStringValue(id);
                }

                writer.WriteEndArray();
            }

            if (notes is not null)
            {
                writer.WriteString("notes", notes);
            }

            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }
}
