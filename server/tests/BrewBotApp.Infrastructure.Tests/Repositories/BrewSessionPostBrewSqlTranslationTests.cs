using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewSessionPostBrewSqlTranslationTests
{
    private static readonly Guid ownerId = Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly Guid sessionId = Guid.Parse("20000000-0000-0000-0000-000000000003");

    [Fact]
    public void Read_queryables_translate_to_postgres_sql_without_client_evaluation()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=u")
            .Options;
        using var db = new BrewBotDbContext(options);

        var headerSql = BrewSessionPostBrewReadRepository
            .BuildSessionHeaderQueryable(db.Set<BrewSessionRow>(), ownerId, sessionId)
            .ToQueryString();
        Assert.Contains("brew_session", headerSql, StringComparison.OrdinalIgnoreCase);

        var usesSql = BrewSessionPostBrewReadRepository
            .BuildEquipmentUsesQueryable(
                db.Set<BrewEquipmentUseRow>(),
                db.Set<EquipmentRow>(),
                ownerId,
                sessionId
            )
            .ToQueryString();
        Assert.Contains("brew_equipment_use", usesSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("equipment", usesSql, StringComparison.OrdinalIgnoreCase);

        var packagingSql = BrewSessionPostBrewReadRepository
            .BuildPackagingEntriesQueryable(db.Set<PackagingEntryRow>(), ownerId, sessionId)
            .ToQueryString();
        Assert.Contains("packaging_entry", packagingSql, StringComparison.OrdinalIgnoreCase);
    }
}
