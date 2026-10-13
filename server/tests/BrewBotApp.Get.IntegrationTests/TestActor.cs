using BrewBotApp.Application.Common.Identity;

namespace BrewBotApp.Get.IntegrationTests;

public sealed class TestActor(
    Guid userId,
    bool inventoryRead = true,
    bool canonicalRead = true,
    bool recipesRead = true
) : IApplicationActorContext
{
    public Guid UserId { get; } = userId;

    public bool HasPermission(ApplicationPermission permission) =>
        permission switch
        {
            ApplicationPermission.InventoryRead => inventoryRead,
            ApplicationPermission.CanonicalRead => canonicalRead,
            ApplicationPermission.RecipesRead => recipesRead,
            _ => false,
        };
}
