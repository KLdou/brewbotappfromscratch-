using System.Text.Json;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.KnowledgeSharing;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Persistence.Models.Stores;
using NpgsqlTypes;

namespace BrewBotApp.Infrastructure.Persistence.Models.Brewing;

public sealed class MeasurementRevisionRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid MeasurementId { get; set; }
    public Guid BrewSessionId { get; set; }
    public int RevisionNumber { get; set; }
    public Guid OperationId { get; set; }
    public decimal RawValue { get; set; }
    public string RawUnit { get; set; } = null!;
    public string Stage { get; set; } = null!;
    public Guid? StepId { get; set; }
    public string Method { get; set; } = null!;
    public Guid? DeviceId { get; set; }
    public string? DeviceNameSnapshot { get; set; }
    public decimal? TemperatureC { get; set; }
    public DateOnly ObservedOn { get; set; }
    public DateTimeOffset? ObservedAt { get; set; }
    public string ObservedTimeZone { get; set; } = null!;
    public string TimePrecision { get; set; } = null!;
    public string FermentationContext { get; set; } = null!;
    public decimal? InstrumentOffset { get; set; }
    public string? InstrumentOffsetUnit { get; set; }
    public decimal? CalibrationTemperatureC { get; set; }
    public decimal? WortCorrectionFactor { get; set; }
    public bool IsVoid { get; set; }
    public string? Notes { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public ICollection<DomainOperationRow> DomainOperationItems { get; set; } =
        new List<DomainOperationRow>();
    public ICollection<BrewMeasurementRow> BrewMeasurementItems { get; set; } =
        new List<BrewMeasurementRow>();
    public AppUserRow AppUser { get; set; } = null!;
    public DomainOperationRow DomainOperation { get; set; } = null!;
    public MeasurementDeviceRow? MeasurementDevice { get; set; }
    public BrewMeasurementRow BrewMeasurement { get; set; } = null!;
    public BrewSessionStepRow? BrewSessionStep { get; set; }
    public ICollection<MeasurementCorrectionRow> MeasurementCorrectionByUserIdBrewSessionIdMeasurementRevisionIdItems { get; set; } =
        new List<MeasurementCorrectionRow>();
    public ICollection<MeasurementCorrectionRow> MeasurementCorrectionByUserIdBrewSessionIdOriginalExtractRevisionIdItems { get; set; } =
        new List<MeasurementCorrectionRow>();
    public ICollection<CalculationMeasurementInputRow> CalculationMeasurementInputItems { get; set; } =
        new List<CalculationMeasurementInputRow>();
}
