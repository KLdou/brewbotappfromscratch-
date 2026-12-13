namespace BrewBotApp.Application.Common.Identity;

public interface IApplicationActorContext
{
    Guid UserId { get; }

    bool CanMutateDomain { get; }
}
