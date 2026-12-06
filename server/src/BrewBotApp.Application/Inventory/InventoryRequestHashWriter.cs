using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using BrewBotApp.Application.Inventory.Models.Commands;

namespace BrewBotApp.Application.Inventory;

internal static class InventoryRequestHashWriter
{
    public static void AppendRequiredText(IncrementalHash hasher, string value)
    {
        var utf8Bytes = Encoding.UTF8.GetBytes(value);
        Span<byte> lengthPrefix = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(lengthPrefix, utf8Bytes.Length);
        hasher.AppendData(lengthPrefix);
        hasher.AppendData(utf8Bytes);
    }

    public static void AppendNullableText(IncrementalHash hasher, string? value)
    {
        if (value is null)
        {
            Span<byte> absent = [0];
            hasher.AppendData(absent);
            return;
        }

        Span<byte> present = [1];
        hasher.AppendData(present);
        AppendRequiredText(hasher, value);
    }

    public static void AppendPatch<T>(
        IncrementalHash hasher,
        InventoryFieldPatch<T> patch,
        Func<T, string> format
    )
    {
        if (!patch.IsSpecified)
        {
            Span<byte> unchanged = [0];
            hasher.AppendData(unchanged);
            return;
        }

        if (patch.Value is null)
        {
            Span<byte> cleared = [1];
            hasher.AppendData(cleared);
            return;
        }

        Span<byte> specified = [2];
        hasher.AppendData(specified);
        AppendRequiredText(hasher, format(patch.Value));
    }

    public static string FinalizeLowerHex(IncrementalHash hasher)
    {
        Span<byte> digest = stackalloc byte[32];
        hasher.GetHashAndReset(digest);
        return Convert.ToHexStringLower(digest);
    }
}
