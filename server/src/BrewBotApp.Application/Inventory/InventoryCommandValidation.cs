using System.Text;

namespace BrewBotApp.Application.Inventory;

internal static class InventoryCommandValidation
{
    private const int maxIdempotencyKeyBytes = 256;

    public static bool TryValidateIdempotencyKey(string? rawKey, out string trimmedKey)
    {
        trimmedKey = string.Empty;
        if (string.IsNullOrWhiteSpace(rawKey) || rawKey.Contains('\0'))
        {
            return false;
        }

        var trimmed = rawKey.Trim();
        if (Encoding.UTF8.GetByteCount(trimmed) > maxIdempotencyKeyBytes)
        {
            return false;
        }

        trimmedKey = trimmed;
        return true;
    }
}
