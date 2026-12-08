using BrewBotApp.Application.Canonical.Models.Queries;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BeerStyleReadRepositoryTests
{
    private static readonly DateTimeOffset baseTime = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Boundary_guards_reject_null_uow_cancelled_empty_id_and_invalid_search_bounds()
    {
        Assert.Throws<ArgumentNullException>(() => new BeerStyleReadRepository(null!));

        var uow = new RepositoryTestUnitOfWork();
        var repo = new BeerStyleReadRepository(uow);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.SearchStylesAsync(new BeerStyleSearchQuery(), cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.GetStyleDetailsAsync(Guid.NewGuid(), false, cts.Token)
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() => repo.SearchStylesAsync(null!));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            repo.SearchStylesAsync(new BeerStyleSearchQuery(Offset: -1))
        );
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            repo.SearchStylesAsync(new BeerStyleSearchQuery(Limit: 0))
        );
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            repo.SearchStylesAsync(new BeerStyleSearchQuery(Limit: 201))
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.GetStyleDetailsAsync(Guid.Empty, false)
        );
    }

    [Fact]
    public async Task SearchStylesAsync_and_GetStyleDetailsAsync_filter_order_paginate_and_project_all_ranges()
    {
        var id3B = Guid.Parse("40000000-0000-0000-0000-000000000001");
        var id21AInactive = Guid.Parse("40000000-0000-0000-0000-000000000002");
        var idOtherStd = Guid.Parse("40000000-0000-0000-0000-000000000003");
        var id3BTieHigh = Guid.Parse("40000000-0000-0000-0000-000000000004");
        var idOlderVersion = Guid.Parse("40000000-0000-0000-0000-000000000005");
        var sourceDocVersionId = Guid.Parse("50000000-0000-0000-0000-000000000001");

        var uow = new RepositoryTestUnitOfWork();
        uow.RegisterTable([
            new BeerStyleRow
            {
                Id = id21AInactive,
                Standard = "BJCP",
                StandardVersion = "2021",
                DatasetRevision = "2021-v1",
                Code = "21A",
                Name = "American IPA",
                Description = "Hoppy American IPA",
                OgBrixMin = 14m,
                OgBrixMax = 17.5m,
                IsActive = false,
                CreatedAt = baseTime,
            },
            new BeerStyleRow
            {
                Id = id3BTieHigh,
                Standard = "BJCP",
                StandardVersion = "2021",
                DatasetRevision = "2021-v2",
                Code = "3B",
                Name = "Czech Premium Pale Lager",
                IsActive = true,
                CreatedAt = baseTime,
            },
            new BeerStyleRow
            {
                Id = id3B,
                Standard = "BJCP",
                StandardVersion = "2021",
                DatasetRevision = "2021-v1",
                Code = "3B",
                Name = "Czech Premium Pale Lager",
                Description = "Rich Czech lager",
                OgBrixMin = 11.3m,
                OgBrixMax = 14.1m,
                FgBrixMin = 3.2m,
                FgBrixMax = 4.8m,
                AbvPercentMin = 4.2m,
                AbvPercentMax = 5.8m,
                IbuMin = 30m,
                IbuMax = 45m,
                ColorEbcMin = 6.9m,
                ColorEbcMax = 11.8m,
                CaMinPpm = 10m,
                CaMaxPpm = 50m,
                MgMinPpm = 0m,
                MgMaxPpm = 10m,
                NaMinPpm = 5m,
                NaMaxPpm = 20m,
                ClMinPpm = 15m,
                ClMaxPpm = 55m,
                So4MinPpm = 20m,
                So4MaxPpm = 60m,
                Hco3MinPpm = 0m,
                Hco3MaxPpm = 40m,
                ChlorideSulfatePreference = "Balanced",
                SourceDocumentVersionId = sourceDocVersionId,
                IsActive = true,
                CreatedAt = baseTime,
            },
            new BeerStyleRow
            {
                Id = idOlderVersion,
                Standard = "BJCP",
                StandardVersion = "2015",
                DatasetRevision = "2015-v1",
                Code = "3B",
                Name = "Czech Premium Pale Lager",
                IsActive = true,
                CreatedAt = baseTime,
            },
            new BeerStyleRow
            {
                Id = idOtherStd,
                Standard = "BA",
                StandardVersion = "2023",
                DatasetRevision = "2023-v1",
                Code = "01",
                Name = "Classic Pilsener",
                IsActive = true,
                CreatedAt = baseTime,
            },
        ]);

        var repo = new BeerStyleReadRepository(uow);

        // Multi-column ordering: Standard -> StandardVersion -> Code -> Name -> Id
        var active = await repo.SearchStylesAsync(new BeerStyleSearchQuery());
        Assert.Equal(4, active.TotalRows);
        Assert.False(active.HasMore);
        Assert.Equal(
            new[] { idOtherStd, idOlderVersion, id3B, id3BTieHigh },
            active.Items.Select(x => x.BeerStyleId).ToArray()
        );

        // Pagination: HasMore=true, exact final page HasMore=false, Offset>=TotalRows, Offset=int.MaxValue
        var page1 = await repo.SearchStylesAsync(new BeerStyleSearchQuery(Offset: 0, Limit: 2));
        Assert.Equal(4, page1.TotalRows);
        Assert.True(page1.HasMore);
        Assert.Equal(
            new[] { idOtherStd, idOlderVersion },
            page1.Items.Select(x => x.BeerStyleId).ToArray()
        );

        var page2 = await repo.SearchStylesAsync(new BeerStyleSearchQuery(Offset: 2, Limit: 2));
        Assert.Equal(4, page2.TotalRows);
        Assert.False(page2.HasMore);
        Assert.Equal(new[] { id3B, id3BTieHigh }, page2.Items.Select(x => x.BeerStyleId).ToArray());

        var pastEnd = await repo.SearchStylesAsync(new BeerStyleSearchQuery(Offset: 10, Limit: 2));
        Assert.Equal(4, pastEnd.TotalRows);
        Assert.Empty(pastEnd.Items);
        Assert.False(pastEnd.HasMore);

        var hugeOffset = await repo.SearchStylesAsync(
            new BeerStyleSearchQuery(Offset: int.MaxValue, Limit: 50)
        );
        Assert.Equal(4, hugeOffset.TotalRows);
        Assert.Empty(hugeOffset.Items);
        Assert.False(hugeOffset.HasMore);

        var caseInsensitiveFilter = await repo.SearchStylesAsync(
            new BeerStyleSearchQuery(
                Standard: "bjcp",
                StandardVersion: "2021",
                Code: "21a",
                IncludeInactive: true
            )
        );
        var ipa = Assert.Single(caseInsensitiveFilter.Items);
        Assert.Equal(id21AInactive, ipa.BeerStyleId);
        Assert.False(ipa.IsActive);

        Assert.Null(await repo.GetStyleDetailsAsync(id21AInactive, includeInactive: false));
        var detail = await repo.GetStyleDetailsAsync(id3B, includeInactive: false);
        Assert.NotNull(detail);
        Assert.Equal("Rich Czech lager", detail.Description);
        Assert.Equal(11.3m, detail.OgBrix.Min);
        Assert.Equal(14.1m, detail.OgBrix.Max);
        Assert.Equal(3.2m, detail.FgBrix.Min);
        Assert.Equal(4.8m, detail.FgBrix.Max);
        Assert.Equal(4.2m, detail.AbvPercent.Min);
        Assert.Equal(5.8m, detail.AbvPercent.Max);
        Assert.Equal(30m, detail.Ibu.Min);
        Assert.Equal(45m, detail.Ibu.Max);
        Assert.Equal(6.9m, detail.ColorEbc.Min);
        Assert.Equal(11.8m, detail.ColorEbc.Max);
        Assert.Equal(10m, detail.WaterTargets.CalciumPpm.Min);
        Assert.Equal(50m, detail.WaterTargets.CalciumPpm.Max);
        Assert.Equal(0m, detail.WaterTargets.MagnesiumPpm.Min);
        Assert.Equal(10m, detail.WaterTargets.MagnesiumPpm.Max);
        Assert.Equal(5m, detail.WaterTargets.SodiumPpm.Min);
        Assert.Equal(20m, detail.WaterTargets.SodiumPpm.Max);
        Assert.Equal(15m, detail.WaterTargets.ChloridePpm.Min);
        Assert.Equal(55m, detail.WaterTargets.ChloridePpm.Max);
        Assert.Equal(20m, detail.WaterTargets.SulfatePpm.Min);
        Assert.Equal(60m, detail.WaterTargets.SulfatePpm.Max);
        Assert.Equal(0m, detail.WaterTargets.BicarbonatePpm.Min);
        Assert.Equal(40m, detail.WaterTargets.BicarbonatePpm.Max);
        Assert.Equal("Balanced", detail.WaterTargets.ChlorideSulfatePreference);
        Assert.Equal(sourceDocVersionId, detail.SourceDocumentVersionId);
        Assert.Equal(baseTime, detail.CreatedAt);
    }

    [Fact]
    public void EfCore_npgsql_translates_beer_style_search_and_detail_queries()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=unused;Password=synthetic")
            .Options;
        using var dbContext = new BrewBotDbContext(options);

        var searchSql = BeerStyleReadRepository
            .BuildSearchPageQueryable(
                dbContext,
                new BeerStyleSearchQuery(
                    Text: "%_!",
                    Standard: "BJCP",
                    StandardVersion: "2021",
                    Code: "3B",
                    IncludeInactive: false,
                    Offset: 3,
                    Limit: 25
                )
            )
            .ToQueryString();

        Assert.Contains("beer_style", searchSql, StringComparison.Ordinal);
        Assert.Contains("lower(", searchSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ILIKE", searchSql, StringComparison.Ordinal);
        Assert.Contains("ESCAPE '!'", searchSql, StringComparison.Ordinal);
        Assert.Contains("!%!_!!", searchSql, StringComparison.Ordinal);
        Assert.Contains("ORDER BY", searchSql, StringComparison.Ordinal);
        Assert.Contains("OFFSET", searchSql, StringComparison.Ordinal);
        Assert.Contains("LIMIT", searchSql, StringComparison.Ordinal);

        var detailSql = BeerStyleReadRepository
            .BuildDetailQueryable(dbContext, Guid.NewGuid(), includeInactive: false)
            .ToQueryString();

        Assert.Contains("beer_style", detailSql, StringComparison.Ordinal);
    }
}
