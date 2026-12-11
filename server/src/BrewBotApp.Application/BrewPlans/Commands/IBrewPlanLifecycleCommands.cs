using BrewBotApp.Application.BrewPlans.Models.Commands;
using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.Common.Commands;

namespace BrewBotApp.Application.BrewPlans.Commands;

public interface IBrewPlanLifecycleCommands
{
    Task<CommandResult<ScheduleBrewPlanResult>> SchedulePlanAsync(
        ScheduleBrewPlanCommand command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<ConfirmBrewPlanResult>> ConfirmPlanAsync(
        ConfirmBrewPlanCommand command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<CancelBrewPlanResult>> CancelPlanAsync(
        CancelBrewPlanCommand command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<RetryBrewPlanResult>> RetryPlanAsync(
        RetryBrewPlanCommand command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<ArchiveBrewPlanResult>> ArchivePlanAsync(
        ArchiveBrewPlanCommand command,
        CancellationToken cancellationToken = default
    );
}
