namespace BrewBotApp.Application.Persistence;

public interface IUnitOfWorkScope
{
    Task FlushAsync(CancellationToken cancellationToken = default);
}
