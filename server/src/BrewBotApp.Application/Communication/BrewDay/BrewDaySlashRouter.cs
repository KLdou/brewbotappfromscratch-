using BrewBotApp.Application.Communication.Turns;

namespace BrewBotApp.Application.Communication.BrewDay;

public sealed class BrewDaySlashRouter : IBrewDaySlashRouter
{
    private const string statusCommand = "/status";
    private const string timersCommand = "/timers";
    private const string stockCommand = "/stock";

    private readonly IBrewDayReadHandler brewDayReadHandler;
    private readonly IInventoryTextTurnHandler inventoryTextTurnHandler;

    public BrewDaySlashRouter(
        IBrewDayReadHandler brewDayReadHandler,
        IInventoryTextTurnHandler inventoryTextTurnHandler
    )
    {
        this.brewDayReadHandler =
            brewDayReadHandler ?? throw new ArgumentNullException(nameof(brewDayReadHandler));
        this.inventoryTextTurnHandler =
            inventoryTextTurnHandler
            ?? throw new ArgumentNullException(nameof(inventoryTextTurnHandler));
    }

    public async Task<BrewDaySlashRouteResult> RouteAsync(
        InventoryVerifiedTurnEnvelope envelope,
        BrewDayReadTarget? target,
        bool inventoryGroupEnabled,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(envelope);

        if (string.IsNullOrWhiteSpace(envelope.Text))
        {
            return BrewDaySlashRouteResult.NotACommand(envelope.CorrelationId);
        }

        var trimmedText = envelope.Text.Trim();
        if (
            string.Equals(trimmedText, statusCommand, StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmedText, timersCommand, StringComparison.OrdinalIgnoreCase)
        )
        {
            var brewDayResult = await this.brewDayReadHandler.HandleAsync(
                envelope,
                target,
                cancellationToken
            );
            cancellationToken.ThrowIfCancellationRequested();
            return BrewDaySlashRouteResult.FromBrewDayRead(brewDayResult);
        }

        if (string.Equals(trimmedText, stockCommand, StringComparison.Ordinal))
        {
            var controls = new InventoryTurnControls(
                InventoryGroupEnabled: inventoryGroupEnabled,
                WritesEnabled: false,
                MutationIdempotencyKey: null,
                MaxModelSteps: 0,
                MaxToolCalls: 0,
                TotalTokenBudget: 0,
                CanonicalGroupEnabled: false
            );
            var inventoryResult = await this.inventoryTextTurnHandler.HandleAsync(
                envelope,
                controls,
                cancellationToken
            );
            cancellationToken.ThrowIfCancellationRequested();
            return BrewDaySlashRouteResult.FromInventoryTurn(inventoryResult);
        }

        if (trimmedText.StartsWith('/'))
        {
            return BrewDaySlashRouteResult.UnsupportedSlashCommand(envelope.CorrelationId);
        }

        return BrewDaySlashRouteResult.NotACommand(envelope.CorrelationId);
    }
}
