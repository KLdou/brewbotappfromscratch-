using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace BrewBotApp.Application.Inventory.Receipts;

internal static class InventoryReceiptRequestHash
{
    private const string hashVersionTag = "RecordInventoryReceipt:v1";

    public static string Compute(
        string originalName,
        decimal receivedAmount,
        string unit,
        Guid? canonicalIngredientId,
        string? callerIngredientKind,
        DateOnly? purchasedOn
    )
    {
        using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        AppendRequiredText(hasher, hashVersionTag);
        AppendRequiredText(hasher, originalName);
        AppendRequiredText(
            hasher,
            receivedAmount.ToString("0.############################", CultureInfo.InvariantCulture)
        );
        AppendRequiredText(hasher, unit);
        AppendNullableText(hasher, canonicalIngredientId?.ToString("D"));
        AppendNullableText(hasher, callerIngredientKind);
        AppendNullableText(
            hasher,
            purchasedOn?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        );

        Span<byte> digest = stackalloc byte[32];
        hasher.GetHashAndReset(digest);
        return Convert.ToHexStringLower(digest);
    }

    private static void AppendNullableText(IncrementalHash hasher, string? value)
    {
        if (value is null)
        {
            Span<byte> absent = stackalloc byte[1];
            absent[0] = 0;
            hasher.AppendData(absent);
            return;
        }

        Span<byte> present = stackalloc byte[1];
        present[0] = 1;
        hasher.AppendData(present);
        AppendRequiredText(hasher, value);
    }

    private static void AppendRequiredText(IncrementalHash hasher, string value)
    {
        var utf8Bytes = Encoding.UTF8.GetBytes(value);
        Span<byte> lengthPrefix = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(lengthPrefix, utf8Bytes.Length);
        hasher.AppendData(lengthPrefix);
        hasher.AppendData(utf8Bytes);
    }
}
