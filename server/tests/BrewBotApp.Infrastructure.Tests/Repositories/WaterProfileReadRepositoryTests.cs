using BrewBotApp.Application.WaterChemistry.Models.Queries;
using BrewBotApp.BrewingCalculations.Water;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class WaterProfileReadRepositoryTests
{
    private static readonly Guid ownerA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ownerB = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly DateTimeOffset baseTime = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Boundary_guards_reject_null_uow_cancelled_empty_ids_and_null_query()
    {
        Assert.Throws<ArgumentNullException>(() => new WaterProfileReadRepository(null!));

        var uow = new RepositoryTestUnitOfWork();
        var repo = new WaterProfileReadRepository(uow);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.ListProfilesAsync(ownerA, new WaterProfileListQuery(), cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.GetProfileDetailsAsync(ownerA, Guid.NewGuid(), false, cts.Token)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.ListProfilesAsync(Guid.Empty, new WaterProfileListQuery())
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repo.ListProfilesAsync(ownerA, null!)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.GetProfileDetailsAsync(Guid.Empty, Guid.NewGuid(), false)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.GetProfileDetailsAsync(ownerA, Guid.Empty, false)
        );
    }

    [Fact]
    public async Task ListProfilesAsync_and_GetProfileDetailsAsync_enforce_ownership_ordering_and_completeness()
    {
        var idOlder = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
        var idTieHigh = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2");
        var idTieLow = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa0");
        var idArchived = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa3");
        var idForeign = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa4");
        var docVersionId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb1");

        var uow = new RepositoryTestUnitOfWork();
        uow.RegisterTable([
            new WaterProfileRow
            {
                Id = idOlder,
                UserId = ownerA,
                Name = "Tap Water",
                CaPpm = 60m,
                MgPpm = null,
                NaPpm = 12m,
                ClPpm = null,
                So4Ppm = 20m,
                Hco3Ppm = null,
                Ph = 7.4m,
                SourceDocumentVersionId = docVersionId,
                Notes = "Municipal supply",
                CreatedAt = baseTime.AddHours(-3),
                UpdatedAt = baseTime.AddHours(-2),
                ConcurrencyVersion = 2L,
            },
            new WaterProfileRow
            {
                Id = idTieHigh,
                UserId = ownerA,
                Name = "RO Water",
                CaPpm = 0m,
                MgPpm = 0m,
                NaPpm = 0m,
                ClPpm = 0m,
                So4Ppm = 0m,
                Hco3Ppm = 0m,
                Ph = null,
                CreatedAt = baseTime.AddHours(-1),
                UpdatedAt = baseTime,
                ConcurrencyVersion = 1L,
            },
            new WaterProfileRow
            {
                Id = idTieLow,
                UserId = ownerA,
                Name = "Unknown Spring",
                Ph = 7.2m,
                CreatedAt = baseTime.AddHours(-1),
                UpdatedAt = baseTime,
                ConcurrencyVersion = 1L,
            },
            new WaterProfileRow
            {
                Id = idArchived,
                UserId = ownerA,
                Name = "Old Well",
                CreatedAt = baseTime.AddDays(-2),
                UpdatedAt = baseTime.AddDays(-1),
                ConcurrencyVersion = 1L,
                ArchivedAt = baseTime,
            },
            new WaterProfileRow
            {
                Id = idForeign,
                UserId = ownerB,
                Name = "Foreign Tap",
                CaPpm = 50m,
                CreatedAt = baseTime,
                UpdatedAt = baseTime.AddHours(1),
                ConcurrencyVersion = 1L,
            },
        ]);

        var repo = new WaterProfileReadRepository(uow);

        var activePage = await repo.ListProfilesAsync(ownerA, new WaterProfileListQuery());
        Assert.Equal(3, activePage.TotalRows);
        Assert.False(activePage.HasMore);
        Assert.Equal(
            [idTieLow, idTieHigh, idOlder],
            activePage.Items.Select(x => x.WaterProfileId)
        );
        Assert.Equal(WaterSourceStatus.UnknownSource, activePage.Items[0].ChemistryStatus);
        Assert.True(activePage.Items[0].IsPhKnown);
        Assert.Equal(WaterSourceStatus.Known, activePage.Items[1].ChemistryStatus);
        Assert.False(activePage.Items[1].IsPhKnown);
        Assert.Equal(WaterSourceStatus.PartialSource, activePage.Items[2].ChemistryStatus);

        var archivedHidden = await repo.GetProfileDetailsAsync(ownerA, idArchived, false);
        Assert.Null(archivedHidden);

        var foreignDenied = await repo.GetProfileDetailsAsync(ownerA, idForeign, true);
        Assert.Null(foreignDenied);

        var detail = await repo.GetProfileDetailsAsync(ownerA, idOlder, false);
        Assert.NotNull(detail);
        Assert.Equal(WaterSourceStatus.PartialSource, detail!.ChemistryStatus);
        Assert.Equal(["Ca", "Na", "SO4"], detail.KnownIons);
        Assert.Equal(["Mg", "Cl", "HCO3"], detail.UnknownIons);
        Assert.Equal(docVersionId, detail.SourceDocumentVersionId);
    }

    [Fact]
    public void EfCore_npgsql_translates_water_profile_list_and_detail_queries()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=unused;Password=synthetic")
            .Options;
        using var dbContext = new BrewBotDbContext(options);

        var listSql = WaterProfileReadRepository
            .BuildListPageQueryable(
                dbContext,
                ownerA,
                new WaterProfileListQuery(Text: "%_!", IncludeArchived: false, Offset: 5, Limit: 20)
            )
            .ToQueryString();

        Assert.Contains("water_profile", listSql, StringComparison.Ordinal);
        Assert.Contains("ILIKE", listSql, StringComparison.Ordinal);
        Assert.Contains("ESCAPE '!'", listSql, StringComparison.Ordinal);
        Assert.Contains("!%!_!!", listSql, StringComparison.Ordinal);
        Assert.Contains("ORDER BY", listSql, StringComparison.Ordinal);
        Assert.Contains("OFFSET", listSql, StringComparison.Ordinal);
        Assert.Contains("LIMIT", listSql, StringComparison.Ordinal);
        Assert.DoesNotContain("user_settings", listSql, StringComparison.Ordinal);

        var detailSql = WaterProfileReadRepository
            .BuildDetailQueryable(dbContext, ownerA, Guid.NewGuid(), includeArchived: false)
            .ToQueryString();

        Assert.Contains("water_profile", detailSql, StringComparison.Ordinal);
        Assert.DoesNotContain("user_settings", detailSql, StringComparison.Ordinal);
    }
}
