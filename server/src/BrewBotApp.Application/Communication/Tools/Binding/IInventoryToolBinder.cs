namespace BrewBotApp.Application.Communication.Tools.Binding;

public interface IInventoryToolBinder
{
    IReadOnlyList<ToolDefinition> DiscoverTools(InventoryToolPolicy policy);

    InventoryToolBindingResult Bind(
        InventoryToolPolicy policy,
        string? toolName,
        string? argumentsJson
    );
}
