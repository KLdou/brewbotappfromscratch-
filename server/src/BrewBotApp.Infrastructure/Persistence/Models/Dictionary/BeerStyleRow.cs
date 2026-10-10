using System.Text.Json;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.KnowledgeSharing;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Persistence.Models.Stores;
using NpgsqlTypes;

namespace BrewBotApp.Infrastructure.Persistence.Models.Dictionary;

public sealed class BeerStyleRow
{
    public Guid Id { get; set; }
    public string Standard { get; set; } = null!;
    public string StandardVersion { get; set; } = null!;
    public string DatasetRevision { get; set; } = null!;
    public string Code { get; set; } = null!;
    public string Name { get; set; } = null!;
    public string? Description { get; set; }
    public decimal? OgBrixMin { get; set; }
    public decimal? OgBrixMax { get; set; }
    public decimal? FgBrixMin { get; set; }
    public decimal? FgBrixMax { get; set; }
    public decimal? AbvPercentMin { get; set; }
    public decimal? AbvPercentMax { get; set; }
    public decimal? IbuMin { get; set; }
    public decimal? IbuMax { get; set; }
    public decimal? ColorEbcMin { get; set; }
    public decimal? ColorEbcMax { get; set; }
    public decimal? CaMinPpm { get; set; }
    public decimal? CaMaxPpm { get; set; }
    public decimal? MgMinPpm { get; set; }
    public decimal? MgMaxPpm { get; set; }
    public decimal? NaMinPpm { get; set; }
    public decimal? NaMaxPpm { get; set; }
    public decimal? ClMinPpm { get; set; }
    public decimal? ClMaxPpm { get; set; }
    public decimal? So4MinPpm { get; set; }
    public decimal? So4MaxPpm { get; set; }
    public decimal? Hco3MinPpm { get; set; }
    public decimal? Hco3MaxPpm { get; set; }
    public string? ChlorideSulfatePreference { get; set; }
    public Guid? SourceDocumentVersionId { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public KnowledgeDocumentVersionRow? KnowledgeDocumentVersion { get; set; }
    public ICollection<RecipeVersionRow> RecipeVersionItems { get; set; } =
        new List<RecipeVersionRow>();
    public ICollection<BrewPlanRevisionRow> BrewPlanRevisionItems { get; set; } =
        new List<BrewPlanRevisionRow>();
}
