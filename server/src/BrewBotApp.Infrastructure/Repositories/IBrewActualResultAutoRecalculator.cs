using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed record BrewActualResultAutoRecalculationResult(BrewActualResultWriteReceipt? Receipt);

public interface IBrewActualResultAutoRecalculator
{
    Task<CommandResult<BrewActualResultAutoRecalculationResult>> ApplyAfterDomainFlushAsync(
        BrewSessionRow session,
        BrewActualResultWriteContext context,
        CancellationToken cancellationToken = default
    );
}
