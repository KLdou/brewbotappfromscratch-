using BrewBotApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace BrewBotApp.Infrastructure.Tests.Mapping;

public sealed class ActualResultInputMappingTests
{
    private const string expectedRoleCheckSql =
        "role IN ('OG', 'FG', 'PreBoilGravity', 'PreBoilVolume', 'PostBoilVolume', 'IntoFermenterVolume', 'PackagedVolume')";

    private const string expectedBoilSnapshotCheckSql =
        "(boil_step_id IS NULL AND boil_step_version IS NULL AND boil_step_status IS NULL AND boil_started_at IS NULL AND boil_ended_at IS NULL) OR (scope = 'ActualResult' AND brew_session_id IS NOT NULL AND boil_step_id IS NOT NULL AND boil_step_version IS NOT NULL AND boil_step_status IS NOT NULL AND (boil_started_at IS NULL OR boil_ended_at IS NULL OR boil_started_at <= boil_ended_at))";

    [Fact]
    public void Brew_measurement_selection_role_check_allows_PreBoilGravity_and_preserves_first_release_roles()
    {
        var model = BuildDesignModel();
        var selection = Assert.Single(
            model.GetEntityTypes(),
            entity => entity.GetTableName() == "brew_measurement_selection"
        );
        var roleCheck = Assert.Single(
            selection.GetCheckConstraints(),
            constraint => constraint.Name == "ck_brew_measurement_selection_value_role"
        );

        Assert.Equal(expectedRoleCheckSql, roleCheck.Sql);
        Assert.Contains(
            selection.GetCheckConstraints(),
            constraint =>
                constraint.Name == "ck_brew_measurement_selection_value_concurrency_version"
                && constraint.Sql == "concurrency_version >= 1"
        );
    }

    [Fact]
    public void Calculation_measurement_input_maps_nullable_role_check_and_role_uniqueness_preserving_revision_uniqueness()
    {
        var model = BuildDesignModel();
        var input = Assert.Single(
            model.GetEntityTypes(),
            entity => entity.GetTableName() == "calculation_measurement_input"
        );
        var store = StoreObjectIdentifier.Table("calculation_measurement_input", "brew");

        var roleProperty = Assert.Single(
            input.GetProperties(),
            property => property.GetColumnName(store) == "role"
        );
        Assert.True(roleProperty.IsNullable);
        Assert.Equal("character varying(40)", roleProperty.GetColumnType());
        Assert.Null(roleProperty.GetDefaultValueSql());
        Assert.Equal(7, roleProperty.GetColumnOrder(store));
        Assert.DoesNotContain(input.GetKeys(), key => key.Properties.Contains(roleProperty));

        var roleCheck = Assert.Single(
            input.GetCheckConstraints(),
            constraint => constraint.Name == "ck_calculation_measurement_input_value_role"
        );
        Assert.Equal(expectedRoleCheckSql, roleCheck.Sql);

        var roleUniqueIndex = Assert.Single(
            input.GetIndexes(),
            index => index.GetDatabaseName() == "uq_calculation_measurement_input_role"
        );
        Assert.True(roleUniqueIndex.IsUnique);
        Assert.Null(roleUniqueIndex.GetFilter());
        Assert.Equal(
            new[] { "user_id", "calculation_id", "role" },
            roleUniqueIndex.Properties.Select(property => property.GetColumnName(store)!).ToArray()
        );

        var revisionUniqueIndex = Assert.Single(
            input.GetIndexes(),
            index => index.GetDatabaseName() == "uq_calculation_measurement_input_input"
        );
        Assert.True(revisionUniqueIndex.IsUnique);
        Assert.Equal(
            new[] { "user_id", "calculation_id", "measurement_revision_id" },
            revisionUniqueIndex
                .Properties.Select(property => property.GetColumnName(store)!)
                .ToArray()
        );
    }

    [Fact]
    public void Brew_session_maps_nullable_boil_step_id_with_full_composite_fk_and_bidirectional_navigation()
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

        var boilStepProperty = Assert.Single(
            session.GetProperties(),
            property => property.GetColumnName(sessionStore) == "boil_step_id"
        );
        Assert.True(boilStepProperty.IsNullable);
        Assert.Equal("uuid", boilStepProperty.GetColumnType());
        Assert.Null(boilStepProperty.GetDefaultValueSql());
        Assert.Equal(17, boilStepProperty.GetColumnOrder(sessionStore));

        var foreignKey = Assert.Single(
            session.GetForeignKeys(),
            fk => fk.GetConstraintName() == "fk_brew_session_user_id_id_boil_step_id"
        );
        Assert.Same(step, foreignKey.PrincipalEntityType);
        Assert.Equal(
            new[] { "user_id", "id", "boil_step_id" },
            foreignKey
                .Properties.Select(property => property.GetColumnName(sessionStore)!)
                .ToArray()
        );
        Assert.Equal(
            new[] { "user_id", "brew_session_id", "id" },
            foreignKey
                .PrincipalKey.Properties.Select(property => property.GetColumnName(stepStore)!)
                .ToArray()
        );
        Assert.Equal(
            "uq_brew_session_step_anchor_user_id_brew_session_id_id",
            foreignKey.PrincipalKey.GetName()
        );
        Assert.False(foreignKey.IsRequired);
        Assert.False(foreignKey.IsUnique);
        Assert.Equal(DeleteBehavior.Restrict, foreignKey.DeleteBehavior);
        Assert.Equal("BrewSessionStepByUserIdIdBoilStepId", foreignKey.DependentToPrincipal?.Name);
        Assert.Equal("BrewSessionByUserIdIdBoilStepIdItems", foreignKey.PrincipalToDependent?.Name);

        Assert.DoesNotContain(
            session.GetIndexes(),
            index => index.GetDatabaseName() == "ix_brew_session_ref_user_id_id_boil_step_id"
        );
        Assert.Contains(
            session.GetCheckConstraints(),
            constraint => constraint.Name == "ck_brew_session_terminal_times"
        );
    }

    [Fact]
    public void Brew_calculation_maps_boil_step_snapshot_columns_checks_full_fk_navigation_and_indexes()
    {
        var model = BuildDesignModel();
        var calculation = Assert.Single(
            model.GetEntityTypes(),
            entity => entity.GetTableName() == "brew_calculation"
        );
        var step = Assert.Single(
            model.GetEntityTypes(),
            entity => entity.GetTableName() == "brew_session_step"
        );
        var calcStore = StoreObjectIdentifier.Table("brew_calculation", "brew");
        var stepStore = StoreObjectIdentifier.Table("brew_session_step", "brew");

        var expectedColumns = new (string Name, string StoreType, int Order)[]
        {
            ("boil_step_id", "uuid", 29),
            ("boil_step_version", "bigint", 30),
            ("boil_step_status", "character varying(40)", 31),
            ("boil_started_at", "timestamp with time zone", 32),
            ("boil_ended_at", "timestamp with time zone", 33),
        };

        foreach (var (name, storeType, order) in expectedColumns)
        {
            var property = Assert.Single(
                calculation.GetProperties(),
                candidate => candidate.GetColumnName(calcStore) == name
            );
            Assert.True(property.IsNullable);
            Assert.Equal(storeType, property.GetColumnType());
            Assert.Null(property.GetDefaultValueSql());
            Assert.Equal(order, property.GetColumnOrder(calcStore));
        }

        Assert.Contains(
            calculation.GetCheckConstraints(),
            constraint =>
                constraint.Name == "ck_brew_calculation_value_boil_step_version"
                && constraint.Sql == "boil_step_version >= 1"
        );
        Assert.Contains(
            calculation.GetCheckConstraints(),
            constraint =>
                constraint.Name == "ck_brew_calculation_value_boil_step_status"
                && constraint.Sql
                    == "boil_step_status IN ('Pending', 'Active', 'Completed', 'Skipped', 'Cancelled')"
        );
        Assert.Contains(
            calculation.GetCheckConstraints(),
            constraint =>
                constraint.Name == "ck_brew_calculation_boil_step_snapshot"
                && constraint.Sql == expectedBoilSnapshotCheckSql
        );
        Assert.Contains(
            calculation.GetCheckConstraints(),
            constraint => constraint.Name == "ck_brew_calculation_scope"
        );
        Assert.Contains(
            calculation.GetCheckConstraints(),
            constraint => constraint.Name == "ck_brew_calculation_effective_efficiency"
        );

        var foreignKey = Assert.Single(
            calculation.GetForeignKeys(),
            fk =>
                fk.GetConstraintName() == "fk_brew_calculation_user_id_brew_session_id_boil_step_id"
        );
        Assert.Same(step, foreignKey.PrincipalEntityType);
        Assert.Equal(
            new[] { "user_id", "brew_session_id", "boil_step_id" },
            foreignKey.Properties.Select(property => property.GetColumnName(calcStore)!).ToArray()
        );
        Assert.Equal(
            new[] { "user_id", "brew_session_id", "id" },
            foreignKey
                .PrincipalKey.Properties.Select(property => property.GetColumnName(stepStore)!)
                .ToArray()
        );
        Assert.Equal(
            "uq_brew_session_step_anchor_user_id_brew_session_id_id",
            foreignKey.PrincipalKey.GetName()
        );
        Assert.False(foreignKey.IsRequired);
        Assert.False(foreignKey.IsUnique);
        Assert.Equal(DeleteBehavior.Restrict, foreignKey.DeleteBehavior);
        Assert.Equal("BrewSessionStep", foreignKey.DependentToPrincipal?.Name);
        Assert.Equal("BrewCalculationItems", foreignKey.PrincipalToDependent?.Name);

        var refIndex = Assert.Single(
            calculation.GetIndexes(),
            index =>
                index.GetDatabaseName()
                == "ix_brew_calculation_ref_user_id_brew_session_id_boil_step_id"
        );
        Assert.False(refIndex.IsUnique);
        Assert.Equal(
            new[] { "user_id", "brew_session_id", "boil_step_id" },
            refIndex.Properties.Select(property => property.GetColumnName(calcStore)!).ToArray()
        );

        var historyIndex = Assert.Single(
            calculation.GetIndexes(),
            index => index.GetDatabaseName() == "ix_brew_calculation_history"
        );
        Assert.False(historyIndex.IsUnique);
        Assert.Null(historyIndex.GetFilter());
        Assert.Equal(
            new[] { "user_id", "brew_session_id", "scope", "created_at", "id" },
            historyIndex.Properties.Select(property => property.GetColumnName(calcStore)!).ToArray()
        );
        Assert.Equal([false, false, false, true, true], historyIndex.IsDescending);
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
