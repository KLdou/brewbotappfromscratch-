using BrewBotApp.Application.WaterChemistry.Models.Queries;
using BrewBotApp.Application.WaterChemistry.Models.Results;

namespace BrewBotApp.Application.WaterChemistry;

public interface IWaterProfileReadRepository
{
    Task<WaterProfilePage> ListProfilesAsync(
        Guid ownerId,
        WaterProfileListQuery query,
        CancellationToken cancellationToken = default
    );

    Task<WaterProfileDetails?> GetProfileDetailsAsync(
        Guid ownerId,
        Guid waterProfileId,
        bool includeArchived,
        CancellationToken cancellationToken = default
    );
}
