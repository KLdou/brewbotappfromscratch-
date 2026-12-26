using System.Globalization;
using System.Text;
using System.Text.Json;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;

namespace BrewBotApp.TestSupport.Fixtures.Reads;

public static class SessionAnalysisFixtureEncoder
{
    public static string EncodeIngredientReference(IngredientReferenceRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return DeterministicRowEncoder.EncodeRow(
            row.Id,
            row.CanonicalIngredientId,
            row.RevisionNumber,
            row.IngredientKind,
            row.ManufacturerName,
            row.CountryOfOrigin,
            row.Form,
            row.CropYear,
            NormalizeDecimal(row.AlphaAcidPercent),
            NormalizeDecimal(row.ColorEbc),
            NormalizeDecimal(row.ExtractPercent),
            row.ExtractBasis,
            NormalizeDecimal(row.MoisturePercent),
            NormalizeDecimal(row.ConcentrationPercent),
            row.ConcentrationBasis,
            NormalizeDecimal(row.DensityGPerMl),
            row.GrainState,
            row.SourceDocumentVersionId,
            row.SourceLocator,
            row.EffectiveFrom,
            row.CreatedAt
        );
    }

    public static string EncodeBrewEvent(BrewEventRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return DeterministicRowEncoder.EncodeRow(
            row.Id,
            row.UserId,
            row.BrewSessionId,
            row.OperationId,
            row.Kind,
            row.OccurredAt,
            row.Description,
            row.StepId,
            row.UsageId,
            row.MeasurementId,
            CanonicalizeJson(row.Metadata),
            row.CreatedAt
        );
    }

    public static string EncodeUsageLedgerAllocation(UsageLedgerAllocationRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return DeterministicRowEncoder.EncodeRow(
            row.Id,
            row.UserId,
            row.UsageId,
            row.InventoryItemId,
            row.TransactionId,
            row.OperationId,
            row.LineNumber,
            NormalizeDecimal(row.ConsumedDelta),
            row.Kind,
            row.ReversesId,
            row.CreatedAt
        );
    }

    public static string? CanonicalizeJson(JsonDocument? document)
    {
        if (document is null)
        {
            return null;
        }

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            WriteCanonicalElement(writer, document.RootElement);
        }

        return "JSON:" + Encoding.UTF8.GetString(stream.ToArray());
    }

    internal static string SerializeCanonicalJson(JsonDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            WriteCanonicalElement(writer, document.RootElement);
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void WriteCanonicalElement(Utf8JsonWriter writer, JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (
                    var prop in element
                        .EnumerateObject()
                        .OrderBy(p => p.Name, StringComparer.Ordinal)
                )
                {
                    writer.WritePropertyName(prop.Name);
                    WriteCanonicalElement(writer, prop.Value);
                }

                writer.WriteEndObject();
                break;

            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in element.EnumerateArray())
                {
                    WriteCanonicalElement(writer, item);
                }

                writer.WriteEndArray();
                break;

            case JsonValueKind.Number:
                if (element.TryGetDecimal(out var dec))
                {
                    writer.WriteRawValue(NormalizeDecimal(dec)!);
                }
                else
                {
                    writer.WriteRawValue(element.GetRawText());
                }

                break;

            case JsonValueKind.String:
                writer.WriteStringValue(element.GetString());
                break;

            case JsonValueKind.True:
                writer.WriteBooleanValue(true);
                break;

            case JsonValueKind.False:
                writer.WriteBooleanValue(false);
                break;

            case JsonValueKind.Null:
                writer.WriteNullValue();
                break;

            default:
                throw new InvalidOperationException(
                    $"Unsupported JSON token kind: {element.ValueKind}."
                );
        }
    }

    private static string? NormalizeDecimal(decimal? value)
    {
        if (!value.HasValue)
        {
            return null;
        }

        return value.Value == 0m
            ? "0"
            : value.Value.ToString("0.############################", CultureInfo.InvariantCulture);
    }
}
