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

public sealed class PackagingEntryRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid BrewSessionId { get; set; }
    public string ContainerKind { get; set; } = null!;
    public int FilledCount { get; set; }
    public decimal NominalVolumeMl { get; set; }
    public DateOnly PackagedOn { get; set; }
    public Guid OperationId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public AppUserRow AppUser { get; set; } = null!;
    public BrewSessionRow BrewSession { get; set; } = null!;
    public DomainOperationRow DomainOperation { get; set; } = null!;
}
