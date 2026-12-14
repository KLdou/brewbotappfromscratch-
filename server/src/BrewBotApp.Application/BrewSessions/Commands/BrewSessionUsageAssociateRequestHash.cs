namespace BrewBotApp.Application.BrewSessions.Commands;

internal static class BrewSessionUsageAssociateRequestHash
{
    public static string Compute(
        Guid brewSessionId,
        long expectedSessionConcurrencyVersion,
        Guid inventoryTransactionId,
        decimal amount,
        Guid? planIngredientId,
        string? notes,
        bool confirmAssociation,
        bool confirmTerminalSessionMutation
    )
    {
        var writer = new BrewSessionRequestHashWriter();
        writer.WriteString("AssociateBrewUsageTransaction:v1");
        writer.WriteGuid(brewSessionId);
        writer.WriteInt64(expectedSessionConcurrencyVersion);
        writer.WriteGuid(inventoryTransactionId);
        writer.WriteNullableDecimal(amount);
        writer.WriteNullableString(planIngredientId?.ToString("D"));
        writer.WriteNullableString(notes);
        writer.WriteBool(confirmAssociation);
        writer.WriteBool(confirmTerminalSessionMutation);
        return writer.ComputeHexHash();
    }
}
