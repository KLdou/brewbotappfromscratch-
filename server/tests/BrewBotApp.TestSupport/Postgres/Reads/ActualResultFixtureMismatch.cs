namespace BrewBotApp.TestSupport.Postgres.Reads;

/// <summary>
/// Test predicate verifying exact refusal reasons for unselected read fixture profiles.
/// </summary>
public static class ActualResultFixtureMismatch
{
    private static readonly HashSet<string> legacySupportedProfiles = new(StringComparer.Ordinal)
    {
        ReadFixtureProfiles.BaselineId,
        ReadFixtureProfiles.BrewPlanId,
        ReadFixtureProfiles.BrewPlanResourcesId,
        ReadFixtureProfiles.BrewSessionDetailId,
        ReadFixtureProfiles.BrewMeasurementId,
    };

    public static string ResolveUnselectedProfile(string configuredProfileId)
    {
        if (
            string.Equals(
                configuredProfileId,
                ReadFixtureProfiles.ActualResultsId,
                StringComparison.Ordinal
            )
            || string.Equals(
                configuredProfileId,
                ReadFixtureProfiles.SessionAnalysisId,
                StringComparison.Ordinal
            )
        )
        {
            return ReadFixtureProfiles.InventoryHistoryId;
        }

        if (
            string.Equals(
                configuredProfileId,
                ReadFixtureProfiles.InventoryHistoryId,
                StringComparison.Ordinal
            ) || legacySupportedProfiles.Contains(configuredProfileId)
        )
        {
            return ReadFixtureProfiles.ActualResultsId;
        }

        throw new InvalidOperationException("The active read fixture profile is unsupported.");
    }

    public static bool IsExpectedRefusal(
        string configuredProfileId,
        string unselectedProfileId,
        ReadDatabaseManifest configuredManifest,
        ReadDatabaseManifest unselectedManifest,
        Exception? error
    )
    {
        if (
            IsExpectedPairRefusal(
                configuredProfileId,
                unselectedProfileId,
                configuredManifest,
                unselectedManifest,
                error
            )
        )
        {
            return true;
        }

        if (error is null || error.GetType() != typeof(InvalidOperationException))
        {
            return false;
        }

        if (configuredManifest is null || unselectedManifest is null)
        {
            return false;
        }

        if (
            string.Equals(
                configuredProfileId,
                ReadFixtureProfiles.SessionAnalysisId,
                StringComparison.Ordinal
            )
        )
        {
            return IsExpectedSessionAnalysisRefusal(
                unselectedProfileId,
                configuredManifest,
                unselectedManifest,
                error.Message
            );
        }

        if (
            !legacySupportedProfiles.Contains(configuredProfileId)
            || !string.Equals(
                unselectedProfileId,
                ReadFixtureProfiles.ActualResultsId,
                StringComparison.Ordinal
            )
        )
        {
            return false;
        }

        if (
            string.Equals(
                configuredManifest.SchemaSha256,
                unselectedManifest.SchemaSha256,
                StringComparison.OrdinalIgnoreCase
            )
            || string.Equals(
                configuredManifest.FixtureSha256,
                unselectedManifest.FixtureSha256,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            return false;
        }

        var message = error.Message;
        if (string.IsNullOrWhiteSpace(message))
        {
            return false;
        }

        var expectedSchemaMismatch =
            $"Structural schema hash mismatch: expected '{unselectedManifest.SchemaSha256}', live '{configuredManifest.SchemaSha256}'.";
        if (string.Equals(message, expectedSchemaMismatch, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var configuredTablesByName = configuredManifest.Tables.ToDictionary(
            t => t.TableName,
            StringComparer.Ordinal
        );
        foreach (var table in unselectedManifest.Tables)
        {
            if (configuredTablesByName.ContainsKey(table.TableName))
            {
                continue;
            }

            var expectedSelectRefusal =
                $"Reader role has invalid privileges on table '{table.TableName}' (SELECT=False, INSERT=False, UPDATE=False, DELETE=False, TRUNCATE=False).";
            if (string.Equals(message, expectedSelectRefusal, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    public static bool IsExpectedPairRefusal(
        string configuredProfileId,
        string unselectedProfileId,
        ReadDatabaseManifest configuredManifest,
        ReadDatabaseManifest unselectedManifest,
        Exception? error
    )
    {
        if (error is null || error.GetType() != typeof(InvalidOperationException))
        {
            return false;
        }

        if (configuredManifest is null || unselectedManifest is null)
        {
            return false;
        }

        var isValidPair =
            (
                string.Equals(
                    configuredProfileId,
                    ReadFixtureProfiles.InventoryHistoryId,
                    StringComparison.Ordinal
                )
                && string.Equals(
                    unselectedProfileId,
                    ReadFixtureProfiles.ActualResultsId,
                    StringComparison.Ordinal
                )
            )
            || (
                string.Equals(
                    configuredProfileId,
                    ReadFixtureProfiles.ActualResultsId,
                    StringComparison.Ordinal
                )
                && string.Equals(
                    unselectedProfileId,
                    ReadFixtureProfiles.InventoryHistoryId,
                    StringComparison.Ordinal
                )
            );
        if (!isValidPair)
        {
            return false;
        }

        if (
            string.Equals(
                configuredManifest.SchemaSha256,
                unselectedManifest.SchemaSha256,
                StringComparison.OrdinalIgnoreCase
            )
            || string.Equals(
                configuredManifest.FixtureSha256,
                unselectedManifest.FixtureSha256,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            return false;
        }

        var message = error.Message;
        if (string.IsNullOrWhiteSpace(message))
        {
            return false;
        }

        // 1. Exact structural schema hash mismatch between the pair.
        var expectedSchemaMismatch =
            $"Structural schema hash mismatch: expected '{unselectedManifest.SchemaSha256}', live '{configuredManifest.SchemaSha256}'.";
        if (string.Equals(message, expectedSchemaMismatch, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // 2. Exact SELECT-only refusal (no DML privileges) on a difference table (unselected \ configured).
        var configuredTablesByName = configuredManifest.Tables.ToDictionary(
            t => t.TableName,
            StringComparer.Ordinal
        );
        foreach (var table in unselectedManifest.Tables)
        {
            if (configuredTablesByName.ContainsKey(table.TableName))
            {
                continue;
            }

            var expectedSelectRefusal =
                $"Reader role has invalid privileges on table '{table.TableName}' (SELECT=False, INSERT=False, UPDATE=False, DELETE=False, TRUNCATE=False).";
            if (string.Equals(message, expectedSelectRefusal, StringComparison.Ordinal))
            {
                return true;
            }
        }

        // 3. Proven exact migration, differing table, or fixture data drift of the pair.
        if (unselectedManifest.Migrations.Count != configuredManifest.Migrations.Count)
        {
            var expectedMigrationDrift =
                $"Persistent read database drift detected: Migrations count mismatch: expected {unselectedManifest.Migrations.Count}, actual {configuredManifest.Migrations.Count}.";
            if (string.Equals(message, expectedMigrationDrift, StringComparison.Ordinal))
            {
                return true;
            }
        }

        foreach (var unselectedTable in unselectedManifest.Tables)
        {
            if (
                !configuredTablesByName.TryGetValue(
                    unselectedTable.TableName,
                    out var configuredTable
                )
            )
            {
                continue;
            }

            if (unselectedTable.RowCount != configuredTable.RowCount)
            {
                var expectedRowCountDrift =
                    $"Persistent read database drift detected: Table '{unselectedTable.TableName}' row count mismatch: expected {unselectedTable.RowCount}, actual {configuredTable.RowCount}.";
                if (string.Equals(message, expectedRowCountDrift, StringComparison.Ordinal))
                {
                    return true;
                }
            }
            else if (
                !string.Equals(
                    unselectedTable.ContentSha256,
                    configuredTable.ContentSha256,
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                var expectedContentDrift =
                    $"Persistent read database drift detected: Table '{unselectedTable.TableName}' content SHA256 mismatch: expected '{unselectedTable.ContentSha256}', actual '{configuredTable.ContentSha256}'.";
                if (
                    string.Equals(message, expectedContentDrift, StringComparison.OrdinalIgnoreCase)
                )
                {
                    return true;
                }
            }
        }

        var expectedFixtureShaDrift =
            $"Persistent read database drift detected: Fixture SHA256 mismatch: expected '{unselectedManifest.FixtureSha256}', actual '{configuredManifest.FixtureSha256}'.";
        return string.Equals(message, expectedFixtureShaDrift, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsExpectedSessionAnalysisRefusal(
        string unselectedProfileId,
        ReadDatabaseManifest configuredManifest,
        ReadDatabaseManifest unselectedManifest,
        string? message
    )
    {
        if (
            !string.Equals(
                unselectedProfileId,
                ReadFixtureProfiles.InventoryHistoryId,
                StringComparison.Ordinal
            ) || string.IsNullOrWhiteSpace(message)
        )
        {
            return false;
        }

        var pinnedConfigured = ReadFixtureProfiles
            .Resolve(ReadFixtureProfiles.SessionAnalysisId)
            .LoadExpectedManifest();
        var pinnedUnselected = ReadFixtureProfiles
            .Resolve(ReadFixtureProfiles.InventoryHistoryId)
            .LoadExpectedManifest();
        if (
            !pinnedConfigured.Matches(configuredManifest, out _)
            || !pinnedUnselected.Matches(unselectedManifest, out _)
        )
        {
            return false;
        }

        if (
            string.Equals(
                pinnedConfigured.SchemaSha256,
                pinnedUnselected.SchemaSha256,
                StringComparison.OrdinalIgnoreCase
            )
            || string.Equals(
                pinnedConfigured.FixtureSha256,
                pinnedUnselected.FixtureSha256,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            return false;
        }

        var expectedSchemaMismatch =
            $"Structural schema hash mismatch: expected '{pinnedUnselected.SchemaSha256}', live '{pinnedConfigured.SchemaSha256}'.";
        return string.Equals(message, expectedSchemaMismatch, StringComparison.OrdinalIgnoreCase);
    }
}
