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

public sealed class MeasurementCorrectionRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid MeasurementRevisionId { get; set; }
    public Guid BrewSessionId { get; set; }
    public Guid? OriginalExtractRevisionId { get; set; }
    public string FormulaKey { get; set; } = null!;
    public string FormulaVersion { get; set; } = null!;
    public decimal? CorrectedValue { get; set; }
    public string? CorrectedUnit { get; set; }
    public decimal? OriginalExtractBrix { get; set; }
    public string State { get; set; } = null!;
    public string? UnavailableReason { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public AppUserRow AppUser { get; set; } = null!;
    public MeasurementRevisionRow MeasurementRevisionByUserIdBrewSessionIdMeasurementRevisionId { get; set; } =
        null!;
    public MeasurementRevisionRow? MeasurementRevisionByUserIdBrewSessionIdOriginalExtractRevisionId { get; set; }
    public ICollection<CalculationMeasurementInputRow> CalculationMeasurementInputItems { get; set; } =
        new List<CalculationMeasurementInputRow>();
}
