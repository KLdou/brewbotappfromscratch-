using BrewBotApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace BrewBotApp.Infrastructure.Tests.Mapping;

public sealed class SessionReminderStepsMappingTests
{
    private const string expectedNotificationKindCheckSql =
        "kind IN ('StepDue', 'MashPh', 'PlanOverdue', 'Custom', 'WaterSalts', 'BoilGravity', 'FinalWortGravity', 'IodineTest')";

    private const string expectedCheckpointTargetCheckSql =
        "(kind <> 'WaterSalts' OR (brew_session_id IS NOT NULL AND step_id IS NULL)) AND (kind NOT IN ('BoilGravity', 'FinalWortGravity', 'IodineTest') OR step_id IS NOT NULL)";

    [Fact]
    public void Brew_session_maps_nullable_checkpoint_step_ids_with_composite_fks_distinct_navigations_and_preserves_boil_step()
    {
        var model = BuildDesignModel();
        var session = Assert.Single(
            model.GetEntityTypes(),
            entity => entity.GetTableName() == "brew_session"
        );
        var step = Assert.Single(
            model.GetEntityTypes(),
            entity => entity.GetTableName() == "brew_session_step"
        );
        var sessionStore = StoreObjectIdentifier.Table("brew_session", "brew");
        var stepStore = StoreObjectIdentifier.Table("brew_session_step", "brew");

        Assert.DoesNotContain(session.GetProperties(), property => property.IsShadowProperty());
        Assert.DoesNotContain(step.GetProperties(), property => property.IsShadowProperty());

        var expectedPointers = new (
            string ColumnName,
            int ColumnOrder,
            string ForeignKeyName,
            string DependentNavigation,
            string PrincipalNavigation
        )[]
        {
            (
                "boil_step_id",
                17,
                "fk_brew_session_user_id_id_boil_step_id",
                "BrewSessionStepByUserIdIdBoilStepId",
                "BrewSessionByUserIdIdBoilStepIdItems"
            ),
            (
                "mash_in_step_id",
                18,
                "fk_brew_session_user_id_id_mash_in_step_id",
                "BrewSessionStepByUserIdIdMashInStepId",
                "BrewSessionByUserIdIdMashInStepIdItems"
            ),
            (
                "mash_out_step_id",
                19,
                "fk_brew_session_user_id_id_mash_out_step_id",
                "BrewSessionStepByUserIdIdMashOutStepId",
                "BrewSessionByUserIdIdMashOutStepIdItems"
            ),
            (
                "gravity_check_step_id",
                20,
                "fk_brew_session_user_id_id_gravity_check_step_id",
                "BrewSessionStepByUserIdIdGravityCheckStepId",
                "BrewSessionByUserIdIdGravityCheckStepIdItems"
            ),
        };

        var seenDependentNavs = new HashSet<string>(StringComparer.Ordinal);
        var seenPrincipalNavs = new HashSet<string>(StringComparer.Ordinal);

        foreach (var (columnName, columnOrder, fkName, depNav, prinNav) in expectedPointers)
        {
            var property = Assert.Single(
                session.GetProperties(),
                candidate => candidate.GetColumnName(sessionStore) == columnName
            );
            Assert.True(property.IsNullable);
            Assert.Equal("uuid", property.GetColumnType());
            Assert.Null(property.GetDefaultValueSql());
            Assert.Equal(columnOrder, property.GetColumnOrder(sessionStore));

            var foreignKey = Assert.Single(
                session.GetForeignKeys(),
                fk => fk.GetConstraintName() == fkName
            );
            Assert.Same(step, foreignKey.PrincipalEntityType);
            Assert.Equal(
                new[] { "user_id", "id", columnName },
                foreignKey.Properties.Select(p => p.GetColumnName(sessionStore)!).ToArray()
            );
            Assert.Equal(
                new[] { "user_id", "brew_session_id", "id" },
                foreignKey
                    .PrincipalKey.Properties.Select(p => p.GetColumnName(stepStore)!)
                    .ToArray()
            );
            Assert.Equal(
                "uq_brew_session_step_anchor_user_id_brew_session_id_id",
                foreignKey.PrincipalKey.GetName()
            );
            Assert.False(foreignKey.IsRequired);
            Assert.False(foreignKey.IsUnique);
            Assert.Equal(DeleteBehavior.Restrict, foreignKey.DeleteBehavior);
            Assert.Equal(depNav, foreignKey.DependentToPrincipal?.Name);
            Assert.Equal(prinNav, foreignKey.PrincipalToDependent?.Name);
            Assert.True(seenDependentNavs.Add(depNav));
            Assert.True(seenPrincipalNavs.Add(prinNav));

            Assert.DoesNotContain(
                session.GetIndexes(),
                index => index.GetDatabaseName() == $"ix_brew_session_ref_user_id_id_{columnName}"
            );
        }

        Assert.Contains(
            session.GetCheckConstraints(),
            constraint => constraint.Name == "ck_brew_session_terminal_times"
        );
    }

    [Fact]
    public void Notification_maps_extended_kind_check_and_checkpoint_target_check_preserving_existing_checks()
    {
        var model = BuildDesignModel();
        var notification = Assert.Single(
            model.GetEntityTypes(),
            entity => entity.GetTableName() == "notification"
        );

        var kindCheck = Assert.Single(
            notification.GetCheckConstraints(),
            constraint => constraint.Name == "ck_notification_value_kind"
        );
        Assert.Equal(expectedNotificationKindCheckSql, kindCheck.Sql);

        var targetCheck = Assert.Single(
            notification.GetCheckConstraints(),
            constraint => constraint.Name == "ck_notification_checkpoint_target"
        );
        Assert.Equal(expectedCheckpointTargetCheckSql, targetCheck.Sql);

        Assert.Contains(
            notification.GetCheckConstraints(),
            constraint =>
                constraint.Name == "ck_notification_mash_ph_delay"
                && constraint.Sql
                    == "kind <> 'MashPh' OR (basis_actual_start_at IS NOT NULL AND step_id IS NOT NULL AND delay_seconds IS NOT NULL AND delay_seconds BETWEEN 600 AND 1200)"
        );
        Assert.Contains(
            notification.GetCheckConstraints(),
            constraint =>
                constraint.Name == "ck_notification_step_session"
                && constraint.Sql == "step_id IS NULL OR brew_session_id IS NOT NULL"
        );
        Assert.Contains(
            notification.GetCheckConstraints(),
            constraint =>
                constraint.Name == "ck_notification_session_plan"
                && constraint.Sql == "brew_session_id IS NULL OR brew_plan_id IS NOT NULL"
        );
    }

    private static IModel BuildDesignModel()
    {
        using var context = new BrewBotDbContext(
            new DbContextOptionsBuilder<BrewBotDbContext>()
                .UseNpgsql("Host=localhost;Database=model_only;Username=unused;Password=unused")
                .Options
        );
        return context.GetService<IDesignTimeModel>().Model;
    }
}
