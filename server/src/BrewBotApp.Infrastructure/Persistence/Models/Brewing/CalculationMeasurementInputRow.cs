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

public sealed class CalculationMeasurementInputRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid CalculationId { get; set; }
    public Guid BrewSessionId { get; set; }
    public Guid MeasurementRevisionId { get; set; }
    public Guid? CorrectionId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string? Role { get; set; }
    public AppUserRow AppUser { get; set; } = null!;
    public BrewCalculationRow BrewCalculation { get; set; } = null!;
    public MeasurementRevisionRow MeasurementRevision { get; set; } = null!;
    public MeasurementCorrectionRow? MeasurementCorrection { get; set; }
}
