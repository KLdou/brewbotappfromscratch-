namespace BrewBotApp.Application.Communication.Tools.Binding;

public sealed record InventoryToolPolicy(
    bool InventoryGroupEnabled,
    bool MutationsPermitted = false
);
