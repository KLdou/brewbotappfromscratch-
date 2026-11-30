using System.Reflection;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Npgsql;
using NpgsqlTypes;

namespace BrewBotApp.TestSupport.Postgres.Reads;

public sealed class BrewPlanResourcesFixtureBatchFactory
    : IBrewPlanResourcesFixtureBatchFactory,
        IBrewPlanFixtureBatchFactory
{
    private static readonly string[] waterProfileColumns =
    [
        "id",
        "user_id",
        "name",
        "ca_ppm",
        "mg_ppm",
        "na_ppm",
        "cl_ppm",
        "so4_ppm",
        "hco3_ppm",
        "ph",
        "source_document_version_id",
        "notes",
        "created_at",
        "updated_at",
        "concurrency_version",
        "archived_at",
    ];

    private static readonly string[] equipmentColumns =
    [
        "id",
        "user_id",
        "brew_plan_id",
        "equipment_id",
        "power_id",
        "role",
        "name_snapshot",
        "capacity_ml",
        "working_min_ml",
        "working_max_ml",
        "fermentation_max_ml",
        "watts",
        "heating_c_per_second",
        "boil_off_ml_per_hour",
        "created_at",
        "plan_revision_id",
    ];

    private static readonly string[] waterGroupColumns =
    [
        "id",
        "user_id",
        "brew_plan_id",
        "kind",
        "water_profile_id",
        "source_name",
        "volume_ml",
        "source_ca_ppm",
        "source_mg_ppm",
        "source_na_ppm",
        "source_cl_ppm",
        "source_so4_ppm",
        "source_hco3_ppm",
        "source_ph",
        "target_ca_min_ppm",
        "target_ca_max_ppm",
        "target_mg_min_ppm",
        "target_mg_max_ppm",
        "target_na_min_ppm",
        "target_na_max_ppm",
        "target_cl_min_ppm",
        "target_cl_max_ppm",
        "target_so4_min_ppm",
        "target_so4_max_ppm",
        "target_hco3_min_ppm",
        "target_hco3_max_ppm",
        "predicted_ca_ppm",
        "predicted_mg_ppm",
        "predicted_na_ppm",
        "predicted_cl_ppm",
        "predicted_so4_ppm",
        "predicted_hco3_ppm",
        "treatment_state",
        "calculation_method",
        "notes",
        "created_at",
        "plan_revision_id",
    ];

    private static readonly string[] ingredientColumns =
    [
        "id",
        "user_id",
        "brew_plan_id",
        "source_recipe_version_id",
        "source_ingredient_id",
        "canonical_ingredient_id",
        "unmapped_package_id",
        "original_name",
        "amount",
        "unit",
        "ingredient_kind",
        "manufacturer_name",
        "country_of_origin",
        "form",
        "crop_year",
        "alpha_acid_percent",
        "color_ebc",
        "extract_percent",
        "extract_basis",
        "moisture_percent",
        "concentration_percent",
        "concentration_basis",
        "density_g_per_ml",
        "grain_state",
        "ingredient_reference_id",
        "property_basis",
        "stock_mode",
        "position",
        "stage",
        "created_at",
        "plan_revision_id",
    ];

    private static readonly string[] waterAdditionColumns =
    [
        "id",
        "user_id",
        "brew_plan_id",
        "water_group_id",
        "ingredient_id",
        "created_at",
        "plan_revision_id",
    ];

    public NpgsqlBatch CreateBatch()
    {
        var batch = new NpgsqlBatch();

        AddRows(
            batch,
            "water_profile",
            waterProfileColumns,
            BrewPlanResourcesFixtureData.CreateWaterProfiles()
        );
        AddRows(
            batch,
            "brew_plan_equipment",
            equipmentColumns,
            BrewPlanResourcesFixtureData.CreateEquipment()
        );
        AddRows(
            batch,
            "brew_plan_water",
            waterGroupColumns,
            BrewPlanResourcesFixtureData.CreateWaterGroups()
        );
        AddRows(
            batch,
            "brew_plan_ingredient",
            ingredientColumns,
            BrewPlanResourcesFixtureData.CreateIngredients()
        );
        AddRows(
            batch,
            "brew_plan_water_addition",
            waterAdditionColumns,
            BrewPlanResourcesFixtureData.CreateWaterAdditions()
        );

        return batch;
    }

    private static void AddRows<T>(
        NpgsqlBatch batch,
        string table,
        IReadOnlyList<string> columns,
        IEnumerable<T> rows
    )
    {
        foreach (var row in rows.OrderBy(row => GetId(row).ToString("D"), StringComparer.Ordinal))
        {
            AddRow(batch, table, columns, row);
        }
    }

    private static void AddRow<T>(
        NpgsqlBatch batch,
        string table,
        IReadOnlyList<string> columns,
        T row
    )
    {
        var columnList = string.Join(", ", columns);
        var parameterList = string.Join(", ", columns.Select(column => "@" + column));
        var command = new NpgsqlBatchCommand(
            $"INSERT INTO brew.{table} ({columnList}) VALUES ({parameterList})"
        );

        foreach (var column in columns)
        {
            var property = GetProperty(typeof(T), column);
            var value = property.GetValue(row);
            command.Parameters.Add(
                new NpgsqlParameter
                {
                    ParameterName = column,
                    NpgsqlDbType = GetDbType(property.PropertyType),
                    Value = value ?? DBNull.Value,
                }
            );
        }

        batch.BatchCommands.Add(command);
    }

    private static Guid GetId<T>(T row) => (Guid)GetProperty(typeof(T), "id").GetValue(row)!;

    private static PropertyInfo GetProperty(Type rowType, string column)
    {
        var name = string.Concat(
            column.Split('_').Select(part => char.ToUpperInvariant(part[0]) + part[1..])
        );
        return rowType.GetProperty(name)
            ?? throw new InvalidOperationException(
                $"Fixture row {rowType.Name} has no scalar property for column {column}."
            );
    }

    private static NpgsqlDbType GetDbType(Type propertyType)
    {
        var type = Nullable.GetUnderlyingType(propertyType) ?? propertyType;
        return type == typeof(Guid) ? NpgsqlDbType.Uuid
            : type == typeof(string) ? NpgsqlDbType.Text
            : type == typeof(decimal) ? NpgsqlDbType.Numeric
            : type == typeof(int) ? NpgsqlDbType.Integer
            : type == typeof(long) ? NpgsqlDbType.Bigint
            : type == typeof(DateTimeOffset) ? NpgsqlDbType.TimestampTz
            : throw new InvalidOperationException($"Unsupported fixture scalar type {type.Name}.");
    }
}
