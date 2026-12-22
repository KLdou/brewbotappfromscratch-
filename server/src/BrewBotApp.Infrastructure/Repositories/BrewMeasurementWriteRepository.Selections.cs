using System.Globalization;
using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewMeasurementWriteRepository
{
    public async Task<CommandResult<BrewMeasurementSelectionResult>> ChangeSelectionAsync(
        Guid ownerId,
        PreparedChangeBrewMeasurementSelection command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateOwner(ownerId);
        ArgumentNullException.ThrowIfNull(command);

        await using var transaction = await this.BeginCleanMeasurementTransactionAsync(
            cancellationToken
        );

        var (replayResult, beginError) = await this.TryBeginSelectionIdempotentOperationAsync(
            ownerId,
            command,
            transaction,
            cancellationToken
        );
        if (beginError is not null)
        {
            return CommandResult<BrewMeasurementSelectionResult>.Failure(beginError);
        }

        if (replayResult is not null)
        {
            return replayResult;
        }

        var (session, sessionError) = await this.LoadOwnedSessionForMeasurementMutationAsync(
            ownerId,
            command.Command.BrewSessionId,
            command.Command.ExpectedSessionConcurrencyVersion,
            cancellationToken
        );
        if (sessionError is not null)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<BrewMeasurementSelectionResult>.Failure(sessionError);
        }

        var (target, targetError) = await this.LoadOwnedTargetProjectionAsync(
            ownerId,
            session!.Id,
            command.Command.MeasurementId,
            command.Command.ExpectedCurrentRevisionId,
            cancellationToken
        );
        if (targetError is not null)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<BrewMeasurementSelectionResult>.Failure(targetError);
        }

        var isSet = string.Equals(command.Command.Action, "Set", StringComparison.Ordinal);
        var isOgRole = string.Equals(command.Command.Role, "OG", StringComparison.Ordinal);
        string? relatedRole =
            isOgRole ? "FG"
            : isSet
            && IsDependentFgRefractometer(target!.Kind, target.Method, target.FermentationContext)
                ? "OG"
            : null;
        this.DetachUnchangedSelections(ownerId, session.Id, command.Command.Role, relatedRole);
        var sessionSelections = await this
            .unitOfWork.GetTable<BrewMeasurementSelectionRow>()
            .Where(s =>
                s.UserId == ownerId
                && s.BrewSessionId == session.Id
                && (s.Role == command.Command.Role || s.Role == relatedRole)
            )
            .ToListAsync(cancellationToken);

        var existingForRole = sessionSelections.SingleOrDefault(s =>
            string.Equals(s.Role, command.Command.Role, StringComparison.Ordinal)
        );

        if (isSet)
        {
            var isTargetCompatible = BrewMeasurementRoleRules.IsCompatible(
                command.Command.Role,
                target!.Kind,
                target.Stage,
                target.FermentationContext
            );

            if (
                existingForRole is not null
                && existingForRole.MeasurementId == target.MeasurementId
            )
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return CommandResult<BrewMeasurementSelectionResult>.Failure(
                    isTargetCompatible
                        ? new CommandError(CommandFailureKind.Conflict, "MeasurementId")
                        : new CommandError(CommandFailureKind.InvalidData, "Selections")
                );
            }

            if (!isTargetCompatible)
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return CommandResult<BrewMeasurementSelectionResult>.Failure(
                    new CommandError(CommandFailureKind.Conflict, "Role")
                );
            }

            if (existingForRole is not null)
            {
                if (existingForRole.ConcurrencyVersion == long.MaxValue)
                {
                    await transaction.RollbackCleanAsync(cancellationToken);
                    return CommandResult<BrewMeasurementSelectionResult>.Failure(
                        new CommandError(CommandFailureKind.Conflict, "Role")
                    );
                }
            }
            else if (command.Command.ConfirmedPreviewHash is not null)
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return CommandResult<BrewMeasurementSelectionResult>.Failure(
                    new CommandError(CommandFailureKind.Conflict, "ConfirmedPreviewHash")
                );
            }
        }
        else if (existingForRole is null || existingForRole.MeasurementId != target!.MeasurementId)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<BrewMeasurementSelectionResult>.Failure(
                new CommandError(CommandFailureKind.Conflict, "MeasurementId")
            );
        }
        else if (
            !BrewMeasurementRoleRules.IsCompatible(
                command.Command.Role,
                target!.Kind,
                target.Stage,
                target.FermentationContext
            )
        )
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<BrewMeasurementSelectionResult>.Failure(
                new CommandError(CommandFailureKind.InvalidData, "Selections")
            );
        }

        // Batch-load ONLY the required related selections (previous selection for role, OG when needed for dependent FG target, FG when changing OG)
        var relatedRoleTargets = new List<(string Role, Guid MeasurementId)>();
        if (isSet && existingForRole is not null)
        {
            relatedRoleTargets.Add((command.Command.Role, existingForRole.MeasurementId));
        }

        var relatedSelection = sessionSelections.SingleOrDefault(s => s.Role == relatedRole);
        if (relatedSelection is not null)
        {
            relatedRoleTargets.Add((relatedSelection.Role, relatedSelection.MeasurementId));
        }

        var (relatedByRole, relatedError) = await this.LoadValidatedSelectedProjectionsAsync(
            ownerId,
            session.Id,
            relatedRoleTargets,
            cancellationToken
        );
        if (relatedError is not null)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<BrewMeasurementSelectionResult>.Failure(relatedError);
        }

        OwnedMeasurementCurrentRevisionProjection? previousProjection = null;
        if (existingForRole is not null)
        {
            previousProjection = isSet ? relatedByRole![command.Command.Role] : target;
        }

        BrewMeasurementSelectionSnapshot? previousSelectionSnapshot = previousProjection is not null
            ? BuildSelectionSnapshot(previousProjection)
            : null;
        BrewMeasurementSelectionSnapshot? proposedSelectionSnapshot = isSet
            ? BuildSelectionSnapshot(target!)
            : null;

        OwnedMeasurementCurrentRevisionProjection? dependentFgProjection =
            isOgRole && relatedByRole!.TryGetValue("FG", out var fgProj) ? fgProj : null;

        var isTargetDependentFg =
            isSet
            && IsDependentFgRefractometer(target!.Kind, target.Method, target.FermentationContext);
        var hasSelectedDependentFg =
            dependentFgProjection is not null
            && IsDependentFgRefractometer(
                dependentFgProjection.Kind,
                dependentFgProjection.Method,
                dependentFgProjection.FermentationContext
            );
        var hasSelectedIndependentFg = dependentFgProjection is not null && !hasSelectedDependentFg;
        var hasSelectedOg = !isOgRole && relatedByRole!.ContainsKey("OG");

        DateTimeOffset now;
        VerifiedMeasurementConfirmation? verifiedConfirmation = null;
        var requiresConfirmation = existingForRole is not null;

        if (requiresConfirmation)
        {
            var consequences = BrewMeasurementRoleRules.BuildSelectionChangeConsequences(
                command.Command.Role,
                command.Command.Action,
                session.CurrentCalculationId,
                isTargetDependentFg,
                hasSelectedDependentFg,
                hasSelectedIndependentFg,
                hasSelectedOg
            );
            var consequenceCodes = BrewMeasurementRoleRules.BuildSelectionChangeConsequenceCodes(
                command.Command.Role,
                command.Command.Action,
                session.CurrentCalculationId,
                isTargetDependentFg,
                hasSelectedDependentFg,
                hasSelectedIndependentFg,
                hasSelectedOg
            );

            long? proposedMeasVersion = isSet ? target!.MeasurementConcurrencyVersion : null;
            var related = relatedSelection is null ? null : relatedByRole![relatedSelection.Role];
            Guid? depSelId = relatedSelection?.Id;
            long? depSelVer = relatedSelection?.ConcurrencyVersion;
            Guid? depMeasId = related?.MeasurementId;
            long? depMeasVer = related?.MeasurementConcurrencyVersion;
            Guid? depRevId = related?.RevisionId;
            int? depRevNum = related?.RevisionNumber;

            if (command.Command.ConfirmedPreviewHash is null)
            {
                now = NormalizeUtcToMicroseconds(this.timeProvider.GetUtcNow());
                if (now > DateTimeOffset.MaxValue - confirmationLifetime)
                {
                    await transaction.RollbackCleanAsync(cancellationToken);
                    return CommandResult<BrewMeasurementSelectionResult>.Failure(
                        new CommandError(CommandFailureKind.Conflict, "ConfirmedPreviewHash")
                    );
                }

                var issuedAtUtc = now;
                var expiresAtUtc = issuedAtUtc + confirmationLifetime;
                var previewHash = BrewMeasurementSelectionHash.ComputeSelectionPreviewHash(
                    ownerId,
                    command.Command,
                    session.ConcurrencyVersion,
                    existingForRole!.Id,
                    existingForRole.ConcurrencyVersion,
                    previousProjection!.MeasurementConcurrencyVersion,
                    previousSelectionSnapshot!,
                    proposedMeasVersion,
                    proposedSelectionSnapshot,
                    depSelId,
                    depSelVer,
                    depMeasId,
                    depMeasVer,
                    depRevId,
                    depRevNum,
                    session.CurrentCalculationId,
                    consequenceCodes,
                    issuedAtUtc,
                    expiresAtUtc
                );

                await transaction.RollbackCleanAsync(cancellationToken);
                var preview = new BrewMeasurementSelectionPreview(
                    command.Command.Role,
                    command.Command.Action,
                    previousSelectionSnapshot!,
                    proposedSelectionSnapshot,
                    session.CurrentCalculationId,
                    consequences,
                    issuedAtUtc,
                    expiresAtUtc,
                    previewHash
                );
                return CommandResult<BrewMeasurementSelectionResult>.Success(
                    new BrewMeasurementSelectionResult(
                        session.Id,
                        session.ConcurrencyVersion,
                        command.Command.Role,
                        command.Command.Action,
                        target!.MeasurementId,
                        target.RevisionId,
                        Committed: false,
                        WasReplayed: false,
                        OperationId: null,
                        CommittedAt: null,
                        PreviousSelection: previousSelectionSnapshot,
                        CurrentSelection: previousSelectionSnapshot,
                        Corrections: [],
                        Preview: preview
                    )
                );
            }

            var (verified, confirmationError) =
                await this.ValidateTrustedSelectionConfirmationAsync(
                    ownerId,
                    command,
                    session.ConcurrencyVersion,
                    existingForRole!.Id,
                    existingForRole.ConcurrencyVersion,
                    previousProjection!.MeasurementConcurrencyVersion,
                    previousSelectionSnapshot!,
                    proposedMeasVersion,
                    proposedSelectionSnapshot,
                    depSelId,
                    depSelVer,
                    depMeasId,
                    depMeasVer,
                    depRevId,
                    depRevNum,
                    session.CurrentCalculationId,
                    consequenceCodes,
                    cancellationToken
                );
            if (confirmationError is not null)
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return CommandResult<BrewMeasurementSelectionResult>.Failure(confirmationError);
            }

            verifiedConfirmation = verified!;
            now = verifiedConfirmation.VerifiedAtUtc;
        }
        else
        {
            now = NormalizeUtcToMicroseconds(this.timeProvider.GetUtcNow());
        }

        // Compute automatic corrections using the post-change selection state (before commit)
        var correctionRows = new List<MeasurementCorrectionRow>();
        var correctionDtos = new List<BrewMeasurementCorrection>();

        BrewMeasurementCorrectionInput? effectiveOgInput = null;
        if (isOgRole)
        {
            effectiveOgInput = isSet ? BuildCorrectionInput(target!) : null;
        }
        else if (relatedByRole!.TryGetValue("OG", out var ogProj))
        {
            effectiveOgInput = BuildCorrectionInput(ogProj);
        }

        if (isSet)
        {
            var targetInput = BuildCorrectionInput(target!);
            var targetOgForCalc = isOgRole ? null : effectiveOgInput;
            var targetOutcome = this.correctionService.ComputeCorrection(
                targetInput,
                targetOgForCalc
            );
            var (tRow, tDto) = CreateCorrectionRow(ownerId, session.Id, targetOutcome, now);
            correctionRows.Add(tRow);
            correctionDtos.Add(tDto);
        }

        if (
            isOgRole
            && dependentFgProjection is not null
            && IsDependentFgRefractometer(
                dependentFgProjection.Kind,
                dependentFgProjection.Method,
                dependentFgProjection.FermentationContext
            )
        )
        {
            var fgOutcome = this.correctionService.ComputeCorrection(
                BuildCorrectionInput(dependentFgProjection),
                effectiveOgInput
            );
            var (fgRow, fgDto) = CreateCorrectionRow(ownerId, session.Id, fgOutcome, now);
            correctionRows.Add(fgRow);
            correctionDtos.Add(fgDto);
        }

        var operationId = Guid.NewGuid();
        var eventId = Guid.NewGuid();
        var auditId = Guid.NewGuid();
        var nextSessionVersion = session.ConcurrencyVersion + 1;

        var operation = InventoryOperationPersistence.CreateOperationRow(
            operationId,
            ownerId,
            selectionChangeOperationKind,
            command.Command.IdempotencyKey,
            command.RequestHash,
            now
        );
        operation.TargetSessionId = session.Id;
        if (verifiedConfirmation is not null)
        {
            operation.ConfirmedAt = verifiedConfirmation.ConfirmedAtUtc;
            operation.ConfirmedPreviewHash = verifiedConfirmation.PreviewHash;
            operation.ConfirmationSourceMessageId = verifiedConfirmation.SourceMessageId;
            operation.ConfirmationCallbackDigest = verifiedConfirmation.CallbackDigestCopy;
        }

        if (isSet)
        {
            if (existingForRole is null)
            {
                this.unitOfWork.Add(
                    new BrewMeasurementSelectionRow
                    {
                        Id = Guid.NewGuid(),
                        UserId = ownerId,
                        BrewSessionId = session.Id,
                        Role = command.Command.Role,
                        MeasurementId = target!.MeasurementId,
                        OperationId = operationId,
                        CreatedAt = now,
                        UpdatedAt = now,
                        ConcurrencyVersion = 1L,
                    }
                );
            }
            else
            {
                existingForRole.MeasurementId = target!.MeasurementId;
                existingForRole.OperationId = operationId;
                existingForRole.UpdatedAt = now;
            }
        }
        else
        {
            this.unitOfWork.Remove(existingForRole!);
        }

        var brewEvent = new BrewEventRow
        {
            Id = eventId,
            UserId = ownerId,
            BrewSessionId = session.Id,
            OperationId = operationId,
            Kind = selectionChangedEventKind,
            OccurredAt = target!.ObservedAt,
            Description = string.Format(
                CultureInfo.InvariantCulture,
                "{0} measurement selection for role {1}.",
                isSet ? "Set" : "Cleared",
                command.Command.Role
            ),
            StepId = target.StepId,
            MeasurementId = target.MeasurementId,
            CreatedAt = now,
        };

        var result = new BrewMeasurementSelectionResult(
            session.Id,
            nextSessionVersion,
            command.Command.Role,
            command.Command.Action,
            target.MeasurementId,
            target.RevisionId,
            Committed: true,
            WasReplayed: false,
            OperationId: operationId,
            CommittedAt: now,
            PreviousSelection: previousSelectionSnapshot,
            CurrentSelection: proposedSelectionSnapshot,
            Corrections: correctionDtos,
            Preview: null
        );

        var audit = new DomainAuditRow
        {
            Id = auditId,
            UserId = ownerId,
            OperationId = operationId,
            EntityKind = auditEntityKind,
            EntityId = target.MeasurementId,
            Action = selectionChangeOperationKind,
            Details = BrewMeasurementSelectionAuditSnapshots.CreateSelectionAudit(
                result,
                correctionRows.Count,
                verifiedConfirmation?.PreviewHash
            ),
            CreatedAt = now,
        };
        var correctionAuditLinks = BrewMeasurementCorrectionAuditLinks.CreateLinkRows(
            ownerId,
            operationId,
            now,
            correctionRows
        );

        session.UpdatedAt = now;
        this.AdvanceSessionVersionOnce(session, nextSessionVersion);

        this.unitOfWork.Add(operation);
        foreach (var row in correctionRows)
        {
            this.unitOfWork.Add(row);
        }

        this.unitOfWork.Add(brewEvent);
        this.unitOfWork.Add(audit);
        foreach (var link in correctionAuditLinks)
        {
            this.unitOfWork.Add(link);
        }

        IReadOnlyDictionary<Guid, Guid>? createdByRevId =
            correctionRows.Count == 0
                ? null
                : correctionRows.ToDictionary(r => r.MeasurementRevisionId, r => r.Id);

        var commitError = await this.CommitMeasurementMutationAsync(
            transaction,
            session,
            ownerId,
            nextSessionVersion,
            now,
            shouldRecalculate: true,
            createdByRevId,
            audit,
            cancellationToken
        );
        if (commitError is not null)
        {
            return CommandResult<BrewMeasurementSelectionResult>.Failure(commitError);
        }

        return CommandResult<BrewMeasurementSelectionResult>.Success(result);
    }

    private static BrewMeasurementSelectionSnapshot BuildSelectionSnapshot(
        OwnedMeasurementCurrentRevisionProjection projection
    ) =>
        new(
            projection.MeasurementId,
            projection.RevisionId,
            projection.RevisionNumber,
            projection.Kind,
            projection.RawValue,
            projection.RawUnit,
            projection.Method,
            projection.Stage,
            projection.FermentationContext
        );
}
