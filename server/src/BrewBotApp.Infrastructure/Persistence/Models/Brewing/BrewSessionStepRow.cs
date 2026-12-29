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

public sealed class BrewSessionStepRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid BrewSessionId { get; set; }
    public Guid BrewPlanId { get; set; }
    public Guid? PlanStepId { get; set; }
    public Guid? ParentStepId { get; set; }
    public string Kind { get; set; } = null!;
    public string NameSnapshot { get; set; } = null!;
    public int Position { get; set; }
    public string Status { get; set; } = null!;
    public DateTimeOffset? EstimatedStartAt { get; set; }
    public DateTimeOffset? EstimatedEndAt { get; set; }
    public DateTimeOffset? ActualStartAt { get; set; }
    public DateTimeOffset? ActualEndAt { get; set; }
    public DateTimeOffset? ConfirmedAt { get; set; }
    public string? Notes { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public long ConcurrencyVersion { get; set; }
    public Guid PlanRevisionId { get; set; }
    public AppUserRow AppUser { get; set; } = null!;
    public BrewSessionRow BrewSession { get; set; } = null!;
    public BrewPlanStepRow? BrewPlanStep { get; set; }
    public BrewSessionStepRow? BrewSessionStep { get; set; }
    public ICollection<BrewSessionStepRow> BrewSessionStepItems { get; set; } =
        new List<BrewSessionStepRow>();
    public ICollection<MeasurementRevisionRow> MeasurementRevisionItems { get; set; } =
        new List<MeasurementRevisionRow>();
    public ICollection<BrewEventRow> BrewEventItems { get; set; } = new List<BrewEventRow>();
    public ICollection<NotificationRow> NotificationItems { get; set; } =
        new List<NotificationRow>();
    public ICollection<BrewSessionRow> BrewSessionByUserIdIdBoilStepIdItems { get; set; } =
        new List<BrewSessionRow>();
    public ICollection<BrewSessionRow> BrewSessionByUserIdIdMashInStepIdItems { get; set; } =
        new List<BrewSessionRow>();
    public ICollection<BrewSessionRow> BrewSessionByUserIdIdMashOutStepIdItems { get; set; } =
        new List<BrewSessionRow>();
    public ICollection<BrewSessionRow> BrewSessionByUserIdIdGravityCheckStepIdItems { get; set; } =
        new List<BrewSessionRow>();
    public ICollection<BrewCalculationRow> BrewCalculationItems { get; set; } =
        new List<BrewCalculationRow>();
}
