using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.WaterChemistry.Models.Commands;
using BrewBotApp.Application.WaterChemistry.Models.Results;

namespace BrewBotApp.Application.WaterChemistry.Commands;

public interface IWaterProfileCommands
{
    Task<CommandResult<CreateWaterProfileResult>> CreateProfileAsync(
        CreateWaterProfileCommand command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<UpdateWaterProfileResult>> UpdateProfileAsync(
        UpdateWaterProfileCommand command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<ArchiveWaterProfileResult>> ArchiveProfileAsync(
        ArchiveWaterProfileCommand command,
        CancellationToken cancellationToken = default
    );
}
