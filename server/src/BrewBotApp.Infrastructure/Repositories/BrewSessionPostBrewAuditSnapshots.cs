using System.Globalization;
using System.Text.Json;
using BrewBotApp.Application.BrewSessions.Models.Results;

namespace BrewBotApp.Infrastructure.Repositories;

internal static class BrewSessionPostBrewAuditSnapshots
{
    private const int currentSchemaVersion = 1;

    public static JsonDocument CreateTransitionStageAudit(TransitionBrewSessionStageResult result)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", currentSchemaVersion);
            writer.WriteString("brewSessionId", result.BrewSessionId);
            writer.WriteString("previousStatus", result.PreviousStatus);
            writer.WriteString("sessionStatus", result.SessionStatus);
            writer.WriteNumber("sessionConcurrencyVersion", result.SessionConcurrencyVersion);
            writer.WritePropertyName("completedStep");
            WriteNullableActualStep(writer, result.CompletedStep);
            writer.WritePropertyName("startedStep");
            WriteNullableActualStep(writer, result.StartedStep);
            writer.WritePropertyName("filledEquipmentUse");
            WriteNullableEquipmentUse(writer, result.FilledEquipmentUse);
            WriteWarningsArray(writer, "warnings", result.Warnings);
            writer.WritePropertyName("recordedEvent");
            WriteEventSummary(writer, result.RecordedEvent);
            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    public static bool TryParseTransitionStageAudit(
        JsonDocument? document,
        Guid operationId,
        DateTimeOffset committedAt,
        out TransitionBrewSessionStageResult? result
    )
    {
        result = null;
        if (document is null || document.RootElement.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var root = document.RootElement;
        if (
            !InventoryAuditJson.TryReadSchemaVersion(root, currentSchemaVersion)
            || !InventoryAuditJson.TryReadRequiredGuid(root, "brewSessionId", out var sessionId)
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                root,
                "previousStatus",
                out var prevStatus
            )
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                root,
                "sessionStatus",
                out var status
            )
            || !TryReadRequiredLong(root, "sessionConcurrencyVersion", out var sessionVersion)
            || !TryReadNullableActualStep(root, "completedStep", out var completedStep)
            || !TryReadNullableActualStep(root, "startedStep", out var startedStep)
            || !TryReadNullableEquipmentUse(root, "filledEquipmentUse", out var filledUse)
            || !TryReadWarningsArray(root, "warnings", out var warnings)
            || !root.TryGetProperty("recordedEvent", out var evEl)
            || !TryParseEventSummary(evEl, out var ev)
            || ev is null
        )
        {
            return false;
        }

        result = new TransitionBrewSessionStageResult(
            operationId,
            sessionId,
            prevStatus,
            status,
            sessionVersion,
            completedStep,
            startedStep,
            filledUse,
            warnings,
            ev,
            committedAt,
            WasReplayed: true
        );
        return true;
    }

    public static JsonDocument CreateEquipmentTransferAudit(
        RecordBrewEquipmentTransferResult result
    )
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", currentSchemaVersion);
            writer.WriteString("brewSessionId", result.BrewSessionId);
            writer.WriteString("sessionStatus", result.SessionStatus);
            writer.WriteNumber("sessionConcurrencyVersion", result.SessionConcurrencyVersion);
            writer.WriteString("transferKind", result.TransferKind);
            writer.WritePropertyName("endedEquipmentUse");
            WriteNullableEquipmentUse(writer, result.EndedEquipmentUse);
            writer.WritePropertyName("startedEquipmentUse");
            WriteNullableEquipmentUse(writer, result.StartedEquipmentUse);
            WriteWarningsArray(writer, "warnings", result.Warnings);
            writer.WritePropertyName("recordedEvent");
            WriteEventSummary(writer, result.RecordedEvent);
            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    public static bool TryParseEquipmentTransferAudit(
        JsonDocument? document,
        Guid operationId,
        DateTimeOffset committedAt,
        out RecordBrewEquipmentTransferResult? result
    )
    {
        result = null;
        if (document is null || document.RootElement.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var root = document.RootElement;
        if (
            !InventoryAuditJson.TryReadSchemaVersion(root, currentSchemaVersion)
            || !InventoryAuditJson.TryReadRequiredGuid(root, "brewSessionId", out var sessionId)
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                root,
                "sessionStatus",
                out var status
            )
            || !TryReadRequiredLong(root, "sessionConcurrencyVersion", out var sessionVersion)
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                root,
                "transferKind",
                out var transferKind
            )
            || !TryReadNullableEquipmentUse(root, "endedEquipmentUse", out var endedUse)
            || !TryReadNullableEquipmentUse(root, "startedEquipmentUse", out var startedUse)
            || !TryReadWarningsArray(root, "warnings", out var warnings)
            || !root.TryGetProperty("recordedEvent", out var evEl)
            || !TryParseEventSummary(evEl, out var ev)
            || ev is null
        )
        {
            return false;
        }

        result = new RecordBrewEquipmentTransferResult(
            operationId,
            sessionId,
            status,
            sessionVersion,
            transferKind,
            endedUse,
            startedUse,
            warnings,
            ev,
            committedAt,
            WasReplayed: true
        );
        return true;
    }

    public static JsonDocument CreatePackagingAudit(RecordBrewPackagingResult result)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", currentSchemaVersion);
            writer.WriteString("brewSessionId", result.BrewSessionId);
            writer.WriteString("previousStatus", result.PreviousStatus);
            writer.WriteString("sessionStatus", result.SessionStatus);
            writer.WriteNumber("sessionConcurrencyVersion", result.SessionConcurrencyVersion);
            writer.WritePropertyName("addedEntries");
            writer.WriteStartArray();
            foreach (var entry in result.AddedEntries)
            {
                WritePackagingEntry(writer, entry);
            }

            writer.WriteEndArray();
            WriteEquipmentUseArray(writer, "releasedEquipmentUses", result.ReleasedEquipmentUses);
            writer.WriteNumber("totalPackagedVolumeMl", result.TotalPackagedVolumeMl);
            writer.WriteNumber("totalFilledContainers", result.TotalFilledContainers);
            writer.WritePropertyName("recordedEvent");
            WriteEventSummary(writer, result.RecordedEvent);
            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    public static bool TryParsePackagingAudit(
        JsonDocument? document,
        Guid operationId,
        DateTimeOffset committedAt,
        out RecordBrewPackagingResult? result
    )
    {
        result = null;
        if (document is null || document.RootElement.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var root = document.RootElement;
        if (
            !InventoryAuditJson.TryReadSchemaVersion(root, currentSchemaVersion)
            || !InventoryAuditJson.TryReadRequiredGuid(root, "brewSessionId", out var sessionId)
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                root,
                "previousStatus",
                out var prevStatus
            )
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                root,
                "sessionStatus",
                out var status
            )
            || !TryReadRequiredLong(root, "sessionConcurrencyVersion", out var sessionVersion)
            || !TryReadPackagingEntriesArray(root, "addedEntries", out var addedEntries)
            || !TryReadEquipmentUseArray(root, "releasedEquipmentUses", out var releasedUses)
            || !TryReadRequiredDecimal(root, "totalPackagedVolumeMl", out var totalVol)
            || !TryReadRequiredLong(root, "totalFilledContainers", out var totalContainers)
            || !root.TryGetProperty("recordedEvent", out var evEl)
            || !TryParseEventSummary(evEl, out var ev)
            || ev is null
        )
        {
            return false;
        }

        result = new RecordBrewPackagingResult(
            operationId,
            sessionId,
            prevStatus,
            status,
            sessionVersion,
            addedEntries,
            releasedUses,
            totalVol,
            totalContainers,
            ev,
            committedAt,
            WasReplayed: true
        );
        return true;
    }

    public static JsonDocument CreateCompleteSessionAudit(CompleteBrewSessionResult result)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", currentSchemaVersion);
            writer.WriteString("brewSessionId", result.BrewSessionId);
            writer.WriteString("brewPlanId", result.BrewPlanId);
            writer.WriteString("previousStatus", result.PreviousStatus);
            writer.WriteString("sessionStatus", result.SessionStatus);
            writer.WriteNumber("sessionConcurrencyVersion", result.SessionConcurrencyVersion);
            writer.WriteString("planStatus", result.PlanStatus);
            writer.WriteNumber("planConcurrencyVersion", result.PlanConcurrencyVersion);
            writer.WriteString("completedAt", result.CompletedAt.ToString("O"));
            WriteEquipmentUseArray(writer, "releasedEquipmentUses", result.ReleasedEquipmentUses);
            WriteEquipmentUseArray(
                writer,
                "remainingOccupiedEquipmentUses",
                result.RemainingOccupiedEquipmentUses
            );
            WriteReleasedReservationsArray(
                writer,
                "releasedReservations",
                result.ReleasedReservations
            );
            WriteWarningsArray(writer, "warnings", result.Warnings);
            writer.WritePropertyName("recordedEvent");
            WriteEventSummary(writer, result.RecordedEvent);
            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    public static bool TryParseCompleteSessionAudit(
        JsonDocument? document,
        Guid operationId,
        DateTimeOffset committedAt,
        out CompleteBrewSessionResult? result
    )
    {
        result = null;
        if (document is null || document.RootElement.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var root = document.RootElement;
        if (
            !InventoryAuditJson.TryReadSchemaVersion(root, currentSchemaVersion)
            || !InventoryAuditJson.TryReadRequiredGuid(root, "brewSessionId", out var sessionId)
            || !InventoryAuditJson.TryReadRequiredGuid(root, "brewPlanId", out var planId)
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                root,
                "previousStatus",
                out var prevStatus
            )
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                root,
                "sessionStatus",
                out var status
            )
            || !TryReadRequiredLong(root, "sessionConcurrencyVersion", out var sessionVersion)
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                root,
                "planStatus",
                out var planStatus
            )
            || !TryReadRequiredLong(root, "planConcurrencyVersion", out var planVersion)
            || !TryReadRequiredTimestamp(root, "completedAt", out var completedAt)
            || !TryReadEquipmentUseArray(root, "releasedEquipmentUses", out var releasedUses)
            || !TryReadEquipmentUseArray(
                root,
                "remainingOccupiedEquipmentUses",
                out var remainingUses
            )
            || !TryReadReleasedReservationsArray(
                root,
                "releasedReservations",
                out var releasedReservations
            )
            || !TryReadWarningsArray(root, "warnings", out var warnings)
            || !root.TryGetProperty("recordedEvent", out var evEl)
            || !TryParseEventSummary(evEl, out var ev)
            || ev is null
        )
        {
            return false;
        }

        result = new CompleteBrewSessionResult(
            operationId,
            sessionId,
            planId,
            prevStatus,
            status,
            sessionVersion,
            planStatus,
            planVersion,
            completedAt,
            releasedUses,
            remainingUses,
            releasedReservations,
            warnings,
            ev,
            committedAt,
            WasReplayed: true
        );
        return true;
    }

    public static JsonDocument CreateCancelSessionAudit(CancelBrewSessionResult result)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", currentSchemaVersion);
            writer.WriteString("brewSessionId", result.BrewSessionId);
            writer.WriteString("brewPlanId", result.BrewPlanId);
            writer.WriteString("previousStatus", result.PreviousStatus);
            writer.WriteString("sessionStatus", result.SessionStatus);
            writer.WriteNumber("sessionConcurrencyVersion", result.SessionConcurrencyVersion);
            writer.WriteString("planStatus", result.PlanStatus);
            writer.WriteNumber("planConcurrencyVersion", result.PlanConcurrencyVersion!.Value);
            writer.WriteString("cancelledAt", result.CancelledAt!.Value.ToString("O"));
            writer.WritePropertyName("recordedActualUsages");
            writer.WriteStartArray();
            foreach (var usage in result.RecordedActualUsages)
            {
                writer.WriteStartObject();
                writer.WriteString("usageId", usage.UsageId);
                writer.WriteString("currentRevisionId", usage.CurrentRevisionId);
                WriteNullableGuid(writer, "inventoryItemId", usage.InventoryItemId);
                WriteNullableGuid(writer, "canonicalIngredientId", usage.CanonicalIngredientId);
                writer.WriteString("stockMode", usage.StockMode);
                writer.WriteString("originalName", usage.OriginalName);
                writer.WriteNumber("amount", usage.Amount);
                writer.WriteString("unit", usage.Unit);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            WriteReleasedReservationsArray(
                writer,
                "releasedReservations",
                result.ReleasedReservations
            );
            WriteEquipmentUseArray(
                writer,
                "remainingOccupiedEquipmentUses",
                result.RemainingOccupiedEquipmentUses
            );
            WriteWarningsArray(writer, "warnings", result.Warnings);
            writer.WritePropertyName("recordedEvent");
            WriteEventSummary(writer, result.RecordedEvent!);
            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    public static bool TryParseCancelSessionAudit(
        JsonDocument? document,
        Guid operationId,
        DateTimeOffset committedAt,
        out CancelBrewSessionResult? result
    )
    {
        result = null;
        if (document is null || document.RootElement.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var root = document.RootElement;
        if (
            !InventoryAuditJson.TryReadSchemaVersion(root, currentSchemaVersion)
            || !InventoryAuditJson.TryReadRequiredGuid(root, "brewSessionId", out var sessionId)
            || !InventoryAuditJson.TryReadRequiredGuid(root, "brewPlanId", out var planId)
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                root,
                "previousStatus",
                out var prevStatus
            )
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                root,
                "sessionStatus",
                out var status
            )
            || !TryReadRequiredLong(root, "sessionConcurrencyVersion", out var sessionVersion)
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                root,
                "planStatus",
                out var planStatus
            )
            || !TryReadRequiredLong(root, "planConcurrencyVersion", out var planVersion)
            || !TryReadRequiredTimestamp(root, "cancelledAt", out var cancelledAt)
            || !TryReadCancellationUsagesArray(root, "recordedActualUsages", out var usages)
            || !TryReadReleasedReservationsArray(
                root,
                "releasedReservations",
                out var releasedReservations
            )
            || !TryReadEquipmentUseArray(
                root,
                "remainingOccupiedEquipmentUses",
                out var remainingUses
            )
            || !TryReadWarningsArray(root, "warnings", out var warnings)
            || !root.TryGetProperty("recordedEvent", out var evEl)
            || !TryParseEventSummary(evEl, out var ev)
            || ev is null
        )
        {
            return false;
        }

        result = new CancelBrewSessionResult(
            Cancelled: true,
            RequiresUsageReviewConfirmation: false,
            operationId,
            sessionId,
            planId,
            prevStatus,
            status,
            sessionVersion,
            planStatus,
            planVersion,
            cancelledAt,
            usages,
            releasedReservations,
            remainingUses,
            warnings,
            ev,
            committedAt,
            WasReplayed: true
        );
        return true;
    }

    private static void WriteNullableGuid(Utf8JsonWriter writer, string name, Guid? value)
    {
        if (value.HasValue)
        {
            writer.WriteString(name, value.Value);
        }
        else
        {
            writer.WriteNull(name);
        }
    }

    private static void WriteNullableString(Utf8JsonWriter writer, string name, string? value)
    {
        if (value is null)
        {
            writer.WriteNull(name);
        }
        else
        {
            writer.WriteString(name, value);
        }
    }

    private static void WriteNullableDecimal(Utf8JsonWriter writer, string name, decimal? value)
    {
        if (value.HasValue)
        {
            writer.WriteNumber(name, value.Value);
        }
        else
        {
            writer.WriteNull(name);
        }
    }

    private static void WriteNullableInt(Utf8JsonWriter writer, string name, int? value)
    {
        if (value.HasValue)
        {
            writer.WriteNumber(name, value.Value);
        }
        else
        {
            writer.WriteNull(name);
        }
    }

    private static void WriteNullableTimestamp(
        Utf8JsonWriter writer,
        string name,
        DateTimeOffset? value
    )
    {
        if (value.HasValue)
        {
            writer.WriteString(name, value.Value.ToString("O"));
        }
        else
        {
            writer.WriteNull(name);
        }
    }

    private static void WriteNullableActualStep(Utf8JsonWriter writer, BrewSessionActualStep? step)
    {
        if (step is null)
        {
            writer.WriteNullValue();
            return;
        }

        writer.WriteStartObject();
        writer.WriteString("stepId", step.StepId);
        WriteNullableGuid(writer, "planStepId", step.PlanStepId);
        WriteNullableGuid(writer, "parentStepId", step.ParentStepId);
        writer.WriteString("kind", step.Kind);
        writer.WriteString("nameSnapshot", step.NameSnapshot);
        writer.WriteNumber("position", step.Position);
        writer.WriteString("status", step.Status);
        WriteNullableTimestamp(writer, "estimatedStartAt", step.EstimatedStartAt);
        WriteNullableTimestamp(writer, "estimatedEndAt", step.EstimatedEndAt);
        WriteNullableTimestamp(writer, "actualStartAt", step.ActualStartAt);
        WriteNullableTimestamp(writer, "actualEndAt", step.ActualEndAt);
        WriteNullableTimestamp(writer, "confirmedAt", step.ConfirmedAt);
        WriteNullableString(writer, "notes", step.Notes);
        writer.WriteEndObject();
    }

    private static bool TryReadNullableActualStep(
        JsonElement obj,
        string property,
        out BrewSessionActualStep? step
    )
    {
        step = null;
        if (!obj.TryGetProperty(property, out var el))
        {
            return false;
        }

        if (el.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (
            el.ValueKind != JsonValueKind.Object
            || !InventoryAuditJson.TryReadRequiredGuid(el, "stepId", out var stepId)
            || !InventoryAuditJson.TryReadNullableGuid(el, "planStepId", out var planStepId)
            || !InventoryAuditJson.TryReadNullableGuid(el, "parentStepId", out var parentStepId)
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(el, "kind", out var kind)
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                el,
                "nameSnapshot",
                out var nameSnapshot
            )
            || !TryReadRequiredInt(el, "position", out var position)
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(el, "status", out var status)
            || !TryReadNullableTimestamp(el, "estimatedStartAt", out var estStart)
            || !TryReadNullableTimestamp(el, "estimatedEndAt", out var estEnd)
            || !TryReadNullableTimestamp(el, "actualStartAt", out var actStart)
            || !TryReadNullableTimestamp(el, "actualEndAt", out var actEnd)
            || !TryReadNullableTimestamp(el, "confirmedAt", out var confirmedAt)
            || !InventoryAuditJson.TryReadNullableNonWhitespaceString(el, "notes", out var notes)
        )
        {
            return false;
        }

        step = new BrewSessionActualStep(
            stepId,
            planStepId,
            parentStepId,
            kind,
            nameSnapshot,
            position,
            status,
            estStart,
            estEnd,
            actStart,
            actEnd,
            confirmedAt,
            notes
        );
        return true;
    }

    private static void WriteNullableEquipmentUse(
        Utf8JsonWriter writer,
        BrewSessionEquipmentUseSummary? use
    )
    {
        if (use is null)
        {
            writer.WriteNullValue();
            return;
        }

        WriteEquipmentUseObject(writer, use);
    }

    private static void WriteEquipmentUseArray(
        Utf8JsonWriter writer,
        string property,
        IReadOnlyList<BrewSessionEquipmentUseSummary> items
    )
    {
        writer.WritePropertyName(property);
        writer.WriteStartArray();
        foreach (var item in items)
        {
            WriteEquipmentUseObject(writer, item);
        }

        writer.WriteEndArray();
    }

    private static void WriteEquipmentUseObject(
        Utf8JsonWriter writer,
        BrewSessionEquipmentUseSummary use
    )
    {
        writer.WriteStartObject();
        writer.WriteString("equipmentUseId", use.EquipmentUseId);
        writer.WriteString("equipmentId", use.EquipmentId);
        WriteNullableGuid(writer, "planEquipmentId", use.PlanEquipmentId);
        writer.WriteString("role", use.Role);
        writer.WriteString("nameSnapshot", use.NameSnapshot);
        WriteNullableString(writer, "equipmentKind", use.EquipmentKind);
        WriteNullableString(writer, "operationalStatus", use.OperationalStatus);
        WriteNullableDecimal(writer, "capacityMl", use.CapacityMl);
        WriteNullableInt(writer, "watts", use.Watts);
        writer.WriteString("startedAt", use.StartedAt.ToString("O"));
        WriteNullableTimestamp(writer, "endedAt", use.EndedAt);
        WriteNullableGuid(writer, "endEventId", use.EndEventId);
        writer.WriteNumber("concurrencyVersion", use.ConcurrencyVersion);
        writer.WriteEndObject();
    }

    private static bool TryReadNullableEquipmentUse(
        JsonElement obj,
        string property,
        out BrewSessionEquipmentUseSummary? use
    )
    {
        use = null;
        if (!obj.TryGetProperty(property, out var el))
        {
            return false;
        }

        if (el.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        return TryParseEquipmentUseObject(el, out use);
    }

    private static bool TryReadEquipmentUseArray(
        JsonElement obj,
        string property,
        out IReadOnlyList<BrewSessionEquipmentUseSummary> items
    )
    {
        items = [];
        if (!obj.TryGetProperty(property, out var el) || el.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var list = new List<BrewSessionEquipmentUseSummary>();
        foreach (var itemEl in el.EnumerateArray())
        {
            if (!TryParseEquipmentUseObject(itemEl, out var item) || item is null)
            {
                return false;
            }

            list.Add(item);
        }

        items = list;
        return true;
    }

    private static bool TryParseEquipmentUseObject(
        JsonElement el,
        out BrewSessionEquipmentUseSummary? use
    )
    {
        use = null;
        if (
            el.ValueKind != JsonValueKind.Object
            || !InventoryAuditJson.TryReadRequiredGuid(el, "equipmentUseId", out var useId)
            || !InventoryAuditJson.TryReadRequiredGuid(el, "equipmentId", out var equipmentId)
            || !InventoryAuditJson.TryReadNullableGuid(el, "planEquipmentId", out var planEqId)
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(el, "role", out var role)
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                el,
                "nameSnapshot",
                out var nameSnapshot
            )
            || !InventoryAuditJson.TryReadNullableNonWhitespaceString(
                el,
                "equipmentKind",
                out var eqKind
            )
            || !InventoryAuditJson.TryReadNullableNonWhitespaceString(
                el,
                "operationalStatus",
                out var opStatus
            )
            || !TryReadNullableDecimal(el, "capacityMl", out var capacityMl)
            || !TryReadNullableInt(el, "watts", out var watts)
            || !TryReadRequiredTimestamp(el, "startedAt", out var startedAt)
            || !TryReadNullableTimestamp(el, "endedAt", out var endedAt)
            || !InventoryAuditJson.TryReadNullableGuid(el, "endEventId", out var endEventId)
            || !TryReadRequiredLong(el, "concurrencyVersion", out var version)
        )
        {
            return false;
        }

        use = new BrewSessionEquipmentUseSummary(
            useId,
            equipmentId,
            planEqId,
            role,
            nameSnapshot,
            eqKind,
            opStatus,
            capacityMl,
            watts,
            startedAt,
            endedAt,
            endEventId,
            version
        );
        return true;
    }

    private static void WritePackagingEntry(
        Utf8JsonWriter writer,
        BrewSessionPackagingEntrySummary entry
    )
    {
        writer.WriteStartObject();
        writer.WriteString("packagingEntryId", entry.PackagingEntryId);
        writer.WriteString("containerKind", entry.ContainerKind);
        writer.WriteNumber("filledCount", entry.FilledCount);
        writer.WriteNumber("nominalVolumeMl", entry.NominalVolumeMl);
        writer.WriteNumber("lineTotalVolumeMl", entry.LineTotalVolumeMl);
        writer.WriteString(
            "packagedOn",
            entry.PackagedOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        );
        writer.WriteString("operationId", entry.OperationId);
        writer.WriteString("createdAt", entry.CreatedAt.ToString("O"));
        writer.WriteEndObject();
    }

    private static bool TryReadPackagingEntriesArray(
        JsonElement obj,
        string property,
        out IReadOnlyList<BrewSessionPackagingEntrySummary> entries
    )
    {
        entries = [];
        if (!obj.TryGetProperty(property, out var el) || el.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var list = new List<BrewSessionPackagingEntrySummary>();
        foreach (var itemEl in el.EnumerateArray())
        {
            if (
                itemEl.ValueKind != JsonValueKind.Object
                || !InventoryAuditJson.TryReadRequiredGuid(itemEl, "packagingEntryId", out var id)
                || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                    itemEl,
                    "containerKind",
                    out var kind
                )
                || !TryReadRequiredInt(itemEl, "filledCount", out var count)
                || !TryReadRequiredDecimal(itemEl, "nominalVolumeMl", out var nomVol)
                || !TryReadRequiredDecimal(itemEl, "lineTotalVolumeMl", out var lineTotal)
                || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                    itemEl,
                    "packagedOn",
                    out var packagedOnStr
                )
                || !DateOnly.TryParseExact(
                    packagedOnStr,
                    "yyyy-MM-dd",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var packagedOn
                )
                || !InventoryAuditJson.TryReadRequiredGuid(itemEl, "operationId", out var opId)
                || !TryReadRequiredTimestamp(itemEl, "createdAt", out var createdAt)
            )
            {
                return false;
            }

            list.Add(
                new BrewSessionPackagingEntrySummary(
                    id,
                    kind,
                    count,
                    nomVol,
                    lineTotal,
                    packagedOn,
                    opId,
                    createdAt
                )
            );
        }

        entries = list;
        return true;
    }

    private static void WriteReleasedReservationsArray(
        Utf8JsonWriter writer,
        string property,
        IReadOnlyList<BrewSessionReleasedReservationSummary> items
    )
    {
        writer.WritePropertyName(property);
        writer.WriteStartArray();
        foreach (var item in items)
        {
            writer.WriteStartObject();
            writer.WriteString("reservationId", item.ReservationId);
            writer.WriteString("planIngredientId", item.PlanIngredientId);
            WriteNullableGuid(writer, "canonicalIngredientId", item.CanonicalIngredientId);
            WriteNullableGuid(writer, "inventoryItemId", item.InventoryItemId);
            writer.WriteNumber("requiredAmount", item.RequiredAmount);
            writer.WriteNumber("fulfilledAmount", item.FulfilledAmount);
            writer.WriteNumber("releasedReservedAmount", item.ReleasedReservedAmount);
            writer.WriteString("requiredUnit", item.RequiredUnit);
            writer.WriteString("newStatus", item.NewStatus);
            writer.WriteNumber("reservationConcurrencyVersion", item.ReservationConcurrencyVersion);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    private static bool TryReadReleasedReservationsArray(
        JsonElement obj,
        string property,
        out IReadOnlyList<BrewSessionReleasedReservationSummary> items
    )
    {
        items = [];
        if (!obj.TryGetProperty(property, out var el) || el.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var list = new List<BrewSessionReleasedReservationSummary>();
        foreach (var itemEl in el.EnumerateArray())
        {
            if (
                itemEl.ValueKind != JsonValueKind.Object
                || !InventoryAuditJson.TryReadRequiredGuid(itemEl, "reservationId", out var resId)
                || !InventoryAuditJson.TryReadRequiredGuid(
                    itemEl,
                    "planIngredientId",
                    out var planIngId
                )
                || !InventoryAuditJson.TryReadNullableGuid(
                    itemEl,
                    "canonicalIngredientId",
                    out var canId
                )
                || !InventoryAuditJson.TryReadNullableGuid(
                    itemEl,
                    "inventoryItemId",
                    out var itemId
                )
                || !TryReadRequiredDecimal(itemEl, "requiredAmount", out var req)
                || !TryReadRequiredDecimal(itemEl, "fulfilledAmount", out var fulfilled)
                || !TryReadRequiredDecimal(itemEl, "releasedReservedAmount", out var released)
                || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                    itemEl,
                    "requiredUnit",
                    out var unit
                )
                || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                    itemEl,
                    "newStatus",
                    out var newStatus
                )
                || !TryReadRequiredLong(itemEl, "reservationConcurrencyVersion", out var version)
            )
            {
                return false;
            }

            list.Add(
                new BrewSessionReleasedReservationSummary(
                    resId,
                    planIngId,
                    canId,
                    itemId,
                    req,
                    fulfilled,
                    released,
                    unit,
                    newStatus,
                    version
                )
            );
        }

        items = list;
        return true;
    }

    private static bool TryReadCancellationUsagesArray(
        JsonElement obj,
        string property,
        out IReadOnlyList<BrewSessionCancellationUsageItem> items
    )
    {
        items = [];
        if (!obj.TryGetProperty(property, out var el) || el.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var list = new List<BrewSessionCancellationUsageItem>();
        foreach (var itemEl in el.EnumerateArray())
        {
            if (
                itemEl.ValueKind != JsonValueKind.Object
                || !InventoryAuditJson.TryReadRequiredGuid(itemEl, "usageId", out var usageId)
                || !InventoryAuditJson.TryReadRequiredGuid(
                    itemEl,
                    "currentRevisionId",
                    out var revId
                )
                || !InventoryAuditJson.TryReadNullableGuid(
                    itemEl,
                    "inventoryItemId",
                    out var itemId
                )
                || !InventoryAuditJson.TryReadNullableGuid(
                    itemEl,
                    "canonicalIngredientId",
                    out var canId
                )
                || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                    itemEl,
                    "stockMode",
                    out var stockMode
                )
                || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                    itemEl,
                    "originalName",
                    out var origName
                )
                || !TryReadRequiredDecimal(itemEl, "amount", out var amount)
                || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                    itemEl,
                    "unit",
                    out var unit
                )
            )
            {
                return false;
            }

            list.Add(
                new BrewSessionCancellationUsageItem(
                    usageId,
                    revId,
                    itemId,
                    canId,
                    stockMode,
                    origName,
                    amount,
                    unit
                )
            );
        }

        items = list;
        return true;
    }

    private static void WriteWarningsArray(
        Utf8JsonWriter writer,
        string property,
        IReadOnlyList<BrewSessionPostBrewWarning> warnings
    )
    {
        writer.WritePropertyName(property);
        writer.WriteStartArray();
        foreach (var warning in warnings)
        {
            writer.WriteStartObject();
            writer.WriteString("code", warning.Code);
            writer.WriteString("message", warning.Message);
            WriteNullableGuid(writer, "equipmentId", warning.EquipmentId);
            WriteNullableGuid(writer, "equipmentUseId", warning.EquipmentUseId);
            WriteNullableGuid(writer, "conflictingSessionId", warning.ConflictingSessionId);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    private static bool TryReadWarningsArray(
        JsonElement obj,
        string property,
        out IReadOnlyList<BrewSessionPostBrewWarning> warnings
    )
    {
        warnings = [];
        if (!obj.TryGetProperty(property, out var el) || el.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var list = new List<BrewSessionPostBrewWarning>();
        foreach (var itemEl in el.EnumerateArray())
        {
            if (
                itemEl.ValueKind != JsonValueKind.Object
                || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                    itemEl,
                    "code",
                    out var code
                )
                || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                    itemEl,
                    "message",
                    out var message
                )
                || !InventoryAuditJson.TryReadNullableGuid(itemEl, "equipmentId", out var eqId)
                || !InventoryAuditJson.TryReadNullableGuid(
                    itemEl,
                    "equipmentUseId",
                    out var eqUseId
                )
                || !InventoryAuditJson.TryReadNullableGuid(
                    itemEl,
                    "conflictingSessionId",
                    out var conflictId
                )
            )
            {
                return false;
            }

            list.Add(new BrewSessionPostBrewWarning(code, message, eqId, eqUseId, conflictId));
        }

        warnings = list;
        return true;
    }

    private static void WriteEventSummary(Utf8JsonWriter writer, BrewSessionEventSummary ev)
    {
        writer.WriteStartObject();
        writer.WriteString("eventId", ev.EventId);
        writer.WriteString("operationId", ev.OperationId);
        writer.WriteString("kind", ev.Kind);
        WriteNullableTimestamp(writer, "occurredAt", ev.OccurredAt);
        writer.WriteString("description", ev.Description);
        WriteNullableGuid(writer, "stepId", ev.StepId);
        writer.WriteString("createdAt", ev.CreatedAt.ToString("O"));
        writer.WriteEndObject();
    }

    private static bool TryParseEventSummary(JsonElement el, out BrewSessionEventSummary? ev)
    {
        ev = null;
        if (
            el.ValueKind != JsonValueKind.Object
            || !InventoryAuditJson.TryReadRequiredGuid(el, "eventId", out var eventId)
            || !InventoryAuditJson.TryReadRequiredGuid(el, "operationId", out var opId)
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(el, "kind", out var kind)
            || !TryReadNullableTimestamp(el, "occurredAt", out var occurredAt)
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                el,
                "description",
                out var desc
            )
            || !InventoryAuditJson.TryReadNullableGuid(el, "stepId", out var stepId)
            || !TryReadRequiredTimestamp(el, "createdAt", out var createdAt)
        )
        {
            return false;
        }

        ev = new BrewSessionEventSummary(eventId, opId, kind, occurredAt, desc, stepId, createdAt);
        return true;
    }

    private static bool TryReadRequiredLong(JsonElement obj, string property, out long value)
    {
        value = 0;
        return obj.TryGetProperty(property, out var el)
            && el.ValueKind == JsonValueKind.Number
            && el.TryGetInt64(out value);
    }

    private static bool TryReadRequiredInt(JsonElement obj, string property, out int value)
    {
        value = 0;
        return obj.TryGetProperty(property, out var el)
            && el.ValueKind == JsonValueKind.Number
            && el.TryGetInt32(out value);
    }

    private static bool TryReadNullableInt(JsonElement obj, string property, out int? value)
    {
        value = null;
        if (!obj.TryGetProperty(property, out var el))
        {
            return false;
        }

        if (el.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (el.ValueKind != JsonValueKind.Number || !el.TryGetInt32(out var parsed))
        {
            return false;
        }

        value = parsed;
        return true;
    }

    private static bool TryReadRequiredDecimal(JsonElement obj, string property, out decimal value)
    {
        value = 0m;
        return obj.TryGetProperty(property, out var el)
            && el.ValueKind == JsonValueKind.Number
            && el.TryGetDecimal(out value);
    }

    private static bool TryReadNullableDecimal(JsonElement obj, string property, out decimal? value)
    {
        value = null;
        if (!obj.TryGetProperty(property, out var el))
        {
            return false;
        }

        if (el.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (el.ValueKind != JsonValueKind.Number || !el.TryGetDecimal(out var parsed))
        {
            return false;
        }

        value = parsed;
        return true;
    }

    private static bool TryReadRequiredTimestamp(
        JsonElement obj,
        string property,
        out DateTimeOffset value
    )
    {
        value = default;
        return obj.TryGetProperty(property, out var el)
            && el.ValueKind == JsonValueKind.String
            && DateTimeOffset.TryParse(
                el.GetString(),
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out value
            );
    }

    private static bool TryReadNullableTimestamp(
        JsonElement obj,
        string property,
        out DateTimeOffset? value
    )
    {
        value = null;
        if (!obj.TryGetProperty(property, out var el))
        {
            return false;
        }

        if (el.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (
            el.ValueKind != JsonValueKind.String
            || !DateTimeOffset.TryParse(
                el.GetString(),
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var parsed
            )
        )
        {
            return false;
        }

        value = parsed;
        return true;
    }
}
