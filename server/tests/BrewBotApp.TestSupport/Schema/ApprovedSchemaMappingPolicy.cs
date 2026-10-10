using System.Text.Json;
using System.Text.RegularExpressions;

namespace BrewBotApp.TestSupport.Schema;

public sealed record ReducedForeignKeyPolicy(
    string Dependent,
    string Constraint,
    string[] RuntimeColumns,
    string[] PrincipalColumns
);

public sealed record PhysicalOnlyIndexPolicy(
    string Table,
    string Name,
    string[] Keys,
    string Method,
    string? Predicate,
    bool Unique
);

public static class ApprovedSchemaMappingPolicy
{
    // These six simple UUID primary keys are assigned by application code and intentionally
    // disable EF's client UUID generator. This is runtime metadata, not a PostgreSQL default.
    public static IReadOnlySet<string> ApplicationAssignedUuidKeys { get; } =
        new HashSet<string>(StringComparer.Ordinal)
        {
            "brew_ingredient_usage",
            "brew_measurement",
            "brew_plan",
            "inventory_item",
            "knowledge_document",
            "recipe",
        };

    public static IReadOnlyList<ReducedForeignKeyPolicy> ReducedForeignKeys { get; } =
    [
        new(
            "operation_stock_line",
            "fk_operation_stock_line_user_id_inventory_item_id__a09514e30104",
            ["user_id", "existing_usage_id"],
            ["user_id", "id"]
        ),
        new(
            "usage_ledger_allocation",
            "fk_usage_ledger_allocation_user_id_inventory_item_id_usage_id",
            ["user_id", "usage_id"],
            ["user_id", "id"]
        ),
        new(
            "brew_session",
            "fk_brew_session_user_id_brew_plan_id_plan_revision_id",
            ["user_id", "brew_plan_id"],
            ["user_id", "id"]
        ),
        new(
            "brew_session",
            "fk_brew_session_user_id_id_current_calculation_id",
            ["user_id", "current_calculation_id"],
            ["user_id", "id"]
        ),
        new(
            "calculation_usage_input",
            "fk_calculation_usage_input_user_id_brew_session_id_409b50a1ad75",
            ["user_id", "calculation_id"],
            ["user_id", "id"]
        ),
        new(
            "calculation_measurement_input",
            "fk_calculation_measurement_input_user_id_brew_sess_76228d82ca43",
            ["user_id", "calculation_id"],
            ["user_id", "id"]
        ),
    ];

    public const string SharedPlanAliasDependent = "brew_session";
    public const string SharedPlanAliasConstraint =
        "fk_brew_session_user_id_brew_plan_id_plan_revision_id";

    public static IReadOnlyList<PhysicalOnlyIndexPolicy> PhysicalOnlyIndexes { get; } =
    [
        new(
            "canonical_ingredient",
            "ix_canonical_ingredient_name_prefix",
            ["lower(name) text_pattern_ops"],
            "btree",
            null,
            false
        ),
        new(
            "store_offer",
            "ix_store_offer_name",
            ["store_id", "lower(original_name) text_pattern_ops"],
            "btree",
            null,
            false
        ),
    ];

    public static IReadOnlyList<string> ValidateManifest(JsonElement catalog, JsonElement manifest)
    {
        var errors = new List<string>();
        var tables = catalog.GetProperty("tables").EnumerateArray().ToArray();
        var tableByName = tables.ToDictionary(
            table => table.GetProperty("name").GetString()!,
            StringComparer.Ordinal
        );
        foreach (var tableName in ApplicationAssignedUuidKeys)
        {
            if (!tableByName.TryGetValue(tableName, out var table))
            {
                errors.Add(
                    $"source.applicationAssignedUuidKeys[{tableName}]: source table missing"
                );
                continue;
            }
            var pk = Strings(table.GetProperty("pk"));
            if (
                pk.Count != 1
                || table
                    .GetProperty("columns")
                    .EnumerateArray()
                    .Single(column => column.GetProperty("name").GetString() == pk[0])
                    .GetProperty("type")
                    .GetString() != "uuid"
            )
            {
                errors.Add(
                    $"source.applicationAssignedUuidKeys[{tableName}]: expected a single UUID primary key"
                );
            }
        }
        var sourceForeignKeys = tables
            .SelectMany(table =>
                table
                    .GetProperty("fks")
                    .EnumerateArray()
                    .Select(foreignKey =>
                        (Dependent: table.GetProperty("name").GetString()!, ForeignKey: foreignKey)
                    )
            )
            .ToArray();
        var rows = manifest.GetProperty("relationships").EnumerateArray().ToArray();
        if (manifest.GetProperty("physicalForeignKeyCount").GetInt32() != sourceForeignKeys.Length)
        {
            errors.Add(
                "manifest.physicalForeignKeyCount: expected source count "
                    + sourceForeignKeys.Length
            );
        }

        if (rows.Length != sourceForeignKeys.Length)
        {
            errors.Add(
                $"manifest.relationships.length: expected {sourceForeignKeys.Length}, actual {rows.Length}"
            );
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (dependent, sourceFk) in sourceForeignKeys)
        {
            var name = sourceFk.GetProperty("name").GetString()!;
            var key = $"{dependent}/{name}";
            var matching = rows.Where(row =>
                    row.GetProperty("dependent").GetString() == dependent
                    && row.GetProperty("physical").GetProperty("name").GetString() == name
                )
                .ToArray();
            if (matching.Length != 1)
            {
                errors.Add(
                    $"manifest.relationships[{key}]: expected one physical mapping, found {matching.Length}"
                );
                continue;
            }
            seen.Add(key);
            var row = matching[0];
            ComparePhysical(sourceFk, row.GetProperty("physical"), key, errors);
            var principal = sourceFk.GetProperty("table").GetString()!;
            var reduction = ReducedForeignKeys.SingleOrDefault(item =>
                item.Dependent == dependent && item.Constraint == name
            );
            var runtimeFk = reduction?.RuntimeColumns ?? Strings(sourceFk.GetProperty("columns"));
            var runtimePk = reduction?.PrincipalColumns ?? Strings(sourceFk.GetProperty("target"));
            CompareStrings(
                row.GetProperty("runtime_fk"),
                runtimeFk,
                $"manifest.relationships[{key}].runtime_fk",
                errors
            );
            CompareStrings(
                row.GetProperty("runtime_pk"),
                runtimePk,
                $"manifest.relationships[{key}].runtime_pk",
                errors
            );
            if (row.GetProperty("principal").GetString() != principal)
            {
                errors.Add($"manifest.relationships[{key}].principal: expected {principal}");
            }

            var dependentTable = tableByName[dependent];
            var principalTable = tableByName[principal];
            var expectedOptional = runtimeFk.Any(column =>
                dependentTable
                    .GetProperty("columns")
                    .EnumerateArray()
                    .Single(item => item.GetProperty("name").GetString() == column)
                    .GetProperty("nullable")
                    .GetBoolean()
            );
            if (row.GetProperty("optional").GetBoolean() != expectedOptional)
            {
                errors.Add($"manifest.relationships[{key}].optional: expected {expectedOptional}");
            }

            var expectedOne = IsUniqueTuple(dependentTable, runtimeFk);
            var expectedCardinality = expectedOne ? "one" : "many";
            if (row.GetProperty("inverse_cardinality").GetString() != expectedCardinality)
            {
                errors.Add(
                    $"manifest.relationships[{key}].inverse_cardinality: expected {expectedCardinality}"
                );
            }

            var siblingRuntimeTuples = sourceForeignKeys
                .Where(item =>
                    item.Dependent == dependent
                    && item.ForeignKey.GetProperty("table").GetString() == principal
                )
                .Select(item =>
                {
                    var siblingReduction = ReducedForeignKeys.SingleOrDefault(policy =>
                        policy.Dependent == dependent
                        && policy.Constraint == item.ForeignKey.GetProperty("name").GetString()
                    );
                    return siblingReduction?.RuntimeColumns
                        ?? Strings(item.ForeignKey.GetProperty("columns"));
                })
                .Select(columns => string.Join('|', columns))
                .Distinct(StringComparer.Ordinal)
                .Count();
            var navigationRole =
                siblingRuntimeTuples == 1 ? "" : "By" + Pascal(string.Join('_', runtimeFk));
            var expectedDependentNavigation = Pascal(principal) + navigationRole;
            var expectedPrincipalNavigation =
                Pascal(dependent) + navigationRole + (expectedOne ? "Item" : "Items");
            if (row.GetProperty("dependent_navigation").GetString() != expectedDependentNavigation)
            {
                errors.Add(
                    $"manifest.relationships[{key}].dependent_navigation: expected {expectedDependentNavigation}"
                );
            }

            if (row.GetProperty("principal_navigation").GetString() != expectedPrincipalNavigation)
            {
                errors.Add(
                    $"manifest.relationships[{key}].principal_navigation: expected {expectedPrincipalNavigation}"
                );
            }

            if (row.GetProperty("dependent_type").GetString() != Pascal(dependent) + "Row")
            {
                errors.Add($"manifest.relationships[{key}].dependent_type: unexpected row type");
            }

            if (row.GetProperty("principal_type").GetString() != Pascal(principal) + "Row")
            {
                errors.Add($"manifest.relationships[{key}].principal_type: unexpected row type");
            }

            var expectedRelationshipId =
                "rel_"
                + Regex.Replace(
                    string.Join('_', new[] { dependent, principal }.Concat(runtimeFk)),
                    "[^a-z0-9_]",
                    "_"
                );
            if (row.GetProperty("relationship_id").GetString() != expectedRelationshipId)
            {
                errors.Add(
                    $"manifest.relationships[{key}].relationship_id: expected {expectedRelationshipId}"
                );
            }

            var aliasExpected =
                dependent == SharedPlanAliasDependent && name == SharedPlanAliasConstraint;
            var aliasValue = aliasExpected
                ? $"runtime relationship represented by {string.Join(',', runtimeFk)} -> {string.Join(',', runtimePk)}"
                : "";
            if (row.GetProperty("alias_of").GetString() != aliasValue)
            {
                errors.Add($"manifest.relationships[{key}].alias_of: expected '{aliasValue}'");
            }

            var uniqueKey = principalTable
                .GetProperty("unique")
                .EnumerateArray()
                .Any(unique => Strings(unique.GetProperty("columns")).SequenceEqual(runtimePk));
            if (!runtimePk.SequenceEqual(Strings(principalTable.GetProperty("pk"))) && !uniqueKey)
            {
                errors.Add(
                    $"source.{principal}.runtime principal tuple ({string.Join(',', runtimePk)}) has no named source UNIQUE constraint"
                );
            }

            if (!runtimePk.SequenceEqual(Strings(principalTable.GetProperty("pk"))))
            {
                foreach (var column in runtimePk)
                {
                    if (
                        principalTable
                            .GetProperty("columns")
                            .EnumerateArray()
                            .Single(item => item.GetProperty("name").GetString() == column)
                            .GetProperty("nullable")
                            .GetBoolean()
                    )
                    {
                        errors.Add(
                            $"source.{principal}.{column}: nullable runtime alternate-key property is forbidden"
                        );
                    }
                }
            }
        }

        foreach (var row in rows)
        {
            var key =
                $"{row.GetProperty("dependent").GetString()}/{row.GetProperty("physical").GetProperty("name").GetString()}";
            if (!seen.Contains(key))
            {
                errors.Add($"manifest.relationships[{key}]: unexpected physical mapping");
            }
        }

        ValidatePhysicalOnlyIndexes(tables, manifest, errors);
        var distinctRelationships = rows.Select(row =>
                row.GetProperty("relationship_id").GetString()
            )
            .Distinct(StringComparer.Ordinal)
            .Count();
        if (manifest.GetProperty("runtimeRelationshipCount").GetInt32() != distinctRelationships)
        {
            errors.Add(
                $"manifest.runtimeRelationshipCount: declared {manifest.GetProperty("runtimeRelationshipCount").GetInt32()}, actual {distinctRelationships}"
            );
        }

        return errors;
    }

    public static bool IsUniqueTuple(JsonElement table, IReadOnlyList<string> columns)
    {
        if (Strings(table.GetProperty("pk")).SequenceEqual(columns))
        {
            return true;
        }

        if (
            table
                .GetProperty("unique")
                .EnumerateArray()
                .Any(unique => Strings(unique.GetProperty("columns")).SequenceEqual(columns))
        )
        {
            return true;
        }

        return table
            .GetProperty("indexes")
            .EnumerateArray()
            .Any(index =>
                index.GetProperty("unique").GetBoolean()
                && index.GetProperty("where").ValueKind == JsonValueKind.Null
                && Strings(index.GetProperty("keys")).Select(FirstIndexToken).SequenceEqual(columns)
            );
    }

    public static IReadOnlyList<string> Strings(JsonElement array) =>
        array.EnumerateArray().Select(item => item.GetString()!).ToArray();

    public static string FirstIndexToken(string key) =>
        key.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];

    public static string Pascal(string value) =>
        string.Concat(
            Regex
                .Matches(value, "[A-Za-z0-9]+")
                .Select(match => char.ToUpperInvariant(match.Value[0]) + match.Value[1..])
        );

    private static void ValidatePhysicalOnlyIndexes(
        JsonElement[] tables,
        JsonElement manifest,
        List<string> errors
    )
    {
        var found = tables
            .SelectMany(table =>
                table
                    .GetProperty("indexes")
                    .EnumerateArray()
                    .Where(index =>
                        Strings(index.GetProperty("keys"))
                            .Any(key =>
                                key.Contains('(')
                                || key.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                                    .Skip(1)
                                    .Any(token =>
                                        token.EndsWith("_ops", StringComparison.OrdinalIgnoreCase)
                                    )
                            )
                    )
                    .Select(index => (Table: table.GetProperty("name").GetString()!, Index: index))
            )
            .ToArray();
        var expectedKeys = PhysicalOnlyIndexes
            .Select(index => $"{index.Table}/{index.Name}")
            .ToHashSet(StringComparer.Ordinal);
        var foundKeys = found
            .Select(item => $"{item.Table}/{item.Index.GetProperty("name").GetString()}")
            .ToHashSet(StringComparer.Ordinal);
        foreach (var unexpected in foundKeys.Except(expectedKeys, StringComparer.Ordinal))
        {
            errors.Add(
                $"source.index[{unexpected}]: unsupported expression/opclass index is not allowlisted"
            );
        }

        foreach (var missing in expectedKeys.Except(foundKeys, StringComparer.Ordinal))
        {
            errors.Add($"source.index[{missing}]: approved physical-only index is missing");
        }

        foreach (var policy in PhysicalOnlyIndexes)
        {
            var item = found.SingleOrDefault(entry =>
                entry.Table == policy.Table
                && entry.Index.GetProperty("name").GetString() == policy.Name
            );
            if (item.Index.ValueKind == JsonValueKind.Undefined)
            {
                continue;
            }

            var idx = item.Index;
            if (!Strings(idx.GetProperty("keys")).SequenceEqual(policy.Keys))
            {
                errors.Add(
                    $"source.index[{policy.Table}/{policy.Name}].keys: unexpected physical-only definition"
                );
            }

            if (
                idx.GetProperty("method").GetString() != policy.Method
                || idx.GetProperty("unique").GetBoolean() != policy.Unique
                || (
                    idx.GetProperty("where").ValueKind == JsonValueKind.Null
                        ? null
                        : idx.GetProperty("where").GetString()
                ) != policy.Predicate
            )
            {
                errors.Add(
                    $"source.index[{policy.Table}/{policy.Name}]: method, predicate, or uniqueness differs from fixed policy"
                );
            }
        }

        var manifestIndexes = manifest
            .GetProperty("physicalOnlyIndexes")
            .EnumerateArray()
            .ToArray();
        if (manifestIndexes.Length != PhysicalOnlyIndexes.Count)
        {
            errors.Add(
                $"manifest.physicalOnlyIndexes.length: expected {PhysicalOnlyIndexes.Count}, actual {manifestIndexes.Length}"
            );
        }

        foreach (var policy in PhysicalOnlyIndexes)
        {
            var rows = manifestIndexes
                .Where(row =>
                    row.GetProperty("table").GetString() == policy.Table
                    && row.GetProperty("name").GetString() == policy.Name
                )
                .ToArray();
            if (rows.Length != 1)
            {
                errors.Add(
                    $"manifest.physicalOnlyIndexes[{policy.Table}/{policy.Name}]: expected one approved representation, found {rows.Length}"
                );
                continue;
            }
            var row = rows[0];
            if (
                !Strings(row.GetProperty("keys")).SequenceEqual(policy.Keys)
                || row.GetProperty("method").GetString() != policy.Method
                || row.GetProperty("unique").GetBoolean() != policy.Unique
                || (
                    row.GetProperty("where").ValueKind == JsonValueKind.Null
                        ? null
                        : row.GetProperty("where").GetString()
                ) != policy.Predicate
                || !row.GetProperty("reason")
                    .GetString()!
                    .Contains("not faithfully representable", StringComparison.Ordinal)
            )
            {
                errors.Add(
                    $"manifest.physicalOnlyIndexes[{policy.Table}/{policy.Name}]: definition or approved rationale differs"
                );
            }
        }
    }

    private static void ComparePhysical(
        JsonElement source,
        JsonElement manifest,
        string key,
        List<string> errors
    )
    {
        foreach (
            var field in new[]
            {
                "name",
                "columns",
                "table",
                "target",
                "on_delete",
                "on_update",
                "match",
                "deferrable",
                "cross_owner_exception",
            }
        )
        {
            if (
                !source.TryGetProperty(field, out var expected)
                || !manifest.TryGetProperty(field, out var actual)
            )
            {
                errors.Add($"manifest.relationships[{key}].physical.{field}: field missing");
                continue;
            }
            if (expected.ValueKind == JsonValueKind.Array)
            {
                if (!Strings(expected).SequenceEqual(Strings(actual)))
                {
                    errors.Add(
                        $"manifest.relationships[{key}].physical.{field}: differs from source"
                    );
                }
            }
            else if (expected.GetRawText() != actual.GetRawText())
            {
                errors.Add($"manifest.relationships[{key}].physical.{field}: differs from source");
            }
        }
    }

    private static void CompareStrings(
        JsonElement actual,
        IReadOnlyList<string> expected,
        string path,
        List<string> errors
    )
    {
        if (!Strings(actual).SequenceEqual(expected))
        {
            errors.Add(
                $"{path}: expected [{string.Join(',', expected)}], actual [{string.Join(',', Strings(actual))}]"
            );
        }
    }
}
