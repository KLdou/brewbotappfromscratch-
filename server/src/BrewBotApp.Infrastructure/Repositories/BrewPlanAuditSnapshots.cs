using System.Globalization;
using System.Text.Json;
using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.Common.Models.Ingredients;

namespace BrewBotApp.Infrastructure.Repositories;

internal static class BrewPlanAuditSnapshots
{
    private const int currentSchemaVersion = 1;

    public static JsonDocument CreateDraftCreatedAudit(
        BrewPlanDetails planDetails,
        BrewPlanResources resources,
        IReadOnlyList<BrewPlanEquipmentWarning> equipmentWarnings
    )
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", currentSchemaVersion);
            writer.WritePropertyName("planDetails");
            WritePlanDetails(writer, planDetails);
            writer.WritePropertyName("resources");
            WriteResources(writer, resources);
            writer.WritePropertyName("equipmentWarnings");
            WriteWarnings(writer, equipmentWarnings);
            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    public static bool TryParseDraftCreatedAudit(
        JsonDocument? document,
        out DraftCreatedAuditPayload? payload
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
            || !root.TryGetProperty("planDetails", out var detailsEl)
            || !TryParsePlanDetails(detailsEl, out var details)
            || details is null
            || !root.TryGetProperty("resources", out var resEl)
            || !TryParseResources(resEl, out var resources)
            || resources is null
            || !root.TryGetProperty("equipmentWarnings", out var warnEl)
            || !TryParseWarnings(warnEl, out var warnings)
        )
        {
            return false;
        }

        payload = new DraftCreatedAuditPayload(details, resources, warnings);
        return true;
    }

    public static JsonDocument CreateDraftUpdatedAudit(
        BrewPlanDetails planDetails,
        bool createdNewRevision
    )
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", currentSchemaVersion);
            writer.WriteBoolean("createdNewRevision", createdNewRevision);
            writer.WritePropertyName("planDetails");
            WritePlanDetails(writer, planDetails);
            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    public static bool TryParseDraftUpdatedAudit(
        JsonDocument? document,
        out DraftUpdatedAuditPayload? payload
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
            || !TryReadRequiredBool(root, "createdNewRevision", out var createdNewRevision)
            || !root.TryGetProperty("planDetails", out var detailsEl)
            || !TryParsePlanDetails(detailsEl, out var details)
            || details is null
        )
        {
            return false;
        }

        payload = new DraftUpdatedAuditPayload(details, createdNewRevision);
        return true;
    }

    public static JsonDocument CreateEquipmentSetAudit(
        Guid brewPlanId,
        Guid revisionId,
        int revisionNumber,
        long concurrencyVersion,
        IReadOnlyList<BrewPlanEquipmentSnapshot> equipment,
        IReadOnlyList<BrewPlanEquipmentWarning> equipmentWarnings
    )
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", currentSchemaVersion);
            writer.WriteString("brewPlanId", brewPlanId);
            writer.WriteString("revisionId", revisionId);
            writer.WriteNumber("revisionNumber", revisionNumber);
            writer.WriteNumber("concurrencyVersion", concurrencyVersion);
            writer.WritePropertyName("equipment");
            WriteEquipmentList(writer, equipment);
            writer.WritePropertyName("equipmentWarnings");
            WriteWarnings(writer, equipmentWarnings);
            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    public static bool TryParseEquipmentSetAudit(
        JsonDocument? document,
        out EquipmentSetAuditPayload? payload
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
            || !InventoryAuditJson.TryReadRequiredGuid(root, "brewPlanId", out var planId)
            || !InventoryAuditJson.TryReadRequiredGuid(root, "revisionId", out var revId)
            || !TryReadRequiredInt(root, "revisionNumber", out var revNum)
            || !TryReadRequiredLong(root, "concurrencyVersion", out var concurrencyVersion)
            || !root.TryGetProperty("equipment", out var eqEl)
            || !TryParseEquipmentList(eqEl, out var equipment)
            || !root.TryGetProperty("equipmentWarnings", out var warnEl)
            || !TryParseWarnings(warnEl, out var warnings)
        )
        {
            return false;
        }

        payload = new EquipmentSetAuditPayload(
            planId,
            revId,
            revNum,
            concurrencyVersion,
            equipment,
            warnings
        );
        return true;
    }

    public static JsonDocument CreateWaterSetAudit(
        Guid brewPlanId,
        Guid revisionId,
        int revisionNumber,
        long concurrencyVersion,
        IReadOnlyList<BrewPlanWaterGroup> waterGroups
    )
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", currentSchemaVersion);
            writer.WriteString("brewPlanId", brewPlanId);
            writer.WriteString("revisionId", revisionId);
            writer.WriteNumber("revisionNumber", revisionNumber);
            writer.WriteNumber("concurrencyVersion", concurrencyVersion);
            writer.WritePropertyName("waterGroups");
            WriteWaterGroups(writer, waterGroups);
            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    public static bool TryParseWaterSetAudit(
        JsonDocument? document,
        out WaterSetAuditPayload? payload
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
            || !InventoryAuditJson.TryReadRequiredGuid(root, "brewPlanId", out var planId)
            || !InventoryAuditJson.TryReadRequiredGuid(root, "revisionId", out var revId)
            || !TryReadRequiredInt(root, "revisionNumber", out var revNum)
            || !TryReadRequiredLong(root, "concurrencyVersion", out var concurrencyVersion)
            || !root.TryGetProperty("waterGroups", out var wgEl)
            || !TryParseWaterGroups(wgEl, out var waterGroups)
        )
        {
            return false;
        }

        payload = new WaterSetAuditPayload(planId, revId, revNum, concurrencyVersion, waterGroups);
        return true;
    }

    public static JsonDocument CreateSubstitutionAppliedAudit(
        Guid brewPlanId,
        Guid revisionId,
        int revisionNumber,
        long concurrencyVersion,
        Guid replacedPlanIngredientId,
        BrewPlanIngredient appliedIngredient
    )
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", currentSchemaVersion);
            writer.WriteString("brewPlanId", brewPlanId);
            writer.WriteString("revisionId", revisionId);
            writer.WriteNumber("revisionNumber", revisionNumber);
            writer.WriteNumber("concurrencyVersion", concurrencyVersion);
            writer.WriteString("replacedPlanIngredientId", replacedPlanIngredientId);
            writer.WritePropertyName("appliedIngredient");
            WriteIngredient(writer, appliedIngredient);
            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    public static bool TryParseSubstitutionAppliedAudit(
        JsonDocument? document,
        out SubstitutionAppliedAuditPayload? payload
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
            || !InventoryAuditJson.TryReadRequiredGuid(root, "brewPlanId", out var planId)
            || !InventoryAuditJson.TryReadRequiredGuid(root, "revisionId", out var revId)
            || !TryReadRequiredInt(root, "revisionNumber", out var revNum)
            || !TryReadRequiredLong(root, "concurrencyVersion", out var concurrencyVersion)
            || !InventoryAuditJson.TryReadRequiredGuid(
                root,
                "replacedPlanIngredientId",
                out var replacedId
            )
            || !root.TryGetProperty("appliedIngredient", out var ingEl)
            || !TryParseIngredient(ingEl, out var applied)
            || applied is null
        )
        {
            return false;
        }

        payload = new SubstitutionAppliedAuditPayload(
            planId,
            revId,
            revNum,
            concurrencyVersion,
            replacedId,
            applied
        );
        return true;
    }

    public static JsonDocument CreatePlanScheduledAudit(BrewPlanDetails planDetails)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", currentSchemaVersion);
            writer.WritePropertyName("planDetails");
            WritePlanDetails(writer, planDetails);
            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    public static bool TryParsePlanScheduledAudit(
        JsonDocument? document,
        out PlanDetailsAuditPayload? payload
    ) => TryParseSinglePlanDetailsAudit(document, out payload);

    public static JsonDocument CreatePlanArchivedAudit(BrewPlanDetails planDetails) =>
        CreatePlanScheduledAudit(planDetails);

    public static bool TryParsePlanArchivedAudit(
        JsonDocument? document,
        out PlanDetailsAuditPayload? payload
    ) => TryParseSinglePlanDetailsAudit(document, out payload);

    public static JsonDocument CreatePlanConfirmedAudit(
        BrewPlanDetails planDetails,
        BrewPlanCoverage coverage,
        IReadOnlyList<BrewPlanReservationItem> reservations
    )
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", currentSchemaVersion);
            writer.WritePropertyName("planDetails");
            WritePlanDetails(writer, planDetails);
            writer.WritePropertyName("coverage");
            WriteCoverage(writer, coverage);
            writer.WritePropertyName("reservations");
            writer.WriteStartArray();
            foreach (var r in reservations)
            {
                WriteReservationItem(writer, r);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    public static bool TryParsePlanConfirmedAudit(
        JsonDocument? document,
        out PlanConfirmedAuditPayload? payload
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
            || !root.TryGetProperty("planDetails", out var detailsEl)
            || !TryParsePlanDetails(detailsEl, out var details)
            || details is null
            || !root.TryGetProperty("coverage", out var covEl)
            || !TryParseCoverage(covEl, out var coverage)
            || coverage is null
            || !root.TryGetProperty("reservations", out var resEl)
            || !TryParseReservationList(resEl, out var reservations)
        )
        {
            return false;
        }

        payload = new PlanConfirmedAuditPayload(details, coverage, reservations);
        return true;
    }

    public static JsonDocument CreatePlanCancelledAudit(
        BrewPlanDetails planDetails,
        IReadOnlyList<BrewPlanReservationItem> releasedReservations
    )
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", currentSchemaVersion);
            writer.WritePropertyName("planDetails");
            WritePlanDetails(writer, planDetails);
            writer.WritePropertyName("releasedReservations");
            writer.WriteStartArray();
            foreach (var r in releasedReservations)
            {
                WriteReservationItem(writer, r);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    public static bool TryParsePlanCancelledAudit(
        JsonDocument? document,
        out PlanCancelledAuditPayload? payload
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
            || !root.TryGetProperty("planDetails", out var detailsEl)
            || !TryParsePlanDetails(detailsEl, out var details)
            || details is null
            || !root.TryGetProperty("releasedReservations", out var resEl)
            || !TryParseReservationList(resEl, out var released)
        )
        {
            return false;
        }

        payload = new PlanCancelledAuditPayload(details, released);
        return true;
    }

    public static JsonDocument CreatePlanRetriedAudit(
        Guid sourceBrewPlanId,
        BrewPlanDetails planDetails,
        BrewPlanResources resources,
        IReadOnlyList<BrewPlanEquipmentWarning> equipmentWarnings
    )
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", currentSchemaVersion);
            writer.WriteString("sourceBrewPlanId", sourceBrewPlanId);
            writer.WritePropertyName("planDetails");
            WritePlanDetails(writer, planDetails);
            writer.WritePropertyName("resources");
            WriteResources(writer, resources);
            writer.WritePropertyName("equipmentWarnings");
            WriteWarnings(writer, equipmentWarnings);
            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    public static bool TryParsePlanRetriedAudit(
        JsonDocument? document,
        out PlanRetriedAuditPayload? payload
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
            || !InventoryAuditJson.TryReadRequiredGuid(
                root,
                "sourceBrewPlanId",
                out var sourceBrewPlanId
            )
            || !root.TryGetProperty("planDetails", out var detailsEl)
            || !TryParsePlanDetails(detailsEl, out var details)
            || details is null
            || !root.TryGetProperty("resources", out var resEl)
            || !TryParseResources(resEl, out var resources)
            || resources is null
            || !root.TryGetProperty("equipmentWarnings", out var warnEl)
            || !TryParseWarnings(warnEl, out var warnings)
        )
        {
            return false;
        }

        payload = new PlanRetriedAuditPayload(sourceBrewPlanId, details, resources, warnings);
        return true;
    }

    private static bool TryParseSinglePlanDetailsAudit(
        JsonDocument? document,
        out PlanDetailsAuditPayload? payload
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
            || !root.TryGetProperty("planDetails", out var detailsEl)
            || !TryParsePlanDetails(detailsEl, out var details)
            || details is null
        )
        {
            return false;
        }

        payload = new PlanDetailsAuditPayload(details);
        return true;
    }

    private static void WritePlanDetails(Utf8JsonWriter writer, BrewPlanDetails d)
    {
        writer.WriteStartObject();
        writer.WritePropertyName("metadata");
        WriteMetadata(writer, d.Metadata);
        writer.WritePropertyName("revision");
        WriteRevision(writer, d.Revision);
        writer.WriteBoolean("isCurrent", d.IsCurrent);
        writer.WriteBoolean("isFrozen", d.IsFrozen);
        writer.WritePropertyName("ingredients");
        writer.WriteStartArray();
        foreach (var ing in d.Ingredients)
        {
            WriteIngredient(writer, ing);
        }

        writer.WriteEndArray();
        writer.WritePropertyName("steps");
        writer.WriteStartArray();
        foreach (var step in d.Steps)
        {
            WriteStep(writer, step);
        }

        writer.WriteEndArray();
        if (d.SessionReference is null)
        {
            writer.WriteNull("sessionReference");
        }
        else
        {
            writer.WritePropertyName("sessionReference");
            writer.WriteStartObject();
            writer.WriteString("sessionId", d.SessionReference.SessionId);
            writer.WriteString("status", d.SessionReference.Status);
            writer.WriteString("planRevisionId", d.SessionReference.PlanRevisionId);
            WriteNullableDateTimeOffset(writer, "archivedAt", d.SessionReference.ArchivedAt);
            writer.WriteEndObject();
        }

        writer.WriteEndObject();
    }

    private static void WriteMetadata(Utf8JsonWriter writer, BrewPlanMetadata m)
    {
        writer.WriteStartObject();
        writer.WriteString("planId", m.PlanId);
        writer.WriteString("name", m.Name);
        writer.WriteString("status", m.Status);
        writer.WriteString("sourceRecipeVersionId", m.SourceRecipeVersionId);
        writer.WriteString("sourceRecipeName", m.SourceRecipeName);
        writer.WritePropertyName("schedule");
        writer.WriteStartObject();
        writer.WriteString("precision", m.Schedule.SchedulePrecision);
        WriteNullableDateOnly(writer, "scheduledOn", m.Schedule.ScheduledOn);
        WriteNullableDateTimeOffset(writer, "scheduledAt", m.Schedule.ScheduledAt);
        WriteNullableString(writer, "scheduleTimeZone", m.Schedule.ScheduleTimeZone);
        writer.WriteEndObject();
        writer.WriteString("currentRevisionId", m.CurrentRevisionId);
        WriteNullableGuid(writer, "frozenRevisionId", m.FrozenRevisionId);
        WriteNullableDateTimeOffset(writer, "frozenAt", m.FrozenAt);
        WriteNullableString(writer, "notes", m.Notes);
        writer.WriteNumber("concurrencyVersion", m.ConcurrencyVersion);
        WriteNullableGuid(writer, "currentCalculationId", m.CurrentCalculationId);
        writer.WriteString("createdAt", m.CreatedAt.ToUniversalTime());
        writer.WriteString("updatedAt", m.UpdatedAt.ToUniversalTime());
        WriteNullableDateTimeOffset(writer, "archivedAt", m.ArchivedAt);
        writer.WriteEndObject();
    }

    private static void WriteRevision(Utf8JsonWriter writer, BrewPlanRevisionSummary r)
    {
        writer.WriteStartObject();
        writer.WriteString("revisionId", r.RevisionId);
        writer.WriteNumber("revisionNumber", r.RevisionNumber);
        writer.WriteString("nameSnapshot", r.NameSnapshot);
        writer.WriteString("sourceRecipeVersionId", r.SourceRecipeVersionId);
        writer.WriteString("createdAt", r.CreatedAt.ToUniversalTime());
        WriteNullableGuid(writer, "calculationPolicyId", r.CalculationPolicyId);
        writer.WritePropertyName("targets");
        writer.WriteStartObject();
        WriteNullableDecimal(writer, "targetVolumeMl", r.Targets.TargetVolumeMl);
        WriteNullableString(writer, "targetVolumeBasis", r.Targets.TargetVolumeBasis);
        WriteNullableDecimal(writer, "targetOgBrix", r.Targets.TargetOgBrix);
        WriteNullableDecimal(writer, "targetFgBrix", r.Targets.TargetFgBrix);
        WriteNullableDecimal(writer, "targetAbvPercent", r.Targets.TargetAbvPercent);
        WriteNullableDecimal(writer, "targetIbu", r.Targets.TargetIbu);
        WriteNullableDecimal(writer, "targetColorEbc", r.Targets.TargetColorEbc);
        WriteNullableDecimal(writer, "efficiencyPercent", r.Targets.EfficiencyPercent);
        WriteNullableString(writer, "efficiencyBasis", r.Targets.EfficiencyBasis);
        writer.WriteEndObject();
        if (r.BeerStyle is null)
        {
            writer.WriteNull("beerStyle");
        }
        else
        {
            writer.WritePropertyName("beerStyle");
            writer.WriteStartObject();
            writer.WriteString("beerStyleId", r.BeerStyle.BeerStyleId);
            writer.WriteString("standard", r.BeerStyle.Standard);
            writer.WriteString("standardVersion", r.BeerStyle.StandardVersion);
            writer.WriteString("datasetRevision", r.BeerStyle.DatasetRevision);
            writer.WriteString("code", r.BeerStyle.Code);
            writer.WriteString("name", r.BeerStyle.Name);
            writer.WriteEndObject();
        }

        writer.WriteEndObject();
    }

    private static void WriteIngredient(Utf8JsonWriter writer, BrewPlanIngredient i)
    {
        writer.WriteStartObject();
        writer.WriteString("ingredientId", i.IngredientId);
        WriteNullableString(writer, "ingredientKind", i.Identity.IngredientKind);
        WriteNullableGuid(writer, "canonicalIngredientId", i.Identity.CanonicalIngredientId);
        WriteNullableString(writer, "declaredIngredientKind", i.DeclaredIngredientKind);
        WriteNullableString(writer, "canonicalName", i.CanonicalName);
        writer.WriteString("sourceRecipeVersionId", i.SourceRecipeVersionId);
        WriteNullableGuid(writer, "sourceIngredientId", i.SourceIngredientId);
        WriteNullableGuid(writer, "unmappedPackageId", i.UnmappedPackageId);
        WriteNullableGuid(writer, "ingredientReferenceId", i.IngredientReferenceId);
        writer.WriteString("originalName", i.OriginalName);
        writer.WriteNumber("amount", i.Amount);
        writer.WriteString("unit", i.Unit);
        writer.WriteNumber("position", i.Position);
        writer.WriteString("stage", i.Stage);
        writer.WriteString("propertyBasis", i.PropertyBasis);
        writer.WriteString("stockMode", i.StockMode);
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
        writer.WriteEndObject();
    }

    private static void WriteStep(Utf8JsonWriter writer, BrewPlanStep s)
    {
        writer.WriteStartObject();
        writer.WriteString("stepId", s.StepId);
        WriteNullableGuid(writer, "parentStepId", s.ParentStepId);
        WriteNullableGuid(writer, "ingredientId", s.IngredientId);
        writer.WriteString("sourceRecipeVersionId", s.SourceRecipeVersionId);
        WriteNullableGuid(writer, "sourceStepId", s.SourceStepId);
        writer.WriteString("kind", s.Kind);
        writer.WriteNumber("position", s.Position);
        writer.WriteString("name", s.Name);
        WriteNullableString(writer, "description", s.Description);
        WriteNullableInt(writer, "durationSeconds", s.DurationSeconds);
        WriteNullableInt(writer, "relativeOffsetSeconds", s.RelativeOffsetSeconds);
        WriteNullableDecimal(writer, "temperatureMinC", s.TemperatureMinC);
        WriteNullableDecimal(writer, "temperatureMaxC", s.TemperatureMaxC);
        WriteNullableDecimal(writer, "phMin", s.PhMin);
        WriteNullableDecimal(writer, "phMax", s.PhMax);
        WriteNullableString(writer, "expectedMeasurement", s.ExpectedMeasurement);
        writer.WriteEndObject();
    }

    private static void WriteResources(Utf8JsonWriter writer, BrewPlanResources r)
    {
        writer.WriteStartObject();
        writer.WritePropertyName("context");
        writer.WriteStartObject();
        writer.WriteString("planId", r.Context.PlanId);
        writer.WriteString("revisionId", r.Context.RevisionId);
        writer.WriteNumber("revisionNumber", r.Context.RevisionNumber);
        writer.WriteString("planSourceRecipeVersionId", r.Context.PlanSourceRecipeVersionId);
        writer.WriteString(
            "revisionSourceRecipeVersionId",
            r.Context.RevisionSourceRecipeVersionId
        );
        writer.WriteBoolean("isCurrent", r.Context.IsCurrent);
        writer.WriteBoolean("isFrozen", r.Context.IsFrozen);
        writer.WriteEndObject();
        writer.WritePropertyName("equipment");
        WriteEquipmentList(writer, r.Equipment);
        writer.WritePropertyName("waterGroups");
        WriteWaterGroups(writer, r.WaterGroups);
        writer.WriteEndObject();
    }

    private static void WriteEquipmentList(
        Utf8JsonWriter writer,
        IReadOnlyList<BrewPlanEquipmentSnapshot> list
    )
    {
        writer.WriteStartArray();
        foreach (var e in list)
        {
            writer.WriteStartObject();
            writer.WriteString("linkId", e.LinkId);
            writer.WriteString("equipmentId", e.EquipmentId);
            WriteNullableGuid(writer, "powerId", e.PowerId);
            writer.WriteString("role", e.Role);
            writer.WriteString("nameSnapshot", e.NameSnapshot);
            WriteNullableDecimal(writer, "capacityMl", e.CapacityMl);
            WriteNullableDecimal(writer, "workingMinMl", e.WorkingMinMl);
            WriteNullableDecimal(writer, "workingMaxMl", e.WorkingMaxMl);
            WriteNullableDecimal(writer, "fermentationMaxMl", e.FermentationMaxMl);
            WriteNullableInt(writer, "watts", e.Watts);
            WriteNullableDecimal(writer, "heatingCPerSecond", e.HeatingCPerSecond);
            WriteNullableDecimal(writer, "boilOffMlPerHour", e.BoilOffMlPerHour);
            writer.WriteString("createdAt", e.CreatedAt.ToUniversalTime());
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    private static void WriteWaterGroups(
        Utf8JsonWriter writer,
        IReadOnlyList<BrewPlanWaterGroup> groups
    )
    {
        writer.WriteStartArray();
        foreach (var g in groups)
        {
            writer.WriteStartObject();
            writer.WriteString("waterGroupId", g.WaterGroupId);
            writer.WriteString("kind", g.Kind);
            WriteNullableGuid(writer, "waterProfileId", g.WaterProfileId);
            WriteNullableString(writer, "sourceName", g.SourceName);
            WriteNullableDecimal(writer, "volumeMl", g.VolumeMl);
            writer.WritePropertyName("source");
            writer.WriteStartObject();
            WriteNullableDecimal(writer, "caPpm", g.Source.Ions.CaPpm);
            WriteNullableDecimal(writer, "mgPpm", g.Source.Ions.MgPpm);
            WriteNullableDecimal(writer, "naPpm", g.Source.Ions.NaPpm);
            WriteNullableDecimal(writer, "clPpm", g.Source.Ions.ClPpm);
            WriteNullableDecimal(writer, "so4Ppm", g.Source.Ions.So4Ppm);
            WriteNullableDecimal(writer, "hco3Ppm", g.Source.Ions.Hco3Ppm);
            WriteNullableDecimal(writer, "ph", g.Source.Ph);
            writer.WriteEndObject();
            writer.WritePropertyName("target");
            writer.WriteStartObject();
            WriteIonRange(writer, "ca", g.Target.Ca);
            WriteIonRange(writer, "mg", g.Target.Mg);
            WriteIonRange(writer, "na", g.Target.Na);
            WriteIonRange(writer, "cl", g.Target.Cl);
            WriteIonRange(writer, "so4", g.Target.So4);
            WriteIonRange(writer, "hco3", g.Target.Hco3);
            writer.WriteEndObject();
            writer.WritePropertyName("predicted");
            writer.WriteStartObject();
            WriteNullableDecimal(writer, "caPpm", g.Predicted.CaPpm);
            WriteNullableDecimal(writer, "mgPpm", g.Predicted.MgPpm);
            WriteNullableDecimal(writer, "naPpm", g.Predicted.NaPpm);
            WriteNullableDecimal(writer, "clPpm", g.Predicted.ClPpm);
            WriteNullableDecimal(writer, "so4Ppm", g.Predicted.So4Ppm);
            WriteNullableDecimal(writer, "hco3Ppm", g.Predicted.Hco3Ppm);
            writer.WriteEndObject();
            writer.WriteString("treatmentState", g.TreatmentState);
            WriteNullableString(writer, "calculationMethod", g.CalculationMethod);
            WriteNullableString(writer, "notes", g.Notes);
            writer.WriteString("createdAt", g.CreatedAt.ToUniversalTime());
            writer.WritePropertyName("additions");
            writer.WriteStartArray();
            foreach (var add in g.Additions)
            {
                writer.WriteStartObject();
                writer.WriteString("additionId", add.AdditionId);
                writer.WriteString("createdAt", add.CreatedAt.ToUniversalTime());
                writer.WritePropertyName("ingredient");
                WriteIngredient(writer, add.Ingredient);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    private static void WriteIonRange(
        Utf8JsonWriter writer,
        string name,
        BrewPlanWaterIonRange range
    )
    {
        writer.WritePropertyName(name);
        writer.WriteStartObject();
        WriteNullableDecimal(writer, "minPpm", range.MinPpm);
        WriteNullableDecimal(writer, "maxPpm", range.MaxPpm);
        writer.WriteEndObject();
    }

    internal static void WriteWarnings(
        Utf8JsonWriter writer,
        IReadOnlyList<BrewPlanEquipmentWarning> warnings
    )
    {
        writer.WriteStartArray();
        foreach (var w in warnings)
        {
            writer.WriteStartObject();
            writer.WriteString("equipmentId", w.EquipmentId);
            writer.WriteString("role", w.Role);
            writer.WriteString("equipmentName", w.EquipmentName);
            writer.WriteString("warningCode", w.WarningCode);
            writer.WriteString("message", w.Message);
            WriteNullableGuid(writer, "relatedSessionId", w.RelatedSessionId);
            WriteNullableString(writer, "relatedSessionName", w.RelatedSessionName);
            WriteNullableDecimal(writer, "limitMl", w.LimitMl);
            WriteNullableDecimal(writer, "plannedMl", w.PlannedMl);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    private static bool TryParsePlanDetails(JsonElement el, out BrewPlanDetails? details)
    {
        details = null;
        if (
            el.ValueKind != JsonValueKind.Object
            || !el.TryGetProperty("metadata", out var metaEl)
            || !TryParseMetadata(metaEl, out var meta)
            || meta is null
            || !el.TryGetProperty("revision", out var revEl)
            || !TryParseRevision(revEl, out var rev)
            || rev is null
            || !TryReadRequiredBool(el, "isCurrent", out var isCurrent)
            || !TryReadRequiredBool(el, "isFrozen", out var isFrozen)
            || !el.TryGetProperty("ingredients", out var ingsEl)
            || ingsEl.ValueKind != JsonValueKind.Array
            || !el.TryGetProperty("steps", out var stepsEl)
            || stepsEl.ValueKind != JsonValueKind.Array
        )
        {
            return false;
        }

        var ingredients = new List<BrewPlanIngredient>();
        foreach (var item in ingsEl.EnumerateArray())
        {
            if (!TryParseIngredient(item, out var ing) || ing is null)
            {
                return false;
            }

            ingredients.Add(ing);
        }

        var steps = new List<BrewPlanStep>();
        foreach (var item in stepsEl.EnumerateArray())
        {
            if (!TryParseStep(item, out var step) || step is null)
            {
                return false;
            }

            steps.Add(step);
        }

        BrewPlanSessionReference? sessionReference = null;
        if (
            el.TryGetProperty("sessionReference", out var sessEl)
            && sessEl.ValueKind != JsonValueKind.Null
        )
        {
            if (
                sessEl.ValueKind != JsonValueKind.Object
                || !InventoryAuditJson.TryReadRequiredGuid(sessEl, "sessionId", out var sessId)
                || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                    sessEl,
                    "status",
                    out var sessStatus
                )
                || !InventoryAuditJson.TryReadRequiredGuid(
                    sessEl,
                    "planRevisionId",
                    out var sessPlanRevId
                )
                || !TryReadNullableDateTimeOffset(sessEl, "archivedAt", out var sessArchivedAt)
            )
            {
                return false;
            }

            sessionReference = new BrewPlanSessionReference(
                sessId,
                sessStatus,
                sessPlanRevId,
                sessArchivedAt
            );
        }

        details = new BrewPlanDetails(
            meta,
            rev,
            isCurrent,
            isFrozen,
            ingredients,
            steps,
            sessionReference
        );
        return true;
    }

    private static bool TryParseMetadata(JsonElement el, out BrewPlanMetadata? meta)
    {
        meta = null;
        if (
            el.ValueKind != JsonValueKind.Object
            || !InventoryAuditJson.TryReadRequiredGuid(el, "planId", out var planId)
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(el, "name", out var name)
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(el, "status", out var status)
            || !InventoryAuditJson.TryReadRequiredGuid(
                el,
                "sourceRecipeVersionId",
                out var srcVerId
            )
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                el,
                "sourceRecipeName",
                out var srcName
            )
            || !el.TryGetProperty("schedule", out var schedEl)
            || schedEl.ValueKind != JsonValueKind.Object
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                schedEl,
                "precision",
                out var precision
            )
            || !TryReadNullableDateOnly(schedEl, "scheduledOn", out var scheduledOn)
            || !TryReadNullableDateTimeOffset(schedEl, "scheduledAt", out var scheduledAt)
            || !TryReadNullableString(schedEl, "scheduleTimeZone", out var tz)
            || !InventoryAuditJson.TryReadRequiredGuid(el, "currentRevisionId", out var curRevId)
            || !InventoryAuditJson.TryReadNullableGuid(el, "frozenRevisionId", out var frozenRevId)
            || !TryReadNullableDateTimeOffset(el, "frozenAt", out var frozenAt)
            || !TryReadNullableString(el, "notes", out var notes)
            || !TryReadRequiredLong(el, "concurrencyVersion", out var concurrencyVersion)
            || !InventoryAuditJson.TryReadNullableGuid(el, "currentCalculationId", out var calcId)
            || !TryReadRequiredDateTimeOffset(el, "createdAt", out var createdAt)
            || !TryReadRequiredDateTimeOffset(el, "updatedAt", out var updatedAt)
            || !TryReadNullableDateTimeOffset(el, "archivedAt", out var archivedAt)
        )
        {
            return false;
        }

        meta = new BrewPlanMetadata(
            planId,
            name,
            status,
            srcVerId,
            srcName,
            new BrewPlanSchedule(precision, scheduledOn, scheduledAt, tz),
            curRevId,
            frozenRevId,
            frozenAt,
            notes,
            concurrencyVersion,
            calcId,
            createdAt,
            updatedAt,
            archivedAt
        );
        return true;
    }

    private static bool TryParseRevision(JsonElement el, out BrewPlanRevisionSummary? rev)
    {
        rev = null;
        if (
            el.ValueKind != JsonValueKind.Object
            || !InventoryAuditJson.TryReadRequiredGuid(el, "revisionId", out var revId)
            || !TryReadRequiredInt(el, "revisionNumber", out var revNum)
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                el,
                "nameSnapshot",
                out var nameSnapshot
            )
            || !InventoryAuditJson.TryReadRequiredGuid(
                el,
                "sourceRecipeVersionId",
                out var srcVerId
            )
            || !TryReadRequiredDateTimeOffset(el, "createdAt", out var createdAt)
            || !InventoryAuditJson.TryReadNullableGuid(el, "calculationPolicyId", out var policyId)
            || !el.TryGetProperty("targets", out var tEl)
            || tEl.ValueKind != JsonValueKind.Object
            || !TryReadNullableDecimal(tEl, "targetVolumeMl", out var tVol)
            || !TryReadNullableString(tEl, "targetVolumeBasis", out var tVolBasis)
            || !TryReadNullableDecimal(tEl, "targetOgBrix", out var tOg)
            || !TryReadNullableDecimal(tEl, "targetFgBrix", out var tFg)
            || !TryReadNullableDecimal(tEl, "targetAbvPercent", out var tAbv)
            || !TryReadNullableDecimal(tEl, "targetIbu", out var tIbu)
            || !TryReadNullableDecimal(tEl, "targetColorEbc", out var tColor)
            || !TryReadNullableDecimal(tEl, "efficiencyPercent", out var tEff)
            || !TryReadNullableString(tEl, "efficiencyBasis", out var tEffBasis)
            || !el.TryGetProperty("beerStyle", out var styleEl)
        )
        {
            return false;
        }

        BrewPlanBeerStyle? style = null;
        if (styleEl.ValueKind != JsonValueKind.Null)
        {
            if (
                styleEl.ValueKind != JsonValueKind.Object
                || !InventoryAuditJson.TryReadRequiredGuid(styleEl, "beerStyleId", out var sId)
                || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                    styleEl,
                    "standard",
                    out var sStd
                )
                || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                    styleEl,
                    "standardVersion",
                    out var sVer
                )
                || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                    styleEl,
                    "datasetRevision",
                    out var sDs
                )
                || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                    styleEl,
                    "code",
                    out var sCode
                )
                || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                    styleEl,
                    "name",
                    out var sName
                )
            )
            {
                return false;
            }

            style = new BrewPlanBeerStyle(sId, sStd, sVer, sDs, sCode, sName);
        }

        rev = new BrewPlanRevisionSummary(
            revId,
            revNum,
            nameSnapshot,
            srcVerId,
            createdAt,
            policyId,
            new BrewPlanTargets(tVol, tVolBasis, tOg, tFg, tAbv, tIbu, tColor, tEff, tEffBasis),
            style
        );
        return true;
    }

    private static bool TryParseIngredient(JsonElement el, out BrewPlanIngredient? ing)
    {
        ing = null;
        if (
            el.ValueKind != JsonValueKind.Object
            || !InventoryAuditJson.TryReadRequiredGuid(el, "ingredientId", out var ingId)
            || !TryReadNullableString(el, "ingredientKind", out var idKind)
            || !InventoryAuditJson.TryReadNullableGuid(
                el,
                "canonicalIngredientId",
                out var canonicalId
            )
            || !TryReadNullableString(el, "declaredIngredientKind", out var declaredKind)
            || !TryReadNullableString(el, "canonicalName", out var canonicalName)
            || !InventoryAuditJson.TryReadRequiredGuid(
                el,
                "sourceRecipeVersionId",
                out var srcVerId
            )
            || !InventoryAuditJson.TryReadNullableGuid(el, "sourceIngredientId", out var srcIngId)
            || !InventoryAuditJson.TryReadNullableGuid(el, "unmappedPackageId", out var unmappedId)
            || !InventoryAuditJson.TryReadNullableGuid(el, "ingredientReferenceId", out var refId)
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                el,
                "originalName",
                out var origName
            )
            || !TryReadRequiredDecimal(el, "amount", out var amount)
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(el, "unit", out var unit)
            || !TryReadRequiredInt(el, "position", out var position)
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(el, "stage", out var stage)
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                el,
                "propertyBasis",
                out var propBasis
            )
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                el,
                "stockMode",
                out var stockMode
            )
            || !TryReadNullableString(el, "manufacturerName", out var mfg)
            || !TryReadNullableString(el, "countryOfOrigin", out var country)
            || !TryReadNullableString(el, "form", out var form)
            || !TryReadNullableInt32(el, "cropYear", out var cropYear)
            || !TryReadNullableDecimal(el, "alphaAcidPercent", out var aa)
            || !TryReadNullableDecimal(el, "colorEbc", out var ebc)
            || !TryReadNullableDecimal(el, "extractPercent", out var extract)
            || !TryReadNullableString(el, "extractBasis", out var extractBasis)
            || !TryReadNullableDecimal(el, "moisturePercent", out var moisture)
            || !TryReadNullableDecimal(el, "concentrationPercent", out var conc)
            || !TryReadNullableString(el, "concentrationBasis", out var concBasis)
            || !TryReadNullableDecimal(el, "densityGPerMl", out var density)
            || !TryReadNullableString(el, "grainState", out var grainState)
        )
        {
            return false;
        }

        ing = new BrewPlanIngredient(
            ingId,
            new IngredientIdentity(idKind, canonicalId),
            declaredKind,
            canonicalName,
            srcVerId,
            srcIngId,
            unmappedId,
            refId,
            origName,
            amount,
            unit,
            position,
            stage,
            propBasis,
            stockMode,
            mfg,
            country,
            form,
            cropYear,
            aa,
            ebc,
            extract,
            extractBasis,
            moisture,
            conc,
            concBasis,
            density,
            grainState
        );
        return true;
    }

    private static bool TryParseStep(JsonElement el, out BrewPlanStep? step)
    {
        step = null;
        if (
            el.ValueKind != JsonValueKind.Object
            || !InventoryAuditJson.TryReadRequiredGuid(el, "stepId", out var stepId)
            || !InventoryAuditJson.TryReadNullableGuid(el, "parentStepId", out var parentId)
            || !InventoryAuditJson.TryReadNullableGuid(el, "ingredientId", out var ingId)
            || !InventoryAuditJson.TryReadRequiredGuid(
                el,
                "sourceRecipeVersionId",
                out var srcVerId
            )
            || !InventoryAuditJson.TryReadNullableGuid(el, "sourceStepId", out var srcStepId)
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(el, "kind", out var kind)
            || !TryReadRequiredInt(el, "position", out var position)
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(el, "name", out var name)
            || !TryReadNullableString(el, "description", out var desc)
            || !TryReadNullableInt32(el, "durationSeconds", out var dur)
            || !TryReadNullableInt32(el, "relativeOffsetSeconds", out var offset)
            || !TryReadNullableDecimal(el, "temperatureMinC", out var tMin)
            || !TryReadNullableDecimal(el, "temperatureMaxC", out var tMax)
            || !TryReadNullableDecimal(el, "phMin", out var phMin)
            || !TryReadNullableDecimal(el, "phMax", out var phMax)
            || !TryReadNullableString(el, "expectedMeasurement", out var expectedMeas)
        )
        {
            return false;
        }

        step = new BrewPlanStep(
            stepId,
            parentId,
            ingId,
            srcVerId,
            srcStepId,
            kind,
            position,
            name,
            desc,
            dur,
            offset,
            tMin,
            tMax,
            phMin,
            phMax,
            expectedMeas
        );
        return true;
    }

    private static bool TryParseResources(JsonElement el, out BrewPlanResources? resources)
    {
        resources = null;
        if (
            el.ValueKind != JsonValueKind.Object
            || !el.TryGetProperty("context", out var ctxEl)
            || ctxEl.ValueKind != JsonValueKind.Object
            || !InventoryAuditJson.TryReadRequiredGuid(ctxEl, "planId", out var planId)
            || !InventoryAuditJson.TryReadRequiredGuid(ctxEl, "revisionId", out var revId)
            || !TryReadRequiredInt(ctxEl, "revisionNumber", out var revNum)
            || !InventoryAuditJson.TryReadRequiredGuid(
                ctxEl,
                "planSourceRecipeVersionId",
                out var planSrcVerId
            )
            || !InventoryAuditJson.TryReadRequiredGuid(
                ctxEl,
                "revisionSourceRecipeVersionId",
                out var revSrcVerId
            )
            || !TryReadRequiredBool(ctxEl, "isCurrent", out var isCurrent)
            || !TryReadRequiredBool(ctxEl, "isFrozen", out var isFrozen)
            || !el.TryGetProperty("equipment", out var eqEl)
            || !TryParseEquipmentList(eqEl, out var equipment)
            || !el.TryGetProperty("waterGroups", out var wgEl)
            || !TryParseWaterGroups(wgEl, out var waterGroups)
        )
        {
            return false;
        }

        resources = new BrewPlanResources(
            new BrewPlanResourceContext(
                planId,
                revId,
                revNum,
                planSrcVerId,
                revSrcVerId,
                isCurrent,
                isFrozen
            ),
            equipment,
            waterGroups
        );
        return true;
    }

    private static bool TryParseEquipmentList(
        JsonElement el,
        out IReadOnlyList<BrewPlanEquipmentSnapshot> list
    )
    {
        list = [];
        if (el.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var items = new List<BrewPlanEquipmentSnapshot>();
        foreach (var item in el.EnumerateArray())
        {
            if (
                item.ValueKind != JsonValueKind.Object
                || !InventoryAuditJson.TryReadRequiredGuid(item, "linkId", out var linkId)
                || !InventoryAuditJson.TryReadRequiredGuid(item, "equipmentId", out var eqId)
                || !InventoryAuditJson.TryReadNullableGuid(item, "powerId", out var powerId)
                || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                    item,
                    "role",
                    out var role
                )
                || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                    item,
                    "nameSnapshot",
                    out var nameSnapshot
                )
                || !TryReadNullableDecimal(item, "capacityMl", out var cap)
                || !TryReadNullableDecimal(item, "workingMinMl", out var wMin)
                || !TryReadNullableDecimal(item, "workingMaxMl", out var wMax)
                || !TryReadNullableDecimal(item, "fermentationMaxMl", out var fMax)
                || !TryReadNullableInt32(item, "watts", out var watts)
                || !TryReadNullableDecimal(item, "heatingCPerSecond", out var heat)
                || !TryReadNullableDecimal(item, "boilOffMlPerHour", out var boilOff)
                || !TryReadRequiredDateTimeOffset(item, "createdAt", out var createdAt)
            )
            {
                return false;
            }

            items.Add(
                new BrewPlanEquipmentSnapshot(
                    linkId,
                    eqId,
                    powerId,
                    role,
                    nameSnapshot,
                    cap,
                    wMin,
                    wMax,
                    fMax,
                    watts,
                    heat,
                    boilOff,
                    createdAt
                )
            );
        }

        list = items;
        return true;
    }

    private static bool TryParseWaterGroups(
        JsonElement el,
        out IReadOnlyList<BrewPlanWaterGroup> groups
    )
    {
        groups = [];
        if (el.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var list = new List<BrewPlanWaterGroup>();
        foreach (var item in el.EnumerateArray())
        {
            if (
                item.ValueKind != JsonValueKind.Object
                || !InventoryAuditJson.TryReadRequiredGuid(item, "waterGroupId", out var wgId)
                || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                    item,
                    "kind",
                    out var kind
                )
                || !InventoryAuditJson.TryReadNullableGuid(
                    item,
                    "waterProfileId",
                    out var profileId
                )
                || !TryReadNullableString(item, "sourceName", out var sourceName)
                || !TryReadNullableDecimal(item, "volumeMl", out var volMl)
                || !item.TryGetProperty("source", out var srcEl)
                || srcEl.ValueKind != JsonValueKind.Object
                || !TryParseIons(srcEl, out var srcIons)
                || !TryReadNullableDecimal(srcEl, "ph", out var srcPh)
                || !item.TryGetProperty("target", out var tgtEl)
                || tgtEl.ValueKind != JsonValueKind.Object
                || !TryParseIonRange(tgtEl, "ca", out var tCa)
                || !TryParseIonRange(tgtEl, "mg", out var tMg)
                || !TryParseIonRange(tgtEl, "na", out var tNa)
                || !TryParseIonRange(tgtEl, "cl", out var tCl)
                || !TryParseIonRange(tgtEl, "so4", out var tSo4)
                || !TryParseIonRange(tgtEl, "hco3", out var tHco3)
                || !item.TryGetProperty("predicted", out var predEl)
                || predEl.ValueKind != JsonValueKind.Object
                || !TryParseIons(predEl, out var predIons)
                || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                    item,
                    "treatmentState",
                    out var treatmentState
                )
                || !TryReadNullableString(item, "calculationMethod", out var calcMethod)
                || !TryReadNullableString(item, "notes", out var notes)
                || !TryReadRequiredDateTimeOffset(item, "createdAt", out var createdAt)
                || !item.TryGetProperty("additions", out var addsEl)
                || addsEl.ValueKind != JsonValueKind.Array
            )
            {
                return false;
            }

            var additions = new List<BrewPlanWaterAddition>();
            foreach (var addEl in addsEl.EnumerateArray())
            {
                if (
                    addEl.ValueKind != JsonValueKind.Object
                    || !InventoryAuditJson.TryReadRequiredGuid(
                        addEl,
                        "additionId",
                        out var additionId
                    )
                    || !TryReadRequiredDateTimeOffset(addEl, "createdAt", out var addCreated)
                    || !addEl.TryGetProperty("ingredient", out var ingEl)
                    || !TryParseIngredient(ingEl, out var ingredient)
                    || ingredient is null
                )
                {
                    return false;
                }

                additions.Add(new BrewPlanWaterAddition(additionId, addCreated, ingredient));
            }

            list.Add(
                new BrewPlanWaterGroup(
                    wgId,
                    kind,
                    profileId,
                    sourceName,
                    volMl,
                    new BrewPlanWaterSource(srcIons!, srcPh),
                    new BrewPlanWaterTarget(tCa!, tMg!, tNa!, tCl!, tSo4!, tHco3!),
                    predIons!,
                    treatmentState,
                    calcMethod,
                    notes,
                    createdAt,
                    additions
                )
            );
        }

        groups = list;
        return true;
    }

    private static bool TryParseIons(JsonElement el, out BrewPlanWaterIons? ions)
    {
        ions = null;
        if (
            !TryReadNullableDecimal(el, "caPpm", out var ca)
            || !TryReadNullableDecimal(el, "mgPpm", out var mg)
            || !TryReadNullableDecimal(el, "naPpm", out var na)
            || !TryReadNullableDecimal(el, "clPpm", out var cl)
            || !TryReadNullableDecimal(el, "so4Ppm", out var so4)
            || !TryReadNullableDecimal(el, "hco3Ppm", out var hco3)
        )
        {
            return false;
        }

        ions = new BrewPlanWaterIons(ca, mg, na, cl, so4, hco3);
        return true;
    }

    private static bool TryParseIonRange(
        JsonElement el,
        string name,
        out BrewPlanWaterIonRange? range
    )
    {
        range = null;
        if (
            !el.TryGetProperty(name, out var rEl)
            || rEl.ValueKind != JsonValueKind.Object
            || !TryReadNullableDecimal(rEl, "minPpm", out var min)
            || !TryReadNullableDecimal(rEl, "maxPpm", out var max)
        )
        {
            return false;
        }

        range = new BrewPlanWaterIonRange(min, max);
        return true;
    }

    internal static bool TryParseWarnings(
        JsonElement el,
        out IReadOnlyList<BrewPlanEquipmentWarning> warnings
    )
    {
        warnings = [];
        if (el.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var list = new List<BrewPlanEquipmentWarning>();
        foreach (var item in el.EnumerateArray())
        {
            if (
                item.ValueKind != JsonValueKind.Object
                || !InventoryAuditJson.TryReadRequiredGuid(item, "equipmentId", out var eqId)
                || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                    item,
                    "role",
                    out var role
                )
                || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                    item,
                    "equipmentName",
                    out var eqName
                )
                || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                    item,
                    "warningCode",
                    out var code
                )
                || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                    item,
                    "message",
                    out var msg
                )
                || !InventoryAuditJson.TryReadNullableGuid(item, "relatedSessionId", out var sessId)
                || !TryReadNullableString(item, "relatedSessionName", out var sessName)
                || !TryReadNullableDecimal(item, "limitMl", out var limitMl)
                || !TryReadNullableDecimal(item, "plannedMl", out var plannedMl)
            )
            {
                return false;
            }

            list.Add(
                new BrewPlanEquipmentWarning(
                    eqId,
                    role,
                    eqName,
                    code,
                    msg,
                    sessId,
                    sessName,
                    limitMl,
                    plannedMl
                )
            );
        }

        warnings = list;
        return true;
    }

    private static void WriteNullableString(Utf8JsonWriter writer, string prop, string? value)
    {
        if (value is null)
        {
            writer.WriteNull(prop);
        }
        else
        {
            writer.WriteString(prop, value);
        }
    }

    private static void WriteNullableGuid(Utf8JsonWriter writer, string prop, Guid? value)
    {
        if (!value.HasValue)
        {
            writer.WriteNull(prop);
        }
        else
        {
            writer.WriteString(prop, value.Value);
        }
    }

    private static void WriteNullableInt(Utf8JsonWriter writer, string prop, int? value)
    {
        if (!value.HasValue)
        {
            writer.WriteNull(prop);
        }
        else
        {
            writer.WriteNumber(prop, value.Value);
        }
    }

    private static void WriteNullableDecimal(Utf8JsonWriter writer, string prop, decimal? value)
    {
        if (!value.HasValue)
        {
            writer.WriteNull(prop);
        }
        else
        {
            writer.WriteNumber(prop, value.Value);
        }
    }

    private static void WriteNullableDateOnly(Utf8JsonWriter writer, string prop, DateOnly? value)
    {
        if (!value.HasValue)
        {
            writer.WriteNull(prop);
        }
        else
        {
            writer.WriteString(
                prop,
                value.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            );
        }
    }

    private static void WriteNullableDateTimeOffset(
        Utf8JsonWriter writer,
        string prop,
        DateTimeOffset? value
    )
    {
        if (!value.HasValue)
        {
            writer.WriteNull(prop);
        }
        else
        {
            writer.WriteString(prop, value.Value.ToUniversalTime());
        }
    }

    private static bool TryReadRequiredBool(JsonElement el, string prop, out bool value)
    {
        value = false;
        if (!el.TryGetProperty(prop, out var p))
        {
            return false;
        }

        if (p.ValueKind == JsonValueKind.True)
        {
            value = true;
            return true;
        }

        if (p.ValueKind == JsonValueKind.False)
        {
            value = false;
            return true;
        }

        return false;
    }

    private static bool TryReadRequiredInt(JsonElement el, string prop, out int value)
    {
        value = 0;
        return el.TryGetProperty(prop, out var p) && p.TryGetInt32(out value);
    }

    private static bool TryReadRequiredLong(JsonElement el, string prop, out long value)
    {
        value = 0L;
        return el.TryGetProperty(prop, out var p) && p.TryGetInt64(out value);
    }

    private static bool TryReadRequiredDecimal(JsonElement el, string prop, out decimal value)
    {
        value = 0m;
        return el.TryGetProperty(prop, out var p) && p.TryGetDecimal(out value);
    }

    private static bool TryReadNullableString(JsonElement el, string prop, out string? value)
    {
        value = null;
        if (!el.TryGetProperty(prop, out var p))
        {
            return false;
        }

        if (p.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (p.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        var raw = p.GetString();
        if (raw is null || raw.Contains('\0'))
        {
            return false;
        }

        value = raw;
        return true;
    }

    private static bool TryReadNullableDecimal(JsonElement el, string prop, out decimal? value)
    {
        value = null;
        if (!el.TryGetProperty(prop, out var p))
        {
            return false;
        }

        if (p.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (p.ValueKind != JsonValueKind.Number || !p.TryGetDecimal(out var parsed))
        {
            return false;
        }

        value = parsed;
        return true;
    }

    private static bool TryReadNullableInt32(JsonElement el, string prop, out int? value)
    {
        value = null;
        if (!el.TryGetProperty(prop, out var p))
        {
            return false;
        }

        if (p.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (p.ValueKind != JsonValueKind.Number || !p.TryGetInt32(out var parsed))
        {
            return false;
        }

        value = parsed;
        return true;
    }

    private static bool TryReadRequiredDateTimeOffset(
        JsonElement el,
        string prop,
        out DateTimeOffset value
    )
    {
        value = default;
        return el.TryGetProperty(prop, out var p)
            && p.ValueKind == JsonValueKind.String
            && DateTimeOffset.TryParse(
                p.GetString(),
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out value
            );
    }

    private static bool TryReadNullableDateTimeOffset(
        JsonElement el,
        string prop,
        out DateTimeOffset? value
    )
    {
        value = null;
        if (!el.TryGetProperty(prop, out var p))
        {
            return false;
        }

        if (p.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (
            p.ValueKind == JsonValueKind.String
            && DateTimeOffset.TryParse(
                p.GetString(),
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var parsed
            )
        )
        {
            value = parsed;
            return true;
        }

        return false;
    }

    private static bool TryReadNullableDateOnly(JsonElement el, string prop, out DateOnly? value)
    {
        value = null;
        if (!el.TryGetProperty(prop, out var p))
        {
            return false;
        }

        if (p.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (
            p.ValueKind == JsonValueKind.String
            && DateOnly.TryParseExact(
                p.GetString(),
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var parsed
            )
        )
        {
            value = parsed;
            return true;
        }

        return false;
    }

    internal sealed record DraftCreatedAuditPayload(
        BrewPlanDetails PlanDetails,
        BrewPlanResources Resources,
        IReadOnlyList<BrewPlanEquipmentWarning> EquipmentWarnings
    );

    internal sealed record DraftUpdatedAuditPayload(
        BrewPlanDetails PlanDetails,
        bool CreatedNewRevision
    );

    internal sealed record EquipmentSetAuditPayload(
        Guid BrewPlanId,
        Guid RevisionId,
        int RevisionNumber,
        long ConcurrencyVersion,
        IReadOnlyList<BrewPlanEquipmentSnapshot> Equipment,
        IReadOnlyList<BrewPlanEquipmentWarning> EquipmentWarnings
    );

    internal sealed record WaterSetAuditPayload(
        Guid BrewPlanId,
        Guid RevisionId,
        int RevisionNumber,
        long ConcurrencyVersion,
        IReadOnlyList<BrewPlanWaterGroup> WaterGroups
    );

    internal sealed record SubstitutionAppliedAuditPayload(
        Guid BrewPlanId,
        Guid RevisionId,
        int RevisionNumber,
        long ConcurrencyVersion,
        Guid ReplacedPlanIngredientId,
        BrewPlanIngredient AppliedIngredient
    );

    internal sealed record PlanDetailsAuditPayload(BrewPlanDetails PlanDetails);

    internal sealed record PlanConfirmedAuditPayload(
        BrewPlanDetails PlanDetails,
        BrewPlanCoverage Coverage,
        IReadOnlyList<BrewPlanReservationItem> Reservations
    );

    internal sealed record PlanCancelledAuditPayload(
        BrewPlanDetails PlanDetails,
        IReadOnlyList<BrewPlanReservationItem> ReleasedReservations
    );

    internal sealed record PlanRetriedAuditPayload(
        Guid SourceBrewPlanId,
        BrewPlanDetails PlanDetails,
        BrewPlanResources Resources,
        IReadOnlyList<BrewPlanEquipmentWarning> EquipmentWarnings
    );

    internal static void WriteCoverage(Utf8JsonWriter writer, BrewPlanCoverage cov)
    {
        writer.WriteStartObject();
        writer.WriteString("brewPlanId", cov.BrewPlanId);
        writer.WriteString("planStatus", cov.PlanStatus);
        writer.WriteString("selectedRevisionId", cov.SelectedRevisionId);
        writer.WriteNumber("selectedRevisionNumber", cov.SelectedRevisionNumber);
        writer.WriteBoolean("isCurrentRevision", cov.IsCurrentRevision);
        writer.WriteBoolean("isFrozen", cov.IsFrozen);
        writer.WriteNumber("sufficientLineCount", cov.SufficientLineCount);
        writer.WriteNumber("shortfallLineCount", cov.ShortfallLineCount);
        writer.WriteNumber("assumedAvailableLineCount", cov.AssumedAvailableLineCount);
        writer.WriteNumber("unmappedLineCount", cov.UnmappedLineCount);
        writer.WritePropertyName("lines");
        writer.WriteStartArray();
        foreach (var line in cov.Lines)
        {
            writer.WriteStartObject();
            writer.WriteString("planIngredientId", line.PlanIngredientId);
            writer.WriteNumber("position", line.Position);
            writer.WriteString("originalName", line.OriginalName);
            WriteNullableString(writer, "ingredientKind", line.Identity.IngredientKind);
            WriteNullableGuid(writer, "canonicalIngredientId", line.Identity.CanonicalIngredientId);
            WriteNullableString(writer, "canonicalName", line.CanonicalName);
            WriteNullableGuid(writer, "unmappedPackageId", line.UnmappedPackageId);
            writer.WriteString("stage", line.Stage);
            writer.WriteString("stockMode", line.StockMode);
            writer.WriteNumber("requiredAmount", line.RequiredAmount);
            writer.WriteString("unit", line.Unit);
            writer.WriteNumber("totalPhysicalAmount", line.TotalPhysicalAmount);
            writer.WriteNumber("reservedByThisPlanAmount", line.ReservedByThisPlanAmount);
            writer.WriteNumber("fulfilledByThisPlanAmount", line.FulfilledByThisPlanAmount);
            writer.WriteNumber("reservedByOtherPlansAmount", line.ReservedByOtherPlansAmount);
            writer.WriteNumber("freeStockAmount", line.FreeStockAmount);
            writer.WriteNumber("shortfallAmount", line.ShortfallAmount);
            writer.WriteNumber(
                "physicalBackingShortfallAmount",
                line.PhysicalBackingShortfallAmount
            );
            WriteNullableGuid(writer, "reservationId", line.ReservationId);
            WriteNullableString(writer, "reservationStatus", line.ReservationStatus);
            WriteNullableGuid(
                writer,
                "reservationInventoryItemId",
                line.ReservationInventoryItemId
            );
            writer.WriteString("coverageStatus", line.CoverageStatus);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    internal static bool TryParseCoverage(JsonElement el, out BrewPlanCoverage? cov)
    {
        cov = null;
        if (
            el.ValueKind != JsonValueKind.Object
            || !InventoryAuditJson.TryReadRequiredGuid(el, "brewPlanId", out var planId)
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                el,
                "planStatus",
                out var status
            )
            || !InventoryAuditJson.TryReadRequiredGuid(el, "selectedRevisionId", out var revId)
            || !TryReadRequiredInt(el, "selectedRevisionNumber", out var revNum)
            || !TryReadRequiredBool(el, "isCurrentRevision", out var isCurrent)
            || !TryReadRequiredBool(el, "isFrozen", out var isFrozen)
            || !TryReadRequiredInt(el, "sufficientLineCount", out var suffCount)
            || !TryReadRequiredInt(el, "shortfallLineCount", out var shortCount)
            || !TryReadRequiredInt(el, "assumedAvailableLineCount", out var assumedCount)
            || !TryReadRequiredInt(el, "unmappedLineCount", out var unmappedCount)
            || !el.TryGetProperty("lines", out var linesEl)
            || linesEl.ValueKind != JsonValueKind.Array
        )
        {
            return false;
        }

        var lines = new List<BrewPlanIngredientCoverageLine>();
        foreach (var item in linesEl.EnumerateArray())
        {
            if (
                item.ValueKind != JsonValueKind.Object
                || !InventoryAuditJson.TryReadRequiredGuid(item, "planIngredientId", out var ingId)
                || !TryReadRequiredInt(item, "position", out var pos)
                || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                    item,
                    "originalName",
                    out var origName
                )
                || !TryReadNullableString(item, "ingredientKind", out var ingKind)
                || !InventoryAuditJson.TryReadNullableGuid(
                    item,
                    "canonicalIngredientId",
                    out var canId
                )
                || !TryReadNullableString(item, "canonicalName", out var canName)
                || !InventoryAuditJson.TryReadNullableGuid(
                    item,
                    "unmappedPackageId",
                    out var unmappedPkgId
                )
                || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                    item,
                    "stage",
                    out var stage
                )
                || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                    item,
                    "stockMode",
                    out var stockMode
                )
                || !TryReadRequiredDecimal(item, "requiredAmount", out var reqAmt)
                || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                    item,
                    "unit",
                    out var unit
                )
                || !TryReadRequiredDecimal(item, "totalPhysicalAmount", out var physAmt)
                || !TryReadRequiredDecimal(item, "reservedByThisPlanAmount", out var resThis)
                || !TryReadRequiredDecimal(item, "fulfilledByThisPlanAmount", out var fulThis)
                || !TryReadRequiredDecimal(item, "reservedByOtherPlansAmount", out var resOther)
                || !TryReadRequiredDecimal(item, "freeStockAmount", out var freeAmt)
                || !TryReadRequiredDecimal(item, "shortfallAmount", out var shortAmt)
                || !TryReadRequiredDecimal(
                    item,
                    "physicalBackingShortfallAmount",
                    out var backingShort
                )
                || !InventoryAuditJson.TryReadNullableGuid(item, "reservationId", out var resId)
                || !TryReadNullableString(item, "reservationStatus", out var resStatus)
                || !InventoryAuditJson.TryReadNullableGuid(
                    item,
                    "reservationInventoryItemId",
                    out var resPkgId
                )
                || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                    item,
                    "coverageStatus",
                    out var covStatus
                )
            )
            {
                return false;
            }

            lines.Add(
                new BrewPlanIngredientCoverageLine(
                    ingId,
                    pos,
                    origName,
                    new IngredientIdentity(ingKind, canId),
                    canName,
                    unmappedPkgId,
                    stage,
                    stockMode,
                    reqAmt,
                    unit,
                    physAmt,
                    resThis,
                    fulThis,
                    resOther,
                    freeAmt,
                    shortAmt,
                    backingShort,
                    resId,
                    resStatus,
                    resPkgId,
                    covStatus
                )
            );
        }

        cov = new BrewPlanCoverage(
            planId,
            status,
            revId,
            revNum,
            isCurrent,
            isFrozen,
            lines,
            suffCount,
            shortCount,
            assumedCount,
            unmappedCount
        );
        return true;
    }

    private static void WriteReservationItem(Utf8JsonWriter writer, BrewPlanReservationItem r)
    {
        writer.WriteStartObject();
        writer.WriteString("reservationId", r.ReservationId);
        writer.WriteString("planRevisionId", r.PlanRevisionId);
        writer.WriteString("planIngredientId", r.PlanIngredientId);
        writer.WriteString("ingredientName", r.IngredientName);
        WriteNullableString(writer, "ingredientKind", r.Identity.IngredientKind);
        WriteNullableGuid(writer, "canonicalIngredientId", r.Identity.CanonicalIngredientId);
        WriteNullableString(writer, "canonicalName", r.CanonicalName);
        WriteNullableGuid(writer, "inventoryItemId", r.InventoryItemId);
        WriteNullableString(writer, "packageOriginalName", r.PackageOriginalName);
        writer.WriteNumber("requiredAmount", r.RequiredAmount);
        writer.WriteNumber("fulfilledAmount", r.FulfilledAmount);
        writer.WriteNumber("reservedAmount", r.ReservedAmount);
        writer.WriteNumber("deficitAmount", r.DeficitAmount);
        writer.WriteString("requiredUnit", r.RequiredUnit);
        writer.WriteString("status", r.Status);
        WriteNullableDateTimeOffset(writer, "expiresAt", r.ExpiresAt);
        writer.WriteString("createdAt", r.CreatedAt.ToUniversalTime());
        writer.WriteString("updatedAt", r.UpdatedAt.ToUniversalTime());
        writer.WriteNumber("concurrencyVersion", r.ConcurrencyVersion);
        writer.WritePropertyName("events");
        writer.WriteStartArray();
        foreach (var ev in r.Events)
        {
            writer.WriteStartObject();
            writer.WriteString("eventId", ev.EventId);
            writer.WriteString("operationId", ev.OperationId);
            writer.WriteNumber("reservedDelta", ev.ReservedDelta);
            writer.WriteNumber("fulfilledDelta", ev.FulfilledDelta);
            writer.WriteString("reason", ev.Reason);
            writer.WriteString("createdAt", ev.CreatedAt.ToUniversalTime());
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static bool TryParseReservationList(
        JsonElement el,
        out IReadOnlyList<BrewPlanReservationItem> list
    )
    {
        list = [];
        if (el.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var items = new List<BrewPlanReservationItem>();
        foreach (var r in el.EnumerateArray())
        {
            if (
                r.ValueKind != JsonValueKind.Object
                || !InventoryAuditJson.TryReadRequiredGuid(r, "reservationId", out var resId)
                || !InventoryAuditJson.TryReadRequiredGuid(r, "planRevisionId", out var revId)
                || !InventoryAuditJson.TryReadRequiredGuid(r, "planIngredientId", out var ingId)
                || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                    r,
                    "ingredientName",
                    out var ingName
                )
                || !TryReadNullableString(r, "ingredientKind", out var ingKind)
                || !InventoryAuditJson.TryReadNullableGuid(
                    r,
                    "canonicalIngredientId",
                    out var canId
                )
                || !TryReadNullableString(r, "canonicalName", out var canName)
                || !InventoryAuditJson.TryReadNullableGuid(r, "inventoryItemId", out var itemId)
                || !TryReadNullableString(r, "packageOriginalName", out var pkgName)
                || !TryReadRequiredDecimal(r, "requiredAmount", out var reqAmt)
                || !TryReadRequiredDecimal(r, "fulfilledAmount", out var fulAmt)
                || !TryReadRequiredDecimal(r, "reservedAmount", out var resAmt)
                || !TryReadRequiredDecimal(r, "deficitAmount", out var defAmt)
                || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                    r,
                    "requiredUnit",
                    out var reqUnit
                )
                || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                    r,
                    "status",
                    out var status
                )
                || !TryReadNullableDateTimeOffset(r, "expiresAt", out var expiresAt)
                || !TryReadRequiredDateTimeOffset(r, "createdAt", out var createdAt)
                || !TryReadRequiredDateTimeOffset(r, "updatedAt", out var updatedAt)
                || !TryReadRequiredLong(r, "concurrencyVersion", out var concurrencyVersion)
                || !r.TryGetProperty("events", out var evEl)
                || evEl.ValueKind != JsonValueKind.Array
            )
            {
                return false;
            }

            var events = new List<BrewPlanReservationEventItem>();
            foreach (var ev in evEl.EnumerateArray())
            {
                if (
                    ev.ValueKind != JsonValueKind.Object
                    || !InventoryAuditJson.TryReadRequiredGuid(ev, "eventId", out var evId)
                    || !InventoryAuditJson.TryReadRequiredGuid(ev, "operationId", out var opId)
                    || !TryReadRequiredDecimal(ev, "reservedDelta", out var resDelta)
                    || !TryReadRequiredDecimal(ev, "fulfilledDelta", out var fulDelta)
                    || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                        ev,
                        "reason",
                        out var reason
                    )
                    || !TryReadRequiredDateTimeOffset(ev, "createdAt", out var evCreatedAt)
                )
                {
                    return false;
                }

                events.Add(
                    new BrewPlanReservationEventItem(
                        evId,
                        opId,
                        resDelta,
                        fulDelta,
                        reason,
                        evCreatedAt
                    )
                );
            }

            items.Add(
                new BrewPlanReservationItem(
                    resId,
                    revId,
                    ingId,
                    ingName,
                    new IngredientIdentity(ingKind, canId),
                    canName,
                    itemId,
                    pkgName,
                    reqAmt,
                    fulAmt,
                    resAmt,
                    defAmt,
                    reqUnit,
                    status,
                    expiresAt,
                    createdAt,
                    updatedAt,
                    concurrencyVersion,
                    events
                )
            );
        }

        list = items;
        return true;
    }
}
