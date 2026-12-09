using BrewBotApp.Application.BrewPlans.Models.Commands;
using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.Common.Commands;

namespace BrewBotApp.Application.BrewPlans.Commands;

public interface IBrewPlanDraftCommands
{
    Task<CommandResult<CreateBrewPlanDraftResult>> CreateDraftPlanAsync(
        CreateBrewPlanDraftCommand command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<UpdateBrewPlanDraftResult>> UpdateDraftPlanAsync(
        UpdateBrewPlanDraftCommand command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<SetBrewPlanEquipmentResult>> SetDraftEquipmentAsync(
        SetBrewPlanEquipmentCommand command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<SetBrewPlanWaterResult>> SetDraftWaterAsync(
        SetBrewPlanWaterCommand command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<ApplyBrewPlanSubstitutionResult>> ApplyDraftSubstitutionAsync(
        ApplyBrewPlanSubstitutionCommand command,
        CancellationToken cancellationToken = default
    );
}
