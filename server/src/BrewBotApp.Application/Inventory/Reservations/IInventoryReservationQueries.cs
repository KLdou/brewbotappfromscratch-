using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.Inventory.Reservations;

public interface IInventoryReservationQueries
{
    Task<QueryResult<InventoryReservationPage>> ListActiveReservationsAsync(
        InventoryReservationFilter query,
        CancellationToken cancellationToken = default
    );
}
