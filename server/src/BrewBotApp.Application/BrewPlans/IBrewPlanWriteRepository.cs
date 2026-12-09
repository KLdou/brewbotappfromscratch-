using BrewBotApp.Application.BrewPlans.Models.Commands;
using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.Common.Commands;

namespace BrewBotApp.Application.BrewPlans;

public interface IBrewPlanWriteRepository
{
    Task<CommandResult<CreateBrewPlanDraftResult>> CreateDraftPlanAsync(
        Guid ownerId,
        PreparedCreateBrewPlanDraft command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<UpdateBrewPlanDraftResult>> UpdateDraftPlanAsync(
        Guid ownerId,
        PreparedUpdateBrewPlanDraft command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<SetBrewPlanEquipmentResult>> SetDraftEquipmentAsync(
        Guid ownerId,
        PreparedSetBrewPlanEquipment command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<SetBrewPlanWaterResult>> SetDraftWaterAsync(
        Guid ownerId,
        PreparedSetBrewPlanWater command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<ApplyBrewPlanSubstitutionResult>> ApplyDraftSubstitutionAsync(
        Guid ownerId,
        PreparedApplyBrewPlanSubstitution command,
        CancellationToken cancellationToken = default
    );
}
