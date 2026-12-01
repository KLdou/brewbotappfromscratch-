using System;
using BrewBotApp.BrewingCalculations.Carbonation;
using BrewBotApp.BrewingCalculations.Common;
using Xunit;

namespace BrewBotApp.BrewingCalculations.Tests.Carbonation;

public sealed class CarbonationCalculatorTests
{
    private readonly CarbonationCalculator calculator = new();

    [Fact]
    public void NullRequests_ThrowArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => this.calculator.CalculatePrimingSugar(null!));
        Assert.Throws<ArgumentNullException>(() =>
            this.calculator.CalculateSpeiseOrKraeusen(null!)
        );
        Assert.Throws<ArgumentNullException>(() =>
            this.calculator.CalculateForcedCarbonationPressure(null!)
        );
        Assert.Throws<ArgumentNullException>(() =>
            this.calculator.CalculateCo2VolumesFromPressure(null!)
        );
    }

    // Reference: ASBC residual CO2 polynomial + stoichiometry (1 vol = 1.977 g/L)
    // 20 L beer @ 20 C max ferment temp -> V_res = 0.8615 vol -> target 2.5 vol: 64.79 g CO2 -> 131.15 g sucrose / 152.08 g dextrose mono / 185.11 g DME
    [Theory]
    [InlineData(PrimerType.Sucrose, 131.15, 6.56)]
    [InlineData(PrimerType.DextroseMonohydrate, 152.08, 7.60)]
    [InlineData(PrimerType.DryMaltExtract, 185.11, 9.26)]
    public void CalculatePrimingSugar_20LAt20CTo25Vol_MatchesStoichiometricReference(
        PrimerType primerType,
        double expectedMassG,
        double expectedGPerL
    )
    {
        PrimingSugarRequest request = new(
            BeerVolumeMl: 20000m,
            TargetCo2Volumes: 2.50m,
            PrimerType: primerType,
            MaxFermentationTempC: 20.0m
        );

        CalculationResult<PrimingSugarData> result = this.calculator.CalculatePrimingSugar(request);

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.Empty(result.Warnings);
        Assert.NotNull(result.Data);
        Assert.Equal(0.861m, result.Data.ResidualCo2Volumes.Value);
        Assert.Equal(64.79m, result.Data.RequiredCo2MassG.Value);
        Assert.Equal((decimal)expectedMassG, result.Data.RequiredPrimerMassG.Value);
        Assert.Equal((decimal)expectedGPerL, result.Data.PrimerDoseGPerLiter.Value);
        Assert.Contains(
            result.FormulasUsed,
            f => f.FormulaKey == "priming_sugar_stoichiometry" && f.FormulaVersion == "1.0.0"
        );
        Assert.Contains(
            result.FormulasUsed,
            f => f.FormulaKey == "residual_co2_asbc_poly" && f.FormulaVersion == "1.0.0"
        );
    }

    [Fact]
    public void CalculatePrimingSugar_MissingTemperatureAndResidualCo2_ReturnsUnavailableWithoutHiddenDefault()
    {
        PrimingSugarRequest request = new(
            BeerVolumeMl: 20000m,
            TargetCo2Volumes: 2.50m,
            PrimerType: PrimerType.Sucrose,
            MaxFermentationTempC: null,
            ResidualCo2Volumes: null
        );

        CalculationResult<PrimingSugarData> result = this.calculator.CalculatePrimingSugar(request);

        Assert.Equal(CalculationStatus.Unavailable, result.Status);
        Assert.Contains(
            result.MissingInputs,
            m => m.Code == DiagnosticCodes.MissingResidualCo2OrFermentationTemp
        );
    }

    // Reference: Braukaiser Speise calculation (20 L @ 20 C -> 2.5 vol, OG=1.050, FG=1.010 -> 1895.4 ml Speise)
    [Fact]
    public void CalculateSpeiseOrKraeusen_SpeiseReference_MatchesBraukaiserMassBalance()
    {
        SpeiseKraeusenRequest request = new(
            BeerVolumeMl: 20000m,
            TargetCo2Volumes: 2.50m,
            Mode: SpeiseKraeusenMode.Speise,
            MaxFermentationTempC: 20.0m,
            OriginalGravitySg: 1.050m,
            FinalGravitySg: 1.010m
        );

        CalculationResult<SpeiseKraeusenData> result = this.calculator.CalculateSpeiseOrKraeusen(
            request
        );

        Assert.Equal(CalculationStatus.Success, result.Status);
        Assert.NotNull(result.Data);
        Assert.Equal(39.12m, result.Data.Co2YieldGPerLiterOfAddition.Value);
        Assert.Equal(1895.4m, result.Data.RequiredAdditionVolumeMl.Value);
        Assert.Equal(21895.4m, result.Data.ResultingTotalVolumeMl.Value);
        Assert.Contains(
            result.FormulasUsed,
            f => f.FormulaKey == "speise_kraeusen_braukaiser" && f.FormulaVersion == "1.0.0"
        );
    }

    [Fact]
    public void CalculateSpeiseOrKraeusen_KraeusenMissingCurrentGravity_ReturnsUnavailable()
    {
        SpeiseKraeusenRequest request = new(
            BeerVolumeMl: 20000m,
            TargetCo2Volumes: 2.50m,
            Mode: SpeiseKraeusenMode.Kraeusen,
            MaxFermentationTempC: 20.0m,
            FinalGravitySg: 1.010m,
            KraeusenCurrentGravitySg: null
        );

        CalculationResult<SpeiseKraeusenData> result = this.calculator.CalculateSpeiseOrKraeusen(
            request
        );

        Assert.Equal(CalculationStatus.Unavailable, result.Status);
        Assert.Contains(
            result.MissingInputs,
            m => m.Code == DiagnosticCodes.MissingKraeusenCurrentGravity
        );
    }

    // Reference: ASBC / Zahm & Nagel (1950) carbonation chart
    [Theory]
    [InlineData(4.0, 2.50, 0.818, 11.86)]
    [InlineData(10.0, 2.50, 1.210, 17.56)]
    [InlineData(20.0, 2.50, 1.906, 27.65)]
    public void CalculateForcedCarbonationPressure_MatchesZahmNagelReferenceAndRoundTrips(
        double tempC,
        double targetVol,
        double expectedBar,
        double expectedPsi
    )
    {
        CalculationResult<ForcedCarbonationPressureData> fwd =
            this.calculator.CalculateForcedCarbonationPressure(
                new ForcedCarbonationPressureRequest((decimal)targetVol, (decimal)tempC)
            );

        Assert.Equal(CalculationStatus.Success, fwd.Status);
        Assert.NotNull(fwd.Data);
        Assert.Equal((decimal)expectedBar, fwd.Data.PressureBar.Value);
        Assert.Equal((decimal)expectedPsi, fwd.Data.PressurePsi.Value);
        Assert.Contains(
            fwd.FormulasUsed,
            f => f.FormulaKey == "forced_carbonation_zahm_nagel" && f.FormulaVersion == "1.0.0"
        );

        CalculationResult<Co2FromPressureData> inv =
            this.calculator.CalculateCo2VolumesFromPressure(
                new Co2FromPressureRequest(
                    PressureBar: fwd.Data.PressureBar.Value,
                    BeerTempC: (decimal)tempC
                )
            );

        Assert.Equal(CalculationStatus.Success, inv.Status);
        Assert.NotNull(inv.Data?.EquilibriumCo2Volumes.Value);
        Assert.InRange(
            Math.Abs(inv.Data.EquilibriumCo2Volumes.Value.Value - (decimal)targetVol),
            0m,
            0.005m
        );
    }

    [Fact]
    public void CalculateForcedCarbonationPressure_HighAltitude_IncreasesGaugePressure()
    {
        CalculationResult<ForcedCarbonationPressureData> seaLevel =
            this.calculator.CalculateForcedCarbonationPressure(
                new ForcedCarbonationPressureRequest(2.50m, 4.0m, AltitudeMeters: 0m)
            );
        CalculationResult<ForcedCarbonationPressureData> denver =
            this.calculator.CalculateForcedCarbonationPressure(
                new ForcedCarbonationPressureRequest(2.50m, 4.0m, AltitudeMeters: 1600m)
            );

        Assert.Equal(CalculationStatus.Success, seaLevel.Status);
        Assert.Equal(CalculationStatus.Success, denver.Status);
        Assert.True(denver.Data!.PressureBar.Value > seaLevel.Data!.PressureBar.Value + 0.15m);
        Assert.True(denver.Data.AltitudeCompensationBar.Value > 0.15m);
    }

    [Fact]
    public void CalculateCo2VolumesFromPressure_MissingBeerTemp_ReturnsUnavailableWithoutHiddenZeroDefault()
    {
        Co2FromPressureRequest request = new(PressureBar: 1.0m, BeerTempC: null);

        CalculationResult<Co2FromPressureData> result =
            this.calculator.CalculateCo2VolumesFromPressure(request);

        Assert.Equal(CalculationStatus.Unavailable, result.Status);
        Assert.Null(result.Data);
        CalculationDiagnostic missing = Assert.Single(result.MissingInputs);
        Assert.Equal(DiagnosticCodes.MissingBeerTemperature, missing.Code);
        Assert.Equal(nameof(Co2FromPressureRequest.BeerTempC), missing.Field);
    }

    [Fact]
    public void ForcedCarbonationAndInverse_SubAtmosphericGaugePressure_RoundTripsSymmetricallyAndRejectsBelowVacuum()
    {
        CalculationResult<ForcedCarbonationPressureData> fwd =
            this.calculator.CalculateForcedCarbonationPressure(
                new ForcedCarbonationPressureRequest(1.00m, 0.0m)
            );

        Assert.Equal(CalculationStatus.Success, fwd.Status);
        Assert.NotNull(fwd.Data);
        Assert.Equal(-0.421m, fwd.Data.PressureBar.Value);
        Assert.Contains(fwd.Warnings, w => w.Code == DiagnosticCodes.NegativeCalculatedPressure);

        CalculationResult<Co2FromPressureData> inv =
            this.calculator.CalculateCo2VolumesFromPressure(
                new Co2FromPressureRequest(PressureBar: fwd.Data.PressureBar.Value, BeerTempC: 0.0m)
            );

        Assert.Equal(CalculationStatus.Success, inv.Status);
        Assert.NotNull(inv.Data);
        Assert.Equal(1.000m, inv.Data.EquilibriumCo2Volumes.Value);
        Assert.Contains(inv.Warnings, w => w.Code == DiagnosticCodes.NegativeCalculatedPressure);

        CalculationResult<Co2FromPressureData> belowVacuum =
            this.calculator.CalculateCo2VolumesFromPressure(
                new Co2FromPressureRequest(PressureBar: -1.5m, BeerTempC: 0.0m)
            );
        Assert.Equal(CalculationStatus.InvalidInput, belowVacuum.Status);
        Assert.Contains(belowVacuum.Errors, e => e.Code == DiagnosticCodes.OutOfRangePressure);
    }
}
