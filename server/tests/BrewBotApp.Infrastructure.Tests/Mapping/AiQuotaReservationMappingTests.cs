using BrewBotApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace BrewBotApp.Infrastructure.Tests.Mapping;

public sealed class AiQuotaReservationMappingTests
{
    private const string expectedIdCheckSql = "id <> '00000000-0000-0000-0000-000000000000'::uuid";

    private const string expectedUserIdCheckSql =
        "user_id <> '00000000-0000-0000-0000-000000000000'::uuid";

    private const string expectedCorrelationIdCheckSql =
        "correlation_id <> '00000000-0000-0000-0000-000000000000'::uuid";

    private const string expectedResourceCheckSql = "resource IN ('Tokens', 'AudioSeconds')";

    private const string expectedReservedUnitsCheckSql = "reserved_units > 0";

    private const string expectedChargedUnitsCheckSql =
        "charged_units IS NULL OR charged_units >= 0";

    private const string expectedConcurrencyVersionCheckSql = "concurrency_version >= 1";

    private const string expectedTimestampsCheckSql = "updated_at >= created_at";

    [Fact]
    public void Ai_quota_reservation_maps_exact_owned_mutable_columns_keys_checks_fk_and_usage_day_index()
    {
        var model = BuildDesignModel();
        var reservation = Assert.Single(
            model.GetEntityTypes(),
            entity =>
                entity.GetSchema() == "brew" && entity.GetTableName() == "ai_quota_reservation"
        );
        var store = StoreObjectIdentifier.Table("ai_quota_reservation", "brew");

        Assert.DoesNotContain(reservation.GetProperties(), property => property.IsShadowProperty());

        var expectedColumns = new (
            string ColumnName,
            int Order,
            string StoreType,
            bool Nullable,
            string? DefaultSql,
            bool IsConcurrencyToken
        )[]
        {
            ("id", 0, "uuid", false, null, false),
            ("user_id", 1, "uuid", false, null, false),
            ("correlation_id", 2, "uuid", false, null, false),
            ("usage_day", 3, "date", false, null, false),
            ("resource", 4, "character varying(40)", false, null, false),
            ("reserved_units", 5, "integer", false, null, false),
            ("charged_units", 6, "bigint", true, null, false),
            ("created_at", 7, "timestamp with time zone", false, "CURRENT_TIMESTAMP", false),
            ("updated_at", 8, "timestamp with time zone", false, "CURRENT_TIMESTAMP", false),
            ("concurrency_version", 9, "bigint", false, "1", true),
        };

        Assert.Equal(expectedColumns.Length, reservation.GetProperties().Count());
        foreach (var expected in expectedColumns)
        {
            var property = Assert.Single(
                reservation.GetProperties(),
                candidate => candidate.GetColumnName(store) == expected.ColumnName
            );
            Assert.Equal(expected.Order, property.GetColumnOrder(store));
            Assert.Equal(expected.StoreType, property.GetColumnType(), ignoreCase: true);
            Assert.Equal(expected.Nullable, property.IsNullable);
            Assert.Equal(expected.DefaultSql, property.GetDefaultValueSql());
            Assert.Equal(expected.IsConcurrencyToken, property.IsConcurrencyToken);
        }

        var pk = reservation.FindPrimaryKey();
        Assert.NotNull(pk);
        Assert.Equal("pk_ai_quota_reservation", pk.GetName());
        Assert.Equal(["id"], pk.Properties.Select(property => property.GetColumnName(store)));

        var checks = reservation
            .GetCheckConstraints()
            .ToDictionary(constraint => constraint.Name!, constraint => constraint.Sql!);
        Assert.Equal(8, checks.Count);
        Assert.Equal(expectedIdCheckSql, checks["ck_ai_quota_reservation_value_id"]);
        Assert.Equal(expectedUserIdCheckSql, checks["ck_ai_quota_reservation_value_user_id"]);
        Assert.Equal(
            expectedCorrelationIdCheckSql,
            checks["ck_ai_quota_reservation_value_correlation_id"]
        );
        Assert.Equal(expectedResourceCheckSql, checks["ck_ai_quota_reservation_value_resource"]);
        Assert.Equal(
            expectedReservedUnitsCheckSql,
            checks["ck_ai_quota_reservation_value_reserved_units"]
        );
        Assert.Equal(
            expectedChargedUnitsCheckSql,
            checks["ck_ai_quota_reservation_value_charged_units"]
        );
        Assert.Equal(
            expectedConcurrencyVersionCheckSql,
            checks["ck_ai_quota_reservation_value_concurrency_version"]
        );
        Assert.Equal(expectedTimestampsCheckSql, checks["ck_ai_quota_reservation_timestamps"]);

        var indexes = reservation
            .GetIndexes()
            .ToDictionary(index => index.GetDatabaseName()!, index => index);
        Assert.Equal(2, indexes.Count);

        var ownerUnique = indexes["uq_ai_quota_reservation_owner"];
        Assert.True(ownerUnique.IsUnique);
        Assert.Null(ownerUnique.GetFilter());
        Assert.Equal(
            ["user_id", "id"],
            ownerUnique.Properties.Select(property => property.GetColumnName(store))
        );

        var usageDayIndex = indexes["ix_ai_quota_reservation_usage_day"];
        Assert.False(usageDayIndex.IsUnique);
        Assert.Null(usageDayIndex.GetFilter());
        Assert.Equal(
            ["user_id", "usage_day", "resource"],
            usageDayIndex.Properties.Select(property => property.GetColumnName(store))
        );

        var fks = reservation
            .GetForeignKeys()
            .ToDictionary(fk => fk.GetConstraintName()!, fk => fk);
        var ownerFk = Assert.Single(fks).Value;
        Assert.Equal("fk_ai_quota_reservation_user_id", ownerFk.GetConstraintName());
        Assert.Equal("app_user", ownerFk.PrincipalEntityType.GetTableName());
        Assert.Equal(DeleteBehavior.Restrict, ownerFk.DeleteBehavior);
        Assert.True(ownerFk.IsRequired);
        Assert.False(ownerFk.IsUnique);
        Assert.Equal(
            ["user_id"],
            ownerFk.Properties.Select(property => property.GetColumnName(store))
        );
        Assert.Equal(
            ["id"],
            ownerFk.PrincipalKey.Properties.Select(property =>
                property.GetColumnName(StoreObjectIdentifier.Table("app_user", "brew"))
            )
        );
        Assert.Equal("AppUser", ownerFk.DependentToPrincipal?.Name);
        Assert.Equal("AiQuotaReservationItems", ownerFk.PrincipalToDependent?.Name);
    }

    private static IModel BuildDesignModel()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql("Host=localhost;Database=model_only;Username=unused;Password=unused")
            .Options;

        using var context = new BrewBotDbContext(options);
        return context.GetService<IDesignTimeModel>().Model;
    }
}
