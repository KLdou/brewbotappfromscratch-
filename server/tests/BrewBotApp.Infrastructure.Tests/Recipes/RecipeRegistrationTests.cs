using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Recipes;
using BrewBotApp.Application.Recipes.Commands;
using BrewBotApp.Application.Recipes.Queries;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests.Recipes;

public sealed class RecipeRegistrationTests
{
    [Fact]
    public async Task Recipe_services_and_repositories_are_resolvable_and_scoped()
    {
        var services = new ServiceCollection()
            .AddBrewBotApplication()
            .AddBrewBotPersistence(
                "Host=localhost;Database=unused;Username=unused;Password=synthetic"
            );
        services.AddScoped<IApplicationActorContext, Actor>();
        await using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true }
        );
        await using var first = provider.CreateAsyncScope();
        await using var second = provider.CreateAsyncScope();

        var previewQueries = Assert.IsType<RecipePreviewQueries>(
            first.ServiceProvider.GetRequiredService<IRecipePreviewQueries>()
        );
        var commands = Assert.IsType<RecipeCommands>(
            first.ServiceProvider.GetRequiredService<IRecipeCommands>()
        );
        var previewRepo = Assert.IsType<RecipePreviewReadRepository>(
            first.ServiceProvider.GetRequiredService<IRecipePreviewReadRepository>()
        );
        var writeRepo = Assert.IsType<RecipeWriteRepository>(
            first.ServiceProvider.GetRequiredService<IRecipeWriteRepository>()
        );

        Assert.Same(
            previewQueries,
            first.ServiceProvider.GetRequiredService<IRecipePreviewQueries>()
        );
        Assert.Same(commands, first.ServiceProvider.GetRequiredService<IRecipeCommands>());
        Assert.Same(
            previewRepo,
            first.ServiceProvider.GetRequiredService<IRecipePreviewReadRepository>()
        );
        Assert.Same(writeRepo, first.ServiceProvider.GetRequiredService<IRecipeWriteRepository>());

        Assert.NotSame(
            previewQueries,
            second.ServiceProvider.GetRequiredService<IRecipePreviewQueries>()
        );
        Assert.NotSame(commands, second.ServiceProvider.GetRequiredService<IRecipeCommands>());
        Assert.NotSame(
            previewRepo,
            second.ServiceProvider.GetRequiredService<IRecipePreviewReadRepository>()
        );
        Assert.NotSame(
            writeRepo,
            second.ServiceProvider.GetRequiredService<IRecipeWriteRepository>()
        );
    }

    [Fact]
    public async Task BrewBotDbContext_SuppressConcurrencyVersionAdvance_keeps_version_at_1_and_restores_on_dispose()
    {
        var now = new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=unused;Password=synthetic")
            .AddInterceptors(new SuppressSaveChangesInterceptor())
            .Options;

        await using var dbContext = new BrewBotDbContext(options);
        var recipe = new RecipeRow
        {
            Id = Guid.NewGuid(),
            UserId = Guid.NewGuid(),
            Name = "Test",
            State = "Proposed",
            Visibility = "Private",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1L,
        };
        dbContext.Attach(recipe);

        recipe.State = "Saved";
        using (dbContext.SuppressConcurrencyVersionAdvance())
        {
            await dbContext.SaveChangesAsync();
            Assert.Equal(1L, recipe.ConcurrencyVersion);
        }

        // After scope disposal, normal updates advance ConcurrencyVersion by +1.
        recipe.Name = "Renamed";
        await dbContext.SaveChangesAsync();
        Assert.Equal(2L, recipe.ConcurrencyVersion);
    }

    private sealed class Actor : IApplicationActorContext
    {
        public Guid UserId => Guid.Parse("11111111-1111-1111-1111-111111111111");

        public bool CanMutateDomain => true;
    }

    private sealed class SuppressSaveChangesInterceptor : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            eventData.Context!.ChangeTracker.AcceptAllChanges();
            return ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(1));
        }
    }
}
