using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.WaterChemistry.Models.Queries;
using BrewBotApp.Application.WaterChemistry.Models.Results;

namespace BrewBotApp.Application.WaterChemistry.Queries;

public interface IWaterCalculationQueries
{
    Task<QueryResult<WaterVolumeCalculationResult>> CalculateWaterVolumesAsync(
        WaterVolumeCalculationQuery query,
        CancellationToken cancellationToken = default
    );

    Task<QueryResult<WaterStyleComparisonResult>> CompareWaterWithStyleAsync(
        WaterStyleComparisonQuery query,
        CancellationToken cancellationToken = default
    );

    Task<QueryResult<WaterSaltCalculationResult>> CalculateSaltAdditionsAsync(
        WaterSaltCalculationQuery query,
        CancellationToken cancellationToken = default
    );

    Task<QueryResult<MashPhPredictionResult>> PredictMashPhAsync(
        MashPhPredictionQuery query,
        CancellationToken cancellationToken = default
    );
}
