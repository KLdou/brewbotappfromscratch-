using System;
using System.Collections.Generic;
using System.Globalization;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Internal;

namespace BrewBotApp.BrewingCalculations.Units;

public sealed class UnitConversionCalculator : IUnitConversionCalculator
{
    private const decimal absoluteZeroC = -273.15m;
    private const decimal mlPerLiter = 1000m;
    private const decimal mlPerUsGallon = 3785.411784m;
    private const decimal mlPerUsQuart = 946.352946m;
    private const decimal mlPerUsFluidOunce = 29.5735295625m;
    private const decimal gramsPerKilogram = 1000m;
    private const decimal gramsPerPound = 453.59237m;
    private const decimal gramsPerOunce = 28.349523125m;
    private const decimal barPerPsi = 0.0689475729m;
    private const decimal kpaPerBar = 100m;
    private const decimal ebcPerSrm = 1.97m;
    private const decimal minGaugePressureBar = -1.01325m;

    private static readonly string[] allowedTemperatureUnits = ["Celsius", "Fahrenheit", "Kelvin"];
    private static readonly string[] allowedVolumeUnits =
    [
        "Milliliter",
        "Liter",
        "UsFluidOunce",
        "UsQuart",
        "UsGallon",
    ];
    private static readonly string[] allowedMassUnits = ["Gram", "Kilogram", "Ounce", "Pound"];
    private static readonly string[] allowedPressureUnits = ["Bar", "Psi", "Kilopascal"];
    private static readonly string[] allowedColorUnits = ["Ebc", "Srm"];

    private static readonly FormulaMetadata temperatureConversionFormula = new(
        "unit_conversion_temperature",
        "1.0.0",
        "SI / NIST exact temperature conversion (°F = 1.8*°C + 32; K = °C + 273.15)",
        "Temperature conversion between °C, °F, and K"
    );

    private static readonly FormulaMetadata volumeConversionFormula = new(
        "unit_conversion_volume",
        "1.0.0",
        "NIST Handbook 44 exact US customary volume definitions (1 US gal = 3785.411784 ml)",
        "Volume conversion between ml, L, US fl oz, US qt, and US gal"
    );

    private static readonly FormulaMetadata massConversionFormula = new(
        "unit_conversion_mass",
        "1.0.0",
        "International Yard and Pound Agreement (1959) exact mass definitions (1 lb = 453.59237 g)",
        "Mass conversion between g, kg, oz, and lb"
    );

    private static readonly FormulaMetadata pressureConversionFormula = new(
        "unit_conversion_pressure",
        "1.0.0",
        "NIST exact pressure definitions (1 psi = 0.0689475729 bar; 1 bar = 100 kPa)",
        "Pressure conversion between bar, psi, and kPa"
    );

    private static readonly FormulaMetadata colorConversionFormula = new(
        "unit_conversion_color_ebc_srm",
        "1.0.0",
        "ASBC / EBC standard color relation (EBC = 1.97 * SRM; SRM = EBC / 1.97)",
        "Beer color conversion between EBC and SRM"
    );

    public CalculationResult<TemperatureConversionData> ConvertTemperature(
        TemperatureConversionRequest request
    )
    {
        ArgumentNullException.ThrowIfNull(request);

        List<CalculationDiagnostic> errors = [];
        List<FormulaMetadata> formulas = [temperatureConversionFormula];

        if (!Enum.IsDefined(request.SourceUnit))
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.IncompatibleUnit,
                    DiagnosticSeverity.Error,
                    nameof(request.SourceUnit),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Unsupported TemperatureUnit '{request.SourceUnit}'."
                    ),
                    AllowedValues: allowedTemperatureUnits
                )
            );
            return BuildResult<TemperatureConversionData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                errors
            );
        }

        decimal celsius = request.SourceUnit switch
        {
            TemperatureUnit.Celsius => request.Value,
            TemperatureUnit.Fahrenheit => (request.Value - 32m) / 1.8m,
            _ => request.Value - 273.15m,
        };

        if (celsius < absoluteZeroC)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangeTemperature,
                    DiagnosticSeverity.Error,
                    nameof(request.Value),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Temperature ({request.Value:0.##} {request.SourceUnit}) is below absolute zero ({absoluteZeroC:0.00} °C)."
                    )
                )
            );
            return BuildResult<TemperatureConversionData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                errors
            );
        }

        decimal fahrenheit = (celsius * 1.8m) + 32m;
        decimal kelvin = celsius + 273.15m;

        TemperatureConversionData data = new(
            request.Value,
            request.SourceUnit,
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(celsius, 2),
                "°C",
                temperatureConversionFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(fahrenheit, 2),
                "°F",
                temperatureConversionFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(kelvin, 2),
                "K",
                temperatureConversionFormula
            )
        );

        return BuildResult(CalculationStatus.Success, data, formulas, errors);
    }

    public CalculationResult<VolumeConversionData> ConvertVolume(VolumeConversionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        List<CalculationDiagnostic> errors = [];
        List<FormulaMetadata> formulas = [volumeConversionFormula];

        if (!Enum.IsDefined(request.SourceUnit))
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.IncompatibleUnit,
                    DiagnosticSeverity.Error,
                    nameof(request.SourceUnit),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Unsupported VolumeUnit '{request.SourceUnit}'."
                    ),
                    AllowedValues: allowedVolumeUnits
                )
            );
            return BuildResult<VolumeConversionData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                errors
            );
        }

        if (request.Value < 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NegativeVolume,
                    DiagnosticSeverity.Error,
                    nameof(request.Value),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Volume ({request.Value:0.##} {request.SourceUnit}) cannot be negative."
                    )
                )
            );
            return BuildResult<VolumeConversionData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                errors
            );
        }

        decimal ml = request.SourceUnit switch
        {
            VolumeUnit.Milliliter => request.Value,
            VolumeUnit.Liter => request.Value * mlPerLiter,
            VolumeUnit.UsFluidOunce => request.Value * mlPerUsFluidOunce,
            VolumeUnit.UsQuart => request.Value * mlPerUsQuart,
            _ => request.Value * mlPerUsGallon,
        };

        VolumeConversionData data = new(
            request.Value,
            request.SourceUnit,
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(ml, 2),
                "ml",
                volumeConversionFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(ml / mlPerLiter, 4),
                "L",
                volumeConversionFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(ml / mlPerUsFluidOunce, 3),
                "fl oz",
                volumeConversionFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(ml / mlPerUsQuart, 4),
                "qt",
                volumeConversionFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(ml / mlPerUsGallon, 4),
                "gal",
                volumeConversionFormula
            )
        );

        return BuildResult(CalculationStatus.Success, data, formulas, errors);
    }

    public CalculationResult<MassConversionData> ConvertMass(MassConversionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        List<CalculationDiagnostic> errors = [];
        List<FormulaMetadata> formulas = [massConversionFormula];

        if (!Enum.IsDefined(request.SourceUnit))
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.IncompatibleUnit,
                    DiagnosticSeverity.Error,
                    nameof(request.SourceUnit),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Unsupported MassUnit '{request.SourceUnit}'."
                    ),
                    AllowedValues: allowedMassUnits
                )
            );
            return BuildResult<MassConversionData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                errors
            );
        }

        if (request.Value < 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.NegativeMass,
                    DiagnosticSeverity.Error,
                    nameof(request.Value),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Mass ({request.Value:0.##} {request.SourceUnit}) cannot be negative."
                    )
                )
            );
            return BuildResult<MassConversionData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                errors
            );
        }

        decimal grams = request.SourceUnit switch
        {
            MassUnit.Gram => request.Value,
            MassUnit.Kilogram => request.Value * gramsPerKilogram,
            MassUnit.Ounce => request.Value * gramsPerOunce,
            _ => request.Value * gramsPerPound,
        };

        MassConversionData data = new(
            request.Value,
            request.SourceUnit,
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(grams, 2),
                "g",
                massConversionFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(grams / gramsPerKilogram, 4),
                "kg",
                massConversionFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(grams / gramsPerOunce, 4),
                "oz",
                massConversionFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(grams / gramsPerPound, 4),
                "lb",
                massConversionFormula
            )
        );

        return BuildResult(CalculationStatus.Success, data, formulas, errors);
    }

    public CalculationResult<PressureConversionData> ConvertPressure(
        PressureConversionRequest request
    )
    {
        ArgumentNullException.ThrowIfNull(request);

        List<CalculationDiagnostic> errors = [];
        List<FormulaMetadata> formulas = [pressureConversionFormula];

        if (!Enum.IsDefined(request.SourceUnit))
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.IncompatibleUnit,
                    DiagnosticSeverity.Error,
                    nameof(request.SourceUnit),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Unsupported PressureUnit '{request.SourceUnit}'."
                    ),
                    AllowedValues: allowedPressureUnits
                )
            );
            return BuildResult<PressureConversionData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                errors
            );
        }

        decimal bar = request.SourceUnit switch
        {
            PressureUnit.Bar => request.Value,
            PressureUnit.Psi => request.Value * barPerPsi,
            _ => request.Value / kpaPerBar,
        };

        if (bar < minGaugePressureBar)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangePressure,
                    DiagnosticSeverity.Error,
                    nameof(request.Value),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Pressure ({request.Value:0.###} {request.SourceUnit}) is below absolute vacuum ({minGaugePressureBar:0.#####} bar gauge)."
                    )
                )
            );
            return BuildResult<PressureConversionData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                errors
            );
        }

        PressureConversionData data = new(
            request.Value,
            request.SourceUnit,
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(bar, 4),
                "bar",
                pressureConversionFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(bar / barPerPsi, 2),
                "psi",
                pressureConversionFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(bar * kpaPerBar, 2),
                "kPa",
                pressureConversionFormula
            )
        );

        return BuildResult(CalculationStatus.Success, data, formulas, errors);
    }

    public CalculationResult<ColorConversionData> ConvertColor(ColorConversionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        List<CalculationDiagnostic> errors = [];
        List<FormulaMetadata> formulas = [colorConversionFormula];

        if (!Enum.IsDefined(request.SourceUnit))
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.IncompatibleUnit,
                    DiagnosticSeverity.Error,
                    nameof(request.SourceUnit),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Unsupported ColorUnit '{request.SourceUnit}'."
                    ),
                    AllowedValues: allowedColorUnits
                )
            );
            return BuildResult<ColorConversionData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                errors
            );
        }

        if (request.Value < 0m)
        {
            errors.Add(
                new CalculationDiagnostic(
                    DiagnosticCodes.OutOfRangeColor,
                    DiagnosticSeverity.Error,
                    nameof(request.Value),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Color ({request.Value:0.##} {request.SourceUnit}) cannot be negative."
                    )
                )
            );
            return BuildResult<ColorConversionData>(
                CalculationStatus.InvalidInput,
                null,
                formulas,
                errors
            );
        }

        decimal ebc =
            request.SourceUnit == ColorUnit.Ebc ? request.Value : request.Value * ebcPerSrm;
        decimal srm =
            request.SourceUnit == ColorUnit.Srm ? request.Value : request.Value / ebcPerSrm;

        ColorConversionData data = new(
            request.Value,
            request.SourceUnit,
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(ebc, 2),
                "EBC",
                colorConversionFormula
            ),
            CalculatedMetricFactory.Calculated(
                DecimalMath.Round(srm, 2),
                "SRM",
                colorConversionFormula
            )
        );

        return BuildResult(CalculationStatus.Success, data, formulas, errors);
    }

    private static CalculationResult<TData> BuildResult<TData>(
        CalculationStatus status,
        TData? data,
        List<FormulaMetadata> formulas,
        List<CalculationDiagnostic> errors
    )
    {
        return new CalculationResult<TData>(status, data, formulas, [], errors, [], []);
    }
}
