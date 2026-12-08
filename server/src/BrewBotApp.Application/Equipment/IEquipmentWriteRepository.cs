using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Equipment.Models.Commands;
using BrewBotApp.Application.Equipment.Models.Results;

namespace BrewBotApp.Application.Equipment;

public interface IEquipmentWriteRepository
{
    Task<CommandResult<CreateEquipmentResult>> CreateEquipmentAsync(
        Guid ownerId,
        PreparedCreateEquipment create,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<UpdateEquipmentResult>> UpdateEquipmentAsync(
        Guid ownerId,
        PreparedUpdateEquipment update,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<SetEquipmentPowersResult>> SetEquipmentPowersAsync(
        Guid ownerId,
        PreparedSetEquipmentPowers setPowers,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<ArchiveEquipmentResult>> ArchiveEquipmentAsync(
        Guid ownerId,
        PreparedArchiveEquipment archive,
        CancellationToken cancellationToken = default
    );
}
