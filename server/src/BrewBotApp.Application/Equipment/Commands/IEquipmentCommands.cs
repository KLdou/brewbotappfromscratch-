using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Equipment.Models.Commands;
using BrewBotApp.Application.Equipment.Models.Results;

namespace BrewBotApp.Application.Equipment.Commands;

public interface IEquipmentCommands
{
    Task<CommandResult<CreateEquipmentResult>> CreateEquipmentAsync(
        CreateEquipmentCommand command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<UpdateEquipmentResult>> UpdateEquipmentAsync(
        UpdateEquipmentCommand command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<SetEquipmentPowersResult>> SetEquipmentPowersAsync(
        SetEquipmentPowersCommand command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<ArchiveEquipmentResult>> ArchiveEquipmentAsync(
        ArchiveEquipmentCommand command,
        CancellationToken cancellationToken = default
    );
}
