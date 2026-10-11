using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Inventory.Models.Filters;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Application.Inventory.Reservations;

public interface IInventoryReservationQueries
{
    Task<QueryResult<InventoryReservationPage>> ListActiveReservationsAsync(
        InventoryReservationFilter query,
        CancellationToken cancellationToken = default
    );
}
