using BrewBotApp.Get.IntegrationTests.Queries;
using BrewBotApp.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Get.IntegrationTests;

public sealed class QuerySession(
    IServiceProvider rootProvider,
    IServiceScope scope,
    BrewBotDbContext context,
    ReadCommandRecorder recorder
) : IAsyncDisposable
{
    public IServiceScope Scope => scope;
    public BrewBotDbContext Context => context;
    public ReadCommandRecorder Recorder => recorder;

    public T GetRequiredService<T>()
        where T : notnull => scope.ServiceProvider.GetRequiredService<T>();

    public async ValueTask DisposeAsync()
    {
        if (scope is IAsyncDisposable asyncScope)
        {
            await asyncScope.DisposeAsync();
        }
        else
        {
            scope.Dispose();
        }

        if (rootProvider is IAsyncDisposable asyncProvider)
        {
            await asyncProvider.DisposeAsync();
        }
        else if (rootProvider is IDisposable disposableProvider)
        {
            disposableProvider.Dispose();
        }
    }
}
