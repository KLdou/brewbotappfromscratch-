namespace BrewBotApp.Application.Communication.Turns;

public interface IInventoryTextTurnHandler
{
    Task<InventoryTextTurnResult> HandleAsync(
        InventoryVerifiedTurnEnvelope envelope,
        InventoryTurnControls controls,
        CancellationToken cancellationToken = default
    );
}
