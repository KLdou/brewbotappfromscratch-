using BrewBotApp.Application.BrewPlans.Models.Commands;
using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;

namespace BrewBotApp.Application.BrewPlans.Commands;

public sealed class BrewPlanDraftCommands : IBrewPlanDraftCommands
{
    private readonly IApplicationActorContext actorContext;
    private readonly IBrewPlanWriteRepository writeRepository;

    public BrewPlanDraftCommands(
        IApplicationActorContext actorContext,
        IBrewPlanWriteRepository writeRepository
    )
    {
        this.actorContext = actorContext ?? throw new ArgumentNullException(nameof(actorContext));
        this.writeRepository =
            writeRepository ?? throw new ArgumentNullException(nameof(writeRepository));
    }

    public Task<CommandResult<CreateBrewPlanDraftResult>> CreateDraftPlanAsync(
        CreateBrewPlanDraftCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!this.TryGetAuthenticatedOwner(out var ownerId, out var authError))
        {
            return Task.FromResult(CommandResult<CreateBrewPlanDraftResult>.Failure(authError!));
        }

        if (command is null)
        {
            return Task.FromResult(
                CommandResult<CreateBrewPlanDraftResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "command")
                )
            );
        }

        if (
            !BrewPlanValidation.TryValidateIdempotencyKey(
                command.IdempotencyKey,
                out var idempotencyKey,
                out var error
            )
        )
        {
            return Task.FromResult(CommandResult<CreateBrewPlanDraftResult>.Failure(error!));
        }

        if (command.SourceRecipeVersionId == Guid.Empty)
        {
            return Task.FromResult(
                CommandResult<CreateBrewPlanDraftResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "SourceRecipeVersionId")
                )
            );
        }

        if (!BrewPlanValidation.TryNormalizeName(command.Name, "Name", out var name, out error))
        {
            return Task.FromResult(CommandResult<CreateBrewPlanDraftResult>.Failure(error!));
        }

        string? revisionName = null;
        if (!string.IsNullOrWhiteSpace(command.RevisionName))
        {
            if (
                !BrewPlanValidation.TryNormalizeName(
                    command.RevisionName,
                    "RevisionName",
                    out var validRevName,
                    out error
                )
            )
            {
                return Task.FromResult(CommandResult<CreateBrewPlanDraftResult>.Failure(error!));
            }

            revisionName = validRevName;
        }
        else if (
            command.RevisionName is not null
            && command.RevisionName.Contains('\0', StringComparison.Ordinal)
        )
        {
            return Task.FromResult(
                CommandResult<CreateBrewPlanDraftResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "RevisionName")
                )
            );
        }

        if (command.BeerStyleId == Guid.Empty)
        {
            return Task.FromResult(
                CommandResult<CreateBrewPlanDraftResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "BeerStyleId")
                )
            );
        }

        if (command.CalculationPolicyId == Guid.Empty)
        {
            return Task.FromResult(
                CommandResult<CreateBrewPlanDraftResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "CalculationPolicyId")
                )
            );
        }

        if (!BrewPlanValidation.TryNormalizeTargets(command.Targets, out var targets, out error))
        {
            return Task.FromResult(CommandResult<CreateBrewPlanDraftResult>.Failure(error!));
        }

        if (
            !BrewPlanValidation.TryNormalizeOptionalNotes(
                command.Notes,
                "Notes",
                out var notes,
                out error
            )
        )
        {
            return Task.FromResult(CommandResult<CreateBrewPlanDraftResult>.Failure(error!));
        }

        if (
            !BrewPlanValidation.TryNormalizeIngredientsAndSteps(
                command.Ingredients,
                command.Steps,
                out var ingredients,
                out var steps,
                out error
            )
        )
        {
            return Task.FromResult(CommandResult<CreateBrewPlanDraftResult>.Failure(error!));
        }

        if (
            !BrewPlanValidation.TryNormalizeEquipmentSelections(
                command.Equipment,
                out var equipment,
                out error
            )
        )
        {
            return Task.FromResult(CommandResult<CreateBrewPlanDraftResult>.Failure(error!));
        }

        if (
            !BrewPlanValidation.TryNormalizeWaterGroups(
                command.WaterGroups,
                ingredients,
                out var waterGroups,
                out error
            )
        )
        {
            return Task.FromResult(CommandResult<CreateBrewPlanDraftResult>.Failure(error!));
        }

        var requestHash = BrewPlanCreateDraftRequestHash.Compute(
            command.SourceRecipeVersionId,
            name,
            revisionName,
            targets,
            command.BeerStyleId,
            command.CalculationPolicyId,
            notes,
            ingredients,
            steps,
            equipment,
            waterGroups
        );

        var prepared = new PreparedCreateBrewPlanDraft(
            idempotencyKey,
            requestHash,
            command.SourceRecipeVersionId,
            name,
            revisionName,
            targets,
            command.BeerStyleId,
            command.CalculationPolicyId,
            notes,
            ingredients,
            steps,
            equipment,
            waterGroups
        );

        return this.writeRepository.CreateDraftPlanAsync(ownerId, prepared, cancellationToken);
    }

    public Task<CommandResult<UpdateBrewPlanDraftResult>> UpdateDraftPlanAsync(
        UpdateBrewPlanDraftCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!this.TryGetAuthenticatedOwner(out var ownerId, out var authError))
        {
            return Task.FromResult(CommandResult<UpdateBrewPlanDraftResult>.Failure(authError!));
        }

        if (command is null)
        {
            return Task.FromResult(
                CommandResult<UpdateBrewPlanDraftResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "command")
                )
            );
        }

        if (
            !BrewPlanValidation.TryValidateIdempotencyKey(
                command.IdempotencyKey,
                out var idempotencyKey,
                out var error
            )
        )
        {
            return Task.FromResult(CommandResult<UpdateBrewPlanDraftResult>.Failure(error!));
        }

        if (command.BrewPlanId == Guid.Empty)
        {
            return Task.FromResult(
                CommandResult<UpdateBrewPlanDraftResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "BrewPlanId")
                )
            );
        }

        if (command.ExpectedConcurrencyVersion < 1L)
        {
            return Task.FromResult(
                CommandResult<UpdateBrewPlanDraftResult>.Failure(
                    new CommandError(
                        CommandFailureKind.InvalidRequest,
                        "ExpectedConcurrencyVersion"
                    )
                )
            );
        }

        var hasAnyChange =
            command.Name.IsSpecified
            || command.Notes.IsSpecified
            || command.RevisionName.IsSpecified
            || command.Targets.IsSpecified
            || command.BeerStyleId.IsSpecified
            || command.CalculationPolicyId.IsSpecified
            || command.Ingredients is not null
            || command.Steps is not null;

        if (!hasAnyChange)
        {
            return Task.FromResult(
                CommandResult<UpdateBrewPlanDraftResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "command")
                )
            );
        }

        var namePatch = BrewPlanFieldPatch<string>.Unchanged;
        if (command.Name.IsSpecified)
        {
            if (
                !BrewPlanValidation.TryNormalizeName(
                    command.Name.Value,
                    "Name",
                    out var validName,
                    out error
                )
            )
            {
                return Task.FromResult(CommandResult<UpdateBrewPlanDraftResult>.Failure(error!));
            }

            namePatch = BrewPlanFieldPatch<string>.Set(validName);
        }

        if (
            !BrewPlanValidation.TryNormalizeNotesPatch(
                command.Notes,
                "Notes",
                out var notesPatch,
                out error
            )
        )
        {
            return Task.FromResult(CommandResult<UpdateBrewPlanDraftResult>.Failure(error!));
        }

        var revisionNamePatch = BrewPlanFieldPatch<string>.Unchanged;
        if (command.RevisionName.IsSpecified)
        {
            if (
                !BrewPlanValidation.TryNormalizeName(
                    command.RevisionName.Value,
                    "RevisionName",
                    out var validRevName,
                    out error
                )
            )
            {
                return Task.FromResult(CommandResult<UpdateBrewPlanDraftResult>.Failure(error!));
            }

            revisionNamePatch = BrewPlanFieldPatch<string>.Set(validRevName);
        }

        var targetsPatch = BrewPlanFieldPatch<PreparedBrewPlanTargets?>.Unchanged;
        if (command.Targets.IsSpecified)
        {
            if (
                !BrewPlanValidation.TryNormalizeTargets(
                    command.Targets.Value,
                    out var preparedTargets,
                    out error
                )
            )
            {
                return Task.FromResult(CommandResult<UpdateBrewPlanDraftResult>.Failure(error!));
            }

            targetsPatch = BrewPlanFieldPatch<PreparedBrewPlanTargets?>.Set(preparedTargets);
        }

        if (command.BeerStyleId.IsSpecified && command.BeerStyleId.Value == Guid.Empty)
        {
            return Task.FromResult(
                CommandResult<UpdateBrewPlanDraftResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "BeerStyleId")
                )
            );
        }

        if (
            command.CalculationPolicyId.IsSpecified
            && command.CalculationPolicyId.Value == Guid.Empty
        )
        {
            return Task.FromResult(
                CommandResult<UpdateBrewPlanDraftResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "CalculationPolicyId")
                )
            );
        }

        IReadOnlyList<PreparedBrewPlanIngredient>? ingredients = null;
        IReadOnlyList<PreparedBrewPlanStep>? steps = null;
        if (command.Ingredients is not null || command.Steps is not null)
        {
            if (
                !BrewPlanValidation.TryNormalizeIngredientsAndSteps(
                    command.Ingredients,
                    command.Steps,
                    out var normIngredients,
                    out var normSteps,
                    out error
                )
            )
            {
                return Task.FromResult(CommandResult<UpdateBrewPlanDraftResult>.Failure(error!));
            }

            if (command.Ingredients is not null)
            {
                ingredients = normIngredients;
            }

            if (command.Steps is not null)
            {
                steps = normSteps;
            }
        }

        var requestHash = BrewPlanUpdateDraftRequestHash.Compute(
            command.BrewPlanId,
            command.ExpectedConcurrencyVersion,
            namePatch,
            notesPatch,
            revisionNamePatch,
            targetsPatch,
            command.BeerStyleId,
            command.CalculationPolicyId,
            ingredients,
            steps
        );

        var prepared = new PreparedUpdateBrewPlanDraft(
            idempotencyKey,
            requestHash,
            command.BrewPlanId,
            command.ExpectedConcurrencyVersion,
            namePatch,
            notesPatch,
            revisionNamePatch,
            targetsPatch,
            command.BeerStyleId,
            command.CalculationPolicyId,
            ingredients,
            steps
        );

        return this.writeRepository.UpdateDraftPlanAsync(ownerId, prepared, cancellationToken);
    }

    public Task<CommandResult<SetBrewPlanEquipmentResult>> SetDraftEquipmentAsync(
        SetBrewPlanEquipmentCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!this.TryGetAuthenticatedOwner(out var ownerId, out var authError))
        {
            return Task.FromResult(CommandResult<SetBrewPlanEquipmentResult>.Failure(authError!));
        }

        if (command is null)
        {
            return Task.FromResult(
                CommandResult<SetBrewPlanEquipmentResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "command")
                )
            );
        }

        if (
            !BrewPlanValidation.TryValidateIdempotencyKey(
                command.IdempotencyKey,
                out var idempotencyKey,
                out var error
            )
        )
        {
            return Task.FromResult(CommandResult<SetBrewPlanEquipmentResult>.Failure(error!));
        }

        if (command.BrewPlanId == Guid.Empty)
        {
            return Task.FromResult(
                CommandResult<SetBrewPlanEquipmentResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "BrewPlanId")
                )
            );
        }

        if (command.ExpectedConcurrencyVersion < 1L)
        {
            return Task.FromResult(
                CommandResult<SetBrewPlanEquipmentResult>.Failure(
                    new CommandError(
                        CommandFailureKind.InvalidRequest,
                        "ExpectedConcurrencyVersion"
                    )
                )
            );
        }

        if (command.Equipment is null)
        {
            return Task.FromResult(
                CommandResult<SetBrewPlanEquipmentResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "Equipment")
                )
            );
        }

        if (
            !BrewPlanValidation.TryNormalizeEquipmentSelections(
                command.Equipment,
                out var equipment,
                out error
            )
        )
        {
            return Task.FromResult(CommandResult<SetBrewPlanEquipmentResult>.Failure(error!));
        }

        string? revisionName = null;
        if (!string.IsNullOrWhiteSpace(command.RevisionName))
        {
            if (
                !BrewPlanValidation.TryNormalizeName(
                    command.RevisionName,
                    "RevisionName",
                    out var validRevName,
                    out error
                )
            )
            {
                return Task.FromResult(CommandResult<SetBrewPlanEquipmentResult>.Failure(error!));
            }

            revisionName = validRevName;
        }

        var requestHash = BrewPlanSetEquipmentRequestHash.Compute(
            command.BrewPlanId,
            command.ExpectedConcurrencyVersion,
            equipment,
            revisionName
        );

        var prepared = new PreparedSetBrewPlanEquipment(
            idempotencyKey,
            requestHash,
            command.BrewPlanId,
            command.ExpectedConcurrencyVersion,
            equipment,
            revisionName
        );

        return this.writeRepository.SetDraftEquipmentAsync(ownerId, prepared, cancellationToken);
    }

    public Task<CommandResult<SetBrewPlanWaterResult>> SetDraftWaterAsync(
        SetBrewPlanWaterCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!this.TryGetAuthenticatedOwner(out var ownerId, out var authError))
        {
            return Task.FromResult(CommandResult<SetBrewPlanWaterResult>.Failure(authError!));
        }

        if (command is null)
        {
            return Task.FromResult(
                CommandResult<SetBrewPlanWaterResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "command")
                )
            );
        }

        if (
            !BrewPlanValidation.TryValidateIdempotencyKey(
                command.IdempotencyKey,
                out var idempotencyKey,
                out var error
            )
        )
        {
            return Task.FromResult(CommandResult<SetBrewPlanWaterResult>.Failure(error!));
        }

        if (command.BrewPlanId == Guid.Empty)
        {
            return Task.FromResult(
                CommandResult<SetBrewPlanWaterResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "BrewPlanId")
                )
            );
        }

        if (command.ExpectedConcurrencyVersion < 1L)
        {
            return Task.FromResult(
                CommandResult<SetBrewPlanWaterResult>.Failure(
                    new CommandError(
                        CommandFailureKind.InvalidRequest,
                        "ExpectedConcurrencyVersion"
                    )
                )
            );
        }

        if (command.WaterGroups is null)
        {
            return Task.FromResult(
                CommandResult<SetBrewPlanWaterResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "WaterGroups")
                )
            );
        }

        if (
            !BrewPlanValidation.TryNormalizeWaterGroups(
                command.WaterGroups,
                [],
                out var waterGroups,
                out error
            )
        )
        {
            return Task.FromResult(CommandResult<SetBrewPlanWaterResult>.Failure(error!));
        }

        string? revisionName = null;
        if (!string.IsNullOrWhiteSpace(command.RevisionName))
        {
            if (
                !BrewPlanValidation.TryNormalizeName(
                    command.RevisionName,
                    "RevisionName",
                    out var validRevName,
                    out error
                )
            )
            {
                return Task.FromResult(CommandResult<SetBrewPlanWaterResult>.Failure(error!));
            }

            revisionName = validRevName;
        }

        var requestHash = BrewPlanSetWaterRequestHash.Compute(
            command.BrewPlanId,
            command.ExpectedConcurrencyVersion,
            waterGroups,
            revisionName
        );

        var prepared = new PreparedSetBrewPlanWater(
            idempotencyKey,
            requestHash,
            command.BrewPlanId,
            command.ExpectedConcurrencyVersion,
            waterGroups,
            revisionName
        );

        return this.writeRepository.SetDraftWaterAsync(ownerId, prepared, cancellationToken);
    }

    public Task<CommandResult<ApplyBrewPlanSubstitutionResult>> ApplyDraftSubstitutionAsync(
        ApplyBrewPlanSubstitutionCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!this.TryGetAuthenticatedOwner(out var ownerId, out var authError))
        {
            return Task.FromResult(
                CommandResult<ApplyBrewPlanSubstitutionResult>.Failure(authError!)
            );
        }

        if (command is null)
        {
            return Task.FromResult(
                CommandResult<ApplyBrewPlanSubstitutionResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "command")
                )
            );
        }

        if (
            !BrewPlanValidation.TryValidateIdempotencyKey(
                command.IdempotencyKey,
                out var idempotencyKey,
                out var error
            )
        )
        {
            return Task.FromResult(CommandResult<ApplyBrewPlanSubstitutionResult>.Failure(error!));
        }

        if (command.BrewPlanId == Guid.Empty)
        {
            return Task.FromResult(
                CommandResult<ApplyBrewPlanSubstitutionResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "BrewPlanId")
                )
            );
        }

        if (command.ExpectedConcurrencyVersion < 1L)
        {
            return Task.FromResult(
                CommandResult<ApplyBrewPlanSubstitutionResult>.Failure(
                    new CommandError(
                        CommandFailureKind.InvalidRequest,
                        "ExpectedConcurrencyVersion"
                    )
                )
            );
        }

        if (command.TargetPlanIngredientId == Guid.Empty)
        {
            return Task.FromResult(
                CommandResult<ApplyBrewPlanSubstitutionResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "TargetPlanIngredientId")
                )
            );
        }

        var syntheticInput = new BrewPlanIngredientInput(
            command.OriginalName,
            command.Amount,
            command.Unit,
            Position: 0,
            Stage: string.IsNullOrWhiteSpace(command.Stage) ? "Other" : command.Stage,
            PropertyBasis: command.PropertyBasis,
            StockMode: command.StockMode,
            CanonicalIngredientId: command.CanonicalIngredientId,
            UnmappedPackageId: command.UnmappedPackageId,
            IngredientReferenceId: command.IngredientReferenceId,
            IngredientKind: command.IngredientKind,
            ManufacturerName: command.ManufacturerName,
            CountryOfOrigin: command.CountryOfOrigin,
            Form: command.Form,
            CropYear: command.CropYear,
            AlphaAcidPercent: command.AlphaAcidPercent,
            ColorEbc: command.ColorEbc,
            ExtractPercent: command.ExtractPercent,
            ExtractBasis: command.ExtractBasis,
            MoisturePercent: command.MoisturePercent,
            ConcentrationPercent: command.ConcentrationPercent,
            ConcentrationBasis: command.ConcentrationBasis,
            DensityGPerMl: command.DensityGPerMl,
            GrainState: command.GrainState
        );

        if (
            !BrewPlanValidation.TryNormalizeSingleIngredient(
                syntheticInput,
                "Substitution",
                new Dictionary<string, int>(StringComparer.Ordinal),
                new HashSet<int>(),
                0,
                out var preparedIng,
                out error
            )
        )
        {
            return Task.FromResult(CommandResult<ApplyBrewPlanSubstitutionResult>.Failure(error!));
        }

        string? preservedOrExplicitStage = string.IsNullOrWhiteSpace(command.Stage)
            ? null
            : preparedIng.Stage;

        string? revisionName = null;
        if (!string.IsNullOrWhiteSpace(command.RevisionName))
        {
            if (
                !BrewPlanValidation.TryNormalizeName(
                    command.RevisionName,
                    "RevisionName",
                    out var validRevName,
                    out error
                )
            )
            {
                return Task.FromResult(
                    CommandResult<ApplyBrewPlanSubstitutionResult>.Failure(error!)
                );
            }

            revisionName = validRevName;
        }

        var requestHash = BrewPlanApplySubstitutionRequestHash.Compute(
            command.BrewPlanId,
            command.ExpectedConcurrencyVersion,
            command.TargetPlanIngredientId,
            preparedIng.OriginalName,
            preparedIng.Amount,
            preparedIng.Unit,
            preparedIng.PropertyBasis,
            preparedIng.StockMode,
            preparedIng.CanonicalIngredientId,
            preparedIng.UnmappedPackageId,
            preparedIng.IngredientReferenceId,
            preparedIng.IngredientKind,
            preservedOrExplicitStage,
            preparedIng.ManufacturerName,
            preparedIng.CountryOfOrigin,
            preparedIng.Form,
            preparedIng.CropYear,
            preparedIng.AlphaAcidPercent,
            preparedIng.ColorEbc,
            preparedIng.ExtractPercent,
            preparedIng.ExtractBasis,
            preparedIng.MoisturePercent,
            preparedIng.ConcentrationPercent,
            preparedIng.ConcentrationBasis,
            preparedIng.DensityGPerMl,
            preparedIng.GrainState,
            revisionName
        );

        var prepared = new PreparedApplyBrewPlanSubstitution(
            idempotencyKey,
            requestHash,
            command.BrewPlanId,
            command.ExpectedConcurrencyVersion,
            command.TargetPlanIngredientId,
            preparedIng.OriginalName,
            preparedIng.Amount,
            preparedIng.Unit,
            preparedIng.PropertyBasis,
            preparedIng.StockMode,
            preparedIng.CanonicalIngredientId,
            preparedIng.UnmappedPackageId,
            preparedIng.IngredientReferenceId,
            preparedIng.IngredientKind,
            preservedOrExplicitStage,
            preparedIng.ManufacturerName,
            preparedIng.CountryOfOrigin,
            preparedIng.Form,
            preparedIng.CropYear,
            preparedIng.AlphaAcidPercent,
            preparedIng.ColorEbc,
            preparedIng.ExtractPercent,
            preparedIng.ExtractBasis,
            preparedIng.MoisturePercent,
            preparedIng.ConcentrationPercent,
            preparedIng.ConcentrationBasis,
            preparedIng.DensityGPerMl,
            preparedIng.GrainState,
            revisionName
        );

        return this.writeRepository.ApplyDraftSubstitutionAsync(
            ownerId,
            prepared,
            cancellationToken
        );
    }

    private bool TryGetAuthenticatedOwner(out Guid ownerId, out CommandError? error)
    {
        ownerId = this.actorContext.UserId;
        if (ownerId == Guid.Empty)
        {
            error = new CommandError(CommandFailureKind.AuthenticationRequired, "UserId");
            return false;
        }

        error = null;
        return true;
    }
}
