using System.Globalization;
using System.Text.Json;
using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Models.Ingredients;

namespace BrewBotApp.Infrastructure.Repositories;

internal static class BrewSessionAuditSnapshots
{
    private const int currentSchemaVersion = 1;

    public static JsonDocument CreateSessionStartedAudit(
        BrewSessionDetails sessionDetails,
        long sessionConcurrencyVersion,
        long planConcurrencyVersion,
        BrewPlanCoverage coverage,
        IReadOnlyList<BrewPlanEquipmentWarning> equipmentWarnings
    )
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", currentSchemaVersion);
            writer.WriteNumber("sessionConcurrencyVersion", sessionConcurrencyVersion);
            writer.WriteNumber("planConcurrencyVersion", planConcurrencyVersion);
            writer.WritePropertyName("sessionDetails");
            WriteSessionDetails(writer, sessionDetails);
            writer.WritePropertyName("coverage");
            BrewPlanAuditSnapshots.WriteCoverage(writer, coverage);
            writer.WritePropertyName("equipmentWarnings");
            BrewPlanAuditSnapshots.WriteWarnings(writer, equipmentWarnings);
            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    public static bool TryParseSessionStartedAudit(
        JsonDocument? document,
        out SessionStartedAuditPayload? payload
    )
    {
        payload = null;
        if (document is null || document.RootElement.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var root = document.RootElement;
        if (
            !InventoryAuditJson.TryReadSchemaVersion(root, currentSchemaVersion)
            || !TryReadRequiredLong(root, "sessionConcurrencyVersion", out var sessionVersion)
            || !TryReadRequiredLong(root, "planConcurrencyVersion", out var planVersion)
            || !root.TryGetProperty("sessionDetails", out var detailsEl)
            || !TryParseSessionDetails(detailsEl, out var details)
            || details is null
            || !root.TryGetProperty("coverage", out var covEl)
            || !BrewPlanAuditSnapshots.TryParseCoverage(covEl, out var coverage)
            || coverage is null
            || !root.TryGetProperty("equipmentWarnings", out var warnEl)
            || !BrewPlanAuditSnapshots.TryParseWarnings(warnEl, out var warnings)
        )
        {
            return false;
        }

        payload = new SessionStartedAuditPayload(
            details,
            sessionVersion,
            planVersion,
            coverage,
            warnings
        );
        return true;
    }

    public static JsonDocument CreateMetadataUpdatedAudit(
        BrewSessionDetails sessionDetails,
        long sessionConcurrencyVersion
    )
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", currentSchemaVersion);
            writer.WriteNumber("sessionConcurrencyVersion", sessionConcurrencyVersion);
            writer.WritePropertyName("sessionDetails");
            WriteSessionDetails(writer, sessionDetails);
            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    public static bool TryParseMetadataUpdatedAudit(
        JsonDocument? document,
        out MetadataUpdatedAuditPayload? payload
    )
    {
        payload = null;
        if (document is null || document.RootElement.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var root = document.RootElement;
        if (
            !InventoryAuditJson.TryReadSchemaVersion(root, currentSchemaVersion)
            || !TryReadRequiredLong(root, "sessionConcurrencyVersion", out var sessionVersion)
            || !root.TryGetProperty("sessionDetails", out var detailsEl)
            || !TryParseSessionDetails(detailsEl, out var details)
            || details is null
        )
        {
            return false;
        }

        payload = new MetadataUpdatedAuditPayload(details, sessionVersion);
        return true;
    }

    public static JsonDocument CreateStepTransitionAudit(
        Guid brewSessionId,
        string sessionStatus,
        long sessionConcurrencyVersion,
        BrewSessionStepProgressItem updatedStep,
        BrewSessionStepProgressItem? startedNextStep,
        IReadOnlyList<BrewSessionStepProgressItem> steps,
        IReadOnlyList<BrewSessionEventSummary> events
    )
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", currentSchemaVersion);
            writer.WriteString("brewSessionId", brewSessionId);
            writer.WriteString("sessionStatus", sessionStatus);
            writer.WriteNumber("sessionConcurrencyVersion", sessionConcurrencyVersion);
            writer.WritePropertyName("updatedStep");
            WriteStepProgressItem(writer, updatedStep);
            writer.WritePropertyName("startedNextStep");
            if (startedNextStep is null)
            {
                writer.WriteNullValue();
            }
            else
            {
                WriteStepProgressItem(writer, startedNextStep);
            }

            writer.WritePropertyName("steps");
            writer.WriteStartArray();
            foreach (var step in steps)
            {
                WriteStepProgressItem(writer, step);
            }

            writer.WriteEndArray();
            writer.WritePropertyName("events");
            writer.WriteStartArray();
            foreach (var ev in events)
            {
                WriteEventSummary(writer, ev);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    public static bool TryParseStepTransitionAudit(
        JsonDocument? document,
        out StepTransitionAuditPayload? payload
    )
    {
        payload = null;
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
                out var sessionStatus
            )
            || !TryReadRequiredLong(root, "sessionConcurrencyVersion", out var sessionVersion)
            || !root.TryGetProperty("updatedStep", out var updatedEl)
            || !TryParseStepProgressItem(updatedEl, out var updatedStep)
            || updatedStep is null
            || !root.TryGetProperty("startedNextStep", out var nextEl)
            || !TryParseNullableStepProgressItem(nextEl, out var startedNextStep)
            || !root.TryGetProperty("steps", out var stepsEl)
            || !TryParseStepProgressArray(stepsEl, out var steps)
            || !root.TryGetProperty("events", out var eventsEl)
            || !TryParseEventSummaryArray(eventsEl, out var events)
        )
        {
            return false;
        }

        payload = new StepTransitionAuditPayload(
            sessionId,
            sessionStatus,
            sessionVersion,
            updatedStep,
            startedNextStep,
            steps,
            events
        );
        return true;
    }

    private static void WriteSessionDetails(Utf8JsonWriter writer, BrewSessionDetails d)
    {
        writer.WriteStartObject();
        writer.WritePropertyName("metadata");
        writer.WriteStartObject();
        writer.WriteString("brewSessionId", d.Metadata.BrewSessionId);
        writer.WriteString("brewPlanId", d.Metadata.BrewPlanId);
        writer.WriteString("planRevisionId", d.Metadata.PlanRevisionId);
        WriteNullableString(writer, "name", d.Metadata.Name);
        writer.WriteString("status", d.Metadata.Status);
        WriteDateTimeOffset(writer, "startedAt", d.Metadata.StartedAt);
        WriteNullableDateTimeOffset(writer, "completedAt", d.Metadata.CompletedAt);
        WriteNullableDateTimeOffset(writer, "cancelledAt", d.Metadata.CancelledAt);
        WriteDateTimeOffset(writer, "createdAt", d.Metadata.CreatedAt);
        WriteDateTimeOffset(writer, "updatedAt", d.Metadata.UpdatedAt);
        WriteNullableDateTimeOffset(writer, "archivedAt", d.Metadata.ArchivedAt);
        writer.WriteEndObject();

        writer.WritePropertyName("frozenPlanReference");
        writer.WriteStartObject();
        writer.WriteString("brewPlanId", d.FrozenPlanReference.BrewPlanId);
        writer.WriteString("planRevisionId", d.FrozenPlanReference.PlanRevisionId);
        writer.WriteNumber("revisionNumber", d.FrozenPlanReference.RevisionNumber);
        writer.WriteString("nameSnapshot", d.FrozenPlanReference.NameSnapshot);
        writer.WriteEndObject();

        writer.WritePropertyName("actualIngredients");
        writer.WriteStartArray();
        foreach (var ing in d.ActualIngredients)
        {
            WriteActualIngredient(writer, ing);
        }

        writer.WriteEndArray();

        writer.WritePropertyName("actualSteps");
        writer.WriteStartArray();
        foreach (var step in d.ActualSteps)
        {
            WriteActualStep(writer, step);
        }

        writer.WriteEndArray();

        writer.WriteBoolean("remindersEnabled", d.RemindersEnabled);
        WriteNullableString(writer, "internalNotes", d.InternalNotes);
        WriteNullableString(writer, "publicNotes", d.PublicNotes);
        writer.WriteEndObject();
    }

    private static bool TryParseSessionDetails(JsonElement el, out BrewSessionDetails? details)
    {
        details = null;
        if (
            el.ValueKind != JsonValueKind.Object
            || !el.TryGetProperty("metadata", out var metaEl)
            || metaEl.ValueKind != JsonValueKind.Object
            || !InventoryAuditJson.TryReadRequiredGuid(metaEl, "brewSessionId", out var sessionId)
            || !InventoryAuditJson.TryReadRequiredGuid(metaEl, "brewPlanId", out var planId)
            || !InventoryAuditJson.TryReadRequiredGuid(metaEl, "planRevisionId", out var revId)
            || !InventoryAuditJson.TryReadNullableNonWhitespaceString(metaEl, "name", out var name)
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                metaEl,
                "status",
                out var status
            )
            || !TryReadRequiredDateTimeOffset(metaEl, "startedAt", out var startedAt)
            || !TryReadNullableDateTimeOffset(metaEl, "completedAt", out var completedAt)
            || !TryReadNullableDateTimeOffset(metaEl, "cancelledAt", out var cancelledAt)
            || !TryReadRequiredDateTimeOffset(metaEl, "createdAt", out var createdAt)
            || !TryReadRequiredDateTimeOffset(metaEl, "updatedAt", out var updatedAt)
            || !TryReadNullableDateTimeOffset(metaEl, "archivedAt", out var archivedAt)
            || !el.TryGetProperty("frozenPlanReference", out var refEl)
            || refEl.ValueKind != JsonValueKind.Object
            || !InventoryAuditJson.TryReadRequiredGuid(refEl, "brewPlanId", out var refPlanId)
            || !InventoryAuditJson.TryReadRequiredGuid(refEl, "planRevisionId", out var refRevId)
            || !TryReadRequiredInt(refEl, "revisionNumber", out var refRevNum)
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                refEl,
                "nameSnapshot",
                out var refName
            )
            || !el.TryGetProperty("actualIngredients", out var ingsEl)
            || !TryParseActualIngredients(ingsEl, out var actualIngredients)
            || !el.TryGetProperty("actualSteps", out var stepsEl)
            || !TryParseActualSteps(stepsEl, out var actualSteps)
            || !TryReadRequiredBool(el, "remindersEnabled", out var remindersEnabled)
            || !InventoryAuditJson.TryReadNullableNonWhitespaceString(
                el,
                "internalNotes",
                out var internalNotes
            )
            || !InventoryAuditJson.TryReadNullableNonWhitespaceString(
                el,
                "publicNotes",
                out var publicNotes
            )
        )
        {
            return false;
        }

        details = new BrewSessionDetails(
            new BrewSessionSummary(
                sessionId,
                planId,
                revId,
                name,
                status,
                startedAt,
                completedAt,
                cancelledAt,
                createdAt,
                updatedAt,
                archivedAt
            ),
            new BrewSessionFrozenPlanReference(refPlanId, refRevId, refRevNum, refName),
            actualIngredients,
            actualSteps,
            remindersEnabled,
            internalNotes,
            publicNotes
        );
        return true;
    }

    private static void WriteActualIngredient(Utf8JsonWriter writer, BrewSessionActualIngredient i)
    {
        writer.WriteStartObject();
        writer.WriteString("usageId", i.UsageId);
        WriteNullableGuid(writer, "planIngredientId", i.PlanIngredientId);
        WriteNullableGuid(writer, "inventoryItemId", i.InventoryItemId);
        writer.WriteString("stockMode", i.StockMode);
        writer.WriteString("revisionId", i.RevisionId);
        writer.WriteNumber("revisionNumber", i.RevisionNumber);
        writer.WriteString("originalName", i.OriginalName);
        WriteNullableGuid(writer, "canonicalAtUseId", i.CanonicalAtUseId);
        writer.WriteNumber("amount", i.Amount);
        writer.WriteString("unit", i.Unit);
        WriteNullableString(writer, "ingredientKind", i.IngredientKind);
        WriteNullableString(writer, "manufacturerName", i.ManufacturerName);
        WriteNullableString(writer, "countryOfOrigin", i.CountryOfOrigin);
        WriteNullableString(writer, "form", i.Form);
        WriteNullableInt(writer, "cropYear", i.CropYear);
        WriteNullableDecimal(writer, "alphaAcidPercent", i.AlphaAcidPercent);
        WriteNullableDecimal(writer, "colorEbc", i.ColorEbc);
        WriteNullableDecimal(writer, "extractPercent", i.ExtractPercent);
        WriteNullableString(writer, "extractBasis", i.ExtractBasis);
        WriteNullableDecimal(writer, "moisturePercent", i.MoisturePercent);
        WriteNullableDecimal(writer, "concentrationPercent", i.ConcentrationPercent);
        WriteNullableString(writer, "concentrationBasis", i.ConcentrationBasis);
        WriteNullableDecimal(writer, "densityGPerMl", i.DensityGPerMl);
        WriteNullableString(writer, "grainState", i.GrainState);
        WriteNullableDateTimeOffset(writer, "occurredAt", i.OccurredAt);
        WriteDateTimeOffset(writer, "revisionCreatedAt", i.RevisionCreatedAt);
        WriteNullableString(writer, "notes", i.Notes);
        writer.WriteEndObject();
    }

    private static bool TryParseActualIngredients(
        JsonElement el,
        out IReadOnlyList<BrewSessionActualIngredient> items
    )
    {
        items = [];
        if (el.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var list = new List<BrewSessionActualIngredient>();
        foreach (var item in el.EnumerateArray())
        {
            if (
                item.ValueKind != JsonValueKind.Object
                || !InventoryAuditJson.TryReadRequiredGuid(item, "usageId", out var usageId)
                || !InventoryAuditJson.TryReadNullableGuid(
                    item,
                    "planIngredientId",
                    out var planIngId
                )
                || !InventoryAuditJson.TryReadNullableGuid(item, "inventoryItemId", out var invId)
                || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                    item,
                    "stockMode",
                    out var stockMode
                )
                || !InventoryAuditJson.TryReadRequiredGuid(item, "revisionId", out var revId)
                || !TryReadRequiredInt(item, "revisionNumber", out var revNum)
                || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                    item,
                    "originalName",
                    out var originalName
                )
                || !InventoryAuditJson.TryReadNullableGuid(
                    item,
                    "canonicalAtUseId",
                    out var canonicalAtUseId
                )
                || !TryReadRequiredDecimal(item, "amount", out var amount)
                || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                    item,
                    "unit",
                    out var unit
                )
                || !InventoryAuditJson.TryReadNullableNonWhitespaceString(
                    item,
                    "ingredientKind",
                    out var kind
                )
                || !InventoryAuditJson.TryReadNullableNonWhitespaceString(
                    item,
                    "manufacturerName",
                    out var mfg
                )
                || !InventoryAuditJson.TryReadNullableNonWhitespaceString(
                    item,
                    "countryOfOrigin",
                    out var country
                )
                || !InventoryAuditJson.TryReadNullableNonWhitespaceString(
                    item,
                    "form",
                    out var form
                )
                || !TryReadNullableInt(item, "cropYear", out var cropYear)
                || !TryReadNullableDecimal(item, "alphaAcidPercent", out var aa)
                || !TryReadNullableDecimal(item, "colorEbc", out var ebc)
                || !TryReadNullableDecimal(item, "extractPercent", out var ext)
                || !InventoryAuditJson.TryReadNullableNonWhitespaceString(
                    item,
                    "extractBasis",
                    out var extBasis
                )
                || !TryReadNullableDecimal(item, "moisturePercent", out var moisture)
                || !TryReadNullableDecimal(item, "concentrationPercent", out var conc)
                || !InventoryAuditJson.TryReadNullableNonWhitespaceString(
                    item,
                    "concentrationBasis",
                    out var concBasis
                )
                || !TryReadNullableDecimal(item, "densityGPerMl", out var density)
                || !InventoryAuditJson.TryReadNullableNonWhitespaceString(
                    item,
                    "grainState",
                    out var grainState
                )
                || !TryReadNullableDateTimeOffset(item, "occurredAt", out var occurredAt)
                || !TryReadRequiredDateTimeOffset(item, "revisionCreatedAt", out var revCreatedAt)
                || !InventoryAuditJson.TryReadNullableNonWhitespaceString(
                    item,
                    "notes",
                    out var notes
                )
            )
            {
                return false;
            }

            list.Add(
                new BrewSessionActualIngredient(
                    usageId,
                    revId,
                    revNum,
                    planIngId,
                    invId,
                    stockMode,
                    originalName,
                    canonicalAtUseId,
                    amount,
                    unit,
                    kind,
                    mfg,
                    country,
                    form,
                    cropYear,
                    aa,
                    ebc,
                    ext,
                    extBasis,
                    moisture,
                    conc,
                    concBasis,
                    density,
                    grainState,
                    occurredAt,
                    revCreatedAt,
                    notes
                )
            );
        }

        items = list;
        return true;
    }

    private static void WriteActualStep(Utf8JsonWriter writer, BrewSessionActualStep s)
    {
        writer.WriteStartObject();
        writer.WriteString("stepId", s.StepId);
        WriteNullableGuid(writer, "planStepId", s.PlanStepId);
        WriteNullableGuid(writer, "parentStepId", s.ParentStepId);
        writer.WriteString("kind", s.Kind);
        writer.WriteString("nameSnapshot", s.NameSnapshot);
        writer.WriteNumber("position", s.Position);
        writer.WriteString("status", s.Status);
        WriteNullableDateTimeOffset(writer, "estimatedStartAt", s.EstimatedStartAt);
        WriteNullableDateTimeOffset(writer, "estimatedEndAt", s.EstimatedEndAt);
        WriteNullableDateTimeOffset(writer, "actualStartAt", s.ActualStartAt);
        WriteNullableDateTimeOffset(writer, "actualEndAt", s.ActualEndAt);
        WriteNullableDateTimeOffset(writer, "confirmedAt", s.ConfirmedAt);
        WriteNullableString(writer, "notes", s.Notes);
        writer.WriteEndObject();
    }

    private static bool TryParseActualSteps(
        JsonElement el,
        out IReadOnlyList<BrewSessionActualStep> steps
    )
    {
        steps = [];
        if (el.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var list = new List<BrewSessionActualStep>();
        foreach (var item in el.EnumerateArray())
        {
            if (
                item.ValueKind != JsonValueKind.Object
                || !InventoryAuditJson.TryReadRequiredGuid(item, "stepId", out var stepId)
                || !InventoryAuditJson.TryReadNullableGuid(item, "planStepId", out var planStepId)
                || !InventoryAuditJson.TryReadNullableGuid(
                    item,
                    "parentStepId",
                    out var parentStepId
                )
                || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                    item,
                    "kind",
                    out var kind
                )
                || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                    item,
                    "nameSnapshot",
                    out var nameSnapshot
                )
                || !TryReadRequiredInt(item, "position", out var position)
                || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                    item,
                    "status",
                    out var status
                )
                || !TryReadNullableDateTimeOffset(item, "estimatedStartAt", out var estStart)
                || !TryReadNullableDateTimeOffset(item, "estimatedEndAt", out var estEnd)
                || !TryReadNullableDateTimeOffset(item, "actualStartAt", out var actStart)
                || !TryReadNullableDateTimeOffset(item, "actualEndAt", out var actEnd)
                || !TryReadNullableDateTimeOffset(item, "confirmedAt", out var confirmedAt)
                || !InventoryAuditJson.TryReadNullableNonWhitespaceString(
                    item,
                    "notes",
                    out var notes
                )
            )
            {
                return false;
            }

            list.Add(
                new BrewSessionActualStep(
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
                )
            );
        }

        steps = list;
        return true;
    }

    private static void WriteStepProgressItem(Utf8JsonWriter writer, BrewSessionStepProgressItem s)
    {
        writer.WriteStartObject();
        writer.WriteString("stepId", s.StepId);
        WriteNullableGuid(writer, "planStepId", s.PlanStepId);
        WriteNullableGuid(writer, "parentStepId", s.ParentStepId);
        writer.WriteString("kind", s.Kind);
        writer.WriteString("nameSnapshot", s.NameSnapshot);
        writer.WriteNumber("position", s.Position);
        writer.WriteString("status", s.Status);
        writer.WriteNumber("concurrencyVersion", s.ConcurrencyVersion);
        WriteNullableDateTimeOffset(writer, "estimatedStartAt", s.EstimatedStartAt);
        WriteNullableDateTimeOffset(writer, "estimatedEndAt", s.EstimatedEndAt);
        WriteNullableDateTimeOffset(writer, "actualStartAt", s.ActualStartAt);
        WriteNullableDateTimeOffset(writer, "actualEndAt", s.ActualEndAt);
        WriteNullableDateTimeOffset(writer, "confirmedAt", s.ConfirmedAt);
        WriteNullableString(writer, "notes", s.Notes);
        WriteNullableInt(writer, "plannedDurationSeconds", s.PlannedDurationSeconds);
        WriteNullableInt(writer, "plannedRelativeOffsetSeconds", s.PlannedRelativeOffsetSeconds);
        WriteNullableDecimal(writer, "plannedTemperatureMinC", s.PlannedTemperatureMinC);
        WriteNullableDecimal(writer, "plannedTemperatureMaxC", s.PlannedTemperatureMaxC);
        WriteNullableDecimal(writer, "plannedPhMin", s.PlannedPhMin);
        WriteNullableDecimal(writer, "plannedPhMax", s.PlannedPhMax);
        WriteNullableString(writer, "expectedMeasurement", s.ExpectedMeasurement);
        WriteNullableString(writer, "plannedDescription", s.PlannedDescription);
        WriteNullableLong(writer, "elapsedSeconds", s.ElapsedSeconds);
        WriteNullableLong(writer, "remainingSeconds", s.RemainingSeconds);
        writer.WriteBoolean("isOverdue", s.IsOverdue);
        writer.WriteEndObject();
    }

    private static bool TryParseNullableStepProgressItem(
        JsonElement el,
        out BrewSessionStepProgressItem? item
    )
    {
        item = null;
        if (el.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        return TryParseStepProgressItem(el, out item);
    }

    private static bool TryParseStepProgressArray(
        JsonElement el,
        out IReadOnlyList<BrewSessionStepProgressItem> items
    )
    {
        items = [];
        if (el.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var list = new List<BrewSessionStepProgressItem>();
        foreach (var child in el.EnumerateArray())
        {
            if (!TryParseStepProgressItem(child, out var item) || item is null)
            {
                return false;
            }

            list.Add(item);
        }

        items = list;
        return true;
    }

    private static bool TryParseStepProgressItem(
        JsonElement item,
        out BrewSessionStepProgressItem? step
    )
    {
        step = null;
        if (
            item.ValueKind != JsonValueKind.Object
            || !InventoryAuditJson.TryReadRequiredGuid(item, "stepId", out var stepId)
            || !InventoryAuditJson.TryReadNullableGuid(item, "planStepId", out var planStepId)
            || !InventoryAuditJson.TryReadNullableGuid(item, "parentStepId", out var parentStepId)
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(item, "kind", out var kind)
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                item,
                "nameSnapshot",
                out var nameSnapshot
            )
            || !TryReadRequiredInt(item, "position", out var position)
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                item,
                "status",
                out var status
            )
            || !TryReadRequiredLong(item, "concurrencyVersion", out var concurrencyVersion)
            || !TryReadNullableDateTimeOffset(item, "estimatedStartAt", out var estStart)
            || !TryReadNullableDateTimeOffset(item, "estimatedEndAt", out var estEnd)
            || !TryReadNullableDateTimeOffset(item, "actualStartAt", out var actStart)
            || !TryReadNullableDateTimeOffset(item, "actualEndAt", out var actEnd)
            || !TryReadNullableDateTimeOffset(item, "confirmedAt", out var confirmedAt)
            || !InventoryAuditJson.TryReadNullableNonWhitespaceString(item, "notes", out var notes)
            || !TryReadNullableInt(item, "plannedDurationSeconds", out var plannedDur)
            || !TryReadNullableInt(item, "plannedRelativeOffsetSeconds", out var plannedOffset)
            || !TryReadNullableDecimal(item, "plannedTemperatureMinC", out var tMin)
            || !TryReadNullableDecimal(item, "plannedTemperatureMaxC", out var tMax)
            || !TryReadNullableDecimal(item, "plannedPhMin", out var phMin)
            || !TryReadNullableDecimal(item, "plannedPhMax", out var phMax)
            || !InventoryAuditJson.TryReadNullableNonWhitespaceString(
                item,
                "expectedMeasurement",
                out var expectedMeas
            )
            || !InventoryAuditJson.TryReadNullableNonWhitespaceString(
                item,
                "plannedDescription",
                out var plannedDesc
            )
            || !TryReadNullableLong(item, "elapsedSeconds", out var elapsed)
            || !TryReadNullableLong(item, "remainingSeconds", out var remaining)
            || !TryReadRequiredBool(item, "isOverdue", out var isOverdue)
        )
        {
            return false;
        }

        step = new BrewSessionStepProgressItem(
            stepId,
            planStepId,
            parentStepId,
            kind,
            nameSnapshot,
            position,
            status,
            concurrencyVersion,
            estStart,
            estEnd,
            actStart,
            actEnd,
            confirmedAt,
            notes,
            plannedDur,
            plannedOffset,
            tMin,
            tMax,
            phMin,
            phMax,
            expectedMeas,
            plannedDesc,
            elapsed,
            remaining,
            isOverdue
        );
        return true;
    }

    private static void WriteEventSummary(Utf8JsonWriter writer, BrewSessionEventSummary ev)
    {
        writer.WriteStartObject();
        writer.WriteString("eventId", ev.EventId);
        writer.WriteString("operationId", ev.OperationId);
        writer.WriteString("kind", ev.Kind);
        WriteNullableDateTimeOffset(writer, "occurredAt", ev.OccurredAt);
        writer.WriteString("description", ev.Description);
        WriteNullableGuid(writer, "stepId", ev.StepId);
        WriteDateTimeOffset(writer, "createdAt", ev.CreatedAt);
        writer.WriteEndObject();
    }

    private static bool TryParseEventSummaryArray(
        JsonElement el,
        out IReadOnlyList<BrewSessionEventSummary> events
    )
    {
        events = [];
        if (el.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var list = new List<BrewSessionEventSummary>();
        foreach (var item in el.EnumerateArray())
        {
            if (
                item.ValueKind != JsonValueKind.Object
                || !InventoryAuditJson.TryReadRequiredGuid(item, "eventId", out var eventId)
                || !InventoryAuditJson.TryReadRequiredGuid(item, "operationId", out var opId)
                || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                    item,
                    "kind",
                    out var kind
                )
                || !TryReadNullableDateTimeOffset(item, "occurredAt", out var occurredAt)
                || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                    item,
                    "description",
                    out var desc
                )
                || !InventoryAuditJson.TryReadNullableGuid(item, "stepId", out var stepId)
                || !TryReadRequiredDateTimeOffset(item, "createdAt", out var createdAt)
            )
            {
                return false;
            }

            list.Add(
                new BrewSessionEventSummary(
                    eventId,
                    opId,
                    kind,
                    occurredAt,
                    desc,
                    stepId,
                    createdAt
                )
            );
        }

        events = list;
        return true;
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

    private static void WriteNullableLong(Utf8JsonWriter writer, string name, long? value)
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

    private static void WriteDateTimeOffset(
        Utf8JsonWriter writer,
        string name,
        DateTimeOffset value
    ) =>
        writer.WriteString(
            name,
            InventoryAuditJson
                .TruncateToUtcMicroseconds(value)
                .ToString("O", CultureInfo.InvariantCulture)
        );

    private static void WriteNullableDateTimeOffset(
        Utf8JsonWriter writer,
        string name,
        DateTimeOffset? value
    )
    {
        if (value.HasValue)
        {
            WriteDateTimeOffset(writer, name, value.Value);
        }
        else
        {
            writer.WriteNull(name);
        }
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

        if (el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out var parsed))
        {
            value = parsed;
            return true;
        }

        return false;
    }

    private static bool TryReadRequiredLong(JsonElement obj, string property, out long value)
    {
        value = 0L;
        return obj.TryGetProperty(property, out var el)
            && el.ValueKind == JsonValueKind.Number
            && el.TryGetInt64(out value);
    }

    private static bool TryReadNullableLong(JsonElement obj, string property, out long? value)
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

        if (el.ValueKind == JsonValueKind.Number && el.TryGetInt64(out var parsed))
        {
            value = parsed;
            return true;
        }

        return false;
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

        if (el.ValueKind == JsonValueKind.Number && el.TryGetDecimal(out var parsed))
        {
            value = parsed;
            return true;
        }

        return false;
    }

    private static bool TryReadRequiredBool(JsonElement obj, string property, out bool value)
    {
        value = false;
        if (!obj.TryGetProperty(property, out var el))
        {
            return false;
        }

        if (el.ValueKind == JsonValueKind.True)
        {
            value = true;
            return true;
        }

        if (el.ValueKind == JsonValueKind.False)
        {
            value = false;
            return true;
        }

        return false;
    }

    private static bool TryReadRequiredDateTimeOffset(
        JsonElement obj,
        string property,
        out DateTimeOffset value
    )
    {
        value = default;
        if (
            !obj.TryGetProperty(property, out var el)
            || el.ValueKind != JsonValueKind.String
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

        value = parsed.ToUniversalTime();
        return true;
    }

    private static bool TryReadNullableDateTimeOffset(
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
            el.ValueKind == JsonValueKind.String
            && DateTimeOffset.TryParse(
                el.GetString(),
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var parsed
            )
        )
        {
            value = parsed.ToUniversalTime();
            return true;
        }

        return false;
    }

    internal sealed record SessionStartedAuditPayload(
        BrewSessionDetails SessionDetails,
        long SessionConcurrencyVersion,
        long PlanConcurrencyVersion,
        BrewPlanCoverage Coverage,
        IReadOnlyList<BrewPlanEquipmentWarning> EquipmentWarnings
    );

    internal sealed record MetadataUpdatedAuditPayload(
        BrewSessionDetails SessionDetails,
        long SessionConcurrencyVersion
    );

    internal sealed record StepTransitionAuditPayload(
        Guid BrewSessionId,
        string SessionStatus,
        long SessionConcurrencyVersion,
        BrewSessionStepProgressItem UpdatedStep,
        BrewSessionStepProgressItem? StartedNextStep,
        IReadOnlyList<BrewSessionStepProgressItem> Steps,
        IReadOnlyList<BrewSessionEventSummary> Events
    );
}
