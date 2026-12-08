using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Equipment.Models.Queries;
using BrewBotApp.Application.Equipment.Models.Results;

namespace BrewBotApp.Application.Equipment.Queries;

public interface IMeasurementDeviceQueries
{
    Task<QueryResult<MeasurementDevicePage>> ListDevicesAsync(
        MeasurementDeviceListQuery query,
        CancellationToken cancellationToken = default
    );

    Task<QueryResult<MeasurementDeviceDetails>> GetDeviceDetailsAsync(
        MeasurementDeviceDetailsQuery query,
        CancellationToken cancellationToken = default
    );
}
