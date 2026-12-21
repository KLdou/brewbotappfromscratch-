using BrewBotApp.Application.BrewMeasurements.Models.Results;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed record BrewActualResultWriteReceipt(
    Guid CalculationId,
    BrewActualResultSnapshot Snapshot,
    IReadOnlyList<Guid> CreatedCorrectionIds,
    IReadOnlyList<BrewActualResultMeasurementInputReceipt> MeasurementInputs,
    IReadOnlyList<BrewActualResultUsageInputReceipt> UsageInputs
);

public sealed record BrewActualResultMeasurementInputReceipt(
    Guid InputId,
    string Role,
    Guid MeasurementId,
    Guid MeasurementRevisionId,
    Guid CorrectionId,
    bool CorrectionWasCreated
);

public sealed record BrewActualResultUsageInputReceipt(
    Guid InputId,
    Guid UsageId,
    Guid UsageRevisionId
);
