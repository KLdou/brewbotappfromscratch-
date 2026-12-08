using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.WaterChemistry.Models.Queries;
using BrewBotApp.Application.WaterChemistry.Models.Results;

namespace BrewBotApp.Application.WaterChemistry.Queries;

public interface IWaterProfileQueries
{
    Task<QueryResult<WaterProfilePage>> ListProfilesAsync(
        WaterProfileListQuery query,
        CancellationToken cancellationToken = default
    );

    Task<QueryResult<WaterProfileDetails>> GetProfileDetailsAsync(
        WaterProfileDetailsQuery query,
        CancellationToken cancellationToken = default
    );
}
