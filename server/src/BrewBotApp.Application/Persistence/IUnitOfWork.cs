namespace BrewBotApp.Application.Persistence;

public interface IUnitOfWork
{
    Task<T> ExecuteAsync<T>(
        Func<IUnitOfWorkScope, CancellationToken, Task<T>> action,
        CancellationToken cancellationToken = default);
}
