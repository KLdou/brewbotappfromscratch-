using BrewBotApp.Application.WaterChemistry;
using BrewBotApp.BrewingCalculations.Carbonation;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.MashAndBoil;
using BrewBotApp.BrewingCalculations.Measurements;
using BrewBotApp.BrewingCalculations.Recipes;
using BrewBotApp.BrewingCalculations.Units;
using BrewBotApp.BrewingCalculations.Volumes;
using BrewBotApp.BrewingCalculations.Water;
using BrewBotApp.BrewingCalculations.Yeast;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests;

public sealed class MashPhCorrectionRegistrationTests
{
    [Fact]
    public async Task AddBrewBotApplication_RegistersAllEightCalculatorsAndGuardedMashPhCorrectionService_WithoutPersistence()
    {
        var services = new ServiceCollection().AddBrewBotApplication();

        await using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true }
        );
        await using var scope = provider.CreateAsyncScope();

        Assert.IsType<CarbonationCalculator>(
            scope.ServiceProvider.GetRequiredService<ICarbonationCalculator>()
        );
        Assert.IsType<MashAndBoilAdjustmentCalculator>(
            scope.ServiceProvider.GetRequiredService<IMashAndBoilAdjustmentCalculator>()
        );
        Assert.IsType<MeasurementCorrectionCalculator>(
            scope.ServiceProvider.GetRequiredService<IMeasurementCorrectionCalculator>()
        );
        Assert.IsType<BrewRecipeAndBatchCalculator>(
            scope.ServiceProvider.GetRequiredService<IBrewRecipeAndBatchCalculator>()
        );
        Assert.IsType<UnitConversionCalculator>(
            scope.ServiceProvider.GetRequiredService<IUnitConversionCalculator>()
        );
        Assert.IsType<BrewVolumeAndEquipmentCalculator>(
            scope.ServiceProvider.GetRequiredService<IBrewVolumeAndEquipmentCalculator>()
        );
        Assert.IsType<WaterChemistryCalculator>(
            scope.ServiceProvider.GetRequiredService<IWaterChemistryCalculator>()
        );
        Assert.IsType<YeastPitchingCalculator>(
            scope.ServiceProvider.GetRequiredService<IYeastPitchingCalculator>()
        );

        IMashPhCorrectionService service =
            scope.ServiceProvider.GetRequiredService<IMashPhCorrectionService>();
        Assert.IsType<MashPhCorrectionService>(service);

        MashPhCorrectionRequest request = new(
            MeasuredMashPhRoomTemp: 5.80m,
            TargetMashPhRoomTemp: 5.40m,
            MashVolumeMl: 10000m,
            TotalGrainBufferingMeqPerPh: 225.0m,
            AcidType: AcidType.Lactic,
            AcidConcentrationPercent: 88.0m,
            AcidConcentrationBasis: AcidConcentrationBasis.MassFraction,
            AcidDensityGPerMl: 1.20568m
        );

        CalculationResult<MashPhCorrectionData> guardedResult = service.Calculate(
            new WaterProfile(Ph: 7.2m),
            request
        );
        Assert.Equal(CalculationStatus.Unavailable, guardedResult.Status);
        Assert.Null(guardedResult.Data);
        Assert.Contains(
            guardedResult.MissingInputs,
            m => m.Code == DiagnosticCodes.UnknownWaterSource
        );

        CalculationResult<MashPhCorrectionData> calculatedResult = service.Calculate(
            new WaterProfile(0m, 0m, 0m, 0m, 0m, 0m),
            request
        );
        Assert.Equal(CalculationStatus.Success, calculatedResult.Status);
        Assert.NotNull(calculatedResult.Data);
        Assert.Equal(9.48m, calculatedResult.Data.RequiredAcidMassG.Value);
    }
}
