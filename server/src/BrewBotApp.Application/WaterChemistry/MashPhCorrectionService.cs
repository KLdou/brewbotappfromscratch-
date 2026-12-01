using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Water;

namespace BrewBotApp.Application.WaterChemistry;

public sealed class MashPhCorrectionService : IMashPhCorrectionService
{
    private readonly IWaterChemistryCalculator waterChemistryCalculator;

    public MashPhCorrectionService(IWaterChemistryCalculator waterChemistryCalculator)
    {
        ArgumentNullException.ThrowIfNull(waterChemistryCalculator);
        this.waterChemistryCalculator = waterChemistryCalculator;
    }

    public CalculationResult<MashPhCorrectionData> Calculate(
        WaterProfile? sourceProfile,
        MashPhCorrectionRequest request
    )
    {
        ArgumentNullException.ThrowIfNull(request);

        if (IsUnknownWaterSource(sourceProfile))
        {
            return new CalculationResult<MashPhCorrectionData>(
                CalculationStatus.Unavailable,
                Data: null,
                FormulasUsed: [],
                Assumptions:
                [
                    new CalculationAssumption(
                        nameof(sourceProfile),
                        "Source water chemical ion composition is unknown; no automatic acid or alkaline salt dose is calculated.",
                        AssumptionSource.Unknown
                    ),
                ],
                Errors: [],
                MissingInputs:
                [
                    new CalculationDiagnostic(
                        DiagnosticCodes.UnknownWaterSource,
                        DiagnosticSeverity.MissingInput,
                        nameof(sourceProfile),
                        "Cannot calculate an automatic mash pH correction dose because the source water chemical composition is unknown. Wait 10–20 minutes after dough-in and re-measure mash pH, or provide a water report (or confirm RO/distilled water) before adding acid or alkaline salts.",
                        ClarificationHint: "Re-measure mash pH after mixing settles and share your source water ion profile (Ca, Mg, Na, Cl, SO4, HCO3 in ppm); general adjustment options include lactic or phosphoric acid to lower pH, or baking soda or slaked lime to raise pH.",
                        RecommendedQuestion: "Can you re-measure the mash pH or provide your source water ion concentrations in ppm (or confirm RO/distilled water)?"
                    ),
                ],
                Warnings: []
            );
        }

        return this.waterChemistryCalculator.CalculateMashPhCorrection(request);
    }

    private static bool IsUnknownWaterSource(WaterProfile? sourceProfile)
    {
        if (sourceProfile is null)
        {
            return true;
        }

        return !sourceProfile.CaPpm.HasValue
            && !sourceProfile.MgPpm.HasValue
            && !sourceProfile.NaPpm.HasValue
            && !sourceProfile.ClPpm.HasValue
            && !sourceProfile.So4Ppm.HasValue
            && !sourceProfile.Hco3Ppm.HasValue;
    }
}
