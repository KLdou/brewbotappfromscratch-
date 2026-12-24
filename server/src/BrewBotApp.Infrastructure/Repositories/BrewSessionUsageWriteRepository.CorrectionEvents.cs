using System.Globalization;
using System.Text.Json;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewSessionUsageWriteRepository
{
    private const int correctionEventMetadataSchemaVersion = 1;

    private static (
        JsonDocument Metadata,
        IReadOnlyList<string> ChangedFields
    ) BuildCorrectionEventMetadata(
        string action,
        string? normalizedReason,
        bool explicitPlanLineDetach,
        Guid oldUsageId,
        BrewUsageRevisionRow oldRevision,
        Guid? oldInventoryItemId,
        Guid? oldEffectivePlanIngredientId,
        Guid? newUsageId,
        BrewUsageRevisionRow? newActiveRevision,
        Guid? newInventoryItemId,
        Guid? newEffectivePlanIngredientId,
        Guid? voidRevisionId
    )
    {
        var changedFields = new List<string>();
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", correctionEventMetadataSchemaVersion);
            writer.WriteString("action", action);
            WriteEventNullableString(writer, "reason", normalizedReason);
            writer.WriteBoolean("explicitPlanLineDetach", explicitPlanLineDetach);

            writer.WritePropertyName("before");
            writer.WriteStartObject();
            writer.WriteString("usageId", oldUsageId.ToString("D"));
            writer.WriteString("revisionId", oldRevision.Id.ToString("D"));
            WriteEventNullableGuid(writer, "inventoryItemId", oldInventoryItemId);
            WriteEventNullableGuid(writer, "planIngredientId", oldEffectivePlanIngredientId);
            writer.WriteEndObject();

            if (newActiveRevision is not null && newUsageId.HasValue)
            {
                writer.WritePropertyName("after");
                writer.WriteStartObject();
                writer.WriteString("usageId", newUsageId.Value.ToString("D"));
                writer.WriteString("revisionId", newActiveRevision.Id.ToString("D"));
                WriteEventNullableGuid(writer, "inventoryItemId", newInventoryItemId);
                WriteEventNullableGuid(writer, "planIngredientId", newEffectivePlanIngredientId);
                writer.WriteEndObject();
            }
            else
            {
                writer.WriteNull("after");
            }

            WriteEventNullableGuid(writer, "voidRevisionId", voidRevisionId);

            writer.WritePropertyName("changes");
            writer.WriteStartObject();

            if (newActiveRevision is not null)
            {
                WriteDecimalDiff(
                    writer,
                    "amount",
                    oldRevision.Amount,
                    newActiveRevision.Amount,
                    changedFields
                );
                WriteStringDiff(
                    writer,
                    "unit",
                    oldRevision.Unit,
                    newActiveRevision.Unit,
                    changedFields
                );
                WriteStringDiff(
                    writer,
                    "originalName",
                    oldRevision.OriginalName,
                    newActiveRevision.OriginalName,
                    changedFields
                );
                WriteStringDiff(
                    writer,
                    "ingredientKind",
                    oldRevision.IngredientKind,
                    newActiveRevision.IngredientKind,
                    changedFields
                );
                WriteGuidDiff(
                    writer,
                    "canonicalAtUseId",
                    oldRevision.CanonicalAtUseId,
                    newActiveRevision.CanonicalAtUseId,
                    changedFields
                );
                WriteStringDiff(
                    writer,
                    "manufacturerName",
                    oldRevision.ManufacturerName,
                    newActiveRevision.ManufacturerName,
                    changedFields
                );
                WriteStringDiff(
                    writer,
                    "countryOfOrigin",
                    oldRevision.CountryOfOrigin,
                    newActiveRevision.CountryOfOrigin,
                    changedFields
                );
                WriteStringDiff(
                    writer,
                    "form",
                    oldRevision.Form,
                    newActiveRevision.Form,
                    changedFields
                );
                WriteIntDiff(
                    writer,
                    "cropYear",
                    oldRevision.CropYear,
                    newActiveRevision.CropYear,
                    changedFields
                );
                WriteDecimalDiff(
                    writer,
                    "alphaAcidPercent",
                    oldRevision.AlphaAcidPercent,
                    newActiveRevision.AlphaAcidPercent,
                    changedFields
                );
                WriteDecimalDiff(
                    writer,
                    "colorEbc",
                    oldRevision.ColorEbc,
                    newActiveRevision.ColorEbc,
                    changedFields
                );
                WriteDecimalDiff(
                    writer,
                    "extractPercent",
                    oldRevision.ExtractPercent,
                    newActiveRevision.ExtractPercent,
                    changedFields
                );
                WriteStringDiff(
                    writer,
                    "extractBasis",
                    oldRevision.ExtractBasis,
                    newActiveRevision.ExtractBasis,
                    changedFields
                );
                WriteDecimalDiff(
                    writer,
                    "moisturePercent",
                    oldRevision.MoisturePercent,
                    newActiveRevision.MoisturePercent,
                    changedFields
                );
                WriteDecimalDiff(
                    writer,
                    "concentrationPercent",
                    oldRevision.ConcentrationPercent,
                    newActiveRevision.ConcentrationPercent,
                    changedFields
                );
                WriteStringDiff(
                    writer,
                    "concentrationBasis",
                    oldRevision.ConcentrationBasis,
                    newActiveRevision.ConcentrationBasis,
                    changedFields
                );
                WriteDecimalDiff(
                    writer,
                    "densityGPerMl",
                    oldRevision.DensityGPerMl,
                    newActiveRevision.DensityGPerMl,
                    changedFields
                );
                WriteStringDiff(
                    writer,
                    "grainState",
                    oldRevision.GrainState,
                    newActiveRevision.GrainState,
                    changedFields
                );
                WriteTimestampDiff(
                    writer,
                    "occurredAt",
                    oldRevision.OccurredAt,
                    newActiveRevision.OccurredAt,
                    changedFields
                );
                if (
                    !string.Equals(
                        oldRevision.Notes,
                        newActiveRevision.Notes,
                        StringComparison.Ordinal
                    )
                )
                {
                    writer.WritePropertyName("notes");
                    writer.WriteStartObject();
                    writer.WriteBoolean("changed", true);
                    writer.WriteEndObject();
                    changedFields.Add("notes");
                }

                WriteGuidDiff(
                    writer,
                    "planIngredientId",
                    oldEffectivePlanIngredientId,
                    newEffectivePlanIngredientId,
                    changedFields
                );
            }

            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return (JsonDocument.Parse(stream.ToArray()), changedFields);
    }

    private static string BuildCorrectionEventDescription(
        string originalName,
        decimal oldAmount,
        decimal newAmount,
        string unit,
        IReadOnlyList<string> changedFields
    )
    {
        if (oldAmount != newAmount)
        {
            return $"Corrected usage of '{originalName}' to {newAmount.ToString(CultureInfo.InvariantCulture)} {unit}.";
        }

        if (changedFields.Count > 0)
        {
            return $"Updated properties ({string.Join(", ", changedFields)}) of usage '{originalName}'.";
        }

        return $"Corrected usage metadata for '{originalName}'.";
    }

    private static void WriteDecimalDiff(
        Utf8JsonWriter writer,
        string name,
        decimal? oldVal,
        decimal? newVal,
        List<string> changedFields
    )
    {
        if (oldVal == newVal)
        {
            return;
        }

        writer.WritePropertyName(name);
        writer.WriteStartObject();
        WriteEventNullableDecimal(writer, "old", oldVal);
        WriteEventNullableDecimal(writer, "new", newVal);
        writer.WriteEndObject();
        changedFields.Add(name);
    }

    private static void WriteIntDiff(
        Utf8JsonWriter writer,
        string name,
        int? oldVal,
        int? newVal,
        List<string> changedFields
    )
    {
        if (oldVal == newVal)
        {
            return;
        }

        writer.WritePropertyName(name);
        writer.WriteStartObject();
        WriteEventNullableInt(writer, "old", oldVal);
        WriteEventNullableInt(writer, "new", newVal);
        writer.WriteEndObject();
        changedFields.Add(name);
    }

    private static void WriteStringDiff(
        Utf8JsonWriter writer,
        string name,
        string? oldVal,
        string? newVal,
        List<string> changedFields
    )
    {
        if (string.Equals(oldVal, newVal, StringComparison.Ordinal))
        {
            return;
        }

        writer.WritePropertyName(name);
        writer.WriteStartObject();
        WriteEventNullableString(writer, "old", oldVal);
        WriteEventNullableString(writer, "new", newVal);
        writer.WriteEndObject();
        changedFields.Add(name);
    }

    private static void WriteGuidDiff(
        Utf8JsonWriter writer,
        string name,
        Guid? oldVal,
        Guid? newVal,
        List<string> changedFields
    )
    {
        if (oldVal == newVal)
        {
            return;
        }

        writer.WritePropertyName(name);
        writer.WriteStartObject();
        WriteEventNullableGuid(writer, "old", oldVal);
        WriteEventNullableGuid(writer, "new", newVal);
        writer.WriteEndObject();
        changedFields.Add(name);
    }

    private static void WriteTimestampDiff(
        Utf8JsonWriter writer,
        string name,
        DateTimeOffset? oldVal,
        DateTimeOffset? newVal,
        List<string> changedFields
    )
    {
        var oldUtc = oldVal?.ToUniversalTime();
        var newUtc = newVal?.ToUniversalTime();
        if (oldUtc == newUtc)
        {
            return;
        }

        writer.WritePropertyName(name);
        writer.WriteStartObject();
        WriteEventNullableString(
            writer,
            "old",
            oldUtc?.ToString("O", CultureInfo.InvariantCulture)
        );
        WriteEventNullableString(
            writer,
            "new",
            newUtc?.ToString("O", CultureInfo.InvariantCulture)
        );
        writer.WriteEndObject();
        changedFields.Add(name);
    }

    private static void WriteEventNullableGuid(Utf8JsonWriter writer, string name, Guid? value)
    {
        if (value.HasValue)
        {
            writer.WriteString(name, value.Value.ToString("D"));
        }
        else
        {
            writer.WriteNull(name);
        }
    }

    private static void WriteEventNullableString(Utf8JsonWriter writer, string name, string? value)
    {
        if (value is not null)
        {
            writer.WriteString(name, value);
        }
        else
        {
            writer.WriteNull(name);
        }
    }

    private static void WriteEventNullableInt(Utf8JsonWriter writer, string name, int? value)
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

    private static void WriteEventNullableDecimal(
        Utf8JsonWriter writer,
        string name,
        decimal? value
    )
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
}
