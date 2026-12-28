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
                writer.WriteRawValue(NormalizeJsonNumber(element.GetRawText()));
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

    private const int maxPlainPaddingZeros = 64;
    private const long maxSupportedExponent = 100_000;

    private static string NormalizeJsonNumber(string rawText)
    {
        if (string.IsNullOrEmpty(rawText))
        {
            throw new InvalidOperationException("JSON number token is empty.");
        }

        var span = rawText.AsSpan();
        var index = 0;
        var isNegative = false;
        if (span[index] == '-')
        {
            isNegative = true;
            index++;
        }

        var expIndex = span.IndexOfAny('e', 'E');
        var mantissaSpan = expIndex >= 0 ? span[index..expIndex] : span[index..];

        long exponent = 0;
        if (expIndex >= 0)
        {
            var expSpan = span[(expIndex + 1)..];
            if (
                !long.TryParse(
                    expSpan,
                    NumberStyles.AllowLeadingSign,
                    CultureInfo.InvariantCulture,
                    out exponent
                ) || exponent is < -maxSupportedExponent or > maxSupportedExponent
            )
            {
                throw new InvalidOperationException(
                    "JSON number exponent is outside the supported normalization range."
                );
            }
        }

        var dotIndex = mantissaSpan.IndexOf('.');
        var intPart = dotIndex >= 0 ? mantissaSpan[..dotIndex] : mantissaSpan;
        var fracPart = dotIndex >= 0 ? mantissaSpan[(dotIndex + 1)..] : ReadOnlySpan<char>.Empty;

        var rawDigits = new StringBuilder(intPart.Length + fracPart.Length);
        rawDigits.Append(intPart);
        rawDigits.Append(fracPart);

        var firstNonZero = 0;
        while (firstNonZero < rawDigits.Length && rawDigits[firstNonZero] == '0')
        {
            firstNonZero++;
        }

        if (firstNonZero == rawDigits.Length)
        {
            return "0";
        }

        var lastNonZero = rawDigits.Length - 1;
        while (lastNonZero > firstNonZero && rawDigits[lastNonZero] == '0')
        {
            lastNonZero--;
        }

        var trailingZeros = rawDigits.Length - 1 - lastNonZero;
        var sigDigits = rawDigits.ToString(firstNonZero, lastNonZero - firstNonZero + 1);
        long lsdExp;
        long msdExp;
        try
        {
            lsdExp = checked(exponent - fracPart.Length + trailingZeros);
            msdExp = checked(lsdExp + sigDigits.Length - 1);
        }
        catch (OverflowException ex)
        {
            throw new InvalidOperationException(
                "JSON number exponent overflowed during normalization.",
                ex
            );
        }

        if (msdExp is < -maxSupportedExponent or > maxSupportedExponent)
        {
            throw new InvalidOperationException(
                "JSON number exponent is outside the supported normalization range."
            );
        }

        var signPrefix = isNegative ? "-" : string.Empty;

        if (lsdExp >= 0)
        {
            if (lsdExp <= maxPlainPaddingZeros)
            {
                return lsdExp == 0
                    ? signPrefix + sigDigits
                    : signPrefix + sigDigits + new string('0', (int)lsdExp);
            }

            return FormatScientific(signPrefix, sigDigits, msdExp);
        }

        if (msdExp >= 0)
        {
            var intDigitsCount = (int)(msdExp + 1);
            return $"{signPrefix}{sigDigits[..intDigitsCount]}.{sigDigits[intDigitsCount..]}";
        }

        var leadingFracZeros = -msdExp - 1;
        if (leadingFracZeros <= maxPlainPaddingZeros)
        {
            return $"{signPrefix}0.{new string('0', (int)leadingFracZeros)}{sigDigits}";
        }

        return FormatScientific(signPrefix, sigDigits, msdExp);
    }

    private static string FormatScientific(string signPrefix, string sigDigits, long msdExp) =>
        sigDigits.Length == 1
            ? $"{signPrefix}{sigDigits}e{msdExp.ToString(CultureInfo.InvariantCulture)}"
            : $"{signPrefix}{sigDigits[0]}.{sigDigits[1..]}e{msdExp.ToString(CultureInfo.InvariantCulture)}";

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
