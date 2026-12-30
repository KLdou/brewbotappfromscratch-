using BrewBotApp.Application.Communication.Turns;

namespace BrewBotApp.Application.Communication.BrewDay;

public interface IBrewDaySlashRouter
{
    Task<BrewDaySlashRouteResult> RouteAsync(
        InventoryVerifiedTurnEnvelope envelope,
        BrewDayReadTarget? target,
        bool inventoryGroupEnabled,
        CancellationToken cancellationToken = default
    );
}
