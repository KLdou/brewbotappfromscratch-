namespace BrewBotApp.Application.Communication.Tools.Binding;

public enum InventoryToolBindingErrorCode
{
    ToolNotAvailable,
    InvalidJson,
    InvalidRootType,
    UnknownProperty,
    DuplicateProperty,
    MissingRequiredProperty,
    InvalidPropertyType,
    InvalidPropertyValue,
}

public sealed record InventoryToolBindingError(
    InventoryToolBindingErrorCode Code,
    string? Field,
    string Message
);

public sealed record InventoryToolBindingResult(
    bool IsSuccess,
    InventoryBoundToolCall? BoundCall,
    InventoryToolBindingError? Error
)
{
    public static InventoryToolBindingResult Success(InventoryBoundToolCall boundCall)
    {
        ArgumentNullException.ThrowIfNull(boundCall);
        return new InventoryToolBindingResult(true, boundCall, null);
    }

    public static InventoryToolBindingResult Failure(
        InventoryToolBindingErrorCode code,
        string? field,
        string message
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        return new InventoryToolBindingResult(
            false,
            null,
            new InventoryToolBindingError(code, field, message)
        );
    }
}
