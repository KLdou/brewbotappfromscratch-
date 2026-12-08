using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Recipes.Models.Commands;
using BrewBotApp.Application.Recipes.Models.Results;

namespace BrewBotApp.Application.Recipes.Commands;

public sealed class RecipeCommands : IRecipeCommands
{
    private readonly IRecipeWriteRepository writeRepository;
    private readonly IApplicationActorContext actorContext;

    public RecipeCommands(
        IRecipeWriteRepository writeRepository,
        IApplicationActorContext actorContext
    )
    {
        this.writeRepository =
            writeRepository ?? throw new ArgumentNullException(nameof(writeRepository));
        this.actorContext = actorContext ?? throw new ArgumentNullException(nameof(actorContext));
    }

    public async Task<CommandResult<CreateRecipeResult>> CreateRecipeAsync(
        CreateRecipeCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var ownerId = this.actorContext.UserId;
        if (ownerId == Guid.Empty)
        {
            return CommandResult<CreateRecipeResult>.Failure(
                new CommandError(CommandFailureKind.AuthenticationRequired)
            );
        }

        if (command is null)
        {
            return CommandResult<CreateRecipeResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "command")
            );
        }

        if (
            !RecipeValidation.TryValidateIdempotencyKey(
                command.IdempotencyKey,
                out var normalizedKey,
                out var error
            )
            || !RecipeValidation.TryNormalizeName(command.Name, "Name", out var name, out error)
            || !RecipeValidation.TryNormalizeVisibility(
                command.Visibility,
                out var visibility,
                out error
            )
            || !RecipeValidation.TryNormalizeOptionalGuid(
                command.BeerStyleId,
                "BeerStyleId",
                out var beerStyleId,
                out error
            )
            || !RecipeValidation.TryNormalizeTargets(command.Targets, out var targets, out error)
            || !RecipeValidation.TryNormalizeOptionalGuid(
                command.CalculationPolicyId,
                "CalculationPolicyId",
                out var calculationPolicyId,
                out error
            )
            || !RecipeValidation.TryNormalizeSource(command.Source, out var source, out error)
            || !RecipeValidation.TryNormalizeIngredientsAndSteps(
                command.Ingredients,
                command.Steps,
                requireAtLeastOneIngredient: true,
                out var ingredients,
                out var steps,
                out error
            )
            || !RecipeValidation.TryNormalizeOptionalNotes(
                command.InternalNotes,
                "InternalNotes",
                out var internalNotes,
                out error
            )
            || !RecipeValidation.TryNormalizeOptionalNotes(
                command.PublicNotes,
                "PublicNotes",
                out var publicNotes,
                out error
            )
        )
        {
            return CommandResult<CreateRecipeResult>.Failure(error!);
        }

        var requestHash = RecipeCreateRequestHash.Compute(
            name,
            visibility,
            beerStyleId,
            targets,
            calculationPolicyId,
            source,
            ingredients,
            steps,
            internalNotes,
            publicNotes
        );

        var prepared = new PreparedCreateRecipe(
            normalizedKey,
            requestHash,
            name,
            visibility,
            beerStyleId,
            targets,
            calculationPolicyId,
            source,
            ingredients,
            steps,
            internalNotes,
            publicNotes
        );

        return await this.writeRepository.CreateRecipeAsync(ownerId, prepared, cancellationToken);
    }

    public async Task<CommandResult<CreateRecipeRevisionResult>> CreateRecipeRevisionAsync(
        CreateRecipeRevisionCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var ownerId = this.actorContext.UserId;
        if (ownerId == Guid.Empty)
        {
            return CommandResult<CreateRecipeRevisionResult>.Failure(
                new CommandError(CommandFailureKind.AuthenticationRequired)
            );
        }

        if (command is null)
        {
            return CommandResult<CreateRecipeRevisionResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "command")
            );
        }

        if (
            !RecipeValidation.TryValidateIdempotencyKey(
                command.IdempotencyKey,
                out var normalizedKey,
                out var error
            )
        )
        {
            return CommandResult<CreateRecipeRevisionResult>.Failure(error!);
        }

        if (command.RecipeId == Guid.Empty)
        {
            return CommandResult<CreateRecipeRevisionResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "RecipeId")
            );
        }

        if (command.ExpectedConcurrencyVersion <= 0)
        {
            return CommandResult<CreateRecipeRevisionResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "ExpectedConcurrencyVersion")
            );
        }

        string? nameSnapshot = null;
        if (command.NameSnapshot is not null)
        {
            if (
                !RecipeValidation.TryNormalizeName(
                    command.NameSnapshot,
                    "NameSnapshot",
                    out var normalizedSnapshot,
                    out error
                )
            )
            {
                return CommandResult<CreateRecipeRevisionResult>.Failure(error!);
            }

            nameSnapshot = normalizedSnapshot;
        }

        if (
            !RecipeValidation.TryNormalizeGuidPatch(
                command.BeerStyleId,
                "BeerStyleId",
                out var beerStylePatch,
                out error
            )
            || !RecipeValidation.TryNormalizeTargets(command.Targets, out var targets, out error)
            || !RecipeValidation.TryNormalizeGuidPatch(
                command.CalculationPolicyId,
                "CalculationPolicyId",
                out var calculationPolicyPatch,
                out error
            )
            || !TryNormalizeSourcePatch(command.Source, out var sourcePatch, out error)
            || !RecipeValidation.TryNormalizeIngredientsAndSteps(
                command.Ingredients,
                command.Steps,
                requireAtLeastOneIngredient: true,
                out var ingredients,
                out var steps,
                out error
            )
        )
        {
            return CommandResult<CreateRecipeRevisionResult>.Failure(error!);
        }

        var requestHash = RecipeCreateRevisionRequestHash.Compute(
            command.RecipeId,
            command.ExpectedConcurrencyVersion,
            nameSnapshot,
            beerStylePatch,
            targets,
            calculationPolicyPatch,
            sourcePatch,
            ingredients,
            steps
        );

        var prepared = new PreparedCreateRecipeRevision(
            normalizedKey,
            requestHash,
            command.RecipeId,
            command.ExpectedConcurrencyVersion,
            nameSnapshot,
            beerStylePatch,
            targets,
            calculationPolicyPatch,
            sourcePatch,
            ingredients,
            steps
        );

        return await this.writeRepository.CreateRecipeRevisionAsync(
            ownerId,
            prepared,
            cancellationToken
        );
    }

    public async Task<CommandResult<UpdateRecipeMetadataResult>> UpdateRecipeMetadataAsync(
        UpdateRecipeMetadataCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var ownerId = this.actorContext.UserId;
        if (ownerId == Guid.Empty)
        {
            return CommandResult<UpdateRecipeMetadataResult>.Failure(
                new CommandError(CommandFailureKind.AuthenticationRequired)
            );
        }

        if (command is null)
        {
            return CommandResult<UpdateRecipeMetadataResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "command")
            );
        }

        if (
            !RecipeValidation.TryValidateIdempotencyKey(
                command.IdempotencyKey,
                out var normalizedKey,
                out var error
            )
        )
        {
            return CommandResult<UpdateRecipeMetadataResult>.Failure(error!);
        }

        if (command.RecipeId == Guid.Empty)
        {
            return CommandResult<UpdateRecipeMetadataResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "RecipeId")
            );
        }

        if (command.ExpectedConcurrencyVersion <= 0)
        {
            return CommandResult<UpdateRecipeMetadataResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "ExpectedConcurrencyVersion")
            );
        }

        if (
            !command.Name.IsSpecified
            && !command.Visibility.IsSpecified
            && !command.InternalNotes.IsSpecified
            && !command.PublicNotes.IsSpecified
            && !command.BeerStyleId.IsSpecified
            && !command.Source.IsSpecified
        )
        {
            return CommandResult<UpdateRecipeMetadataResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "command")
            );
        }

        var namePatch = RecipeFieldPatch<string>.Unchanged;
        if (command.Name.IsSpecified)
        {
            if (
                !RecipeValidation.TryNormalizeName(
                    command.Name.Value,
                    "Name",
                    out var normalizedName,
                    out error
                )
            )
            {
                return CommandResult<UpdateRecipeMetadataResult>.Failure(error!);
            }

            namePatch = RecipeFieldPatch<string>.Set(normalizedName);
        }

        var visibilityPatch = RecipeFieldPatch<string>.Unchanged;
        if (command.Visibility.IsSpecified)
        {
            if (
                !RecipeValidation.TryNormalizeVisibility(
                    command.Visibility.Value,
                    out var normalizedVisibility,
                    out error
                )
            )
            {
                return CommandResult<UpdateRecipeMetadataResult>.Failure(error!);
            }

            visibilityPatch = RecipeFieldPatch<string>.Set(normalizedVisibility);
        }

        if (
            !RecipeValidation.TryNormalizeNotesPatch(
                command.InternalNotes,
                "InternalNotes",
                out var internalNotesPatch,
                out error
            )
            || !RecipeValidation.TryNormalizeNotesPatch(
                command.PublicNotes,
                "PublicNotes",
                out var publicNotesPatch,
                out error
            )
            || !RecipeValidation.TryNormalizeGuidPatch(
                command.BeerStyleId,
                "BeerStyleId",
                out var beerStylePatch,
                out error
            )
            || !TryNormalizeSourcePatch(command.Source, out var sourcePatch, out error)
        )
        {
            return CommandResult<UpdateRecipeMetadataResult>.Failure(error!);
        }

        var requestHash = RecipeUpdateMetadataRequestHash.Compute(
            command.RecipeId,
            command.ExpectedConcurrencyVersion,
            namePatch,
            visibilityPatch,
            internalNotesPatch,
            publicNotesPatch,
            beerStylePatch,
            sourcePatch
        );

        var prepared = new PreparedUpdateRecipeMetadata(
            normalizedKey,
            requestHash,
            command.RecipeId,
            command.ExpectedConcurrencyVersion,
            namePatch,
            visibilityPatch,
            internalNotesPatch,
            publicNotesPatch,
            beerStylePatch,
            sourcePatch
        );

        return await this.writeRepository.UpdateRecipeMetadataAsync(
            ownerId,
            prepared,
            cancellationToken
        );
    }

    public async Task<CommandResult<ArchiveRecipeResult>> ArchiveRecipeAsync(
        ArchiveRecipeCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var ownerId = this.actorContext.UserId;
        if (ownerId == Guid.Empty)
        {
            return CommandResult<ArchiveRecipeResult>.Failure(
                new CommandError(CommandFailureKind.AuthenticationRequired)
            );
        }

        if (command is null)
        {
            return CommandResult<ArchiveRecipeResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "command")
            );
        }

        if (
            !RecipeValidation.TryValidateIdempotencyKey(
                command.IdempotencyKey,
                out var normalizedKey,
                out var error
            )
        )
        {
            return CommandResult<ArchiveRecipeResult>.Failure(error!);
        }

        if (command.RecipeId == Guid.Empty)
        {
            return CommandResult<ArchiveRecipeResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "RecipeId")
            );
        }

        if (command.ExpectedConcurrencyVersion <= 0)
        {
            return CommandResult<ArchiveRecipeResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "ExpectedConcurrencyVersion")
            );
        }

        var requestHash = RecipeArchiveRequestHash.Compute(
            command.RecipeId,
            command.ExpectedConcurrencyVersion
        );

        var prepared = new PreparedArchiveRecipe(
            normalizedKey,
            requestHash,
            command.RecipeId,
            command.ExpectedConcurrencyVersion
        );

        return await this.writeRepository.ArchiveRecipeAsync(ownerId, prepared, cancellationToken);
    }

    private static bool TryNormalizeSourcePatch(
        RecipeFieldPatch<RecipeSourceInput> patch,
        out RecipeFieldPatch<PreparedRecipeSource> normalized,
        out CommandError? error
    )
    {
        if (!patch.IsSpecified)
        {
            normalized = RecipeFieldPatch<PreparedRecipeSource>.Unchanged;
            error = null;
            return true;
        }

        if (patch.Value is null)
        {
            normalized = RecipeFieldPatch<PreparedRecipeSource>.Unchanged;
            error = new CommandError(CommandFailureKind.InvalidRequest, "Source");
            return false;
        }

        if (!RecipeValidation.TryNormalizeSource(patch.Value, out var preparedSource, out error))
        {
            normalized = RecipeFieldPatch<PreparedRecipeSource>.Unchanged;
            return false;
        }

        normalized = RecipeFieldPatch<PreparedRecipeSource>.Set(preparedSource);
        error = null;
        return true;
    }
}
