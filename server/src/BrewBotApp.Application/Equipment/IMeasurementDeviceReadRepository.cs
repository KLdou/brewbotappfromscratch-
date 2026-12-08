using BrewBotApp.Application.Equipment.Models.Queries;
using BrewBotApp.Application.Equipment.Models.Results;

namespace BrewBotApp.Application.Equipment;

public interface IMeasurementDeviceReadRepository
{
    Task<MeasurementDevicePage> ListDevicesAsync(
        Guid ownerId,
        MeasurementDeviceListQuery query,
        CancellationToken cancellationToken = default
    );

    Task<MeasurementDeviceDetails?> GetDeviceDetailsAsync(
        Guid ownerId,
        Guid measurementDeviceId,
        bool includeArchived,
        CancellationToken cancellationToken = default
    );
}
