using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;

namespace BrewBotApp.Application.BrewSessions.Commands;

public sealed class BrewSessionUsageCommands : IBrewSessionUsageCommands
{
    private readonly ICommandAccessService commandAccessService;
    private readonly IBrewSessionUsageWriteRepository writeRepository;

    public BrewSessionUsageCommands(
        ICommandAccessService commandAccessService,
        IBrewSessionUsageWriteRepository writeRepository
    )
    {
        this.commandAccessService =
            commandAccessService ?? throw new ArgumentNullException(nameof(commandAccessService));
        this.writeRepository =
            writeRepository ?? throw new ArgumentNullException(nameof(writeRepository));
    }

    public Task<CommandResult<BrewIngredientUsageOperationResult>> RecordIngredientUsageAsync(
        RecordBrewIngredientUsageCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!this.TryGetAuthenticatedOwner(out var ownerId, out var authError))
        {
            return Task.FromResult(
                CommandResult<BrewIngredientUsageOperationResult>.Failure(authError!)
            );
        }

        if (command is null)
        {
            return Fail("command");
        }

        if (
            !BrewSessionValidation.TryValidateIdempotencyKey(
                command.IdempotencyKey,
                out var idempotencyKey,
                out var error
            )
        )
        {
            return Fail(error!);
        }

        if (command.BrewSessionId == Guid.Empty)
        {
            return Fail("BrewSessionId");
        }

        if (command.ExpectedSessionConcurrencyVersion < 1L)
        {
            return Fail("ExpectedSessionConcurrencyVersion");
        }

        if (
            !BrewSessionUsageValidation.TryValidateStockMode(
                command.StockMode,
                out var stockMode,
                out error
            )
        )
        {
            return Fail(error!);
        }

        var isTracked = string.Equals(stockMode, "Tracked", StringComparison.Ordinal);
        if (isTracked)
        {
            if (!command.InventoryItemId.HasValue || command.InventoryItemId == Guid.Empty)
            {
                return Fail("InventoryItemId");
            }

            if (
                command.ExpectedPackageConcurrencyVersion.HasValue
                && command.ExpectedPackageConcurrencyVersion.Value < 1L
            )
            {
                return Fail("ExpectedPackageConcurrencyVersion");
            }

            if (command.CanonicalIngredientId.HasValue)
            {
                return Fail("CanonicalIngredientId");
            }
        }
        else
        {
            if (command.InventoryItemId.HasValue)
            {
                return Fail("InventoryItemId");
            }

            if (command.ExpectedPackageConcurrencyVersion.HasValue)
            {
                return Fail("ExpectedPackageConcurrencyVersion");
            }

            if (command.CanonicalIngredientId == Guid.Empty)
            {
                return Fail("CanonicalIngredientId");
            }
        }

        if (command.PlanIngredientId == Guid.Empty)
        {
            return Fail("PlanIngredientId");
        }

        if (command.OutsidePlan && command.PlanIngredientId.HasValue)
        {
            return Fail("OutsidePlan");
        }

        if (command.TargetAffectedPlanId == Guid.Empty)
        {
            return Fail("TargetAffectedPlanId");
        }

        if (
            !TryNormalizeExplicitAffectedPlanChoices(
                command.TargetAffectedPlanId,
                command.ExplicitAffectedPlanChoices,
                out var normalizedChoices
            )
        )
        {
            return Fail("ExplicitAffectedPlanChoices");
        }

        if (
            !TryNormalizeExplicitSiblingLineChoices(
                command.ExplicitSiblingLineChoices,
                out var normalizedSiblingChoices
            )
        )
        {
            return Fail("ExplicitSiblingLineChoices");
        }

        if (
            !TryNormalizeConfirmedPreviewHash(
                command.ConfirmedPreviewHash,
                out var normalizedPreviewHash
            )
        )
        {
            return Fail("ConfirmedPreviewHash");
        }

        if (
            !BrewSessionUsageValidation.TryNormalizeShortText(
                command.OriginalName,
                "OriginalName",
                out var normalizedOriginalName,
                out error
            )
        )
        {
            return Fail(error!);
        }

        if (!isTracked && normalizedOriginalName is null)
        {
            return Fail("OriginalName");
        }

        if (!BrewSessionUsageValidation.TryValidateUnit(command.Unit, out var unit, out error))
        {
            return Fail(error!);
        }

        if (
            !BrewSessionUsageValidation.TryValidatePositiveAmount(
                command.Amount,
                unit,
                "Amount",
                out error
            )
        )
        {
            return Fail(error!);
        }

        if (
            !BrewSessionUsageValidation.TryValidateIngredientProperties(
                command.IngredientKind,
                command.ManufacturerName,
                command.CountryOfOrigin,
                command.Form,
                command.CropYear,
                command.AlphaAcidPercent,
                command.ColorEbc,
                command.ExtractPercent,
                command.ExtractBasis,
                command.MoisturePercent,
                command.ConcentrationPercent,
                command.ConcentrationBasis,
                command.DensityGPerMl,
                command.GrainState,
                out var normProps,
                out error
            )
        )
        {
            return Fail(error!);
        }

        if (
            !BrewSessionValidation.TryNormalizeOptionalTimestamp(
                command.OccurredAt,
                "OccurredAt",
                out var normalizedOccurredAt,
                out error
            )
        )
        {
            return Fail(error!);
        }

        if (
            !BrewSessionValidation.TryNormalizeOptionalNotes(
                command.Notes,
                "Notes",
                out var normalizedNotes,
                out error
            )
        )
        {
            return Fail(error!);
        }

        var requestHash = BrewSessionUsageRecordRequestHash.Compute(
            command.BrewSessionId,
            command.ExpectedSessionConcurrencyVersion,
            stockMode,
            command.InventoryItemId,
            command.ExpectedPackageConcurrencyVersion,
            command.CanonicalIngredientId,
            normalizedOriginalName,
            command.PlanIngredientId,
            command.Amount,
            unit,
            normProps.IngredientKind,
            normProps.ManufacturerName,
            normProps.CountryOfOrigin,
            normProps.Form,
            command.CropYear,
            command.AlphaAcidPercent,
            command.ColorEbc,
            command.ExtractPercent,
            normProps.ExtractBasis,
            command.MoisturePercent,
            command.ConcentrationPercent,
            normProps.ConcentrationBasis,
            command.DensityGPerMl,
            normProps.GrainState,
            normalizedOccurredAt,
            normalizedNotes,
            command.ConfirmCrossPlanReservationImpact,
            command.TargetAffectedPlanId,
            command.ConfirmTerminalSessionMutation,
            command.OutsidePlan,
            command.ConfirmSiblingReservationImpact,
            normalizedChoices,
            command.ConfirmOwnReservationImpact,
            normalizedSiblingChoices
        );

        var prepared = new PreparedRecordBrewIngredientUsage(
            idempotencyKey,
            requestHash,
            command.BrewSessionId,
            command.ExpectedSessionConcurrencyVersion,
            stockMode,
            command.InventoryItemId,
            command.ExpectedPackageConcurrencyVersion,
            command.CanonicalIngredientId,
            normalizedOriginalName,
            command.PlanIngredientId,
            command.Amount,
            unit,
            normProps.IngredientKind,
            normProps.ManufacturerName,
            normProps.CountryOfOrigin,
            normProps.Form,
            command.CropYear,
            command.AlphaAcidPercent,
            command.ColorEbc,
            command.ExtractPercent,
            normProps.ExtractBasis,
            command.MoisturePercent,
            command.ConcentrationPercent,
            normProps.ConcentrationBasis,
            command.DensityGPerMl,
            normProps.GrainState,
            normalizedOccurredAt,
            normalizedNotes,
            command.ConfirmCrossPlanReservationImpact,
            command.TargetAffectedPlanId,
            command.ConfirmTerminalSessionMutation,
            command.OutsidePlan,
            command.ConfirmSiblingReservationImpact,
            normalizedChoices,
            normalizedPreviewHash,
            command.ConfirmOwnReservationImpact,
            normalizedSiblingChoices
        );

        return this.writeRepository.RecordIngredientUsageAsync(
            ownerId,
            prepared,
            cancellationToken
        );
    }

    public Task<CommandResult<BrewIngredientUsageOperationResult>> CorrectIngredientUsageAsync(
        CorrectBrewIngredientUsageCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!this.TryGetAuthenticatedOwner(out var ownerId, out var authError))
        {
            return Task.FromResult(
                CommandResult<BrewIngredientUsageOperationResult>.Failure(authError!)
            );
        }

        if (command is null)
        {
            return Fail("command");
        }

        if (
            !BrewSessionValidation.TryValidateIdempotencyKey(
                command.IdempotencyKey,
                out var idempotencyKey,
                out var error
            )
        )
        {
            return Fail(error!);
        }

        if (command.BrewSessionId == Guid.Empty)
        {
            return Fail("BrewSessionId");
        }

        if (command.UsageId == Guid.Empty)
        {
            return Fail("UsageId");
        }

        if (command.ExpectedSessionConcurrencyVersion < 1L)
        {
            return Fail("ExpectedSessionConcurrencyVersion");
        }

        if (command.ExpectedUsageConcurrencyVersion is < 1L)
        {
            return Fail("ExpectedUsageConcurrencyVersion");
        }

        if (command.ExpectedPackageConcurrencyVersion is < 1L)
        {
            return Fail("ExpectedPackageConcurrencyVersion");
        }

        if (command.ExpectedReplacementPackageConcurrencyVersion is < 1L)
        {
            return Fail("ExpectedReplacementPackageConcurrencyVersion");
        }

        if (command.ReplacementInventoryItemId == Guid.Empty)
        {
            return Fail("ReplacementInventoryItemId");
        }

        if (command.TargetAffectedPlanId == Guid.Empty)
        {
            return Fail("TargetAffectedPlanId");
        }

        if (
            !TryNormalizeExplicitAffectedPlanChoices(
                command.TargetAffectedPlanId,
                command.ExplicitAffectedPlanChoices,
                out var normalizedChoices
            )
        )
        {
            return Fail("ExplicitAffectedPlanChoices");
        }

        if (
            !TryNormalizeExplicitSiblingLineChoices(
                command.ExplicitSiblingLineChoices,
                out var normalizedSiblingChoices
            )
        )
        {
            return Fail("ExplicitSiblingLineChoices");
        }

        if (
            !TryNormalizeConfirmedPreviewHash(
                command.ConfirmedPreviewHash,
                out var normalizedPreviewHash
            )
        )
        {
            return Fail("ConfirmedPreviewHash");
        }

        if (!BrewSessionUsageValidation.HasAnyCorrectionPatch(command))
        {
            return Fail("command");
        }

        if (command.VoidUsage)
        {
            if (command.NewAmount.HasValue)
            {
                return Fail("NewAmount");
            }

            if (command.ReplacementInventoryItemId.HasValue)
            {
                return Fail("ReplacementInventoryItemId");
            }
        }

        if (
            command.NewAmount.HasValue
            && !BrewSessionUsageValidation.TryValidatePositiveAmount(
                command.NewAmount.Value,
                null,
                "NewAmount",
                out error
            )
        )
        {
            return Fail(error!);
        }

        if (command.PlanIngredientId.IsSpecified && command.PlanIngredientId.Value == Guid.Empty)
        {
            return Fail("PlanIngredientId");
        }

        var normalizedOriginalNamePatch = command.OriginalName;
        if (command.OriginalName.IsSpecified)
        {
            if (
                !BrewSessionUsageValidation.TryNormalizeShortText(
                    command.OriginalName.Value,
                    "OriginalName",
                    out var normOrig,
                    out error
                )
            )
            {
                return Fail(error!);
            }

            if (normOrig is null)
            {
                return Fail("OriginalName");
            }

            normalizedOriginalNamePatch = BrewSessionFieldPatch<string?>.Of(normOrig);
        }

        if (
            !BrewSessionUsageValidation.TryValidateIngredientProperties(
                command.IngredientKind.IsSpecified ? command.IngredientKind.Value : null,
                command.ManufacturerName.IsSpecified ? command.ManufacturerName.Value : null,
                command.CountryOfOrigin.IsSpecified ? command.CountryOfOrigin.Value : null,
                command.Form.IsSpecified ? command.Form.Value : null,
                command.CropYear.IsSpecified ? command.CropYear.Value : null,
                command.AlphaAcidPercent.IsSpecified ? command.AlphaAcidPercent.Value : null,
                command.ColorEbc.IsSpecified ? command.ColorEbc.Value : null,
                command.ExtractPercent.IsSpecified ? command.ExtractPercent.Value : null,
                command.ExtractBasis.IsSpecified ? command.ExtractBasis.Value : null,
                command.MoisturePercent.IsSpecified ? command.MoisturePercent.Value : null,
                command.ConcentrationPercent.IsSpecified
                    ? command.ConcentrationPercent.Value
                    : null,
                command.ConcentrationBasis.IsSpecified ? command.ConcentrationBasis.Value : null,
                command.DensityGPerMl.IsSpecified ? command.DensityGPerMl.Value : null,
                command.GrainState.IsSpecified ? command.GrainState.Value : null,
                out var normProps,
                out error,
                requireExtractBasisIfExtractSet: command.ExtractBasis.IsSpecified,
                requireConcentrationBasisIfConcentrationSet: command.ConcentrationBasis.IsSpecified
            )
        )
        {
            return Fail(error!);
        }

        var normalizedOccurredAtPatch = command.OccurredAt;
        if (command.OccurredAt.IsSpecified && command.OccurredAt.Value.HasValue)
        {
            if (
                !BrewSessionValidation.TryNormalizeTimestamp(
                    command.OccurredAt.Value.Value,
                    "OccurredAt",
                    out var normOccurredAt,
                    out error
                )
            )
            {
                return Fail(error!);
            }

            normalizedOccurredAtPatch = BrewSessionFieldPatch<DateTimeOffset?>.Of(normOccurredAt);
        }

        var normalizedNotesPatch = command.Notes;
        if (command.Notes.IsSpecified)
        {
            if (
                !BrewSessionValidation.TryNormalizeOptionalNotes(
                    command.Notes.Value,
                    "Notes",
                    out var normNotes,
                    out error
                )
            )
            {
                return Fail(error!);
            }

            normalizedNotesPatch = BrewSessionFieldPatch<string?>.Of(normNotes);
        }

        if (
            !BrewSessionValidation.TryNormalizeOptionalReason(
                command.Reason,
                out var normalizedReason,
                out error
            )
        )
        {
            return Fail(error!);
        }

        var prepared = new PreparedCorrectBrewIngredientUsage(
            idempotencyKey,
            string.Empty,
            command.BrewSessionId,
            command.UsageId,
            command.ExpectedSessionConcurrencyVersion,
            command.ExpectedUsageConcurrencyVersion,
            command.ExpectedPackageConcurrencyVersion,
            command.VoidUsage,
            command.NewAmount,
            command.ReplacementInventoryItemId,
            command.ExpectedReplacementPackageConcurrencyVersion,
            command.PlanIngredientId,
            normalizedOriginalNamePatch,
            command.IngredientKind.IsSpecified
                ? BrewSessionFieldPatch<string?>.Of(normProps.IngredientKind)
                : default,
            command.ManufacturerName.IsSpecified
                ? BrewSessionFieldPatch<string?>.Of(normProps.ManufacturerName)
                : default,
            command.CountryOfOrigin.IsSpecified
                ? BrewSessionFieldPatch<string?>.Of(normProps.CountryOfOrigin)
                : default,
            command.Form.IsSpecified ? BrewSessionFieldPatch<string?>.Of(normProps.Form) : default,
            command.CropYear,
            command.AlphaAcidPercent,
            command.ColorEbc,
            command.ExtractPercent,
            command.ExtractBasis.IsSpecified
                ? BrewSessionFieldPatch<string?>.Of(normProps.ExtractBasis)
                : default,
            command.MoisturePercent,
            command.ConcentrationPercent,
            command.ConcentrationBasis.IsSpecified
                ? BrewSessionFieldPatch<string?>.Of(normProps.ConcentrationBasis)
                : default,
            command.DensityGPerMl,
            command.GrainState.IsSpecified
                ? BrewSessionFieldPatch<string?>.Of(normProps.GrainState)
                : default,
            normalizedOccurredAtPatch,
            normalizedNotesPatch,
            normalizedReason,
            command.ConfirmCrossPlanReservationImpact,
            command.TargetAffectedPlanId,
            command.ConfirmTerminalSessionMutation,
            command.ConfirmSiblingReservationImpact,
            normalizedChoices,
            normalizedPreviewHash,
            command.ConfirmOwnReservationImpact,
            normalizedSiblingChoices
        );

        prepared = prepared with
        {
            RequestHash = BrewSessionUsageCorrectionRequestHash.Compute(prepared),
        };

        return this.writeRepository.CorrectIngredientUsageAsync(
            ownerId,
            prepared,
            cancellationToken
        );
    }

    public Task<
        CommandResult<BrewIngredientUsageOperationResult>
    > AssociateStandaloneTransactionAsync(
        AssociateBrewUsageTransactionCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!this.TryGetAuthenticatedOwner(out var ownerId, out var authError))
        {
            return Task.FromResult(
                CommandResult<BrewIngredientUsageOperationResult>.Failure(authError!)
            );
        }

        if (command is null)
        {
            return Fail("command");
        }

        if (
            !BrewSessionValidation.TryValidateIdempotencyKey(
                command.IdempotencyKey,
                out var idempotencyKey,
                out var error
            )
        )
        {
            return Fail(error!);
        }

        if (command.BrewSessionId == Guid.Empty)
        {
            return Fail("BrewSessionId");
        }

        if (command.ExpectedSessionConcurrencyVersion < 1L)
        {
            return Fail("ExpectedSessionConcurrencyVersion");
        }

        if (command.InventoryTransactionId == Guid.Empty)
        {
            return Fail("InventoryTransactionId");
        }

        if (command.PlanIngredientId == Guid.Empty)
        {
            return Fail("PlanIngredientId");
        }

        if (command.OutsidePlan && command.PlanIngredientId.HasValue)
        {
            return Fail("OutsidePlan");
        }

        if (
            !BrewSessionUsageValidation.TryValidatePositiveAmount(
                command.Amount,
                null,
                "Amount",
                out error
            )
        )
        {
            return Fail(error!);
        }

        if (
            !BrewSessionValidation.TryNormalizeOptionalNotes(
                command.Notes,
                "Notes",
                out var normalizedNotes,
                out error
            )
        )
        {
            return Fail(error!);
        }

        var requestHash = BrewSessionUsageAssociateRequestHash.Compute(
            command.BrewSessionId,
            command.ExpectedSessionConcurrencyVersion,
            command.InventoryTransactionId,
            command.Amount,
            command.PlanIngredientId,
            normalizedNotes,
            command.ConfirmAssociation,
            command.ConfirmTerminalSessionMutation,
            command.OutsidePlan
        );

        var prepared = new PreparedAssociateBrewUsageTransaction(
            idempotencyKey,
            requestHash,
            command.BrewSessionId,
            command.ExpectedSessionConcurrencyVersion,
            command.InventoryTransactionId,
            command.Amount,
            command.PlanIngredientId,
            normalizedNotes,
            command.ConfirmAssociation,
            command.ConfirmTerminalSessionMutation,
            command.OutsidePlan
        );

        return this.writeRepository.AssociateStandaloneTransactionAsync(
            ownerId,
            prepared,
            cancellationToken
        );
    }

    private bool TryGetAuthenticatedOwner(out Guid ownerId, out CommandError? error)
    {
        var (userId, accessError) = this.commandAccessService.CheckMutationAccess();
        if (accessError is not null)
        {
            ownerId = Guid.Empty;
            error = accessError;
            return false;
        }

        ownerId = userId;
        error = null;
        return true;
    }

    private static bool TryNormalizeExplicitAffectedPlanChoices(
        Guid? targetAffectedPlanId,
        IReadOnlyList<BrewSessionUsageProjection.ScopedPlanChoice>? rawChoices,
        out IReadOnlyList<BrewSessionUsageProjection.ScopedPlanChoice>? normalizedChoices
    )
    {
        normalizedChoices = null;
        if (targetAffectedPlanId.HasValue && rawChoices is { Count: > 0 })
        {
            return false;
        }

        if (rawChoices is null)
        {
            return true;
        }

        var copy = new BrewSessionUsageProjection.ScopedPlanChoice[rawChoices.Count];
        var seenChoices =
            new HashSet<(
                BrewSessionUsageProjection.UsageReservationPoolScope Scope,
                Guid TargetId,
                string Unit,
                Guid BrewPlanId
            )>();
        for (var i = 0; i < rawChoices.Count; i++)
        {
            var choice = rawChoices[i];
            if (
                choice is null
                || choice.PoolKey is null
                || !Enum.IsDefined(choice.PoolKey.Scope)
                || choice.PoolKey.TargetId == Guid.Empty
                || choice.BrewPlanId == Guid.Empty
            )
            {
                return false;
            }

            if (
                !BrewSessionUsageValidation.TryValidateUnit(
                    choice.PoolKey.Unit,
                    out var choiceUnit,
                    out _
                )
            )
            {
                return false;
            }

            if (
                !seenChoices.Add(
                    (choice.PoolKey.Scope, choice.PoolKey.TargetId, choiceUnit, choice.BrewPlanId)
                )
            )
            {
                return false;
            }

            copy[i] = new BrewSessionUsageProjection.ScopedPlanChoice(
                new BrewSessionUsageProjection.ReservationPoolKey(
                    choice.PoolKey.Scope,
                    choice.PoolKey.TargetId,
                    choiceUnit
                ),
                choice.BrewPlanId
            );
        }

        normalizedChoices = Array.AsReadOnly(copy);
        return true;
    }

    private static bool TryNormalizeExplicitSiblingLineChoices(
        IReadOnlyList<BrewSessionUsageProjection.ScopedSiblingLineChoice>? rawChoices,
        out IReadOnlyList<BrewSessionUsageProjection.ScopedSiblingLineChoice>? normalizedChoices
    )
    {
        normalizedChoices = null;
        if (rawChoices is null)
        {
            return true;
        }

        var copy = new BrewSessionUsageProjection.ScopedSiblingLineChoice[rawChoices.Count];
        var seenChoices =
            new HashSet<(
                BrewSessionUsageProjection.UsageReservationPoolScope Scope,
                Guid TargetId,
                string Unit,
                Guid PlanIngredientId
            )>();
        for (var i = 0; i < rawChoices.Count; i++)
        {
            var choice = rawChoices[i];
            if (
                choice is null
                || choice.PoolKey is null
                || !Enum.IsDefined(choice.PoolKey.Scope)
                || choice.PoolKey.TargetId == Guid.Empty
                || choice.PlanIngredientId == Guid.Empty
            )
            {
                return false;
            }

            if (
                !BrewSessionUsageValidation.TryValidateUnit(
                    choice.PoolKey.Unit,
                    out var choiceUnit,
                    out _
                )
            )
            {
                return false;
            }

            if (
                !seenChoices.Add(
                    (
                        choice.PoolKey.Scope,
                        choice.PoolKey.TargetId,
                        choiceUnit,
                        choice.PlanIngredientId
                    )
                )
            )
            {
                return false;
            }

            copy[i] = new BrewSessionUsageProjection.ScopedSiblingLineChoice(
                new BrewSessionUsageProjection.ReservationPoolKey(
                    choice.PoolKey.Scope,
                    choice.PoolKey.TargetId,
                    choiceUnit
                ),
                choice.PlanIngredientId
            );
        }

        normalizedChoices = Array.AsReadOnly(copy);
        return true;
    }

    private static bool TryNormalizeConfirmedPreviewHash(
        string? rawHash,
        out string? normalizedPreviewHash
    )
    {
        normalizedPreviewHash = null;
        if (rawHash is null)
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(rawHash) || rawHash.Contains('\0', StringComparison.Ordinal))
        {
            return false;
        }

        var trimmedHash = rawHash.Trim();
        if (!BrewSessionBoilStepValidation.IsLowerHex64(trimmedHash))
        {
            return false;
        }

        normalizedPreviewHash = trimmedHash;
        return true;
    }

    private static Task<CommandResult<BrewIngredientUsageOperationResult>> Fail(string field) =>
        Fail(new CommandError(CommandFailureKind.InvalidRequest, field));

    private static Task<CommandResult<BrewIngredientUsageOperationResult>> Fail(
        CommandError error
    ) => Task.FromResult(CommandResult<BrewIngredientUsageOperationResult>.Failure(error));
}
