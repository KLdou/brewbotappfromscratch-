using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class RecipePreviewReadRepositoryTests
{
    private static readonly Guid maltId = Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly Guid hopId = Guid.Parse("10000000-0000-0000-0000-000000000002");
    private static readonly Guid policyId = Guid.Parse("20000000-0000-0000-0000-000000000001");

    [Fact]
    public async Task Boundary_guards_reject_null_uow_cancelled_null_list_and_empty_policy_id()
    {
        Assert.Throws<ArgumentNullException>(() => new RecipePreviewReadRepository(null!));

        var repo = new RecipePreviewReadRepository(new RepositoryTestUnitOfWork());
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.GetCanonicalIngredientsByIdsAsync([maltId], cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.GetCalculationPolicyAsync(policyId, cts.Token)
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repo.GetCanonicalIngredientsByIdsAsync(null!)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.GetCalculationPolicyAsync(Guid.Empty)
        );
    }

    [Fact]
    public async Task GetCanonicalIngredientsByIdsAsync_and_GetCalculationPolicyAsync_return_projected_rows()
    {
        var now = DateTimeOffset.UtcNow;
        var uow = new RepositoryTestUnitOfWork();
        uow.RegisterTable([
            new CanonicalIngredientRow
            {
                Id = maltId,
                CanonicalKey = "pilsner",
                Kind = "Malt",
                Name = "Pilsner Malt",
                Aliases = [],
                IsActive = true,
                DefaultStockMode = "Strict",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
            new CanonicalIngredientRow
            {
                Id = hopId,
                CanonicalKey = "saaz-old",
                Kind = "Hop",
                Name = "Saaz Old",
                Aliases = [],
                IsActive = false,
                DefaultStockMode = "Strict",
                CreatedAt = now,
                UpdatedAt = now,
                ConcurrencyVersion = 1L,
            },
        ]);
        uow.RegisterTable([
            new CalculationPolicyRow
            {
                Id = policyId,
                Key = "homebrew-std",
                RevisionNumber = 2,
                InitialEfficiencyPercent = 72m,
                EfficiencyBasis = "IntoFermenter",
                SourceDocumentVersionId = Guid.NewGuid(),
                Description = "Standard homebrew policy",
                CreatedAt = now,
            },
        ]);

        var repo = new RecipePreviewReadRepository(uow);

        var emptyResult = await repo.GetCanonicalIngredientsByIdsAsync([]);
        Assert.Empty(emptyResult);

        var batch = await repo.GetCanonicalIngredientsByIdsAsync([
            maltId,
            maltId,
            hopId,
            Guid.NewGuid(),
        ]);
        Assert.Equal(2, batch.Count);
        Assert.Equal("Pilsner Malt", batch[maltId].Name);
        Assert.True(batch[maltId].IsActive);
        Assert.False(batch[hopId].IsActive);

        var policy = await repo.GetCalculationPolicyAsync(policyId);
        Assert.NotNull(policy);
        Assert.Equal("homebrew-std", policy!.Key);
        Assert.Equal(72m, policy.InitialEfficiencyPercent);
        Assert.Equal("IntoFermenter", policy.EfficiencyBasis);

        Assert.Null(await repo.GetCalculationPolicyAsync(Guid.NewGuid()));
    }

    [Fact]
    public void EfCore_npgsql_translates_canonical_batch_and_policy_queries_without_unmapped_tables()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=unused;Password=synthetic")
            .Options;
        using var dbContext = new BrewBotDbContext(options);

        var canonicalSql = RecipePreviewReadRepository
            .BuildCanonicalBatchQueryable(dbContext.CanonicalIngredients, [maltId, hopId])
            .ToQueryString();
        Assert.Contains("canonical_ingredient", canonicalSql, StringComparison.Ordinal);
        Assert.DoesNotContain("ingredient_tag", canonicalSql, StringComparison.Ordinal);
        Assert.DoesNotContain("user_settings", canonicalSql, StringComparison.Ordinal);

        var policySql = RecipePreviewReadRepository
            .BuildCalculationPolicyQueryable(dbContext.Set<CalculationPolicyRow>(), policyId)
            .ToQueryString();
        Assert.Contains("calculation_policy", policySql, StringComparison.Ordinal);
        Assert.DoesNotContain("user_settings", policySql, StringComparison.Ordinal);
    }
}
