using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Measurements;
using BrewBotApp.BrewingCalculations.Recipes;
using BrewBotApp.BrewingCalculations.Units;

namespace BrewBotApp.Application.Tests.BrewMeasurements;

internal static class BrewActualResultTestData
{
    public static readonly Guid UserId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    public static readonly Guid OtherUserId = Guid.Parse("99999999-9999-9999-9999-999999999999");
    public static readonly Guid SessionId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    public static readonly Guid OtherSessionId = Guid.Parse("88888888-8888-8888-8888-888888888888");
    public static readonly Guid BoilStepId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    public static readonly Guid OtherStepId = Guid.Parse("44444444-4444-4444-4444-444444444444");

    public static readonly DateTimeOffset BoilStartUtc = new(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);
    public static readonly DateTimeOffset BoilEndUtc = new(2026, 12, 18, 11, 30, 0, TimeSpan.Zero);

    public static BrewActualResultCalculator CreateRealCalculator()
    {
        var measurementCalc = new MeasurementCorrectionCalculator();
        var unitConv = new UnitConversionCalculator();
        var correctionService = new BrewMeasurementCorrectionService(measurementCalc, unitConv);
        var recipeCalc = new BrewRecipeAndBatchCalculator();
        return new BrewActualResultCalculator(correctionService, measurementCalc, recipeCalc);
    }

    public static (
        BrewActualResultCalculator Calc,
        RecordingRecipeCalculator Recorder
    ) CreateRecordingCalculator()
    {
        var measCalc = new MeasurementCorrectionCalculator();
        var corrSvc = new BrewMeasurementCorrectionService(
            measCalc,
            new UnitConversionCalculator()
        );
        var recorder = new RecordingRecipeCalculator(new BrewRecipeAndBatchCalculator());
        return (new BrewActualResultCalculator(corrSvc, measCalc, recorder), recorder);
    }

    public static BrewActualResultFacts BaseFactsWithUsages(
        params BrewActualResultUsage[] usages
    ) =>
        new(
            UserId,
            SessionId,
            [
                HydrometerSelection("OG", 1.050m, "PostBoil", "BeforeAlcohol"),
                HydrometerSelection("FG", 1.010m, "Fermentation", "AlcoholPresent"),
                HydrometerSelection("PreBoilGravity", 1.050m, "PreBoil", "BeforeAlcohol"),
                VolumeSelection("PostBoilVolume", 20000m, "ml", "PostBoil"),
            ],
            CompletedBoilStep(),
            usages
        );

    public static BrewActualResultBoilStep CompletedBoilStep(
        DateTimeOffset? start = null,
        DateTimeOffset? end = null,
        long version = 2,
        string kind = "Timed",
        string status = "Completed"
    ) =>
        new(
            UserId,
            SessionId,
            BoilStepId,
            version,
            kind,
            status,
            start ?? BoilStartUtc,
            end ?? BoilEndUtc
        );

    public static BrewActualResultSelection HydrometerSelection(
        string role,
        decimal rawSg,
        string stage,
        string fermentationContext = "BeforeAlcohol",
        decimal? tempC = 20m,
        decimal? calTempC = 20m,
        Guid? measurementId = null,
        Guid? revisionId = null,
        IReadOnlyList<BrewMeasurementCorrection>? candidates = null,
        Guid? prevCorrId = null,
        Guid? opCorrId = null
    )
    {
        var revId = revisionId ?? DeterministicGuid($"rev:{role}:{rawSg}:{stage}");
        var measId = measurementId ?? DeterministicGuid($"meas:{role}:{stage}");
        return new BrewActualResultSelection(
            UserId,
            SessionId,
            role,
            measId,
            revId,
            CurrentRevisionIsVoid: false,
            new BrewMeasurementCorrectionInput(
                revId,
                "Density",
                rawSg,
                "SG",
                "Hydrometer",
                stage,
                fermentationContext,
                tempC,
                InstrumentOffset: null,
                InstrumentOffsetUnit: null,
                calTempC,
                WortCorrectionFactor: null
            ),
            candidates ?? [],
            prevCorrId,
            opCorrId
        );
    }

    public static BrewActualResultSelection RefractometerSelection(
        string role,
        decimal rawBrix,
        string stage,
        string fermentationContext,
        decimal? wcf = 1.04m,
        Guid? measurementId = null,
        Guid? revisionId = null,
        IReadOnlyList<BrewMeasurementCorrection>? candidates = null,
        Guid? prevCorrId = null,
        Guid? opCorrId = null
    )
    {
        var revId = revisionId ?? DeterministicGuid($"rev-ref:{role}:{rawBrix}:{stage}");
        var measId = measurementId ?? DeterministicGuid($"meas-ref:{role}:{stage}");
        return new BrewActualResultSelection(
            UserId,
            SessionId,
            role,
            measId,
            revId,
            CurrentRevisionIsVoid: false,
            new BrewMeasurementCorrectionInput(
                revId,
                "Density",
                rawBrix,
                "Brix",
                "Refractometer",
                stage,
                fermentationContext,
                TemperatureC: null,
                InstrumentOffset: null,
                InstrumentOffsetUnit: null,
                CalibrationTemperatureC: null,
                WortCorrectionFactor: wcf
            ),
            candidates ?? [],
            prevCorrId,
            opCorrId
        );
    }

    public static BrewActualResultSelection VolumeSelection(
        string role,
        decimal rawValue,
        string rawUnit,
        string stage,
        Guid? measurementId = null,
        Guid? revisionId = null,
        IReadOnlyList<BrewMeasurementCorrection>? candidates = null,
        Guid? prevCorrId = null,
        Guid? opCorrId = null
    )
    {
        var revId = revisionId ?? DeterministicGuid($"rev-vol:{role}:{rawValue}:{rawUnit}");
        var measId = measurementId ?? DeterministicGuid($"meas-vol:{role}");
        return new BrewActualResultSelection(
            UserId,
            SessionId,
            role,
            measId,
            revId,
            CurrentRevisionIsVoid: false,
            new BrewMeasurementCorrectionInput(
                revId,
                "Volume",
                rawValue,
                rawUnit,
                "SightGlass",
                stage,
                "NotApplicable",
                TemperatureC: null,
                InstrumentOffset: null,
                InstrumentOffsetUnit: null,
                CalibrationTemperatureC: null,
                WortCorrectionFactor: null
            ),
            candidates ?? [],
            prevCorrId,
            opCorrId
        );
    }

    public static BrewActualResultUsage HopUsage(
        string name,
        decimal amount,
        string unit,
        string? form,
        decimal? alphaAcidPercent,
        DateTimeOffset? occurredAt,
        Guid? usageId = null,
        Guid? revisionId = null,
        Guid? canonicalAtUseId = null,
        Guid? eventStepId = null,
        bool isVoid = false,
        string? ingredientKind = "Hop"
    )
    {
        var uId = usageId ?? DeterministicGuid($"usage:{name}:{occurredAt?.Ticks}");
        var rId = revisionId ?? DeterministicGuid($"usage-rev:{name}:{occurredAt?.Ticks}");
        return new BrewActualResultUsage(
            UserId,
            SessionId,
            uId,
            rId,
            rId,
            isVoid,
            ingredientKind,
            canonicalAtUseId,
            name,
            amount,
            unit,
            form,
            alphaAcidPercent,
            occurredAt,
            eventStepId
        );
    }

    public static Guid DeterministicGuid(string seed)
    {
        var hash = System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(seed)
        );
        return new Guid(hash.AsSpan(0, 16));
    }

    public sealed class RecordingRecipeCalculator(IBrewRecipeAndBatchCalculator inner)
        : IBrewRecipeAndBatchCalculator
    {
        public List<FermentationAndAlcoholRequest> AlcoholRequests { get; } = [];
        public List<BitternessRequest> BitternessRequests { get; } = [];
        public Func<
            FermentationAndAlcoholRequest,
            CalculationResult<FermentationAndAlcoholData>
        >? AlcoholOverride { get; set; }
        public Func<
            BitternessRequest,
            CalculationResult<BitternessData>
        >? BitternessOverride { get; set; }

        public CalculationResult<FermentationAndAlcoholData> CalculateFermentationAndAlcohol(
            FermentationAndAlcoholRequest request
        )
        {
            this.AlcoholRequests.Add(request);
            return this.AlcoholOverride is not null
                ? this.AlcoholOverride(request)
                : inner.CalculateFermentationAndAlcohol(request);
        }

        public CalculationResult<BitternessData> CalculateBitterness(BitternessRequest request)
        {
            this.BitternessRequests.Add(request);
            return this.BitternessOverride is not null
                ? this.BitternessOverride(request)
                : inner.CalculateBitterness(request);
        }

        public CalculationResult<OriginalGravityData> CalculateOriginalGravity(
            OriginalGravityRequest request
        ) => inner.CalculateOriginalGravity(request);

        public CalculationResult<BatchRecalculationData> RecalculateBatchForGrainBillChange(
            BatchRecalculationRequest request
        ) => inner.RecalculateBatchForGrainBillChange(request);

        public CalculationResult<ColorData> CalculateColor(ColorRequest request) =>
            inner.CalculateColor(request);

        public CalculationResult<HopSubstitutionData> SubstituteHop(
            HopSubstitutionRequest request
        ) => inner.SubstituteHop(request);

        public CalculationResult<FermentableSubstitutionData> SubstituteFermentable(
            FermentableSubstitutionRequest request
        ) => inner.SubstituteFermentable(request);

        public CalculationResult<HopAgingData> CalculateAgedHopAlphaAcid(HopAgingRequest request) =>
            inner.CalculateAgedHopAlphaAcid(request);

        public CalculationResult<RecipeScalingData> ScaleRecipe(RecipeScalingRequest request) =>
            inner.ScaleRecipe(request);

        public CalculationResult<RecipeSummaryData> CalculateRecipeSummary(
            RecipeSummaryRequest request
        ) => inner.CalculateRecipeSummary(request);
    }
}
