using System.Text.Json;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.KnowledgeSharing;
using BrewBotApp.Infrastructure.Persistence.Models.Stores;
using NpgsqlTypes;

namespace BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;

public sealed class RecipeRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string Name { get; set; } = null!;
    public string State { get; set; } = null!;
    public string Visibility { get; set; } = null!;
    public Guid? CurrentVersionId { get; set; }
    public Guid? CopiedFromRecipeId { get; set; }
    public string? InternalNotes { get; set; }
    public string? PublicNotes { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public long ConcurrencyVersion { get; set; }
    public DateTimeOffset? ArchivedAt { get; set; }
    public AppUserRow AppUser { get; set; } = null!;
    public RecipeRow? Recipe { get; set; }
    public ICollection<RecipeRow> RecipeItems { get; set; } = new List<RecipeRow>();
    public RecipeVersionRow? RecipeVersion { get; set; }
    public ICollection<RecipeVersionRow> RecipeVersionItems { get; set; } =
        new List<RecipeVersionRow>();
    public ICollection<RecipeShareRow> RecipeShareItems { get; set; } = new List<RecipeShareRow>();
    public ICollection<AssetRow> AssetItems { get; set; } = new List<AssetRow>();
}
