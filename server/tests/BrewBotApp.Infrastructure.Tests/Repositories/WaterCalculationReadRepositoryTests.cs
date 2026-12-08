using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class WaterCalculationReadRepositoryTests
{
    private static readonly Guid ownerA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid planId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid equipmentId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb1");

    [Fact]
    public async Task Boundary_guards_reject_null_uow_cancelled_and_empty_ids()
    {
        Assert.Throws<ArgumentNullException>(() => new WaterCalculationReadRepository(null!));

        var uow = new RepositoryTestUnitOfWork();
        var repo = new WaterCalculationReadRepository(uow);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.GetPlanWaterVolumeContextAsync(ownerA, planId, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.GetEquipmentVolumeContextAsync(ownerA, equipmentId, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.GetPlanMashPhContextAsync(ownerA, planId, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.ListWaterSaltInventoryPackagesAsync(ownerA, null, null, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            repo.ListActiveSaltReservationsAsync(ownerA, [], [], null, cts.Token)
        );

        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.GetPlanWaterVolumeContextAsync(Guid.Empty, planId)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.GetPlanWaterVolumeContextAsync(ownerA, Guid.Empty)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.GetEquipmentVolumeContextAsync(ownerA, Guid.Empty)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repo.GetPlanMashPhContextAsync(ownerA, Guid.Empty)
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repo.ListActiveSaltReservationsAsync(ownerA, null!, [], null)
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repo.ListActiveSaltReservationsAsync(ownerA, [], null!, null)
        );

        var emptyReservations = await repo.ListActiveSaltReservationsAsync(ownerA, [], [], null);
        Assert.Empty(emptyReservations);
    }

    [Fact]
    public void EfCore_npgsql_translates_calculation_queries_without_restricted_tables()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=unused;Password=synthetic")
            .Options;
        using var dbContext = new BrewBotDbContext(options);

        var planSql = WaterCalculationReadRepository
            .BuildPlanHeaderQueryable(dbContext, ownerA, planId)
            .ToQueryString();
        Assert.Contains("brew_plan", planSql, StringComparison.Ordinal);
        Assert.Contains("brew_plan_revision", planSql, StringComparison.Ordinal);

        var equipSql = WaterCalculationReadRepository
            .BuildEquipmentVolumeQueryable(dbContext, ownerA, equipmentId)
            .ToQueryString();
        Assert.Contains("equipment", equipSql, StringComparison.Ordinal);

        var pkgSql = WaterCalculationReadRepository
            .BuildSaltPackagesQueryable(dbContext, ownerA, [Guid.NewGuid()], [Guid.NewGuid()])
            .ToQueryString();
        Assert.Contains("inventory_item", pkgSql, StringComparison.Ordinal);
        Assert.Contains("canonical_ingredient", pkgSql, StringComparison.Ordinal);
        Assert.DoesNotContain("user_settings", pkgSql, StringComparison.Ordinal);
        Assert.DoesNotContain("ingredient_reference", pkgSql, StringComparison.Ordinal);
        Assert.DoesNotContain("ingredient_tag", pkgSql, StringComparison.Ordinal);

        var resSql = WaterCalculationReadRepository
            .BuildActiveSaltReservationsQueryable(
                dbContext,
                ownerA,
                [Guid.NewGuid()],
                [Guid.NewGuid()],
                planId
            )
            .ToQueryString();
        Assert.Contains("inventory_reservation", resSql, StringComparison.Ordinal);

        var revId = Guid.NewGuid();
        var planEquipSql = WaterCalculationReadRepository
            .BuildPlanEquipmentQueryable(dbContext, ownerA, revId)
            .ToQueryString();
        Assert.Contains("brew_plan_equipment", planEquipSql, StringComparison.Ordinal);

        var boilStepsSql = WaterCalculationReadRepository
            .BuildPlanBoilStepsQueryable(dbContext, ownerA, revId)
            .ToQueryString();
        Assert.Contains("brew_plan_step", boilStepsSql, StringComparison.Ordinal);
        Assert.Contains("brew_plan_ingredient", boilStepsSql, StringComparison.Ordinal);

        var grainsSql = WaterCalculationReadRepository
            .BuildPlanGrainsQueryable(dbContext, ownerA, revId, maltsOnly: false)
            .ToQueryString();
        Assert.Contains("brew_plan_ingredient", grainsSql, StringComparison.Ordinal);

        var mashWaterSql = WaterCalculationReadRepository
            .BuildPlanMashWaterQueryable(dbContext, ownerA, revId)
            .ToQueryString();
        Assert.Contains("brew_plan_water", mashWaterSql, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetPlanWaterVolumeContextAsync_resolves_top_level_boil_steps_without_including_mash_or_child_steps()
    {
        var revId = Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc1");
        var uow = new RepositoryTestUnitOfWork();
        uow.RegisterTable([
            new BrewPlanRow
            {
                Id = planId,
                UserId = ownerA,
                CurrentRevisionId = revId,
                SourceRecipeVersionId = Guid.NewGuid(),
                SourceRecipeName = "Pils",
                Name = "Pils Plan",
                Status = "Draft",
                SchedulePrecision = "Unscheduled",
            },
        ]);
        uow.RegisterTable([
            new BrewPlanRevisionRow
            {
                Id = revId,
                UserId = ownerA,
                BrewPlanId = planId,
                SourceRecipeVersionId = Guid.NewGuid(),
                RevisionNumber = 1,
                NameSnapshot = "Pils",
                TargetVolumeMl = 20000m,
                TargetVolumeBasis = "IntoFermenter",
                OperationId = Guid.NewGuid(),
            },
        ]);
        uow.RegisterTable<BrewPlanEquipmentRow>([]);
        uow.RegisterTable<BrewPlanIngredientRow>([]);

        var boilParentId = Guid.NewGuid();
        uow.RegisterTable([
            new BrewPlanStepRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerA,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                SourceRecipeVersionId = Guid.NewGuid(),
                Kind = "Timed",
                Position = 1,
                Name = "Mash Rest",
                DurationSeconds = 3600,
            },
            new BrewPlanStepRow
            {
                Id = boilParentId,
                UserId = ownerA,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                SourceRecipeVersionId = Guid.NewGuid(),
                Kind = "Timed",
                Position = 2,
                Name = "Main Boil",
                DurationSeconds = 3600,
            },
            new BrewPlanStepRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerA,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                SourceRecipeVersionId = Guid.NewGuid(),
                ParentStepId = boilParentId,
                Kind = "Action",
                Position = 3,
                Name = "Boil Hop Addition",
                DurationSeconds = 900,
            },
            new BrewPlanStepRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerA,
                BrewPlanId = planId,
                PlanRevisionId = revId,
                SourceRecipeVersionId = Guid.NewGuid(),
                Kind = "Fermentation",
                Position = 4,
                Name = "Primary Fermentation (after boil)",
                DurationSeconds = 604800,
            },
        ]);

        var repo = new WaterCalculationReadRepository(uow);
        var context = await repo.GetPlanWaterVolumeContextAsync(ownerA, planId);
        Assert.NotNull(context);
        Assert.Equal(TimeSpan.FromMinutes(60), context!.BoilDuration);
    }
}
