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

public sealed class AppUserRow
{
    public Guid Id { get; set; }
    public string? DisplayName { get; set; }
    public bool IsAdmin { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public long ConcurrencyVersion { get; set; }
    public DateTimeOffset? ArchivedAt { get; set; }
    public UserIdentityRow? UserIdentityItem { get; set; }
    public ICollection<TelegramAccessRow> TelegramAccessItems { get; set; } =
        new List<TelegramAccessRow>();
    public ICollection<ApiSessionRow> ApiSessionItems { get; set; } = new List<ApiSessionRow>();
    public UserSettingsRow? UserSettingsItem { get; set; }
    public ICollection<DomainOperationRow> DomainOperationItems { get; set; } =
        new List<DomainOperationRow>();
    public ICollection<OperationExpectationRow> OperationExpectationItems { get; set; } =
        new List<OperationExpectationRow>();
    public ICollection<OperationStockLineRow> OperationStockLineItems { get; set; } =
        new List<OperationStockLineRow>();
    public ICollection<OperationPlanImpactRow> OperationPlanImpactItems { get; set; } =
        new List<OperationPlanImpactRow>();
    public ICollection<DomainAuditRow> DomainAuditItems { get; set; } = new List<DomainAuditRow>();
    public ICollection<EquipmentRow> EquipmentItems { get; set; } = new List<EquipmentRow>();
    public ICollection<EquipmentPowerRow> EquipmentPowerItems { get; set; } =
        new List<EquipmentPowerRow>();
    public ICollection<EquipmentPerformanceRow> EquipmentPerformanceItems { get; set; } =
        new List<EquipmentPerformanceRow>();
    public ICollection<MeasurementDeviceRow> MeasurementDeviceItems { get; set; } =
        new List<MeasurementDeviceRow>();
    public ICollection<WaterProfileRow> WaterProfileItems { get; set; } =
        new List<WaterProfileRow>();
    public ICollection<RecipeRow> RecipeItems { get; set; } = new List<RecipeRow>();
    public ICollection<RecipeVersionRow> RecipeVersionItems { get; set; } =
        new List<RecipeVersionRow>();
    public ICollection<RecipeIngredientRow> RecipeIngredientItems { get; set; } =
        new List<RecipeIngredientRow>();
    public ICollection<RecipeStepRow> RecipeStepItems { get; set; } = new List<RecipeStepRow>();
    public ICollection<BrewPlanRow> BrewPlanItems { get; set; } = new List<BrewPlanRow>();
    public ICollection<BrewPlanIngredientRow> BrewPlanIngredientItems { get; set; } =
        new List<BrewPlanIngredientRow>();
    public ICollection<BrewPlanStepRow> BrewPlanStepItems { get; set; } =
        new List<BrewPlanStepRow>();
    public ICollection<BrewPlanEquipmentRow> BrewPlanEquipmentItems { get; set; } =
        new List<BrewPlanEquipmentRow>();
    public ICollection<BrewPlanWaterRow> BrewPlanWaterItems { get; set; } =
        new List<BrewPlanWaterRow>();
    public ICollection<BrewPlanWaterAdditionRow> BrewPlanWaterAdditionItems { get; set; } =
        new List<BrewPlanWaterAdditionRow>();
    public ICollection<InventoryItemRow> InventoryItemItems { get; set; } =
        new List<InventoryItemRow>();
    public ICollection<InventoryValuationRow> InventoryValuationItems { get; set; } =
        new List<InventoryValuationRow>();
    public ICollection<InventoryTransactionRow> InventoryTransactionItems { get; set; } =
        new List<InventoryTransactionRow>();
    public ICollection<InventoryReservationRow> InventoryReservationItems { get; set; } =
        new List<InventoryReservationRow>();
    public ICollection<ReservationEventRow> ReservationEventItems { get; set; } =
        new List<ReservationEventRow>();
    public ICollection<InventoryMappingEventRow> InventoryMappingEventItems { get; set; } =
        new List<InventoryMappingEventRow>();
    public ICollection<IngredientStockPolicyRow> IngredientStockPolicyItems { get; set; } =
        new List<IngredientStockPolicyRow>();
    public ICollection<BrewSessionRow> BrewSessionItems { get; set; } = new List<BrewSessionRow>();
    public ICollection<BrewSessionStepRow> BrewSessionStepItems { get; set; } =
        new List<BrewSessionStepRow>();
    public ICollection<BrewIngredientUsageRow> BrewIngredientUsageItems { get; set; } =
        new List<BrewIngredientUsageRow>();
    public ICollection<BrewUsageRevisionRow> BrewUsageRevisionItems { get; set; } =
        new List<BrewUsageRevisionRow>();
    public ICollection<UsageLedgerAllocationRow> UsageLedgerAllocationItems { get; set; } =
        new List<UsageLedgerAllocationRow>();
    public ICollection<BrewMeasurementRow> BrewMeasurementItems { get; set; } =
        new List<BrewMeasurementRow>();
    public ICollection<MeasurementRevisionRow> MeasurementRevisionItems { get; set; } =
        new List<MeasurementRevisionRow>();
    public ICollection<MeasurementCorrectionRow> MeasurementCorrectionItems { get; set; } =
        new List<MeasurementCorrectionRow>();
    public ICollection<BrewMeasurementSelectionRow> BrewMeasurementSelectionItems { get; set; } =
        new List<BrewMeasurementSelectionRow>();
    public ICollection<BrewCalculationRow> BrewCalculationItems { get; set; } =
        new List<BrewCalculationRow>();
    public ICollection<CalculationUsageInputRow> CalculationUsageInputItems { get; set; } =
        new List<CalculationUsageInputRow>();
    public ICollection<CalculationMeasurementInputRow> CalculationMeasurementInputItems { get; set; } =
        new List<CalculationMeasurementInputRow>();
    public ICollection<BrewEventRow> BrewEventItems { get; set; } = new List<BrewEventRow>();
    public ICollection<BrewEquipmentUseRow> BrewEquipmentUseItems { get; set; } =
        new List<BrewEquipmentUseRow>();
    public ICollection<PackagingEntryRow> PackagingEntryItems { get; set; } =
        new List<PackagingEntryRow>();
    public ICollection<TelegramInboxRow> TelegramInboxItems { get; set; } =
        new List<TelegramInboxRow>();
    public ICollection<ConversationRow> ConversationItems { get; set; } =
        new List<ConversationRow>();
    public ICollection<ConversationMessageRow> ConversationMessageItems { get; set; } =
        new List<ConversationMessageRow>();
    public ICollection<ToolExecutionRow> ToolExecutionItems { get; set; } =
        new List<ToolExecutionRow>();
    public ICollection<NotificationRow> NotificationItems { get; set; } =
        new List<NotificationRow>();
    public ICollection<NotificationDeliveryRow> NotificationDeliveryItems { get; set; } =
        new List<NotificationDeliveryRow>();
    public ICollection<NotificationDeliveryItemRow> NotificationDeliveryItemItems { get; set; } =
        new List<NotificationDeliveryItemRow>();
    public ICollection<TelegramReplyOutboxRow> TelegramReplyOutboxItems { get; set; } =
        new List<TelegramReplyOutboxRow>();
    public ICollection<AiQuotaReservationRow> AiQuotaReservationItems { get; set; } =
        new List<AiQuotaReservationRow>();
    public ICollection<InventoryReceiptJournalRow> InventoryReceiptJournalItems { get; set; } =
        new List<InventoryReceiptJournalRow>();
    public ICollection<ShoppingListRow> ShoppingListItems { get; set; } =
        new List<ShoppingListRow>();
    public ICollection<ShoppingListItemRow> ShoppingListItemItems { get; set; } =
        new List<ShoppingListItemRow>();
    public ICollection<AnswerSourceRow> AnswerSourceItems { get; set; } =
        new List<AnswerSourceRow>();
    public ICollection<RecipeShareRow> RecipeShareItems { get; set; } = new List<RecipeShareRow>();
    public ICollection<BrewSessionShareRow> BrewSessionShareItems { get; set; } =
        new List<BrewSessionShareRow>();
    public ICollection<AssetRow> AssetItems { get; set; } = new List<AssetRow>();
    public ICollection<BrewPlanRevisionRow> BrewPlanRevisionItems { get; set; } =
        new List<BrewPlanRevisionRow>();
}
