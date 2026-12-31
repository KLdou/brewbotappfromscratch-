namespace BrewBotApp.Application.Communication.Turns;

public sealed record InventoryDomainDescriptor(string Name, string Purpose);

public sealed record InventoryDomainDiscoveryRequest(
    Guid CorrelationId,
    string UserText,
    IReadOnlyList<InventoryDomainDescriptor> AvailableDomains,
    int RemainingTokenBudget,
    InventoryTurnModelContext? Context = null
);

public sealed record InventoryDomainDiscoveryResult(
    string? SelectedDomain,
    string? FinalText,
    InventoryTokenUsage Usage
);

public interface IInventoryDomainDiscoveryModel
{
    Task<InventoryDomainDiscoveryResult> SelectDomainAsync(
        InventoryDomainDiscoveryRequest request,
        CancellationToken cancellationToken = default
    );
}
