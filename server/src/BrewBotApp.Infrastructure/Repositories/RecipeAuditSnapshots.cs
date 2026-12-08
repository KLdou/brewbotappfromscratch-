using System.Globalization;
using System.Text.Json;
using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Recipes.Models.Results;

namespace BrewBotApp.Infrastructure.Repositories;

internal static class RecipeAuditSnapshots
{
    private const int currentSchemaVersion = 1;

    private static readonly HashSet<string> allowedVisibilities = new(StringComparer.Ordinal)
    {
        "Private",
        "Unlisted",
        "Public",
    };

    private static readonly HashSet<string> allowedVolumeBases = new(StringComparer.Ordinal)
    {
        "PreBoil",
        "PostBoil",
        "IntoFermenter",
        "Packaged",
    };

    private static readonly HashSet<string> allowedEfficiencyBases = new(StringComparer.Ordinal)
    {
        "MashExtraction",
        "IntoFermenter",
    };

    private static readonly HashSet<string> allowedStages = new(StringComparer.Ordinal)
    {
        "Mash",
        "Boil",
        "Whirlpool",
        "Fermentation",
        "Packaging",
        "WaterTreatment",
        "Other",
    };

    private static readonly HashSet<string> allowedStepKinds = new(StringComparer.Ordinal)
    {
        "Action",
        "Timed",
        "Wait",
        "Measurement",
        "Heating",
        "Fermentation",
    };

    private static readonly HashSet<string> allowedExpectedMeasurements = new(
        StringComparer.Ordinal
    )
    {
        "Density",
        "PH",
        "Temperature",
        "Volume",
        "Other",
    };

    public static JsonDocument CreateRecipeDetailsAudit(RecipeDetails details)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", currentSchemaVersion);
            writer.WritePropertyName("recipeDetails");
            WriteRecipeDetails(writer, details);
            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    public static bool TryParseRecipeDetailsAudit(
        JsonDocument? document,
        out RecipeDetails? details
    )
    {
        details = null;
        if (document is null || document.RootElement.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var root = document.RootElement;
        if (
            !InventoryAuditJson.TryReadSchemaVersion(root, currentSchemaVersion)
            || !root.TryGetProperty("recipeDetails", out var el)
            || el.ValueKind != JsonValueKind.Object
        )
        {
            return false;
        }

        return TryParseRecipeDetailsObject(el, out details);
    }

    public static JsonDocument CreateUpdateMetadataAudit(
        RecipeDetails details,
        bool createdNewRevision
    )
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", currentSchemaVersion);
            writer.WriteBoolean("createdNewRevision", createdNewRevision);
            writer.WritePropertyName("recipeDetails");
            WriteRecipeDetails(writer, details);
            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    public static bool TryParseUpdateMetadataAudit(
        JsonDocument? document,
        out UpdateRecipeMetadataAuditPayload? payload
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
            || !root.TryGetProperty("recipeDetails", out var detailsEl)
            || detailsEl.ValueKind != JsonValueKind.Object
            || !TryParseRecipeDetailsObject(detailsEl, out var details)
            || details is null
        )
        {
            return false;
        }

        payload = new UpdateRecipeMetadataAuditPayload(details, createdNewRevision);
        return true;
    }

    public static JsonDocument CreateArchiveAudit(
        Guid recipeId,
        string name,
        DateTimeOffset archivedAt,
        long concurrencyVersion,
        int linkedBrewPlanCount
    )
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", currentSchemaVersion);
            writer.WriteString("recipeId", recipeId.ToString("D"));
            writer.WriteString("name", name);
            WriteDateTimeOffset(writer, "archivedAt", archivedAt);
            writer.WriteNumber("concurrencyVersion", concurrencyVersion);
            writer.WriteNumber("linkedBrewPlanCount", linkedBrewPlanCount);
            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    public static bool TryParseArchiveAudit(
        JsonDocument? document,
        out ArchiveRecipeAuditPayload? payload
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
            || !InventoryAuditJson.TryReadRequiredGuid(root, "recipeId", out var recipeId)
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(root, "name", out var name)
            || !InventoryAuditJson.TryReadRequiredDateTimeOffset(
                root,
                "archivedAt",
                out var archivedAt
            )
            || !TryReadRequiredInt64(root, "concurrencyVersion", 1L, out var concurrencyVersion)
            || !TryReadRequiredInt32(root, "linkedBrewPlanCount", 0, out var linkedBrewPlanCount)
        )
        {
            return false;
        }

        payload = new ArchiveRecipeAuditPayload(
            recipeId,
            name,
            archivedAt,
            concurrencyVersion,
            linkedBrewPlanCount
        );
        return true;
    }

    private static void WriteRecipeDetails(Utf8JsonWriter writer, RecipeDetails details)
    {
        writer.WriteStartObject();
        writer.WritePropertyName("recipe");
        WriteRecipeMetadata(writer, details.Recipe);
        writer.WriteString("currentVersionId", details.CurrentVersionId.ToString("D"));
        writer.WriteBoolean("isCurrent", details.IsCurrent);
        writer.WritePropertyName("version");
        WriteVersionSummary(writer, details.Version);
        writer.WritePropertyName("source");
        WriteSource(writer, details.Source);

        writer.WritePropertyName("ingredients");
        writer.WriteStartArray();
        foreach (var item in details.Ingredients)
        {
            WriteIngredient(writer, item);
        }
        writer.WriteEndArray();

        writer.WritePropertyName("steps");
        writer.WriteStartArray();
        foreach (var step in details.Steps)
        {
            WriteStep(writer, step);
        }
        writer.WriteEndArray();

        writer.WriteEndObject();
    }

    private static void WriteRecipeMetadata(Utf8JsonWriter writer, RecipeMetadata m)
    {
        writer.WriteStartObject();
        writer.WriteString("recipeId", m.RecipeId.ToString("D"));
        writer.WriteString("name", m.Name);
        writer.WriteString("visibility", m.Visibility);
        WriteDateTimeOffset(writer, "createdAt", m.CreatedAt);
        WriteDateTimeOffset(writer, "updatedAt", m.UpdatedAt);
        WriteNullableDateTimeOffset(writer, "archivedAt", m.ArchivedAt);
        WriteNullableString(writer, "internalNotes", m.InternalNotes);
        WriteNullableString(writer, "publicNotes", m.PublicNotes);
        WriteNullableGuid(writer, "copiedFromRecipeId", m.CopiedFromRecipeId);
        writer.WriteNumber("concurrencyVersion", m.ConcurrencyVersion);
        writer.WriteEndObject();
    }

    private static void WriteVersionSummary(Utf8JsonWriter writer, RecipeVersionSummary v)
    {
        writer.WriteStartObject();
        writer.WriteString("versionId", v.VersionId.ToString("D"));
        writer.WriteString("recipeId", v.RecipeId.ToString("D"));
        writer.WriteNumber("revisionNumber", v.RevisionNumber);
        writer.WriteString("nameSnapshot", v.NameSnapshot);
        WriteNullableGuid(writer, "parentVersionId", v.ParentVersionId);
        WriteDateTimeOffset(writer, "createdAt", v.CreatedAt);
        WriteDateTimeOffset(writer, "acceptedAt", v.AcceptedAt);
        writer.WritePropertyName("beerStyle");
        if (v.BeerStyle is null)
        {
            writer.WriteNullValue();
        }
        else
        {
            WriteBeerStyle(writer, v.BeerStyle);
        }

        writer.WritePropertyName("targets");
        WriteTargets(writer, v.Targets);
        WriteNullableGuid(writer, "calculationPolicyId", v.CalculationPolicyId);
        writer.WriteEndObject();
    }

    private static void WriteBeerStyle(Utf8JsonWriter writer, RecipeBeerStyle s)
    {
        writer.WriteStartObject();
        writer.WriteString("beerStyleId", s.BeerStyleId.ToString("D"));
        writer.WriteString("standard", s.Standard);
        writer.WriteString("standardVersion", s.StandardVersion);
        writer.WriteString("datasetRevision", s.DatasetRevision);
        writer.WriteString("code", s.Code);
        writer.WriteString("name", s.Name);
        writer.WriteEndObject();
    }

    private static void WriteTargets(Utf8JsonWriter writer, RecipeTargets t)
    {
        writer.WriteStartObject();
        WriteNullableDecimal(writer, "targetVolumeMl", t.TargetVolumeMl);
        WriteNullableString(writer, "targetVolumeBasis", t.TargetVolumeBasis);
        WriteNullableDecimal(writer, "targetOgBrix", t.TargetOgBrix);
        WriteNullableDecimal(writer, "targetFgBrix", t.TargetFgBrix);
        WriteNullableDecimal(writer, "targetAbvPercent", t.TargetAbvPercent);
        WriteNullableDecimal(writer, "targetIbu", t.TargetIbu);
        WriteNullableDecimal(writer, "targetColorEbc", t.TargetColorEbc);
        WriteNullableDecimal(writer, "efficiencyPercent", t.EfficiencyPercent);
        WriteNullableString(writer, "efficiencyBasis", t.EfficiencyBasis);
        writer.WriteEndObject();
    }

    private static void WriteSource(Utf8JsonWriter writer, RecipeSource s)
    {
        writer.WriteStartObject();
        writer.WriteString("sourceKind", s.SourceKind);
        WriteNullableString(writer, "sourceUrl", s.SourceUrl);
        WriteNullableString(writer, "sourceName", s.SourceName);
        WriteNullableString(writer, "sourceAuthor", s.SourceAuthor);
        WriteNullableString(writer, "sourceFormat", s.SourceFormat);
        writer.WriteEndObject();
    }

    private static void WriteIngredient(Utf8JsonWriter writer, RecipeIngredient i)
    {
        writer.WriteStartObject();
        writer.WriteString("ingredientId", i.IngredientId.ToString("D"));
        WriteNullableString(writer, "identityKind", i.Identity.IngredientKind);
        WriteNullableGuid(writer, "canonicalIngredientId", i.Identity.CanonicalIngredientId);
        WriteNullableString(writer, "declaredIngredientKind", i.DeclaredIngredientKind);
        WriteNullableString(writer, "canonicalName", i.CanonicalName);
        writer.WriteString("originalName", i.OriginalName);
        writer.WriteNumber("amount", i.Amount);
        writer.WriteString("unit", i.Unit);
        writer.WriteNumber("position", i.Position);
        writer.WriteString("stage", i.Stage);
        WriteNullableString(writer, "notes", i.Notes);
        WriteNullableString(writer, "manufacturerName", i.ManufacturerName);
        WriteNullableString(writer, "countryOfOrigin", i.CountryOfOrigin);
        WriteNullableString(writer, "form", i.Form);
        WriteNullableInt32(writer, "cropYear", i.CropYear);
        WriteNullableDecimal(writer, "alphaAcidPercent", i.AlphaAcidPercent);
        WriteNullableDecimal(writer, "colorEbc", i.ColorEbc);
        WriteNullableDecimal(writer, "extractPercent", i.ExtractPercent);
        WriteNullableDecimal(writer, "moisturePercent", i.MoisturePercent);
        WriteNullableDecimal(writer, "concentrationPercent", i.ConcentrationPercent);
        WriteNullableDecimal(writer, "densityGPerMl", i.DensityGPerMl);
        WriteNullableString(writer, "extractBasis", i.ExtractBasis);
        WriteNullableString(writer, "concentrationBasis", i.ConcentrationBasis);
        WriteNullableString(writer, "grainState", i.GrainState);
        writer.WriteEndObject();
    }

    private static void WriteStep(Utf8JsonWriter writer, RecipeStep s)
    {
        writer.WriteStartObject();
        writer.WriteString("stepId", s.StepId.ToString("D"));
        WriteNullableGuid(writer, "parentStepId", s.ParentStepId);
        WriteNullableGuid(writer, "ingredientId", s.IngredientId);
        writer.WriteString("kind", s.Kind);
        writer.WriteNumber("position", s.Position);
        writer.WriteString("name", s.Name);
        WriteNullableString(writer, "description", s.Description);
        WriteNullableInt32(writer, "durationSeconds", s.DurationSeconds);
        WriteNullableInt32(writer, "relativeOffsetSeconds", s.RelativeOffsetSeconds);
        WriteNullableDecimal(writer, "temperatureMinC", s.TemperatureMinC);
        WriteNullableDecimal(writer, "temperatureMaxC", s.TemperatureMaxC);
        WriteNullableDecimal(writer, "phMin", s.PhMin);
        WriteNullableDecimal(writer, "phMax", s.PhMax);
        WriteNullableString(writer, "expectedMeasurement", s.ExpectedMeasurement);
        writer.WriteEndObject();
    }

    private static bool TryParseRecipeDetailsObject(JsonElement el, out RecipeDetails? details)
    {
        details = null;
        if (
            !el.TryGetProperty("recipe", out var recipeEl)
            || recipeEl.ValueKind != JsonValueKind.Object
            || !TryParseRecipeMetadata(recipeEl, out var metadata)
            || metadata is null
            || !InventoryAuditJson.TryReadRequiredGuid(
                el,
                "currentVersionId",
                out var currentVersionId
            )
            || !TryReadRequiredBool(el, "isCurrent", out var isCurrent)
            || !el.TryGetProperty("version", out var versionEl)
            || versionEl.ValueKind != JsonValueKind.Object
            || !TryParseVersionSummary(versionEl, out var version)
            || version is null
            || !el.TryGetProperty("source", out var sourceEl)
            || sourceEl.ValueKind != JsonValueKind.Object
            || !TryParseSource(sourceEl, out var source)
            || source is null
            || !el.TryGetProperty("ingredients", out var ingredientsEl)
            || ingredientsEl.ValueKind != JsonValueKind.Array
            || !el.TryGetProperty("steps", out var stepsEl)
            || stepsEl.ValueKind != JsonValueKind.Array
        )
        {
            return false;
        }

        var ingredients = new List<RecipeIngredient>(ingredientsEl.GetArrayLength());
        foreach (var itemEl in ingredientsEl.EnumerateArray())
        {
            if (
                itemEl.ValueKind != JsonValueKind.Object
                || !TryParseIngredient(itemEl, out var item)
            )
            {
                return false;
            }

            ingredients.Add(item!);
        }

        var steps = new List<RecipeStep>(stepsEl.GetArrayLength());
        foreach (var stepEl in stepsEl.EnumerateArray())
        {
            if (stepEl.ValueKind != JsonValueKind.Object || !TryParseStep(stepEl, out var step))
            {
                return false;
            }

            steps.Add(step!);
        }

        details = new RecipeDetails(
            metadata,
            currentVersionId,
            isCurrent,
            version,
            source,
            ingredients,
            steps
        );
        return true;
    }

    private static bool TryParseRecipeMetadata(JsonElement el, out RecipeMetadata? metadata)
    {
        metadata = null;
        if (
            !InventoryAuditJson.TryReadRequiredGuid(el, "recipeId", out var recipeId)
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(el, "name", out var name)
            || !InventoryAuditJson.TryReadRequiredEnum(
                el,
                "visibility",
                allowedVisibilities,
                out var visibility
            )
            || !InventoryAuditJson.TryReadRequiredDateTimeOffset(el, "createdAt", out var createdAt)
            || !InventoryAuditJson.TryReadRequiredDateTimeOffset(el, "updatedAt", out var updatedAt)
            || !TryReadNullableDateTimeOffset(el, "archivedAt", out var archivedAt)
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
            || !InventoryAuditJson.TryReadNullableGuid(
                el,
                "copiedFromRecipeId",
                out var copiedFromRecipeId
            )
            || !TryReadRequiredInt64(el, "concurrencyVersion", 1L, out var concurrencyVersion)
        )
        {
            return false;
        }

        metadata = new RecipeMetadata(
            recipeId,
            name,
            visibility,
            createdAt,
            updatedAt,
            archivedAt,
            internalNotes,
            publicNotes,
            copiedFromRecipeId,
            concurrencyVersion
        );
        return true;
    }

    private static bool TryParseVersionSummary(JsonElement el, out RecipeVersionSummary? summary)
    {
        summary = null;
        if (
            !InventoryAuditJson.TryReadRequiredGuid(el, "versionId", out var versionId)
            || !InventoryAuditJson.TryReadRequiredGuid(el, "recipeId", out var recipeId)
            || !TryReadRequiredInt32(el, "revisionNumber", 1, out var revisionNumber)
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                el,
                "nameSnapshot",
                out var nameSnapshot
            )
            || !InventoryAuditJson.TryReadNullableGuid(
                el,
                "parentVersionId",
                out var parentVersionId
            )
            || !InventoryAuditJson.TryReadRequiredDateTimeOffset(el, "createdAt", out var createdAt)
            || !InventoryAuditJson.TryReadRequiredDateTimeOffset(
                el,
                "acceptedAt",
                out var acceptedAt
            )
            || !el.TryGetProperty("beerStyle", out var styleEl)
            || !el.TryGetProperty("targets", out var targetsEl)
            || targetsEl.ValueKind != JsonValueKind.Object
            || !TryParseTargets(targetsEl, out var targets)
            || targets is null
            || !InventoryAuditJson.TryReadNullableGuid(
                el,
                "calculationPolicyId",
                out var calculationPolicyId
            )
        )
        {
            return false;
        }

        RecipeBeerStyle? beerStyle = null;
        if (styleEl.ValueKind == JsonValueKind.Object)
        {
            if (!TryParseBeerStyle(styleEl, out beerStyle))
            {
                return false;
            }
        }
        else if (styleEl.ValueKind != JsonValueKind.Null)
        {
            return false;
        }

        summary = new RecipeVersionSummary(
            versionId,
            recipeId,
            revisionNumber,
            nameSnapshot,
            parentVersionId,
            createdAt,
            acceptedAt,
            beerStyle,
            targets,
            calculationPolicyId
        );
        return true;
    }

    private static bool TryParseBeerStyle(JsonElement el, out RecipeBeerStyle? style)
    {
        style = null;
        if (
            !InventoryAuditJson.TryReadRequiredGuid(el, "beerStyleId", out var beerStyleId)
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                el,
                "standard",
                out var standard
            )
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                el,
                "standardVersion",
                out var standardVersion
            )
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                el,
                "datasetRevision",
                out var datasetRevision
            )
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(el, "code", out var code)
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(el, "name", out var name)
        )
        {
            return false;
        }

        style = new RecipeBeerStyle(
            beerStyleId,
            standard,
            standardVersion,
            datasetRevision,
            code,
            name
        );
        return true;
    }

    private static bool TryParseTargets(JsonElement el, out RecipeTargets? targets)
    {
        targets = null;
        if (
            !InventoryAuditJson.TryReadNullableDecimal(
                el,
                "targetVolumeMl",
                0m,
                false,
                InventoryAuditJson.MaxNumeric18Scale6,
                out var targetVolumeMl
            )
            || !InventoryAuditJson.TryReadNullableEnum(
                el,
                "targetVolumeBasis",
                allowedVolumeBases,
                out var targetVolumeBasis
            )
            || !InventoryAuditJson.TryReadNullableDecimal(
                el,
                "targetOgBrix",
                0m,
                false,
                100m,
                out var targetOgBrix
            )
            || !InventoryAuditJson.TryReadNullableDecimal(
                el,
                "targetFgBrix",
                -InventoryAuditJson.MaxNumeric18Scale6,
                false,
                100m,
                out var targetFgBrix
            )
            || !InventoryAuditJson.TryReadNullableDecimal(
                el,
                "targetAbvPercent",
                0m,
                false,
                100m,
                out var targetAbvPercent
            )
            || !InventoryAuditJson.TryReadNullableDecimal(
                el,
                "targetIbu",
                0m,
                false,
                InventoryAuditJson.MaxNumeric18Scale6,
                out var targetIbu
            )
            || !InventoryAuditJson.TryReadNullableDecimal(
                el,
                "targetColorEbc",
                0m,
                false,
                InventoryAuditJson.MaxNumeric18Scale6,
                out var targetColorEbc
            )
            || !InventoryAuditJson.TryReadNullableDecimal(
                el,
                "efficiencyPercent",
                0m,
                false,
                100m,
                out var efficiencyPercent
            )
            || !InventoryAuditJson.TryReadNullableEnum(
                el,
                "efficiencyBasis",
                allowedEfficiencyBases,
                out var efficiencyBasis
            )
        )
        {
            return false;
        }

        targets = new RecipeTargets(
            targetVolumeMl,
            targetVolumeBasis,
            targetOgBrix,
            targetFgBrix,
            targetAbvPercent,
            targetIbu,
            targetColorEbc,
            efficiencyPercent,
            efficiencyBasis
        );
        return true;
    }

    private static bool TryParseSource(JsonElement el, out RecipeSource? source)
    {
        source = null;
        if (
            !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                el,
                "sourceKind",
                out var sourceKind
            )
            || !InventoryAuditJson.TryReadNullableNonWhitespaceString(
                el,
                "sourceUrl",
                out var sourceUrl
            )
            || !InventoryAuditJson.TryReadNullableNonWhitespaceString(
                el,
                "sourceName",
                out var sourceName
            )
            || !InventoryAuditJson.TryReadNullableNonWhitespaceString(
                el,
                "sourceAuthor",
                out var sourceAuthor
            )
            || !InventoryAuditJson.TryReadNullableNonWhitespaceString(
                el,
                "sourceFormat",
                out var sourceFormat
            )
        )
        {
            return false;
        }

        source = new RecipeSource(sourceKind, sourceUrl, sourceName, sourceAuthor, sourceFormat);
        return true;
    }

    private static bool TryParseIngredient(JsonElement el, out RecipeIngredient? ingredient)
    {
        ingredient = null;
        if (
            !InventoryAuditJson.TryReadRequiredGuid(el, "ingredientId", out var ingredientId)
            || !InventoryAuditJson.TryReadNullableEnum(
                el,
                "identityKind",
                InventoryAuditJson.AllowedIngredientKinds,
                out var identityKind
            )
            || !InventoryAuditJson.TryReadNullableGuid(
                el,
                "canonicalIngredientId",
                out var canonicalIngredientId
            )
            || !InventoryAuditJson.TryReadNullableEnum(
                el,
                "declaredIngredientKind",
                InventoryAuditJson.AllowedIngredientKinds,
                out var declaredKind
            )
            || !InventoryAuditJson.TryReadNullableNonWhitespaceString(
                el,
                "canonicalName",
                out var canonicalName
            )
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                el,
                "originalName",
                out var originalName
            )
            || !InventoryAuditJson.TryReadRequiredDecimal(
                el,
                "amount",
                0m,
                true,
                InventoryAuditJson.MaxNumeric18Scale6,
                out var amount
            )
            || !InventoryAuditJson.TryReadRequiredEnum(
                el,
                "unit",
                InventoryAuditJson.AllowedUnits,
                out var unit
            )
            || !TryReadRequiredInt32(el, "position", 0, out var position)
            || !InventoryAuditJson.TryReadRequiredEnum(el, "stage", allowedStages, out var stage)
            || !InventoryAuditJson.TryReadNullableNonWhitespaceString(el, "notes", out var notes)
            || !InventoryAuditJson.TryReadNullableNonWhitespaceString(
                el,
                "manufacturerName",
                out var manufacturerName
            )
            || !InventoryAuditJson.TryReadNullableNonWhitespaceString(
                el,
                "countryOfOrigin",
                out var countryOfOrigin
            )
            || !InventoryAuditJson.TryReadNullableNonWhitespaceString(el, "form", out var form)
            || !InventoryAuditJson.TryReadNullableInt(el, "cropYear", 1900, out var cropYear)
            || !InventoryAuditJson.TryReadNullableDecimal(
                el,
                "alphaAcidPercent",
                0m,
                false,
                100m,
                out var alphaAcidPercent
            )
            || !InventoryAuditJson.TryReadNullableDecimal(
                el,
                "colorEbc",
                0m,
                false,
                InventoryAuditJson.MaxNumeric18Scale6,
                out var colorEbc
            )
            || !InventoryAuditJson.TryReadNullableDecimal(
                el,
                "extractPercent",
                0m,
                false,
                100m,
                out var extractPercent
            )
            || !InventoryAuditJson.TryReadNullableDecimal(
                el,
                "moisturePercent",
                0m,
                false,
                100m,
                out var moisturePercent
            )
            || !InventoryAuditJson.TryReadNullableDecimal(
                el,
                "concentrationPercent",
                0m,
                false,
                100m,
                out var concentrationPercent
            )
            || !InventoryAuditJson.TryReadNullableDecimal(
                el,
                "densityGPerMl",
                0m,
                true,
                InventoryAuditJson.MaxNumeric18Scale6,
                out var densityGPerMl
            )
            || !InventoryAuditJson.TryReadNullableEnum(
                el,
                "extractBasis",
                InventoryAuditJson.AllowedExtractBases,
                out var extractBasis
            )
            || !InventoryAuditJson.TryReadNullableEnum(
                el,
                "concentrationBasis",
                InventoryAuditJson.AllowedConcentrationBases,
                out var concentrationBasis
            )
            || !InventoryAuditJson.TryReadNullableEnum(
                el,
                "grainState",
                InventoryAuditJson.AllowedGrainStates,
                out var grainState
            )
        )
        {
            return false;
        }

        ingredient = new RecipeIngredient(
            ingredientId,
            new IngredientIdentity(identityKind, canonicalIngredientId),
            declaredKind,
            canonicalName,
            originalName,
            amount,
            unit,
            position,
            stage,
            notes,
            manufacturerName,
            countryOfOrigin,
            form,
            cropYear,
            alphaAcidPercent,
            colorEbc,
            extractPercent,
            moisturePercent,
            concentrationPercent,
            densityGPerMl,
            extractBasis,
            concentrationBasis,
            grainState
        );
        return true;
    }

    private static bool TryParseStep(JsonElement el, out RecipeStep? step)
    {
        step = null;
        if (
            !InventoryAuditJson.TryReadRequiredGuid(el, "stepId", out var stepId)
            || !InventoryAuditJson.TryReadNullableGuid(el, "parentStepId", out var parentStepId)
            || !InventoryAuditJson.TryReadNullableGuid(el, "ingredientId", out var ingredientId)
            || !InventoryAuditJson.TryReadRequiredEnum(el, "kind", allowedStepKinds, out var kind)
            || !TryReadRequiredInt32(el, "position", 0, out var position)
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(el, "name", out var name)
            || !InventoryAuditJson.TryReadNullableNonWhitespaceString(
                el,
                "description",
                out var description
            )
            || !InventoryAuditJson.TryReadNullableInt(
                el,
                "durationSeconds",
                0,
                out var durationSeconds
            )
            || !InventoryAuditJson.TryReadNullableInt(
                el,
                "relativeOffsetSeconds",
                0,
                out var relativeOffsetSeconds
            )
            || !InventoryAuditJson.TryReadNullableDecimal(
                el,
                "temperatureMinC",
                -273.15m,
                false,
                InventoryAuditJson.MaxNumeric18Scale6,
                out var tempMinC
            )
            || !InventoryAuditJson.TryReadNullableDecimal(
                el,
                "temperatureMaxC",
                -273.15m,
                false,
                InventoryAuditJson.MaxNumeric18Scale6,
                out var tempMaxC
            )
            || !InventoryAuditJson.TryReadNullableDecimal(
                el,
                "phMin",
                0m,
                false,
                14m,
                out var phMin
            )
            || !InventoryAuditJson.TryReadNullableDecimal(
                el,
                "phMax",
                0m,
                false,
                14m,
                out var phMax
            )
            || !InventoryAuditJson.TryReadNullableEnum(
                el,
                "expectedMeasurement",
                allowedExpectedMeasurements,
                out var expectedMeasurement
            )
        )
        {
            return false;
        }

        step = new RecipeStep(
            stepId,
            parentStepId,
            ingredientId,
            kind,
            position,
            name,
            description,
            durationSeconds,
            relativeOffsetSeconds,
            tempMinC,
            tempMaxC,
            phMin,
            phMax,
            expectedMeasurement
        );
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

    private static void WriteNullableDecimal(Utf8JsonWriter writer, string name, decimal? value)
    {
        if (!value.HasValue)
        {
            writer.WriteNull(name);
        }
        else
        {
            writer.WriteNumber(name, value.Value);
        }
    }

    private static void WriteNullableInt32(Utf8JsonWriter writer, string name, int? value)
    {
        if (!value.HasValue)
        {
            writer.WriteNull(name);
        }
        else
        {
            writer.WriteNumber(name, value.Value);
        }
    }

    private static void WriteNullableGuid(Utf8JsonWriter writer, string name, Guid? value)
    {
        if (!value.HasValue)
        {
            writer.WriteNull(name);
        }
        else
        {
            writer.WriteString(name, value.Value.ToString("D"));
        }
    }

    private static void WriteDateTimeOffset(
        Utf8JsonWriter writer,
        string name,
        DateTimeOffset value
    )
    {
        var truncated = InventoryAuditJson.TruncateToUtcMicroseconds(value);
        writer.WriteString(name, truncated.ToString("O", CultureInfo.InvariantCulture));
    }

    private static void WriteNullableDateTimeOffset(
        Utf8JsonWriter writer,
        string name,
        DateTimeOffset? value
    )
    {
        if (!value.HasValue)
        {
            writer.WriteNull(name);
        }
        else
        {
            WriteDateTimeOffset(writer, name, value.Value);
        }
    }

    private static bool TryReadRequiredInt32(
        JsonElement root,
        string propertyName,
        int minValue,
        out int value
    )
    {
        value = default;
        if (
            !root.TryGetProperty(propertyName, out var el)
            || el.ValueKind != JsonValueKind.Number
            || !el.TryGetInt32(out var parsed)
            || parsed < minValue
        )
        {
            return false;
        }

        value = parsed;
        return true;
    }

    private static bool TryReadRequiredInt64(
        JsonElement root,
        string propertyName,
        long minValue,
        out long value
    )
    {
        value = default;
        if (
            !root.TryGetProperty(propertyName, out var el)
            || el.ValueKind != JsonValueKind.Number
            || !el.TryGetInt64(out var parsed)
            || parsed < minValue
        )
        {
            return false;
        }

        value = parsed;
        return true;
    }

    private static bool TryReadRequiredBool(JsonElement root, string propertyName, out bool value)
    {
        value = false;
        if (!root.TryGetProperty(propertyName, out var el))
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

    private static bool TryReadNullableDateTimeOffset(
        JsonElement root,
        string propertyName,
        out DateTimeOffset? value
    )
    {
        value = null;
        if (!root.TryGetProperty(propertyName, out var el))
        {
            return false;
        }

        if (el.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (!InventoryAuditJson.TryReadRequiredDateTimeOffset(root, propertyName, out var parsed))
        {
            return false;
        }

        value = parsed;
        return true;
    }

    internal sealed record UpdateRecipeMetadataAuditPayload(
        RecipeDetails Recipe,
        bool CreatedNewRevision
    );

    internal sealed record ArchiveRecipeAuditPayload(
        Guid RecipeId,
        string Name,
        DateTimeOffset ArchivedAt,
        long ConcurrencyVersion,
        int LinkedBrewPlanCount
    );
}
