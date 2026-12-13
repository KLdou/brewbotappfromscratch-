using BrewBotApp.Application.Common.Identity;

namespace BrewBotApp.Get.IntegrationTests;

public sealed class TestActor(Guid userId) : IApplicationActorContext
{
    public Guid UserId { get; } = userId;

    public bool CanMutateDomain => false;
}
