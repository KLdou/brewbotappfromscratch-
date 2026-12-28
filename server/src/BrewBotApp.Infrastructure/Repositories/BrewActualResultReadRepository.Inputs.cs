using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewActualResultReadRepository
{
    private async Task<InputsLoadResult> LoadAndValidateInputsAsync(
        Guid ownerId,
        Guid sessionId,
        Guid calculationId,
        CancellationToken cancellationToken
    )
    {
        // Two separate bounded queries (measurement inputs + usage inputs) avoid a Cartesian product
        // across independent child collections while eliminating N+1 queries.
        var measurementRows = await this
            .unitOfWork.GetTable<CalculationMeasurementInputRow>()
            .AsNoTracking()
            .Where(input => input.CalculationId == calculationId)
            .OrderBy(input => input.Id)
            .Select(input => new MeasurementInputProjection
            {
                InputId = input.Id,
                InputOwnerId = input.UserId,
                InputSessionId = input.BrewSessionId,
                InputCalculationId = input.CalculationId,
                Role = input.Role,
                MeasurementRevisionId = input.MeasurementRevisionId,
                CorrectionId = input.CorrectionId,
                Revision = this
                    .unitOfWork.GetTable<MeasurementRevisionRow>()
                    .Where(revision =>
                        revision.UserId == ownerId
                        && revision.BrewSessionId == sessionId
                        && revision.Id == input.MeasurementRevisionId
                    )
                    .Select(revision => new MeasurementInputRevisionProjection
                    {
                        Id = revision.Id,
                        UserId = revision.UserId,
                        BrewSessionId = revision.BrewSessionId,
                        MeasurementId = revision.MeasurementId,
                        RevisionNumber = revision.RevisionNumber,
                        RawValue = revision.RawValue,
                        RawUnit = revision.RawUnit,
                        Stage = revision.Stage,
                        StepId = revision.StepId,
                        Method = revision.Method,
                        DeviceId = revision.DeviceId,
                        DeviceNameSnapshot = revision.DeviceNameSnapshot,
                        TemperatureC = revision.TemperatureC,
                        ObservedOn = revision.ObservedOn,
                        ObservedAt = revision.ObservedAt,
                        ObservedTimeZone = revision.ObservedTimeZone,
                        TimePrecision = revision.TimePrecision,
                        FermentationContext = revision.FermentationContext,
                        InstrumentOffset = revision.InstrumentOffset,
                        InstrumentOffsetUnit = revision.InstrumentOffsetUnit,
                        CalibrationTemperatureC = revision.CalibrationTemperatureC,
                        WortCorrectionFactor = revision.WortCorrectionFactor,
                        IsVoid = revision.IsVoid,
                        Notes = revision.Notes,
                        CreatedAt = revision.CreatedAt,
                    })
                    .FirstOrDefault(),
                Correction =
                    input.CorrectionId == null
                        ? null
                        : this
                            .unitOfWork.GetTable<MeasurementCorrectionRow>()
                            .Where(correction =>
                                correction.UserId == ownerId
                                && correction.BrewSessionId == sessionId
                                && correction.MeasurementRevisionId == input.MeasurementRevisionId
                                && correction.Id == input.CorrectionId
                            )
                            .Select(correction => new MeasurementInputCorrectionProjection
                            {
                                Id = correction.Id,
                                UserId = correction.UserId,
                                BrewSessionId = correction.BrewSessionId,
                                MeasurementRevisionId = correction.MeasurementRevisionId,
                                FormulaKey = correction.FormulaKey,
                                FormulaVersion = correction.FormulaVersion,
                                State = correction.State,
                                CorrectedValue = correction.CorrectedValue,
                                CorrectedUnit = correction.CorrectedUnit,
                                OriginalExtractRevisionId = correction.OriginalExtractRevisionId,
                                OriginalExtractBrix = correction.OriginalExtractBrix,
                                UnavailableReason = correction.UnavailableReason,
                                CreatedAt = correction.CreatedAt,
                            })
                            .FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);

        var measurementInputs = new List<BrewActualResultMeasurementDetails>(measurementRows.Count);
        foreach (var row in measurementRows)
        {
            if (
                row.InputId == Guid.Empty
                || row.InputOwnerId != ownerId
                || row.InputSessionId != sessionId
                || row.InputCalculationId != calculationId
                || row.MeasurementRevisionId == Guid.Empty
                || row.Revision is null
                || row.Revision.Id != row.MeasurementRevisionId
                || row.Revision.UserId != ownerId
                || row.Revision.BrewSessionId != sessionId
                || row.Revision.MeasurementId == Guid.Empty
                || row.Revision.RevisionNumber < 1
            )
            {
                return InputsLoadResult.Fail(
                    new QueryError(QueryFailureKind.InvalidData, "MeasurementInputs")
                );
            }

            BrewMeasurementCorrection? correctionDto = null;
            if (row.CorrectionId.HasValue)
            {
                if (
                    row.CorrectionId.Value == Guid.Empty
                    || row.Correction is null
                    || row.Correction.Id != row.CorrectionId.Value
                    || row.Correction.UserId != ownerId
                    || row.Correction.BrewSessionId != sessionId
                    || row.Correction.MeasurementRevisionId != row.MeasurementRevisionId
                )
                {
                    return InputsLoadResult.Fail(
                        new QueryError(QueryFailureKind.InvalidData, "MeasurementInputs")
                    );
                }

                correctionDto = new BrewMeasurementCorrection(
                    row.Correction.Id,
                    row.Correction.MeasurementRevisionId,
                    row.Correction.FormulaKey,
                    row.Correction.FormulaVersion,
                    row.Correction.State,
                    row.Correction.CorrectedValue,
                    row.Correction.CorrectedUnit,
                    row.Correction.OriginalExtractRevisionId,
                    row.Correction.OriginalExtractBrix,
                    row.Correction.UnavailableReason,
                    row.Correction.CreatedAt
                );
            }

            measurementInputs.Add(
                new BrewActualResultMeasurementDetails(
                    row.InputId,
                    row.Role,
                    row.Revision.MeasurementId,
                    row.Revision.Id,
                    row.Revision.RevisionNumber,
                    row.Revision.RawValue,
                    row.Revision.RawUnit,
                    row.Revision.Stage,
                    row.Revision.StepId,
                    row.Revision.Method,
                    row.Revision.DeviceId,
                    row.Revision.DeviceNameSnapshot,
                    row.Revision.TemperatureC,
                    row.Revision.ObservedOn,
                    row.Revision.ObservedAt,
                    row.Revision.ObservedTimeZone,
                    row.Revision.TimePrecision,
                    row.Revision.FermentationContext,
                    row.Revision.InstrumentOffset,
                    row.Revision.InstrumentOffsetUnit,
                    row.Revision.CalibrationTemperatureC,
                    row.Revision.WortCorrectionFactor,
                    row.Revision.IsVoid,
                    row.Revision.Notes,
                    row.Revision.CreatedAt,
                    correctionDto
                )
            );
        }

        if (!AreOriginalExtractDependenciesValid(measurementInputs))
        {
            return InputsLoadResult.Fail(
                new QueryError(QueryFailureKind.InvalidData, "MeasurementInputs")
            );
        }

        var usageRows = await this
            .unitOfWork.GetTable<CalculationUsageInputRow>()
            .AsNoTracking()
            .Where(input => input.CalculationId == calculationId)
            .OrderBy(input => input.Id)
            .Select(input => new UsageInputProjection
            {
                InputId = input.Id,
                InputOwnerId = input.UserId,
                InputSessionId = input.BrewSessionId,
                InputCalculationId = input.CalculationId,
                UsageRevisionId = input.UsageRevisionId,
                CanonicalAtCalculationId = input.CanonicalAtCalculationId,
                IngredientReferenceId = input.IngredientReferenceId,
                EffectiveExtractAsIsPercent = input.EffectiveExtractAsIsPercent,
                EffectiveExtractAsIsPercentSource = input.EffectiveExtractAsIsPercentSource,
                EffectiveAlphaAcidPercent = input.EffectiveAlphaAcidPercent,
                EffectiveAlphaAcidPercentSource = input.EffectiveAlphaAcidPercentSource,
                EffectiveColorEbc = input.EffectiveColorEbc,
                EffectiveColorEbcSource = input.EffectiveColorEbcSource,
                Revision = this
                    .unitOfWork.GetTable<BrewUsageRevisionRow>()
                    .Where(revision =>
                        revision.UserId == ownerId
                        && revision.BrewSessionId == sessionId
                        && revision.Id == input.UsageRevisionId
                    )
                    .Select(revision => new UsageInputRevisionProjection
                    {
                        Id = revision.Id,
                        UserId = revision.UserId,
                        BrewSessionId = revision.BrewSessionId,
                        UsageId = revision.UsageId,
                        RevisionNumber = revision.RevisionNumber,
                        OriginalName = revision.OriginalName,
                        CanonicalAtUseId = revision.CanonicalAtUseId,
                        Amount = revision.Amount,
                        Unit = revision.Unit,
                        IngredientKind = revision.IngredientKind,
                        ManufacturerName = revision.ManufacturerName,
                        CountryOfOrigin = revision.CountryOfOrigin,
                        Form = revision.Form,
                        CropYear = revision.CropYear,
                        AlphaAcidPercent = revision.AlphaAcidPercent,
                        ColorEbc = revision.ColorEbc,
                        ExtractPercent = revision.ExtractPercent,
                        ExtractBasis = revision.ExtractBasis,
                        MoisturePercent = revision.MoisturePercent,
                        ConcentrationPercent = revision.ConcentrationPercent,
                        ConcentrationBasis = revision.ConcentrationBasis,
                        DensityGPerMl = revision.DensityGPerMl,
                        GrainState = revision.GrainState,
                        OccurredAt = revision.OccurredAt,
                        IsVoid = revision.IsVoid,
                        Notes = revision.Notes,
                        CreatedAt = revision.CreatedAt,
                    })
                    .FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);

        var usageInputs = new List<BrewActualResultUsageDetails>(usageRows.Count);
        foreach (var row in usageRows)
        {
            if (
                row.InputId == Guid.Empty
                || row.InputOwnerId != ownerId
                || row.InputSessionId != sessionId
                || row.InputCalculationId != calculationId
                || row.UsageRevisionId == Guid.Empty
                || row.Revision is null
                || row.Revision.Id != row.UsageRevisionId
                || row.Revision.UserId != ownerId
                || row.Revision.BrewSessionId != sessionId
                || row.Revision.UsageId == Guid.Empty
                || row.Revision.RevisionNumber < 1
            )
            {
                return InputsLoadResult.Fail(
                    new QueryError(QueryFailureKind.InvalidData, "UsageInputs")
                );
            }

            usageInputs.Add(
                new BrewActualResultUsageDetails(
                    row.InputId,
                    row.Revision.UsageId,
                    row.Revision.Id,
                    row.Revision.RevisionNumber,
                    row.Revision.OriginalName,
                    row.Revision.CanonicalAtUseId,
                    row.CanonicalAtCalculationId,
                    row.IngredientReferenceId,
                    row.Revision.Amount,
                    row.Revision.Unit,
                    row.Revision.IngredientKind,
                    row.Revision.ManufacturerName,
                    row.Revision.CountryOfOrigin,
                    row.Revision.Form,
                    row.Revision.CropYear,
                    row.Revision.AlphaAcidPercent,
                    row.Revision.ColorEbc,
                    row.Revision.ExtractPercent,
                    row.Revision.ExtractBasis,
                    row.Revision.MoisturePercent,
                    row.Revision.ConcentrationPercent,
                    row.Revision.ConcentrationBasis,
                    row.Revision.DensityGPerMl,
                    row.Revision.GrainState,
                    row.Revision.OccurredAt,
                    row.Revision.IsVoid,
                    row.Revision.Notes,
                    row.Revision.CreatedAt,
                    row.EffectiveExtractAsIsPercent,
                    row.EffectiveExtractAsIsPercentSource,
                    row.EffectiveAlphaAcidPercent,
                    row.EffectiveAlphaAcidPercentSource,
                    row.EffectiveColorEbc,
                    row.EffectiveColorEbcSource
                )
            );
        }

        return InputsLoadResult.Ok(measurementInputs, usageInputs);
    }

    private static bool AreOriginalExtractDependenciesValid(
        IReadOnlyList<BrewActualResultMeasurementDetails> measurementInputs
    )
    {
        Guid? explicitOgRevisionId = null;
        var explicitOgCount = 0;
        foreach (var input in measurementInputs)
        {
            if (string.Equals(input.Role, "OG", StringComparison.Ordinal))
            {
                explicitOgCount++;
                explicitOgRevisionId = input.MeasurementRevisionId;
            }
        }

        foreach (var input in measurementInputs)
        {
            var origRevId = input.Correction?.OriginalExtractRevisionId;
            if (!origRevId.HasValue)
            {
                continue;
            }

            if (
                origRevId.Value == Guid.Empty
                || origRevId.Value == input.MeasurementRevisionId
                || (
                    input.Role is not null
                    && !string.Equals(input.Role, "FG", StringComparison.Ordinal)
                )
            )
            {
                return false;
            }

            if (explicitOgCount > 0)
            {
                if (explicitOgCount != 1 || origRevId.Value != explicitOgRevisionId!.Value)
                {
                    return false;
                }

                continue;
            }

            var matchingNullRoleCount = 0;
            foreach (var candidate in measurementInputs)
            {
                if (candidate.Role is null && candidate.MeasurementRevisionId == origRevId.Value)
                {
                    matchingNullRoleCount++;
                }
            }

            if (matchingNullRoleCount != 1)
            {
                return false;
            }
        }

        return true;
    }
}
