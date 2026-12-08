using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.WaterChemistry.Models.Commands;
using BrewBotApp.Application.WaterChemistry.Models.Results;

namespace BrewBotApp.Application.WaterChemistry;

public interface IWaterProfileWriteRepository
{
    Task<CommandResult<CreateWaterProfileResult>> CreateProfileAsync(
        Guid ownerId,
        PreparedCreateWaterProfile create,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<UpdateWaterProfileResult>> UpdateProfileAsync(
        Guid ownerId,
        PreparedUpdateWaterProfile update,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<ArchiveWaterProfileResult>> ArchiveProfileAsync(
        Guid ownerId,
        PreparedArchiveWaterProfile archive,
        CancellationToken cancellationToken = default
    );
}
