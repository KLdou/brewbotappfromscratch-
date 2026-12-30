using BrewBotApp.Application.Communication.Turns;

namespace BrewBotApp.Application.Communication.BrewDay;

public interface IBrewDayReadHandler
{
    Task<BrewDayReadResult> HandleAsync(
        InventoryVerifiedTurnEnvelope envelope,
        BrewDayReadTarget? target,
        CancellationToken cancellationToken = default
    );
}
