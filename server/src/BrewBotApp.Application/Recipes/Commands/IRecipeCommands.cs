using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Recipes.Models.Commands;
using BrewBotApp.Application.Recipes.Models.Results;

namespace BrewBotApp.Application.Recipes.Commands;

public interface IRecipeCommands
{
    Task<CommandResult<CreateRecipeResult>> CreateRecipeAsync(
        CreateRecipeCommand command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<CreateRecipeRevisionResult>> CreateRecipeRevisionAsync(
        CreateRecipeRevisionCommand command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<UpdateRecipeMetadataResult>> UpdateRecipeMetadataAsync(
        UpdateRecipeMetadataCommand command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<ArchiveRecipeResult>> ArchiveRecipeAsync(
        ArchiveRecipeCommand command,
        CancellationToken cancellationToken = default
    );
}
