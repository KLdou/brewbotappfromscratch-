using System.Globalization;
using System.Text.Json;
using BrewBotApp.Application.BrewPlans;
using BrewBotApp.Application.BrewPlans.Models.Queries;
using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Persistence;
using BrewBotApp.BrewingCalculations.Volumes;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewSessionWriteRepository : IBrewSessionWriteRepository
{
    private static async Task<CommandResult<T>> RollbackCleanAndFailAsync<T>(
        IUnitOfWorkTransaction transaction,
        CommandError error,
        CancellationToken cancellationToken
    )
        where T : class
    {
        await transaction.RollbackCleanAsync(cancellationToken);
        return CommandResult<T>.Failure(error);
    }

    private void DetachIfTracked(object entity)
    {
        var entry = this.dbContext.Entry(entity);
        if (entry.State != EntityState.Detached)
        {
            entry.State = EntityState.Detached;
        }
    }

    private void DetachUnchangedSession(Guid ownerId, Guid brewSessionId)
    {
        var entries = this
            .dbContext.ChangeTracker.Entries<BrewSessionRow>()
            .Where(e =>
                e.State == EntityState.Unchanged
                && e.Entity.UserId == ownerId
                && e.Entity.Id == brewSessionId
            )
            .ToList();

        foreach (var entry in entries)
        {
            entry.State = EntityState.Detached;
        }
    }

    private void DetachUnchangedSteps(
        Guid ownerId,
        Guid brewSessionId,
        Guid brewPlanId,
        Guid planRevisionId
    )
    {
        var entries = this
            .dbContext.ChangeTracker.Entries<BrewSessionStepRow>()
            .Where(e =>
                e.State == EntityState.Unchanged
                && e.Entity.UserId == ownerId
                && e.Entity.BrewSessionId == brewSessionId
                && e.Entity.BrewPlanId == brewPlanId
                && e.Entity.PlanRevisionId == planRevisionId
            )
            .ToList();

        foreach (var entry in entries)
        {
            entry.State = EntityState.Detached;
        }
    }

    private async Task<(
        BrewSessionRow? Session,
        CommandError? Error
    )> LoadOwnedSessionForUpdateAsync(
        Guid ownerId,
        Guid brewSessionId,
        long expectedConcurrencyVersion,
        bool requireActiveStatus,
        string versionErrorField,
        CancellationToken cancellationToken
    )
    {
        this.DetachUnchangedSession(ownerId, brewSessionId);

        var session = await this
            .unitOfWork.GetTable<BrewSessionRow>()
            .SingleOrDefaultAsync(
                s => s.UserId == ownerId && s.Id == brewSessionId,
                cancellationToken
            );

        if (session is null)
        {
            return (null, new CommandError(CommandFailureKind.NotFound, "BrewSessionId"));
        }

        if (session.ArchivedAt.HasValue)
        {
            return (null, new CommandError(CommandFailureKind.Conflict, "ArchivedAt"));
        }

        if (requireActiveStatus && !IsActiveSessionStatus(session.Status))
        {
            return (null, new CommandError(CommandFailureKind.Conflict, "Status"));
        }

        if (
            session.ConcurrencyVersion == long.MaxValue
            || session.ConcurrencyVersion != expectedConcurrencyVersion
        )
        {
            return (null, new CommandError(CommandFailureKind.Conflict, versionErrorField));
        }

        return (session, null);
    }

    internal static IQueryable<PlanRevisionStartProjection> BuildStartPlanRevisionQueryable(
        IQueryable<BrewPlanRevisionRow> revisions,
        Guid ownerId,
        Guid brewPlanId,
        Guid revisionId
    ) =>
        revisions
            .AsNoTracking()
            .Where(r => r.UserId == ownerId && r.BrewPlanId == brewPlanId && r.Id == revisionId)
            .Select(r => new PlanRevisionStartProjection
            {
                Id = r.Id,
                RevisionNumber = r.RevisionNumber,
                NameSnapshot = r.NameSnapshot,
                TargetVolumeMl = r.TargetVolumeMl,
                TargetVolumeBasis = r.TargetVolumeBasis,
            });

    internal static IQueryable<PlanEquipmentSelectionProjection> BuildPlanEquipmentSelectionQueryable(
        IQueryable<BrewPlanEquipmentRow> planEquipment,
        Guid ownerId,
        Guid brewPlanId,
        Guid planRevisionId
    ) =>
        planEquipment
            .AsNoTracking()
            .Where(e =>
                e.UserId == ownerId
                && e.BrewPlanId == brewPlanId
                && e.PlanRevisionId == planRevisionId
            )
            .OrderBy(e => e.Role)
            .ThenBy(e => e.Id)
            .Select(e => new PlanEquipmentSelectionProjection
            {
                EquipmentId = e.EquipmentId,
                Role = e.Role,
            });

    internal static IQueryable<PlanStepCloneProjection> BuildPlanStepsForCloneQueryable(
        IQueryable<BrewPlanStepRow> planSteps,
        Guid ownerId,
        Guid brewPlanId,
        Guid planRevisionId
    ) =>
        planSteps
            .AsNoTracking()
            .Where(s =>
                s.UserId == ownerId
                && s.BrewPlanId == brewPlanId
                && s.PlanRevisionId == planRevisionId
            )
            .OrderBy(s => s.Position)
            .ThenBy(s => s.Id)
            .Select(s => new PlanStepCloneProjection
            {
                Id = s.Id,
                ParentStepId = s.ParentStepId,
                Kind = s.Kind,
                Name = s.Name,
                Position = s.Position,
                DurationSeconds = s.DurationSeconds,
                RelativeOffsetSeconds = s.RelativeOffsetSeconds,
            });

    internal static IQueryable<BrewSessionProgressReadRepository.FrozenRevisionProjection> BuildFrozenRevisionQueryable(
        IQueryable<BrewPlanRevisionRow> revisions,
        Guid ownerId,
        Guid brewPlanId,
        Guid planRevisionId
    ) =>
        revisions
            .AsNoTracking()
            .Where(r => r.UserId == ownerId && r.BrewPlanId == brewPlanId && r.Id == planRevisionId)
            .Select(r => new BrewSessionProgressReadRepository.FrozenRevisionProjection
            {
                Id = r.Id,
                RevisionNumber = r.RevisionNumber,
                NameSnapshot = r.NameSnapshot,
            });

    internal static IQueryable<SessionStepDetailsProjection> BuildSessionStepDetailsQueryable(
        IQueryable<BrewSessionStepRow> steps,
        Guid ownerId,
        Guid brewSessionId,
        Guid brewPlanId,
        Guid planRevisionId
    ) =>
        steps
            .AsNoTracking()
            .Where(s =>
                s.UserId == ownerId
                && s.BrewSessionId == brewSessionId
                && s.BrewPlanId == brewPlanId
                && s.PlanRevisionId == planRevisionId
            )
            .OrderBy(s => s.Position)
            .ThenBy(s => s.Id)
            .Select(s => new SessionStepDetailsProjection
            {
                Id = s.Id,
                PlanStepId = s.PlanStepId,
                ParentStepId = s.ParentStepId,
                Kind = s.Kind,
                NameSnapshot = s.NameSnapshot,
                Position = s.Position,
                Status = s.Status,
                EstimatedStartAt = s.EstimatedStartAt,
                EstimatedEndAt = s.EstimatedEndAt,
                ActualStartAt = s.ActualStartAt,
                ActualEndAt = s.ActualEndAt,
                ConfirmedAt = s.ConfirmedAt,
                Notes = s.Notes,
            });

    internal static IQueryable<ActiveUsageRowProjection> BuildActiveUsagesQueryable(
        IQueryable<BrewIngredientUsageRow> usages,
        IQueryable<BrewUsageRevisionRow> revisions,
        Guid ownerId,
        Guid brewSessionId,
        Guid brewPlanId,
        Guid planRevisionId
    ) =>
        usages
            .AsNoTracking()
            .Where(row =>
                row.UserId == ownerId
                && row.BrewSessionId == brewSessionId
                && row.BrewPlanId == brewPlanId
                && row.PlanRevisionId == planRevisionId
                && row.CurrentRevisionId != null
            )
            .Select(row => new ActiveUsageRowProjection
            {
                UsageId = row.Id,
                PlanIngredientId = row.PlanIngredientId,
                InventoryItemId = row.InventoryItemId,
                StockMode = row.StockMode,
                Rev = revisions
                    .Where(rev =>
                        rev.UserId == ownerId
                        && rev.BrewSessionId == brewSessionId
                        && rev.UsageId == row.Id
                        && rev.Id == row.CurrentRevisionId
                    )
                    .Select(rev => new ActiveUsageRevisionProjection
                    {
                        Id = rev.Id,
                        RevisionNumber = rev.RevisionNumber,
                        IsVoid = rev.IsVoid,
                        OriginalName = rev.OriginalName,
                        CanonicalAtUseId = rev.CanonicalAtUseId,
                        Amount = rev.Amount,
                        Unit = rev.Unit,
                        IngredientKind = rev.IngredientKind,
                        ManufacturerName = rev.ManufacturerName,
                        CountryOfOrigin = rev.CountryOfOrigin,
                        Form = rev.Form,
                        CropYear = rev.CropYear,
                        AlphaAcidPercent = rev.AlphaAcidPercent,
                        ColorEbc = rev.ColorEbc,
                        ExtractPercent = rev.ExtractPercent,
                        ExtractBasis = rev.ExtractBasis,
                        MoisturePercent = rev.MoisturePercent,
                        ConcentrationPercent = rev.ConcentrationPercent,
                        ConcentrationBasis = rev.ConcentrationBasis,
                        DensityGPerMl = rev.DensityGPerMl,
                        GrainState = rev.GrainState,
                        OccurredAt = rev.OccurredAt,
                        CreatedAt = rev.CreatedAt,
                        Notes = rev.Notes,
                    })
                    .FirstOrDefault(),
            });

    private Task<BrewSessionProgressReadRepository.FrozenRevisionProjection?> LoadFrozenRevisionAsNoTrackingAsync(
        Guid ownerId,
        Guid brewPlanId,
        Guid planRevisionId,
        CancellationToken cancellationToken
    ) =>
        BuildFrozenRevisionQueryable(
                this.unitOfWork.GetTable<BrewPlanRevisionRow>(),
                ownerId,
                brewPlanId,
                planRevisionId
            )
            .FirstOrDefaultAsync(cancellationToken);

    private Task<List<BrewSessionStepRow>> LoadStepsForUpdateAsync(
        Guid ownerId,
        Guid brewSessionId,
        Guid brewPlanId,
        Guid planRevisionId,
        CancellationToken cancellationToken
    )
    {
        this.DetachUnchangedSteps(ownerId, brewSessionId, brewPlanId, planRevisionId);

        return this
            .unitOfWork.GetTable<BrewSessionStepRow>()
            .Where(s =>
                s.UserId == ownerId
                && s.BrewSessionId == brewSessionId
                && s.BrewPlanId == brewPlanId
                && s.PlanRevisionId == planRevisionId
            )
            .OrderBy(s => s.Position)
            .ThenBy(s => s.Id)
            .ToListAsync(cancellationToken);
    }

    private async Task<List<BrewSessionActualStep>> LoadStepsAsNoTrackingAsync(
        Guid ownerId,
        Guid brewSessionId,
        Guid brewPlanId,
        Guid planRevisionId,
        CancellationToken cancellationToken
    )
    {
        var rows = await BuildSessionStepDetailsQueryable(
                this.unitOfWork.GetTable<BrewSessionStepRow>(),
                ownerId,
                brewSessionId,
                brewPlanId,
                planRevisionId
            )
            .ToListAsync(cancellationToken);

        return rows.Select(s => new BrewSessionActualStep(
                s.Id,
                s.PlanStepId,
                s.ParentStepId,
                s.Kind,
                s.NameSnapshot,
                s.Position,
                s.Status,
                s.EstimatedStartAt,
                s.EstimatedEndAt,
                s.ActualStartAt,
                s.ActualEndAt,
                s.ConfirmedAt,
                s.Notes
            ))
            .ToList();
    }

    private async Task<
        IReadOnlyDictionary<Guid, BrewSessionProgressReadRepository.PlanStepTargetProjection>
    > LoadPlanStepTargetMapAsync(
        Guid ownerId,
        Guid brewPlanId,
        Guid planRevisionId,
        CancellationToken cancellationToken
    )
    {
        var rows = await BrewSessionProgressReadRepository
            .BuildPlanStepsQueryable(
                this.unitOfWork.GetTable<BrewPlanStepRow>(),
                ownerId,
                brewPlanId,
                planRevisionId
            )
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(p => p.PlanStepId);
    }

    private async Task<(
        List<BrewSessionActualIngredient>? Usages,
        CommandError? Error
    )> LoadActiveUsagesForSessionDetailsAsync(
        Guid ownerId,
        Guid brewSessionId,
        Guid brewPlanId,
        Guid planRevisionId,
        CancellationToken cancellationToken
    )
    {
        var rows = await BuildActiveUsagesQueryable(
                this.unitOfWork.GetTable<BrewIngredientUsageRow>(),
                this.unitOfWork.GetTable<BrewUsageRevisionRow>(),
                ownerId,
                brewSessionId,
                brewPlanId,
                planRevisionId
            )
            .ToListAsync(cancellationToken);

        var items = new List<BrewSessionActualIngredient>(rows.Count);
        foreach (var row in rows)
        {
            if (row.Rev is null)
            {
                return (
                    null,
                    new CommandError(CommandFailureKind.InvalidData, "CurrentRevisionId")
                );
            }

            if (row.Rev.IsVoid)
            {
                continue;
            }

            items.Add(
                new BrewSessionActualIngredient(
                    row.UsageId,
                    row.Rev.Id,
                    row.Rev.RevisionNumber,
                    row.PlanIngredientId,
                    row.InventoryItemId,
                    row.StockMode,
                    row.Rev.OriginalName,
                    row.Rev.CanonicalAtUseId,
                    row.Rev.Amount,
                    row.Rev.Unit,
                    row.Rev.IngredientKind,
                    row.Rev.ManufacturerName,
                    row.Rev.CountryOfOrigin,
                    row.Rev.Form,
                    row.Rev.CropYear,
                    row.Rev.AlphaAcidPercent,
                    row.Rev.ColorEbc,
                    row.Rev.ExtractPercent,
                    row.Rev.ExtractBasis,
                    row.Rev.MoisturePercent,
                    row.Rev.ConcentrationPercent,
                    row.Rev.ConcentrationBasis,
                    row.Rev.DensityGPerMl,
                    row.Rev.GrainState,
                    row.Rev.OccurredAt,
                    row.Rev.CreatedAt,
                    row.Rev.Notes
                )
            );
        }

        return (
            items
                .OrderBy(i => i.OccurredAt ?? DateTimeOffset.MaxValue)
                .ThenBy(i => i.UsageId)
                .ToList(),
            null
        );
    }

    private async Task<IReadOnlyList<BrewPlanEquipmentWarning>> EvaluateEquipmentWarningsAsync(
        Guid ownerId,
        IReadOnlyList<PlanEquipmentSelectionProjection> planEquipment,
        decimal? plannedVolumeMl,
        string? plannedVolumeBasis,
        CancellationToken cancellationToken
    )
    {
        if (planEquipment.Count == 0)
        {
            return [];
        }

        var eqIds = planEquipment.Select(e => e.EquipmentId).Distinct().ToArray();
        var eqRows = await BrewPlanAdaptationReadRepository
            .BuildEquipmentCandidatesQueryable(
                this.unitOfWork.GetTable<EquipmentRow>(),
                ownerId,
                eqIds
            )
            .ToListAsync(cancellationToken);

        var openUses = await BrewPlanAdaptationReadRepository
            .BuildOpenEquipmentOccupanciesQueryable(
                this.unitOfWork.GetTable<BrewEquipmentUseRow>(),
                this.unitOfWork.GetTable<BrewSessionRow>(),
                ownerId,
                eqIds
            )
            .ToListAsync(cancellationToken);

        var occMap = openUses
            .GroupBy(u => u.EquipmentId)
            .ToDictionary(
                g => g.Key,
                g =>
                    (IReadOnlyList<BrewPlanEquipmentOccupancyRead>)
                        g.Select(u => new BrewPlanEquipmentOccupancyRead(
                                u.BrewSessionId,
                                u.BrewSessionName,
                                u.BrewPlanId
                            ))
                            .ToList()
            );

        var candById = new Dictionary<Guid, BrewPlanEquipmentCandidateRead>(eqRows.Count);
        foreach (var eq in eqRows)
        {
            occMap.TryGetValue(eq.EquipmentId, out var occs);
            candById[eq.EquipmentId] = new BrewPlanEquipmentCandidateRead(
                eq.EquipmentId,
                eq.Kind,
                eq.Name,
                eq.OperationalStatus,
                eq.StatusNote,
                eq.CapacityMl,
                eq.WorkingMinMl,
                eq.WorkingRecommendedMl,
                eq.WorkingMaxMl,
                eq.FermentationMaxMl,
                eq.BoilOffMlPerHour,
                eq.IsArchived,
                eq.Powers,
                occs ?? []
            );
        }

        var warnings = new List<BrewPlanEquipmentWarning>();
        var evalPairs =
            new List<(Guid EquipmentId, string Role, BrewPlanEquipmentCandidateRead Candidate)>();
        foreach (var eq in planEquipment)
        {
            if (candById.TryGetValue(eq.EquipmentId, out var cand))
            {
                if (cand.IsArchived)
                {
                    warnings.Add(
                        new BrewPlanEquipmentWarning(
                            eq.EquipmentId,
                            eq.Role,
                            cand.Name,
                            "EquipmentArchived",
                            $"Equipment '{cand.Name}' is archived; replace or unarchive before brewing.",
                            null,
                            null,
                            null,
                            plannedVolumeMl
                        )
                    );
                }

                evalPairs.Add((eq.EquipmentId, eq.Role, cand));
            }
        }

        if (evalPairs.Count > 0)
        {
            warnings.AddRange(
                BrewPlanEquipmentWarningsEvaluator.Evaluate(
                    evalPairs,
                    plannedVolumeMl,
                    plannedVolumeBasis,
                    this.volumeCalculator
                )
            );
        }

        return warnings;
    }

    private static BrewSessionDetails BuildDetailsDto(
        BrewSessionRow session,
        Guid revisionId,
        int revisionNumber,
        string revisionNameSnapshot,
        IReadOnlyList<BrewSessionActualIngredient> actualIngredients,
        IReadOnlyList<BrewSessionActualStep> steps
    ) =>
        new(
            new BrewSessionSummary(
                session.Id,
                session.BrewPlanId,
                session.PlanRevisionId,
                session.Name,
                session.Status,
                session.StartedAt,
                session.CompletedAt,
                session.CancelledAt,
                session.CreatedAt,
                session.UpdatedAt,
                session.ArchivedAt
            ),
            new BrewSessionFrozenPlanReference(
                session.BrewPlanId,
                revisionId,
                revisionNumber,
                revisionNameSnapshot
            ),
            actualIngredients,
            steps,
            session.RemindersEnabled,
            session.InternalNotes,
            session.PublicNotes
        );

    private static bool TryBuildTopologicalStepWaves(
        IReadOnlyList<BrewSessionStepRow> steps,
        out List<List<BrewSessionStepRow>> waves
    )
    {
        waves = [];
        var placed = new HashSet<Guid>();
        var remaining = steps.ToList();

        while (remaining.Count > 0)
        {
            var wave = new List<BrewSessionStepRow>();
            var nextRemaining = new List<BrewSessionStepRow>();
            foreach (var step in remaining)
            {
                if (!step.ParentStepId.HasValue || placed.Contains(step.ParentStepId.Value))
                {
                    wave.Add(step);
                }
                else
                {
                    nextRemaining.Add(step);
                }
            }

            if (wave.Count == 0)
            {
                waves = [];
                return false;
            }

            foreach (var step in wave)
            {
                placed.Add(step.Id);
            }

            waves.Add(wave);
            remaining = nextRemaining;
        }

        return true;
    }

    private static string FormatCanonicalDecimal(decimal value)
    {
        var normalized = value == 0m ? 0m : value;
        var raw = normalized.ToString(CultureInfo.InvariantCulture);
        if (!raw.Contains('.', StringComparison.Ordinal))
        {
            return raw;
        }

        var trimmed = raw.TrimEnd('0').TrimEnd('.');
        return trimmed.Length == 0 || trimmed == "-0" ? "0" : trimmed;
    }

    private static JsonDocument? CreateTemperatureMetadata(decimal? reportedTemperatureC)
    {
        if (!reportedTemperatureC.HasValue)
        {
            return null;
        }

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("reportedTemperatureC", reportedTemperatureC.Value);
            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    private static JsonDocument CreateTimingCorrectionMetadata(
        DateTimeOffset? previousStart,
        DateTimeOffset? previousEnd,
        DateTimeOffset? newStart,
        DateTimeOffset? newEnd,
        string? reason
    )
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            WriteOptionalDateTimeOffset(writer, "previousActualStartAt", previousStart);
            WriteOptionalDateTimeOffset(writer, "previousActualEndAt", previousEnd);
            WriteOptionalDateTimeOffset(writer, "newActualStartAt", newStart);
            WriteOptionalDateTimeOffset(writer, "newActualEndAt", newEnd);
            if (reason is null)
            {
                writer.WriteNull("reason");
            }
            else
            {
                writer.WriteString("reason", reason);
            }

            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    private static void WriteOptionalDateTimeOffset(
        Utf8JsonWriter writer,
        string propertyName,
        DateTimeOffset? value
    )
    {
        if (value.HasValue)
        {
            writer.WriteString(
                propertyName,
                InventoryAuditJson
                    .TruncateToUtcMicroseconds(value.Value)
                    .ToString("O", CultureInfo.InvariantCulture)
            );
        }
        else
        {
            writer.WriteNull(propertyName);
        }
    }

    private static bool IsActiveSessionStatus(string status) =>
        string.Equals(status, sessionStatusBrewing, StringComparison.Ordinal)
        || string.Equals(status, sessionStatusFermenting, StringComparison.Ordinal)
        || string.Equals(status, sessionStatusPackaging, StringComparison.Ordinal);

    private long AdvancePlanRowVersion(BrewPlanRow row, long expectedConcurrencyVersion)
    {
        var nextVersion = checked(expectedConcurrencyVersion + 1L);
        var entry = this.dbContext.Entry(row);
        if (entry.State != EntityState.Detached)
        {
            entry.Property(nameof(BrewPlanRow.UpdatedAt)).IsModified = true;
        }
        else
        {
            row.ConcurrencyVersion = nextVersion;
        }

        return nextVersion;
    }

    private long AdvanceSessionRowVersion(BrewSessionRow row, long expectedConcurrencyVersion)
    {
        var nextVersion = checked(expectedConcurrencyVersion + 1L);
        var entry = this.dbContext.Entry(row);
        if (entry.State != EntityState.Detached)
        {
            entry.Property(nameof(BrewSessionRow.UpdatedAt)).IsModified = true;
        }
        else
        {
            row.ConcurrencyVersion = nextVersion;
        }

        return nextVersion;
    }

    private long AdvanceStepRowVersion(BrewSessionStepRow row)
    {
        var nextVersion = checked(row.ConcurrencyVersion + 1L);
        var entry = this.dbContext.Entry(row);
        if (entry.State != EntityState.Detached)
        {
            entry.Property(nameof(BrewSessionStepRow.UpdatedAt)).IsModified = true;
        }
        else
        {
            row.ConcurrencyVersion = nextVersion;
        }

        return nextVersion;
    }

    private static DomainAuditRow CreateAuditRow(
        Guid ownerId,
        Guid operationId,
        Guid entityId,
        string action,
        JsonDocument details,
        DateTimeOffset now
    ) =>
        new()
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            OperationId = operationId,
            EntityKind = auditEntityKind,
            EntityId = entityId,
            Action = action,
            Details = details,
            CreatedAt = now,
        };

    private async Task<(bool Ok, T? Parsed)> LoadAndParseSingleAuditAsync<T>(
        Guid ownerId,
        Guid operationId,
        Guid? entityId,
        string action,
        InventoryOperationPersistence.AuditDocumentParser<T> parser,
        CancellationToken cancellationToken
    )
    {
        var query = this
            .unitOfWork.GetTable<DomainAuditRow>()
            .AsNoTracking()
            .Where(a =>
                a.UserId == ownerId
                && a.OperationId == operationId
                && a.EntityKind == auditEntityKind
                && a.Action == action
            );

        if (entityId.HasValue)
        {
            query = query.Where(a => a.EntityId == entityId.Value);
        }

        var auditDocs = await query.Select(a => a.Details).ToListAsync(cancellationToken);

        try
        {
            if (auditDocs.Count != 1 || !parser(auditDocs[0], out var parsed))
            {
                return (false, default);
            }

            return (true, parsed);
        }
        finally
        {
            foreach (var doc in auditDocs)
            {
                doc?.Dispose();
            }
        }
    }

    private Task<CommandError?> SaveWithExceptionMappingAsync(
        string concurrencyErrorField,
        CancellationToken cancellationToken
    ) =>
        this.ExecuteWithExceptionMappingAsync(
            () => this.unitOfWork.SaveChangesAsync(cancellationToken),
            concurrencyErrorField
        );

    private Task<CommandError?> CommitWithExceptionMappingAsync(
        IUnitOfWorkTransaction transaction,
        string concurrencyErrorField,
        CancellationToken cancellationToken
    ) =>
        this.ExecuteWithExceptionMappingAsync(
            () => transaction.CommitAsync(cancellationToken),
            concurrencyErrorField
        );

    private async Task<CommandError?> ExecuteWithExceptionMappingAsync(
        Func<Task> action,
        string concurrencyErrorField
    )
    {
        try
        {
            await action();
            return null;
        }
        catch (DbUpdateConcurrencyException)
        {
            return new CommandError(CommandFailureKind.Conflict, concurrencyErrorField);
        }
        catch (DbUpdateException exception)
            when (exception.GetBaseException()
                    is PostgresException
                    {
                        SqlState: PostgresErrorCodes.UniqueViolation,
                        ConstraintName: idempotencyUniqueConstraint
                    }
            )
        {
            return new CommandError(CommandFailureKind.Conflict, "IdempotencyKey");
        }
        catch (DbUpdateException exception)
            when (exception.GetBaseException()
                    is PostgresException
                    {
                        SqlState: PostgresErrorCodes.UniqueViolation,
                        ConstraintName: sessionOnePerPlanConstraint
                    }
            )
        {
            return new CommandError(CommandFailureKind.Conflict, "BrewPlanId");
        }
        catch (DbUpdateException exception)
            when (exception.GetBaseException()
                    is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation } pgEx
            )
        {
            if (
                string.Equals(
                    pgEx.ConstraintName,
                    "fk_brew_session_step_user_id_brew_session_id_parent_step_id",
                    StringComparison.Ordinal
                )
            )
            {
                return new CommandError(CommandFailureKind.InvalidData, "ParentStepId");
            }

            var field = pgEx.ConstraintName switch
            {
                var c when c is not null && c.Contains("brew_plan", StringComparison.Ordinal) =>
                    "BrewPlanId",
                _ => "BrewSessionId",
            };
            return new CommandError(CommandFailureKind.NotFound, field);
        }
    }

    private static void ValidateOwner(Guid ownerId)
    {
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner id must not be empty.", nameof(ownerId));
        }
    }

    internal sealed class PlanRevisionStartProjection
    {
        public Guid Id { get; init; }
        public int RevisionNumber { get; init; }
        public string NameSnapshot { get; init; } = string.Empty;
        public decimal? TargetVolumeMl { get; init; }
        public string? TargetVolumeBasis { get; init; }
    }

    internal sealed class PlanEquipmentSelectionProjection
    {
        public Guid EquipmentId { get; init; }
        public string Role { get; init; } = string.Empty;
    }

    internal sealed class PlanStepCloneProjection
    {
        public Guid Id { get; init; }
        public Guid? ParentStepId { get; init; }
        public string Kind { get; init; } = string.Empty;
        public string Name { get; init; } = string.Empty;
        public int Position { get; init; }
        public int? DurationSeconds { get; init; }
        public int? RelativeOffsetSeconds { get; init; }
    }

    internal sealed class SessionStepDetailsProjection
    {
        public Guid Id { get; init; }
        public Guid? PlanStepId { get; init; }
        public Guid? ParentStepId { get; init; }
        public string Kind { get; init; } = string.Empty;
        public string NameSnapshot { get; init; } = string.Empty;
        public int Position { get; init; }
        public string Status { get; init; } = string.Empty;
        public DateTimeOffset? EstimatedStartAt { get; init; }
        public DateTimeOffset? EstimatedEndAt { get; init; }
        public DateTimeOffset? ActualStartAt { get; init; }
        public DateTimeOffset? ActualEndAt { get; init; }
        public DateTimeOffset? ConfirmedAt { get; init; }
        public string? Notes { get; init; }
    }

    internal sealed class ActiveUsageRowProjection
    {
        public Guid UsageId { get; init; }
        public Guid? PlanIngredientId { get; init; }
        public Guid? InventoryItemId { get; init; }
        public string StockMode { get; init; } = string.Empty;
        public ActiveUsageRevisionProjection? Rev { get; init; }
    }

    internal sealed class ActiveUsageRevisionProjection
    {
        public Guid Id { get; init; }
        public int RevisionNumber { get; init; }
        public bool IsVoid { get; init; }
        public string OriginalName { get; init; } = string.Empty;
        public Guid? CanonicalAtUseId { get; init; }
        public decimal Amount { get; init; }
        public string Unit { get; init; } = string.Empty;
        public string? IngredientKind { get; init; }
        public string? ManufacturerName { get; init; }
        public string? CountryOfOrigin { get; init; }
        public string? Form { get; init; }
        public int? CropYear { get; init; }
        public decimal? AlphaAcidPercent { get; init; }
        public decimal? ColorEbc { get; init; }
        public decimal? ExtractPercent { get; init; }
        public string? ExtractBasis { get; init; }
        public decimal? MoisturePercent { get; init; }
        public decimal? ConcentrationPercent { get; init; }
        public string? ConcentrationBasis { get; init; }
        public decimal? DensityGPerMl { get; init; }
        public string? GrainState { get; init; }
        public DateTimeOffset? OccurredAt { get; init; }
        public DateTimeOffset CreatedAt { get; init; }
        public string? Notes { get; init; }
    }
}
