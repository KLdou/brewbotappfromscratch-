using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddBrewBotPersistence(this IServiceCollection services, string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        services.AddSingleton(TimeProvider.System);
        services.AddDbContext<BrewBotDbContext>(options => options.UseNpgsql(connectionString));
        services.AddScoped<EfUnitOfWorkSession>(provider =>
            new EfUnitOfWorkSession(provider.GetRequiredService<BrewBotDbContext>()));
        services.AddScoped<IUnitOfWork>(provider => new EfUnitOfWork(
            provider.GetRequiredService<EfUnitOfWorkSession>(),
            provider.GetRequiredService<TimeProvider>()));
        services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
        services.AddScoped<IInventoryRepository, InventoryRepository>();
        return services;
    }
}
