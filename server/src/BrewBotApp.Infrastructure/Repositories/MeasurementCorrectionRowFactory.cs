using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;

namespace BrewBotApp.Infrastructure.Repositories;

internal static class MeasurementCorrectionRowFactory
{
    public static MeasurementCorrectionRow Create(
        Guid id,
        Guid ownerId,
        Guid brewSessionId,
        BrewMeasurementCorrectionOutcome outcome,
        DateTimeOffset createdAt
    ) =>
        new()
        {
            Id = id,
            UserId = ownerId,
            BrewSessionId = brewSessionId,
            MeasurementRevisionId = outcome.MeasurementRevisionId,
            OriginalExtractRevisionId = outcome.OriginalExtractRevisionId,
            FormulaKey = outcome.FormulaKey,
            FormulaVersion = outcome.FormulaVersion,
            State = outcome.State,
            CorrectedValue = outcome.CorrectedValue,
            CorrectedUnit = outcome.CorrectedUnit,
            OriginalExtractBrix = outcome.OriginalExtractBrix,
            UnavailableReason = outcome.UnavailableReason,
            CreatedAt = createdAt,
        };
}
