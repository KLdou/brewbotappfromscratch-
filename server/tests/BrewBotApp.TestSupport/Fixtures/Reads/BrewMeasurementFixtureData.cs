using System.Security.Cryptography;
using System.Text;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;

namespace BrewBotApp.TestSupport.Fixtures.Reads;

public static class BrewMeasurementFixtureData
{
    private static readonly DateTimeOffset recordingBase = new(
        2026,
        10,
        16,
        9,
        0,
        0,
        TimeSpan.Zero
    );

    private static readonly DateOnly d13 = new(2026, 10, 13);
    private static readonly DateOnly d14 = new(2026, 10, 14);
    private static readonly DateOnly d15 = new(2026, 10, 15);
    private static readonly Guid s5ActualStepId = Guid.Parse(
        "0000002e-0000-0000-0000-000000000003"
    );

    public static IReadOnlyList<BrewMeasurementRow> CreateMeasurements() =>
        [
            MeasurementHeader(1, BrewPlanFixtureIds.Session2, "Density", 2, 1, 2),
            MeasurementHeader(2, BrewPlanFixtureIds.Session2, "Density", 3, 3, 3),
            MeasurementHeader(3, BrewPlanFixtureIds.Session2, "Density", 4, 4, 4),
            MeasurementHeader(4, BrewPlanFixtureIds.Session2, "Density", 5, 5, 5),
            MeasurementHeader(5, BrewPlanFixtureIds.Session2, "Volume", 6, 6, 6),
            MeasurementHeader(6, BrewPlanFixtureIds.Session2, "PH", 7, 7, 7),
            MeasurementHeader(7, BrewPlanFixtureIds.Session2, "Density", 9, 8, 9),
            MeasurementHeader(8, BrewPlanFixtureIds.Session2, "Other", null, 0, 0),
            MeasurementHeader(9, BrewPlanFixtureIds.Session4, "Density", 10, 10, 10),
            MeasurementHeader(10, BrewPlanFixtureIds.Session5, "Temperature", 11, 11, 11),
        ];

    public static IReadOnlyList<MeasurementRevisionRow> CreateRevisions() =>
        [
            Revision(
                number: 1,
                measurementNumber: 1,
                sessionId: BrewPlanFixtureIds.Session2,
                revisionNumber: 1,
                rawValue: 12.125m,
                rawUnit: "Brix",
                stage: "PostBoil",
                method: "Refractometer",
                observedOn: d13,
                observedAt: null,
                fermentationContext: "BeforeAlcohol",
                deviceId: ReadFixtureIds.OwnerAEquipmentDeviceRefractometer,
                deviceNameSnapshot: "Fixture Refractometer at Use",
                withRefractometerCalibration: true
            ),
            Revision(
                number: 2,
                measurementNumber: 1,
                sessionId: BrewPlanFixtureIds.Session2,
                revisionNumber: 2,
                rawValue: 12.375m,
                rawUnit: "Brix",
                stage: "IntoFermenter",
                method: "Refractometer",
                observedOn: d13,
                observedAt: null,
                fermentationContext: "BeforeAlcohol",
                deviceId: ReadFixtureIds.OwnerAEquipmentDeviceRefractometer,
                deviceNameSnapshot: "Fixture Refractometer at Use",
                withRefractometerCalibration: true,
                notes: "Corrected original reading"
            ),
            Revision(
                number: 3,
                measurementNumber: 2,
                sessionId: BrewPlanFixtureIds.Session2,
                revisionNumber: 1,
                rawValue: 6.234567891234m,
                rawUnit: "Brix",
                stage: "Fermentation",
                method: "Refractometer",
                observedOn: d14,
                observedAt: Utc(2026, 10, 14, 5, 15),
                fermentationContext: "AlcoholPresent",
                deviceId: ReadFixtureIds.OwnerAEquipmentDeviceRefractometer,
                deviceNameSnapshot: "Fixture Refractometer at Use",
                withRefractometerCalibration: true
            ),
            Revision(
                number: 4,
                measurementNumber: 3,
                sessionId: BrewPlanFixtureIds.Session2,
                revisionNumber: 1,
                rawValue: 1.011m,
                rawUnit: "SG",
                stage: "Fermentation",
                method: "Hydrometer",
                observedOn: d15,
                observedAt: null,
                fermentationContext: "AlcoholPresent",
                deviceId: ReadFixtureIds.OwnerAEquipmentDeviceArchived,
                deviceNameSnapshot: "Fixture Archived Hydrometer at Use"
            ),
            Revision(
                number: 5,
                measurementNumber: 4,
                sessionId: BrewPlanFixtureIds.Session2,
                revisionNumber: 1,
                rawValue: 1.013m,
                rawUnit: "SG",
                stage: "Fermentation",
                method: "Hydrometer",
                observedOn: d14,
                observedAt: Utc(2026, 10, 14, 5, 15),
                fermentationContext: "AlcoholPresent"
            ),
            Revision(
                number: 6,
                measurementNumber: 5,
                sessionId: BrewPlanFixtureIds.Session2,
                revisionNumber: 1,
                rawValue: 21450.125m,
                rawUnit: "ml",
                stage: "PreBoil",
                method: "Volumetric",
                observedOn: d13,
                observedAt: Utc(2026, 10, 13, 10, 0),
                fermentationContext: "BeforeAlcohol"
            ),
            Revision(
                number: 7,
                measurementNumber: 6,
                sessionId: BrewPlanFixtureIds.Session2,
                revisionNumber: 1,
                rawValue: 5.31m,
                rawUnit: "pH",
                stage: "Mash",
                method: "PhMeter",
                observedOn: d13,
                observedAt: null,
                fermentationContext: "BeforeAlcohol"
            ),
            Revision(
                number: 8,
                measurementNumber: 7,
                sessionId: BrewPlanFixtureIds.Session2,
                revisionNumber: 1,
                rawValue: 1.019m,
                rawUnit: "SG",
                stage: "Fermentation",
                method: "Hydrometer",
                observedOn: d14,
                observedAt: null,
                fermentationContext: "AlcoholPresent"
            ),
            Revision(
                number: 9,
                measurementNumber: 7,
                sessionId: BrewPlanFixtureIds.Session2,
                revisionNumber: 2,
                rawValue: 1.019m,
                rawUnit: "SG",
                stage: "Fermentation",
                method: "Hydrometer",
                observedOn: d14,
                observedAt: null,
                fermentationContext: "AlcoholPresent",
                isVoid: true,
                notes: "Duplicate reading voided"
            ),
            Revision(
                number: 10,
                measurementNumber: 9,
                sessionId: BrewPlanFixtureIds.Session4,
                revisionNumber: 1,
                rawValue: 1.050m,
                rawUnit: "SG",
                stage: "PostBoil",
                method: "Hydrometer",
                observedOn: d13,
                observedAt: Utc(2026, 10, 13, 9, 45),
                fermentationContext: "BeforeAlcohol"
            ),
            Revision(
                number: 11,
                measurementNumber: 10,
                sessionId: BrewPlanFixtureIds.Session5,
                revisionNumber: 1,
                rawValue: 0m,
                rawUnit: "C",
                stage: "Unknown",
                method: "Thermometer",
                observedOn: d13,
                observedAt: Utc(2026, 10, 13, 9, 20),
                fermentationContext: "Unknown",
                stepId: s5ActualStepId
            ),
        ];

    public static IReadOnlyList<MeasurementCorrectionRow> CreateCorrections() =>
        [
            Correction(
                number: 1,
                rawRevisionNumber: 3,
                formulaKey: "fixture-fermentation-gravity",
                formulaVersion: "1",
                state: "Calculated",
                correctedValue: 1.012345678912m,
                correctedUnit: "SG",
                originalExtractRevisionNumber: 2,
                originalExtractBrix: 12.375m,
                unavailableReason: null,
                createdMinutes: 25
            ),
            Correction(
                number: 2,
                rawRevisionNumber: 3,
                formulaKey: "fixture-fermentation-gravity",
                formulaVersion: "2",
                state: "Calculated",
                correctedValue: 1.013m,
                correctedUnit: "SG",
                originalExtractRevisionNumber: 2,
                originalExtractBrix: 12.375m,
                unavailableReason: null,
                createdMinutes: 25
            ),
            Correction(
                number: 3,
                rawRevisionNumber: 3,
                formulaKey: "fixture-temperature",
                formulaVersion: "1",
                state: "Unavailable",
                correctedValue: null,
                correctedUnit: null,
                originalExtractRevisionNumber: null,
                originalExtractBrix: null,
                unavailableReason: "MissingReferenceTemperature",
                createdMinutes: 26
            ),
            Correction(
                number: 4,
                rawRevisionNumber: 1,
                formulaKey: "fixture-instrument",
                formulaVersion: "1",
                state: "Calculated",
                correctedValue: 12m,
                correctedUnit: "Brix",
                originalExtractRevisionNumber: null,
                originalExtractBrix: null,
                unavailableReason: null,
                createdMinutes: 1
            ),
        ];

    public static IReadOnlyList<BrewMeasurementSelectionRow> CreateSelections() =>
        [
            Selection(number: 1, measurementNumber: 1, role: "OG"),
            Selection(number: 2, measurementNumber: 2, role: "FG"),
            Selection(number: 3, measurementNumber: 5, role: "PreBoilVolume"),
        ];

    public static IReadOnlyList<DomainOperationRow> CreateOperations() =>
        [
            Operation(
                1,
                "FixtureRecordMeasurement",
                BrewPlanFixtureIds.Plan4,
                BrewPlanFixtureIds.Session2
            ),
            Operation(
                2,
                "FixtureCorrectMeasurement",
                BrewPlanFixtureIds.Plan4,
                BrewPlanFixtureIds.Session2
            ),
            Operation(
                3,
                "FixtureRecordMeasurement",
                BrewPlanFixtureIds.Plan4,
                BrewPlanFixtureIds.Session2
            ),
            Operation(
                4,
                "FixtureRecordMeasurement",
                BrewPlanFixtureIds.Plan4,
                BrewPlanFixtureIds.Session2
            ),
            Operation(
                5,
                "FixtureRecordMeasurement",
                BrewPlanFixtureIds.Plan4,
                BrewPlanFixtureIds.Session2
            ),
            Operation(
                6,
                "FixtureRecordMeasurement",
                BrewPlanFixtureIds.Plan4,
                BrewPlanFixtureIds.Session2
            ),
            Operation(
                7,
                "FixtureRecordMeasurement",
                BrewPlanFixtureIds.Plan4,
                BrewPlanFixtureIds.Session2
            ),
            Operation(
                8,
                "FixtureRecordMeasurement",
                BrewPlanFixtureIds.Plan4,
                BrewPlanFixtureIds.Session2
            ),
            Operation(
                9,
                "FixtureVoidMeasurement",
                BrewPlanFixtureIds.Plan4,
                BrewPlanFixtureIds.Session2
            ),
            Operation(
                10,
                "FixtureRecordMeasurement",
                BrewPlanFixtureIds.Plan6,
                BrewPlanFixtureIds.Session4
            ),
            Operation(
                11,
                "FixtureRecordMeasurement",
                BrewPlanFixtureIds.Plan7,
                BrewPlanFixtureIds.Session5
            ),
            Operation(
                12,
                "FixtureSelectMeasurement",
                BrewPlanFixtureIds.Plan4,
                BrewPlanFixtureIds.Session2
            ),
            Operation(
                13,
                "FixtureSelectMeasurement",
                BrewPlanFixtureIds.Plan4,
                BrewPlanFixtureIds.Session2
            ),
            Operation(
                14,
                "FixtureSelectMeasurement",
                BrewPlanFixtureIds.Plan4,
                BrewPlanFixtureIds.Session2
            ),
        ];

    private static BrewMeasurementRow MeasurementHeader(
        int number,
        Guid sessionId,
        string kind,
        int? currentRevisionNumber,
        int createdMinutes,
        int updatedMinutes
    ) =>
        new()
        {
            Id = Id("36", number),
            UserId = ReadFixtureIds.OwnerA,
            BrewSessionId = sessionId,
            Kind = kind,
            CurrentRevisionId = currentRevisionNumber is { } revisionNumber
                ? Id("37", revisionNumber)
                : null,
            CreatedAt = Time(createdMinutes),
            UpdatedAt = Time(updatedMinutes),
            ConcurrencyVersion = 1L,
        };

    private static MeasurementRevisionRow Revision(
        int number,
        int measurementNumber,
        Guid sessionId,
        int revisionNumber,
        decimal rawValue,
        string rawUnit,
        string stage,
        string method,
        DateOnly observedOn,
        DateTimeOffset? observedAt,
        string fermentationContext,
        Guid? deviceId = null,
        string? deviceNameSnapshot = null,
        bool withRefractometerCalibration = false,
        Guid? stepId = null,
        bool isVoid = false,
        string? notes = null
    ) =>
        new()
        {
            Id = Id("37", number),
            UserId = ReadFixtureIds.OwnerA,
            MeasurementId = Id("36", measurementNumber),
            BrewSessionId = sessionId,
            RevisionNumber = revisionNumber,
            OperationId = Id("3a", number),
            RawValue = rawValue,
            RawUnit = rawUnit,
            Stage = stage,
            StepId = stepId,
            Method = method,
            DeviceId = deviceId,
            DeviceNameSnapshot = deviceNameSnapshot,
            TemperatureC = withRefractometerCalibration ? 20.5m : null,
            ObservedOn = observedOn,
            ObservedAt = observedAt,
            ObservedTimeZone = "Europe/Minsk",
            TimePrecision = observedAt is null ? "Date" : "Instant",
            FermentationContext = fermentationContext,
            InstrumentOffset = withRefractometerCalibration ? -0.25m : null,
            InstrumentOffsetUnit = withRefractometerCalibration ? "Brix" : null,
            CalibrationTemperatureC = withRefractometerCalibration ? 19.5m : null,
            WortCorrectionFactor = withRefractometerCalibration ? 1.08m : null,
            IsVoid = isVoid,
            Notes = notes,
            CreatedAt = Time(number),
        };

    private static MeasurementCorrectionRow Correction(
        int number,
        int rawRevisionNumber,
        string formulaKey,
        string formulaVersion,
        string state,
        decimal? correctedValue,
        string? correctedUnit,
        int? originalExtractRevisionNumber,
        decimal? originalExtractBrix,
        string? unavailableReason,
        int createdMinutes
    ) =>
        new()
        {
            Id = Id("38", number),
            UserId = ReadFixtureIds.OwnerA,
            MeasurementRevisionId = Id("37", rawRevisionNumber),
            BrewSessionId = BrewPlanFixtureIds.Session2,
            OriginalExtractRevisionId = originalExtractRevisionNumber is { } sourceNumber
                ? Id("37", sourceNumber)
                : null,
            FormulaKey = formulaKey,
            FormulaVersion = formulaVersion,
            CorrectedValue = correctedValue,
            CorrectedUnit = correctedUnit,
            OriginalExtractBrix = originalExtractBrix,
            State = state,
            UnavailableReason = unavailableReason,
            CreatedAt = Time(createdMinutes),
        };

    private static BrewMeasurementSelectionRow Selection(
        int number,
        int measurementNumber,
        string role
    )
    {
        var timestamp = Time(11 + number);
        return new()
        {
            Id = Id("39", number),
            UserId = ReadFixtureIds.OwnerA,
            BrewSessionId = BrewPlanFixtureIds.Session2,
            Role = role,
            MeasurementId = Id("36", measurementNumber),
            OperationId = Id("3a", 11 + number),
            CreatedAt = timestamp,
            UpdatedAt = timestamp,
            ConcurrencyVersion = 1L,
        };
    }

    private static DomainOperationRow Operation(
        int number,
        string kind,
        Guid targetPlanId,
        Guid targetSessionId
    )
    {
        var key = $"fixture-brew-measurement:{number}";
        var timestamp = Time(number);
        return new()
        {
            Id = Id("3a", number),
            UserId = ReadFixtureIds.OwnerA,
            Kind = kind,
            IdempotencyKey = key,
            RequestHash = ComputeSha256Hex(key),
            Status = "Committed",
            TargetPlanId = targetPlanId,
            TargetSessionId = targetSessionId,
            CommittedAt = timestamp,
            CreatedAt = timestamp,
            UpdatedAt = timestamp,
            ConcurrencyVersion = 1L,
        };
    }

    private static Guid Id(string prefix, int number) =>
        Guid.Parse($"000000{prefix}-0000-0000-0000-{number:000000000000}");

    private static DateTimeOffset Time(int minutes) => recordingBase.AddMinutes(minutes);

    private static DateTimeOffset Utc(int year, int month, int day, int hour, int minute) =>
        new(year, month, day, hour, minute, 0, TimeSpan.Zero);

    private static string ComputeSha256Hex(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
}
