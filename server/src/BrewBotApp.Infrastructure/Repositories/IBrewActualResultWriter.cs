using BrewBotApp.Application.Common.Commands;

namespace BrewBotApp.Infrastructure.Repositories;

public interface IBrewActualResultWriter
{
    Task<CommandResult<BrewActualResultWriteReceipt>> StageAsync(
        BrewActualResultWriteContext context,
        CancellationToken cancellationToken = default
    );
}
