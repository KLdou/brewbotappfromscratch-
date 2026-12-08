using BrewBotApp.Application.Equipment.Models.Queries;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class EquipmentOccupancyAndMatchingRepositoryTests
{
    private static readonly Guid ownerA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid ownerB = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2");
    private static readonly DateTimeOffset baseTime = new(2026, 12, 8, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Boundary_guards_reject_cancelled_empty_owner_and_null_query()
    {
        var uow = new RepositoryTestUnitOfWork();
        var occupancyRepo = new EquipmentOccupancyRepository(uow);
        var matchingRepo = new EquipmentMatchingRepository(uow);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            occupancyRepo.ListOccupancyAsync(ownerA, new EquipmentOccupancyQuery(), cts.Token)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            occupancyRepo.ListOccupancyAsync(Guid.Empty, new EquipmentOccupancyQuery())
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            occupancyRepo.ListOccupancyAsync(ownerA, null!)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            matchingRepo.GetCandidatesAsync(ownerA, null, true, cts.Token)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            matchingRepo.GetCandidatesAsync(Guid.Empty, null, true)
        );
    }

    [Fact]
    public async Task Occupancy_repository_filters_owner_kind_equipment_paginates_and_orders_deterministically()
    {
        var uow = new RepositoryTestUnitOfWork();
        var fermActive = Equipment(Guid.NewGuid(), ownerA, "Fermenter", "Ferm 1", "Serviceable");
        var kettleActive = Equipment(Guid.NewGuid(), ownerA, "Kettle", "Kettle 1", "Serviceable");
        var fermArchived = Equipment(
            Guid.NewGuid(),
            ownerA,
            "Fermenter",
            "Ferm Archived",
            "Faulty",
            archivedAt: baseTime
        );
        var foreignFerm = Equipment(
            Guid.NewGuid(),
            ownerB,
            "Fermenter",
            "Foreign Ferm",
            "Serviceable"
        );

        var s1 = Session(Guid.NewGuid(), ownerA, "IPA", "Brewing");
        var s2 = Session(Guid.NewGuid(), ownerA, "Stout", "Fermenting");
        var s3 = Session(Guid.NewGuid(), ownerA, "Pils", "Brewing");
        var sB = Session(Guid.NewGuid(), ownerB, "Lager", "Fermenting");

        var open1 = Use(
            Guid.NewGuid(),
            ownerA,
            fermActive.Id,
            s1.Id,
            s1.BrewPlanId,
            "Fermenter",
            baseTime.AddHours(1),
            null
        );
        var open2 = Use(
            Guid.NewGuid(),
            ownerA,
            fermArchived.Id,
            s2.Id,
            s2.BrewPlanId,
            "Fermenter",
            baseTime,
            null
        );
        var openKettle = Use(
            Guid.NewGuid(),
            ownerA,
            kettleActive.Id,
            s3.Id,
            s3.BrewPlanId,
            "Kettle",
            baseTime.AddHours(2),
            null
        );
        var closed = Use(
            Guid.NewGuid(),
            ownerA,
            fermActive.Id,
            s1.Id,
            s1.BrewPlanId,
            "Fermenter",
            baseTime.AddHours(-3),
            baseTime.AddHours(-1)
        );
        var foreignOpen = Use(
            Guid.NewGuid(),
            ownerB,
            foreignFerm.Id,
            sB.Id,
            sB.BrewPlanId,
            "Fermenter",
            baseTime,
            null
        );

        uow.RegisterTable([fermActive, kettleActive, fermArchived, foreignFerm]);
        uow.RegisterTable([s1, s2, s3, sB]);
        uow.RegisterTable([open1, open2, openKettle, closed, foreignOpen]);

        var repo = new EquipmentOccupancyRepository(uow);

        var allOpen = await repo.ListOccupancyAsync(
            ownerA,
            new EquipmentOccupancyQuery(IncludeArchivedEquipment: true)
        );
        Assert.True(allOpen.IsSuccess);
        Assert.Equal(3, allOpen.Value!.TotalRows);
        Assert.False(allOpen.Value.HasMore);
        Assert.Equal(
            new[] { open2.Id, open1.Id, openKettle.Id },
            allOpen.Value.Items.Select(x => x.EquipmentUseId).ToArray()
        );

        var paged = await repo.ListOccupancyAsync(
            ownerA,
            new EquipmentOccupancyQuery(IncludeArchivedEquipment: true, Offset: 1, Limit: 1)
        );
        Assert.True(paged.IsSuccess);
        Assert.Equal(3, paged.Value!.TotalRows);
        Assert.True(paged.Value.HasMore);
        Assert.Equal(open1.Id, Assert.Single(paged.Value.Items).EquipmentUseId);

        var beyondEnd = await repo.ListOccupancyAsync(
            ownerA,
            new EquipmentOccupancyQuery(IncludeArchivedEquipment: true, Offset: 10, Limit: 5)
        );
        Assert.True(beyondEnd.IsSuccess);
        Assert.Equal(3, beyondEnd.Value!.TotalRows);
        Assert.False(beyondEnd.Value.HasMore);
        Assert.Empty(beyondEnd.Value.Items);

        var byKind = await repo.ListOccupancyAsync(
            ownerA,
            new EquipmentOccupancyQuery(Kind: "Kettle")
        );
        Assert.Equal(openKettle.Id, Assert.Single(byKind.Value!.Items).EquipmentUseId);

        var byEquipment = await repo.ListOccupancyAsync(
            ownerA,
            new EquipmentOccupancyQuery(EquipmentId: fermActive.Id)
        );
        Assert.Equal(open1.Id, Assert.Single(byEquipment.Value!.Items).EquipmentUseId);

        var activeOnly = await repo.ListOccupancyAsync(
            ownerA,
            new EquipmentOccupancyQuery(Kind: "Fermenter", IncludeArchivedEquipment: false)
        );
        Assert.Equal(open1.Id, Assert.Single(activeOnly.Value!.Items).EquipmentUseId);
    }

    [Fact]
    public async Task Matching_repository_projects_active_equipment_active_powers_open_occupancies_and_excludes_maintenance()
    {
        var uow = new RepositoryTestUnitOfWork();
        var kettle = Equipment(Guid.NewGuid(), ownerA, "Kettle", "Kettle 35", "Serviceable");
        var fermenter = Equipment(Guid.NewGuid(), ownerA, "Fermenter", "Ferm 30", "Unknown");
        var faultyKettle = Equipment(Guid.NewGuid(), ownerA, "Kettle", "Broken Kettle", "Faulty");
        var maintKettle = Equipment(
            Guid.NewGuid(),
            ownerA,
            "Kettle",
            "Maint Kettle",
            "Maintenance"
        );
        var archivedKettle = Equipment(
            Guid.NewGuid(),
            ownerA,
            "Kettle",
            "Old Kettle",
            "Serviceable",
            archivedAt: baseTime
        );
        var foreignKettle = Equipment(
            Guid.NewGuid(),
            ownerB,
            "Kettle",
            "Foreign Kettle",
            "Serviceable"
        );

        var pActive = new EquipmentPowerRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerA,
            EquipmentId = kettle.Id,
            Watts = 1800,
            CreatedAt = baseTime,
            UpdatedAt = baseTime,
            ConcurrencyVersion = 1L,
        };
        var pArchived = new EquipmentPowerRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerA,
            EquipmentId = kettle.Id,
            Watts = 2500,
            CreatedAt = baseTime,
            UpdatedAt = baseTime,
            ConcurrencyVersion = 1L,
            ArchivedAt = baseTime,
        };
        kettle.EquipmentPowerItems = [pActive, pArchived];

        var session = Session(Guid.NewGuid(), ownerA, "Pilsner", "Brewing");
        var openUse = Use(
            Guid.NewGuid(),
            ownerA,
            kettle.Id,
            session.Id,
            session.BrewPlanId,
            "Kettle",
            baseTime,
            null
        );

        uow.RegisterTable([
            kettle,
            fermenter,
            faultyKettle,
            maintKettle,
            archivedKettle,
            foreignKettle,
        ]);
        uow.RegisterTable([pActive, pArchived]);
        uow.RegisterTable([session]);
        uow.RegisterTable([openUse]);

        var repo = new EquipmentMatchingRepository(uow);

        var allKinds = await repo.GetCandidatesAsync(
            ownerA,
            kind: null,
            includeUnserviceable: true
        );
        Assert.Equal(4, allKinds.Count);

        var onlyServiceableKettles = await repo.GetCandidatesAsync(
            ownerA,
            "Kettle",
            includeUnserviceable: false
        );
        var candidate = Assert.Single(onlyServiceableKettles);
        Assert.Equal(kettle.Id, candidate.Equipment.EquipmentId);
        var p = Assert.Single(candidate.Powers);
        Assert.Equal(1800, p.Watts);
        var occ = Assert.Single(candidate.ActiveOccupancies);
        Assert.Equal(openUse.Id, occ.EquipmentUseId);

        // Empty equipment short-circuit
        var noneForOtherKind = await repo.GetCandidatesAsync(
            ownerA,
            "Chiller",
            includeUnserviceable: true
        );
        Assert.Empty(noneForOtherKind);
    }

    [Fact]
    public void EfCore_npgsql_query_translation_succeeds_for_occupancy_and_matching_queries()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=unused;Password=synthetic")
            .Options;
        using var dbContext = new BrewBotDbContext(options);

        var occupancySql = (
            from use in dbContext.Set<BrewEquipmentUseRow>().AsNoTracking()
            join equipment in dbContext.Set<EquipmentRow>().AsNoTracking()
                on use.EquipmentId equals equipment.Id
            join session in dbContext.Set<BrewSessionRow>().AsNoTracking()
                on use.BrewSessionId equals session.Id
            where
                use.UserId == ownerA
                && equipment.UserId == ownerA
                && session.UserId == ownerA
                && use.EndedAt == null
            orderby use.StartedAt, use.Id
            select new
            {
                use.Id,
                equipment.Name,
                session.Status,
            }
        ).ToQueryString();

        Assert.Contains("brew_equipment_use", occupancySql, StringComparison.Ordinal);
        Assert.Contains("user_id", occupancySql, StringComparison.Ordinal);

        var matchingSql = dbContext
            .Set<EquipmentRow>()
            .AsNoTracking()
            .Where(row => row.UserId == ownerA && row.ArchivedAt == null)
            .OrderBy(row => row.Name)
            .ThenBy(row => row.Id)
            .Select(row => new
            {
                row.Id,
                row.Name,
                Powers = row
                    .EquipmentPowerItems.Where(p => p.UserId == ownerA && p.ArchivedAt == null)
                    .OrderBy(p => p.Watts)
                    .ThenBy(p => p.Id)
                    .Select(p => new { p.Id, p.Watts })
                    .ToList(),
            })
            .ToQueryString();

        Assert.Contains("equipment_power", matchingSql, StringComparison.Ordinal);
        Assert.Contains("user_id", matchingSql, StringComparison.Ordinal);
    }

    private static EquipmentRow Equipment(
        Guid id,
        Guid userId,
        string kind,
        string name,
        string status,
        DateTimeOffset? archivedAt = null
    ) =>
        new()
        {
            Id = id,
            UserId = userId,
            Kind = kind,
            Name = name,
            OperationalStatus = status,
            CreatedAt = baseTime,
            UpdatedAt = baseTime,
            ConcurrencyVersion = 1L,
            ArchivedAt = archivedAt,
        };

    private static BrewSessionRow Session(Guid id, Guid userId, string name, string status) =>
        new()
        {
            Id = id,
            UserId = userId,
            BrewPlanId = Guid.NewGuid(),
            PlanRevisionId = Guid.NewGuid(),
            Name = name,
            Status = status,
            StartedAt = baseTime,
            CreatedAt = baseTime,
            UpdatedAt = baseTime,
            ConcurrencyVersion = 1L,
        };

    private static BrewEquipmentUseRow Use(
        Guid id,
        Guid userId,
        Guid equipmentId,
        Guid sessionId,
        Guid planId,
        string role,
        DateTimeOffset startedAt,
        DateTimeOffset? endedAt
    ) =>
        new()
        {
            Id = id,
            UserId = userId,
            EquipmentId = equipmentId,
            BrewSessionId = sessionId,
            BrewPlanId = planId,
            PlanRevisionId = Guid.NewGuid(),
            Role = role,
            NameSnapshot = role,
            StartedAt = startedAt,
            EndedAt = endedAt,
            EndEventId = endedAt.HasValue ? Guid.NewGuid() : null,
            CreatedAt = startedAt,
            UpdatedAt = startedAt,
            ConcurrencyVersion = 1L,
        };
}
