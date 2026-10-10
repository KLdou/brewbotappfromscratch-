using System.Text.Json;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.KnowledgeSharing;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Persistence.Models.Stores;
using NpgsqlTypes;

namespace BrewBotApp.Infrastructure.Persistence.Models.Identity;

public sealed class DomainOperationRow
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string Kind { get; set; } = null!;
    public string IdempotencyKey { get; set; } = null!;
    public string RequestHash { get; set; } = null!;
    public string Status { get; set; } = null!;
    public Guid? SourceMessageId { get; set; }
    public Guid? TargetPlanId { get; set; }
    public Guid? TargetSessionId { get; set; }
    public Guid? CandidateRecipeVersionId { get; set; }
    public Guid? CandidateMeasurementRevisionId { get; set; }
    public Guid? CandidateUsageRevisionId { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
    public DateTimeOffset? CommittedAt { get; set; }
    public string? ConfirmedPreviewHash { get; set; }
    public DateTimeOffset? ConfirmedAt { get; set; }
    public Guid? ConfirmationSourceMessageId { get; set; }
    public byte[]? ConfirmationCallbackDigest { get; set; }
    public string? ErrorCode { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public long ConcurrencyVersion { get; set; }
    public AppUserRow AppUser { get; set; } = null!;
    public ConversationMessageRow? ConversationMessageByUserIdSourceMessageId { get; set; }
    public ConversationMessageRow? ConversationMessageByUserIdConfirmationSourceMessageId { get; set; }
    public BrewPlanRow? BrewPlan { get; set; }
    public BrewSessionRow? BrewSession { get; set; }
    public RecipeVersionRow? RecipeVersion { get; set; }
    public MeasurementRevisionRow? MeasurementRevision { get; set; }
    public BrewUsageRevisionRow? BrewUsageRevision { get; set; }
    public ICollection<OperationExpectationRow> OperationExpectationItems { get; set; } =
        new List<OperationExpectationRow>();
    public ICollection<OperationStockLineRow> OperationStockLineItems { get; set; } =
        new List<OperationStockLineRow>();
    public ICollection<OperationPlanImpactRow> OperationPlanImpactItems { get; set; } =
        new List<OperationPlanImpactRow>();
    public ICollection<DomainAuditRow> DomainAuditItems { get; set; } = new List<DomainAuditRow>();
    public ICollection<EquipmentPerformanceRow> EquipmentPerformanceItems { get; set; } =
        new List<EquipmentPerformanceRow>();
    public ICollection<RecipeVersionRow> RecipeVersionItems { get; set; } =
        new List<RecipeVersionRow>();
    public ICollection<InventoryValuationRow> InventoryValuationItems { get; set; } =
        new List<InventoryValuationRow>();
    public ICollection<InventoryTransactionRow> InventoryTransactionItems { get; set; } =
        new List<InventoryTransactionRow>();
    public ICollection<ReservationEventRow> ReservationEventItems { get; set; } =
        new List<ReservationEventRow>();
    public ICollection<InventoryMappingEventRow> InventoryMappingEventItems { get; set; } =
        new List<InventoryMappingEventRow>();
    public ICollection<BrewUsageRevisionRow> BrewUsageRevisionItems { get; set; } =
        new List<BrewUsageRevisionRow>();
    public ICollection<UsageLedgerAllocationRow> UsageLedgerAllocationItems { get; set; } =
        new List<UsageLedgerAllocationRow>();
    public ICollection<MeasurementRevisionRow> MeasurementRevisionItems { get; set; } =
        new List<MeasurementRevisionRow>();
    public ICollection<BrewMeasurementSelectionRow> BrewMeasurementSelectionItems { get; set; } =
        new List<BrewMeasurementSelectionRow>();
    public ICollection<BrewEventRow> BrewEventItems { get; set; } = new List<BrewEventRow>();
    public ICollection<PackagingEntryRow> PackagingEntryItems { get; set; } =
        new List<PackagingEntryRow>();
    public ICollection<ToolExecutionRow> ToolExecutionItems { get; set; } =
        new List<ToolExecutionRow>();
    public ICollection<BrewPlanRevisionRow> BrewPlanRevisionItems { get; set; } =
        new List<BrewPlanRevisionRow>();
}
