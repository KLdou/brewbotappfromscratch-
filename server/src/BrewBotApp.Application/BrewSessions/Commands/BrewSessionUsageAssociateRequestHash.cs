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
        bool confirmTerminalSessionMutation,
        bool outsidePlan = false
    )
    {
        var writer = new BrewSessionRequestHashWriter();
        writer.WriteString(
            outsidePlan ? "AssociateBrewUsageTransaction:v2" : "AssociateBrewUsageTransaction:v1"
        );
        writer.WriteGuid(brewSessionId);
        writer.WriteInt64(expectedSessionConcurrencyVersion);
        writer.WriteGuid(inventoryTransactionId);
        writer.WriteNullableDecimal(amount);
        writer.WriteNullableString(planIngredientId?.ToString("D"));
        writer.WriteNullableString(notes);
        writer.WriteBool(confirmAssociation);
        writer.WriteBool(confirmTerminalSessionMutation);
        if (outsidePlan)
        {
            writer.WriteBool(true);
        }

        return writer.ComputeHexHash();
    }
}
