using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Recipes.Models.Commands;
using BrewBotApp.Application.Recipes.Models.Results;

namespace BrewBotApp.Application.Recipes;

public interface IRecipeWriteRepository
{
    Task<CommandResult<CreateRecipeResult>> CreateRecipeAsync(
        Guid ownerId,
        PreparedCreateRecipe create,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<CreateRecipeRevisionResult>> CreateRecipeRevisionAsync(
        Guid ownerId,
        PreparedCreateRecipeRevision revision,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<UpdateRecipeMetadataResult>> UpdateRecipeMetadataAsync(
        Guid ownerId,
        PreparedUpdateRecipeMetadata update,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<ArchiveRecipeResult>> ArchiveRecipeAsync(
        Guid ownerId,
        PreparedArchiveRecipe archive,
        CancellationToken cancellationToken = default
    );
}
