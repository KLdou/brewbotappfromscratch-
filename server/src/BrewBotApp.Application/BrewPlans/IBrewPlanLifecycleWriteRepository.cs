using BrewBotApp.Application.BrewPlans.Models.Commands;
using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.Common.Commands;

namespace BrewBotApp.Application.BrewPlans;

public interface IBrewPlanLifecycleWriteRepository
{
    Task<CommandResult<ScheduleBrewPlanResult>> SchedulePlanAsync(
        Guid ownerId,
        PreparedScheduleBrewPlan command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<ConfirmBrewPlanResult>> ConfirmPlanAsync(
        Guid ownerId,
        PreparedConfirmBrewPlan command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<CancelBrewPlanResult>> CancelPlanAsync(
        Guid ownerId,
        PreparedCancelBrewPlan command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<RetryBrewPlanResult>> RetryPlanAsync(
        Guid ownerId,
        PreparedRetryBrewPlan command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<ArchiveBrewPlanResult>> ArchivePlanAsync(
        Guid ownerId,
        PreparedArchiveBrewPlan command,
        CancellationToken cancellationToken = default
    );
}
