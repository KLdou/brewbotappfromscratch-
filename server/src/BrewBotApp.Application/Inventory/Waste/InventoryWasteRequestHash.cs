using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BrewBotApp.Application.Inventory.Models.Commands;

namespace BrewBotApp.Application.Inventory.Waste;

internal static class InventoryWasteRequestHash
{
    private const string hashVersionTag = "RecordInventoryWaste:v1";

    public static string Compute(
        Guid packageId,
        decimal amount,
        string unit,
        long expectedConcurrencyVersion,
        InventoryWasteIntent intent,
        string reason,
        DateTimeOffset? occurredAt
    )
    {
        var intentName = intent switch
        {
            InventoryWasteIntent.Requested => nameof(InventoryWasteIntent.Requested),
            InventoryWasteIntent.AlreadyDiscarded => nameof(InventoryWasteIntent.AlreadyDiscarded),
            _ => throw new ArgumentOutOfRangeException(nameof(intent), intent, null),
        };

        using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        AppendRequiredText(hasher, hashVersionTag);
        AppendRequiredText(hasher, packageId.ToString("D"));
        AppendRequiredText(
            hasher,
            amount.ToString("0.############################", CultureInfo.InvariantCulture)
        );
        AppendRequiredText(hasher, unit);
        AppendRequiredText(
            hasher,
            expectedConcurrencyVersion.ToString(CultureInfo.InvariantCulture)
        );
        AppendRequiredText(hasher, intentName);
        AppendRequiredText(hasher, reason);
        AppendNullableText(hasher, occurredAt?.ToString("O", CultureInfo.InvariantCulture));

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
