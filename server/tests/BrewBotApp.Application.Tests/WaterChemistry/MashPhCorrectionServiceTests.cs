using BrewBotApp.Application.WaterChemistry;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Water;

namespace BrewBotApp.Application.Tests.WaterChemistry;

public sealed class MashPhCorrectionServiceTests
{
    private readonly WaterChemistryCalculator waterChemistryCalculator = new();
    private readonly MashPhCorrectionService service;

    public MashPhCorrectionServiceTests()
    {
        this.service = new MashPhCorrectionService(this.waterChemistryCalculator);
    }

    [Fact]
    public void Calculate_NullRequest_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() =>
            this.service.Calculate(new WaterProfile(CaPpm: 50m), null!)
        );
    }

    [Fact]
    public void Calculate_NullSourceProfile_ReturnsUnavailableNoDoseAndRetryRecommendationEvenWithCompleteMathInputs()
    {
        MashPhCorrectionRequest request = CreateCompleteAcidifyRequest();

        CalculationResult<MashPhCorrectionData> result = this.service.Calculate(null, request);

        Assert.Equal(CalculationStatus.Unavailable, result.Status);
        Assert.Null(result.Data);
        Assert.Empty(result.Errors);
        CalculationDiagnostic diagnostic = Assert.Single(
            result.MissingInputs,
            m => m.Code == DiagnosticCodes.UnknownWaterSource
        );
        Assert.False(string.IsNullOrWhiteSpace(diagnostic.Message));
        Assert.False(string.IsNullOrWhiteSpace(diagnostic.ClarificationHint));
        Assert.Contains(
            "re-measure",
            diagnostic.ClarificationHint,
            StringComparison.OrdinalIgnoreCase
        );
    }

    [Fact]
    public void Calculate_AllSixIonsUnknownIncludingPhOnlyProfile_ReturnsUnavailableNoDoseAndUnknownWaterSource()
    {
        MashPhCorrectionRequest request = CreateCompleteAcidifyRequest();
        WaterProfile phOnlyProfile = new(Ph: 7.4m);

        CalculationResult<MashPhCorrectionData> result = this.service.Calculate(
            phOnlyProfile,
            request
        );

        Assert.Equal(CalculationStatus.Unavailable, result.Status);
        Assert.Null(result.Data);
        Assert.Contains(result.MissingInputs, m => m.Code == DiagnosticCodes.UnknownWaterSource);
    }

    [Fact]
    public void Calculate_KnownZeroPpmProfile_CalculatesDoseWithRealCalculator()
    {
        WaterProfile roWater = new(0m, 0m, 0m, 0m, 0m, 0m);
        MashPhCorrectionRequest request = CreateCompleteAcidifyRequest();

        CalculationResult<MashPhCorrectionData> result = this.service.Calculate(roWater, request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.NotNull(result.Data);
        Assert.Equal(MashPhCorrectionDirection.Acidify, result.Data.Direction);
        Assert.Equal(90.00m, result.Data.RequiredMilliequivalents.Value);
        Assert.Equal(9.48m, result.Data.RequiredAcidMassG.Value);
        Assert.Equal(7.86m, result.Data.RequiredAcidVolumeMl.Value);
    }

    [Fact]
    public void Calculate_PartiallyKnownProfileWithAtLeastOneIon_DelegatesToCalculatorAndCalculatesDose()
    {
        WaterProfile partialProfile = new(Hco3Ppm: 120m);
        MashPhCorrectionRequest request = CreateCompleteAcidifyRequest();

        CalculationResult<MashPhCorrectionData> result = this.service.Calculate(
            partialProfile,
            request
        );

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.NotNull(result.Data);
        Assert.Equal(9.48m, result.Data.RequiredAcidMassG.Value);
        Assert.Equal(7.86m, result.Data.RequiredAcidVolumeMl.Value);
    }

    [Fact]
    public void Calculate_KnownProfileWithMissingAcidInputs_ReportsMissingAcidInputs()
    {
        WaterProfile knownProfile = new(50m, 10m, 10m, 20m, 30m, 120m);
        MashPhCorrectionRequest request = new(
            MeasuredMashPhRoomTemp: 5.80m,
            TargetMashPhRoomTemp: 5.40m,
            MashVolumeMl: 10000m,
            TotalGrainBufferingMeqPerPh: 225.0m
        );

        CalculationResult<MashPhCorrectionData> result = this.service.Calculate(
            knownProfile,
            request
        );

        Assert.Equal(CalculationStatus.Partial, result.Status);
        Assert.NotNull(result.Data);
        Assert.Null(result.Data.RequiredAcidMassG.Value);
        Assert.Null(result.Data.RequiredAcidVolumeMl.Value);
        Assert.Contains(
            result.MissingInputs,
            m => m.Code == DiagnosticCodes.MissingPhCorrectionAgent
        );
        Assert.Contains(
            result.MissingInputs,
            m => m.Code == DiagnosticCodes.MissingAcidConcentration
        );
        Assert.Contains(
            result.MissingInputs,
            m => m.Code == DiagnosticCodes.MissingAcidConcentrationBasis
        );
        Assert.Contains(result.MissingInputs, m => m.Code == DiagnosticCodes.MissingAcidDensity);
    }

    private static MashPhCorrectionRequest CreateCompleteAcidifyRequest()
    {
        return new MashPhCorrectionRequest(
            MeasuredMashPhRoomTemp: 5.80m,
            TargetMashPhRoomTemp: 5.40m,
            MashVolumeMl: 10000m,
            TotalGrainBufferingMeqPerPh: 225.0m,
            AcidType: AcidType.Lactic,
            AcidConcentrationPercent: 88.0m,
            AcidConcentrationBasis: AcidConcentrationBasis.MassFraction,
            AcidDensityGPerMl: 1.20568m
        );
    }
}
