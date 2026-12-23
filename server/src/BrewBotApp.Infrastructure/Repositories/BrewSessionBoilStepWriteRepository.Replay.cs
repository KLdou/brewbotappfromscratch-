using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Commands;
using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewSessionBoilStepWriteRepository
{
    private async Task<(
        BrewSessionBoilStepResult? Payload,
        CommandError? Error
    )> LoadAndVerifyReplayAsync(
        Guid ownerId,
        Guid operationId,
        DateTimeOffset committedAt,
        ChangeBrewSessionBoilStepCommand command,
        CancellationToken cancellationToken
    )
    {
        var audits = await BuildOperationAuditsQueryable(
                this.unitOfWork.GetTable<DomainAuditRow>(),
                ownerId,
                operationId
            )
            .ToListAsync(cancellationToken);

        try
        {
            var committedUtc = committedAt.ToUniversalTime();
            if (audits.Count != 1)
            {
                return (null, new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"));
            }

            var mainRow = audits[0];
            if (
                !string.Equals(mainRow.EntityKind, auditEntityKind, StringComparison.Ordinal)
                || mainRow.EntityId != command.BrewSessionId
                || !string.Equals(mainRow.Action, operationKind, StringComparison.Ordinal)
                || mainRow.CreatedAt.ToUniversalTime() != committedUtc
            )
            {
                return (null, new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"));
            }

            if (
                !BrewSessionBoilStepAuditSnapshots.TryParseBoilStepAudit(
                    mainRow.Details,
                    operationId,
                    committedAt,
                    out var parsed
                )
                || parsed is null
                || parsed.Result.BrewSessionId != command.BrewSessionId
                || !string.Equals(parsed.Result.Action, command.Action, StringComparison.Ordinal)
                || parsed.Result.StepId != command.StepId
                || parsed.ExpectedSessionConcurrencyVersion
                    != command.ExpectedSessionConcurrencyVersion
                || parsed.ExpectedStepConcurrencyVersion != command.ExpectedStepConcurrencyVersion
                || parsed.Result.SessionConcurrencyVersion
                    != command.ExpectedSessionConcurrencyVersion + 1L
                || parsed.WasConfirmed != (command.ConfirmedPreviewHash is not null)
                || !string.Equals(
                    parsed.ConfirmedPreviewHash,
                    command.ConfirmedPreviewHash,
                    StringComparison.Ordinal
                )
                || !DoesReplayAuditMatchSemantics(ownerId, command, parsed)
            )
            {
                return (null, new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"));
            }

            var evidenceError = await this.ValidateReplayConfirmationEvidenceAsync(
                ownerId,
                operationId,
                committedUtc,
                command.ConfirmedPreviewHash,
                parsed.PreviewIssuedAtUtc,
                parsed.PreviewExpiresAtUtc,
                cancellationToken
            );
            if (evidenceError is not null)
            {
                return (null, evidenceError);
            }

            return (parsed.Result, null);
        }
        finally
        {
            foreach (var row in audits)
            {
                row.Details?.Dispose();
            }
        }
    }

    private static bool DoesReplayAuditMatchSemantics(
        Guid ownerId,
        ChangeBrewSessionBoilStepCommand command,
        BrewSessionBoilStepAuditSnapshots.ParsedBoilStepAudit parsed
    )
    {
        var isSet = string.Equals(command.Action, "Set", StringComparison.Ordinal);
        var result = parsed.Result;

        if (isSet)
        {
            if (
                result.CurrentSelection is null
                || result.CurrentSelection.StepId != command.StepId
                || result.CurrentSelection.ConcurrencyVersion
                    != command.ExpectedStepConcurrencyVersion
                || !BrewSessionBoilStepValidation.IsSelectableBoilStepStatus(
                    result.CurrentSelection.Status
                )
            )
            {
                return false;
            }

            if (parsed.WasConfirmed)
            {
                if (
                    result.PreviousSelection is null
                    || result.PreviousSelection.StepId == command.StepId
                )
                {
                    return false;
                }
            }
            else if (result.PreviousSelection is not null)
            {
                return false;
            }
        }
        else
        {
            if (
                !parsed.WasConfirmed
                || result.CurrentSelection is not null
                || result.PreviousSelection is null
                || result.PreviousSelection.StepId != command.StepId
                || result.PreviousSelection.ConcurrencyVersion
                    != command.ExpectedStepConcurrencyVersion
            )
            {
                return false;
            }
        }

        if (parsed.WasConfirmed)
        {
            var expectedCodes = BrewSessionBoilStepValidation.BuildConsequenceCodes(
                command.Action,
                parsed.PreviousCurrentCalculationId,
                result.CurrentSelection
            );
            var legacyCodes = BuildLegacyPreAutoRecalcConsequenceCodes(
                command.Action,
                parsed.PreviousCurrentCalculationId,
                result.CurrentSelection
            );
            if (
                parsed.ConsequenceCodes is null
                || (
                    !parsed.ConsequenceCodes.SequenceEqual(expectedCodes, StringComparer.Ordinal)
                    && !parsed.ConsequenceCodes.SequenceEqual(legacyCodes, StringComparer.Ordinal)
                )
            )
            {
                return false;
            }

            var expectedPreviewHash = BrewSessionBoilStepHash.ComputePreviewHash(
                ownerId,
                command,
                command.ExpectedSessionConcurrencyVersion,
                parsed.BrewPlanId,
                parsed.PlanRevisionId,
                result.PreviousSelection!,
                result.CurrentSelection,
                parsed.PreviousCurrentCalculationId,
                parsed.ConsequenceCodes,
                parsed.PreviewIssuedAtUtc!.Value,
                parsed.PreviewExpiresAtUtc!.Value
            );
            if (
                !string.Equals(
                    expectedPreviewHash,
                    command.ConfirmedPreviewHash,
                    StringComparison.Ordinal
                )
            )
            {
                return false;
            }
        }

        return true;
    }

    private async Task<CommandError?> ValidateReplayConfirmationEvidenceAsync(
        Guid ownerId,
        Guid operationId,
        DateTimeOffset committedUtc,
        string? expectedConfirmedPreviewHash,
        DateTimeOffset? previewIssuedAtUtc,
        DateTimeOffset? previewExpiresAtUtc,
        CancellationToken cancellationToken
    )
    {
        var evidenceRows = await BuildOperationConfirmationEvidenceQueryable(
                this.unitOfWork.GetTable<DomainOperationRow>(),
                ownerId,
                operationId
            )
            .Take(2)
            .ToListAsync(cancellationToken);

        if (evidenceRows.Count != 1)
        {
            return new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey");
        }

        var ev = evidenceRows[0];
        var hasPreviewHash = ev.ConfirmedPreviewHash is not null;
        var hasConfirmedAt = ev.ConfirmedAt.HasValue;
        var hasSourceMessage = ev.HasConfirmationSourceMessageId;
        var hasCallbackDigest = ev.HasConfirmationCallbackDigest;
        var allEmpty =
            !hasPreviewHash && !hasConfirmedAt && !hasSourceMessage && !hasCallbackDigest;

        if (expectedConfirmedPreviewHash is null)
        {
            return allEmpty
                ? null
                : new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey");
        }

        if (
            !hasPreviewHash
            || !string.Equals(
                ev.ConfirmedPreviewHash,
                expectedConfirmedPreviewHash,
                StringComparison.Ordinal
            )
            || !hasConfirmedAt
            || ev.ConfirmedAt!.Value.ToUniversalTime().UtcTicks % 10L != 0L
            || ev.ConfirmedAt.Value.ToUniversalTime() < previewIssuedAtUtc!.Value
            || ev.ConfirmedAt.Value.ToUniversalTime() > committedUtc
            || ev.ConfirmedAt.Value.ToUniversalTime() >= previewExpiresAtUtc!.Value
            || committedUtc >= previewExpiresAtUtc.Value
            || hasSourceMessage == hasCallbackDigest
            || (hasSourceMessage && ev.HasEmptyConfirmationSourceMessageId)
            || (hasCallbackDigest && !ev.HasValidConfirmationCallbackDigestLength)
        )
        {
            return new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey");
        }

        return null;
    }

    private static IReadOnlyList<string> BuildLegacyPreAutoRecalcConsequenceCodes(
        string action,
        Guid? currentCalculationId,
        BrewSessionBoilStepSnapshot? proposedSelection
    )
    {
        var isClear = string.Equals(action, "Clear", StringComparison.Ordinal);
        var codes = new List<string> { isClear ? "BoilStepCleared" : "BoilStepReplaced" };

        if (currentCalculationId.HasValue)
        {
            codes.Add("CurrentCalculationCleared");
        }

        codes.Add("BoilIntervalChangedAffectsHopAdditionsAndTinsethIbu");

        if (isClear)
        {
            codes.Add("IbuUnavailableWithoutBoilStep");
        }
        else if (!BrewSessionBoilStepValidation.HasCompletedPositiveBoilInterval(proposedSelection))
        {
            codes.Add("IbuUnavailableWithoutCompletedPositiveBoilInterval");
        }

        return codes;
    }
}
