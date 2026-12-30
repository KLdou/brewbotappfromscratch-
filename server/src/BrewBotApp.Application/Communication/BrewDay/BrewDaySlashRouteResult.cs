using BrewBotApp.Application.Communication.Turns;

namespace BrewBotApp.Application.Communication.BrewDay;

public enum BrewDaySlashRouteOutcome
{
    BrewDayRead = 1,
    InventoryTurn = 2,
    UnsupportedSlashCommand = 3,
    NotACommand = 4,
}

public sealed record BrewDaySlashRouteResult
{
    private BrewDaySlashRouteResult(
        BrewDaySlashRouteOutcome outcome,
        Guid correlationId,
        BrewDayReadResult? brewDayReadResult,
        InventoryTextTurnResult? inventoryTurnResult
    )
    {
        this.Outcome = outcome;
        this.CorrelationId = correlationId;
        this.BrewDayReadResult = brewDayReadResult;
        this.InventoryTurnResult = inventoryTurnResult;
    }

    public BrewDaySlashRouteOutcome Outcome { get; }

    public Guid CorrelationId { get; }

    public BrewDayReadResult? BrewDayReadResult { get; }

    public InventoryTextTurnResult? InventoryTurnResult { get; }

    public static BrewDaySlashRouteResult FromBrewDayRead(BrewDayReadResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return new BrewDaySlashRouteResult(
            BrewDaySlashRouteOutcome.BrewDayRead,
            result.CorrelationId,
            result,
            null
        );
    }

    public static BrewDaySlashRouteResult FromInventoryTurn(InventoryTextTurnResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return new BrewDaySlashRouteResult(
            BrewDaySlashRouteOutcome.InventoryTurn,
            result.CorrelationId,
            null,
            result
        );
    }

    public static BrewDaySlashRouteResult UnsupportedSlashCommand(Guid correlationId) =>
        new(BrewDaySlashRouteOutcome.UnsupportedSlashCommand, correlationId, null, null);

    public static BrewDaySlashRouteResult NotACommand(Guid correlationId) =>
        new(BrewDaySlashRouteOutcome.NotACommand, correlationId, null, null);
}
