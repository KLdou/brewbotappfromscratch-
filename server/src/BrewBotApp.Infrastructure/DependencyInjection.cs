using BrewBotApp.Application.Canonical;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Queries;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddBrewBotApplication(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IInventoryQueries, InventoryQueries>();
        return services;
    }

    public static IServiceCollection AddBrewBotPersistence(
        this IServiceCollection services,
        string connectionString
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        services.AddSingleton(TimeProvider.System);
        services.AddDbContext<BrewBotDbContext>(options => options.UseNpgsql(connectionString));
        services.AddScoped<IUnitOfWork, EfUnitOfWork>();
        services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
        services.AddScoped<IInventoryRepository, InventoryRepository>();
        services.AddScoped<ICanonicalHierarchyRepository, CanonicalHierarchyRepository>();
        return services;
    }
}
