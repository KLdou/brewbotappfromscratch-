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

public sealed class BrewEventRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid BrewSessionId { get; set; }
    public Guid OperationId { get; set; }
    public string Kind { get; set; } = null!;
    public DateTimeOffset? OccurredAt { get; set; }
    public string Description { get; set; } = null!;
    public Guid? StepId { get; set; }
    public Guid? UsageId { get; set; }
    public Guid? MeasurementId { get; set; }
    public JsonDocument? Metadata { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public AppUserRow AppUser { get; set; } = null!;
    public BrewSessionRow BrewSession { get; set; } = null!;
    public DomainOperationRow DomainOperation { get; set; } = null!;
    public BrewSessionStepRow? BrewSessionStep { get; set; }
    public BrewIngredientUsageRow? BrewIngredientUsage { get; set; }
    public BrewMeasurementRow? BrewMeasurement { get; set; }
    public ICollection<BrewEquipmentUseRow> BrewEquipmentUseItems { get; set; } =
        new List<BrewEquipmentUseRow>();
}
