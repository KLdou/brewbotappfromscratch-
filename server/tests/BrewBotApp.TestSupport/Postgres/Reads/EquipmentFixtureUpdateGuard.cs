namespace BrewBotApp.TestSupport.Postgres.Reads;

public static class EquipmentFixtureUpdateGuard
{
    public static void ValidateRollbackCompletion(
        EquipmentFixtureValidatedRecovery initial,
        EquipmentFixtureValidatedRecovery completion
    )
    {
        ArgumentNullException.ThrowIfNull(initial);
        ArgumentNullException.ThrowIfNull(completion);
        if (
            initial.StageEntry != initial.BaselineEntry
            || initial.RegistryEntry != initial.BaselineEntry
            || completion != initial
        )
        {
            throw new InvalidOperationException(
                "Rollback metadata or saved evidence changed before completion."
            );
        }
    }

    public static void ValidateFreshEvidenceDirectory(string evidenceDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(evidenceDirectory);

        if (Directory.Exists(evidenceDirectory))
        {
            throw new InvalidOperationException(
                $"Evidence directory '{evidenceDirectory}' already exists. Normal mutation requires a fresh, nonexistent evidence directory."
            );
        }

        if (File.Exists(evidenceDirectory))
        {
            throw new InvalidOperationException(
                $"Evidence directory path '{evidenceDirectory}' points to an existing file."
            );
        }
    }

    public static void ValidateLoginRestoration(
        ReadTestDatabaseSettings settings,
        ReadDatabaseRegistryEntry baselineEntry,
        EquipmentFixtureOwnershipSnapshot liveOwnership
    )
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(baselineEntry);
        ArgumentNullException.ThrowIfNull(liveOwnership);

        if (
            settings.ExpectedDatabaseOid is null
            || settings.ExpectedReaderRoleOid is null
            || string.IsNullOrWhiteSpace(settings.ExpectedServerIdentity)
            || string.IsNullOrWhiteSpace(settings.ExpectedOwnershipNonce)
        )
        {
            throw new InvalidOperationException(
                "ReadTestDatabaseSettings is missing independent database/role identity."
            );
        }

        if (
            !string.Equals(baselineEntry.Generation, settings.Generation, StringComparison.Ordinal)
            || !string.Equals(
                baselineEntry.DatabaseName,
                settings.DatabaseName,
                StringComparison.Ordinal
            )
            || baselineEntry.DatabaseOid != settings.ExpectedDatabaseOid.Value
            || !string.Equals(
                baselineEntry.ReaderRoleName,
                settings.ReaderRoleName,
                StringComparison.Ordinal
            )
            || baselineEntry.ReaderRoleOid != settings.ExpectedReaderRoleOid.Value
            || !string.Equals(
                baselineEntry.ServerIdentity,
                settings.ExpectedServerIdentity,
                StringComparison.Ordinal
            )
            || !string.Equals(
                baselineEntry.OwnershipNonce,
                settings.ExpectedOwnershipNonce,
                StringComparison.Ordinal
            )
        )
        {
            throw new InvalidOperationException(
                "Baseline registry entry does not agree with independent test settings identity."
            );
        }

        if (
            !string.Equals(
                liveOwnership.DatabaseName,
                settings.DatabaseName,
                StringComparison.Ordinal
            )
        )
        {
            throw new InvalidOperationException(
                $"Live database name '{liveOwnership.DatabaseName}' does not match expected '{settings.DatabaseName}'."
            );
        }

        if (liveOwnership.DatabaseOid != settings.ExpectedDatabaseOid.Value)
        {
            throw new InvalidOperationException(
                $"Live database OID '{liveOwnership.DatabaseOid}' does not match expected '{settings.ExpectedDatabaseOid.Value}'."
            );
        }

        if (
            !string.Equals(
                liveOwnership.ReaderRoleName,
                settings.ReaderRoleName,
                StringComparison.Ordinal
            )
        )
        {
            throw new InvalidOperationException(
                $"Live reader role name '{liveOwnership.ReaderRoleName}' does not match expected '{settings.ReaderRoleName}'."
            );
        }

        if (liveOwnership.ReaderRoleOid != settings.ExpectedReaderRoleOid.Value)
        {
            throw new InvalidOperationException(
                $"Live reader role OID '{liveOwnership.ReaderRoleOid}' does not match expected '{settings.ExpectedReaderRoleOid.Value}'."
            );
        }

        if (
            !string.Equals(
                liveOwnership.ServerIdentity,
                settings.ExpectedServerIdentity,
                StringComparison.Ordinal
            )
        )
        {
            throw new InvalidOperationException(
                $"Live server identity '{liveOwnership.ServerIdentity}' does not match expected '{settings.ExpectedServerIdentity}'."
            );
        }

        var expectedMarker =
            $"BrewBotAppRead:v1:{settings.Generation}:{settings.ExpectedOwnershipNonce}";

        if (string.IsNullOrEmpty(liveOwnership.DatabaseMarker))
        {
            throw new InvalidOperationException("Live database ownership marker is missing.");
        }

        if (!string.Equals(liveOwnership.DatabaseMarker, expectedMarker, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Live database ownership marker '{liveOwnership.DatabaseMarker}' does not match expected '{expectedMarker}'."
            );
        }

        if (string.IsNullOrEmpty(liveOwnership.ReaderRoleMarker))
        {
            throw new InvalidOperationException("Live reader role ownership marker is missing.");
        }

        if (
            !string.Equals(liveOwnership.ReaderRoleMarker, expectedMarker, StringComparison.Ordinal)
        )
        {
            throw new InvalidOperationException(
                $"Live reader role ownership marker '{liveOwnership.ReaderRoleMarker}' does not match expected '{expectedMarker}'."
            );
        }
    }

    public static void ValidateRollbackState(
        ReadTestDatabaseSettings settings,
        ReadDatabaseRegistryEntry baselineEntry,
        ReadDatabaseRegistryEntry stageEntry,
        ReadDatabaseRegistryEntry registryEntry,
        ReadDatabaseManifest predecessor,
        EquipmentRollbackReaderSnapshot readerSnapshot
    )
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(baselineEntry);
        ArgumentNullException.ThrowIfNull(stageEntry);
        ArgumentNullException.ThrowIfNull(registryEntry);
        ArgumentNullException.ThrowIfNull(predecessor);
        ArgumentNullException.ThrowIfNull(readerSnapshot);

        if (
            !string.Equals(
                stageEntry.FixtureSha256,
                predecessor.FixtureSha256,
                StringComparison.OrdinalIgnoreCase
            )
            || !string.Equals(
                registryEntry.FixtureSha256,
                predecessor.FixtureSha256,
                StringComparison.OrdinalIgnoreCase
            )
            || !string.Equals(
                baselineEntry.FixtureSha256,
                predecessor.FixtureSha256,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            throw new InvalidOperationException(
                "Rollback requires strict predecessor baseline fixture hash on stage and central registry."
            );
        }

        if (
            stageEntry.CreatedAtUtc != baselineEntry.CreatedAtUtc
            || registryEntry.CreatedAtUtc != baselineEntry.CreatedAtUtc
        )
        {
            throw new InvalidOperationException(
                "Rollback requires matching CreatedAtUtc timestamp between saved baseline and current entries."
            );
        }

        if (stageEntry.CleanedUpAtUtc is not null || registryEntry.CleanedUpAtUtc is not null)
        {
            throw new InvalidOperationException(
                "CleanedUpAtUtc must be null for active rollback candidate."
            );
        }

        if (
            !string.Equals(stageEntry.Stage, "Ready", StringComparison.OrdinalIgnoreCase)
            || !string.Equals(registryEntry.Stage, "Ready", StringComparison.OrdinalIgnoreCase)
        )
        {
            throw new InvalidOperationException(
                "Entries must be in stage 'Ready' during rollback."
            );
        }

        ValidateLoginRestoration(settings, baselineEntry, readerSnapshot.Ownership);

        if (
            !string.Equals(
                readerSnapshot.SessionUser,
                settings.ReaderRoleName,
                StringComparison.Ordinal
            )
        )
        {
            throw new InvalidOperationException(
                $"Session user '{readerSnapshot.SessionUser}' does not match expected reader '{settings.ReaderRoleName}'."
            );
        }

        if (
            !string.Equals(
                readerSnapshot.CurrentUser,
                settings.ReaderRoleName,
                StringComparison.Ordinal
            )
        )
        {
            throw new InvalidOperationException(
                $"Current user '{readerSnapshot.CurrentUser}' does not match expected reader '{settings.ReaderRoleName}'."
            );
        }

        if (!readerSnapshot.CanConnect)
        {
            throw new InvalidOperationException("Reader cannot connect to database.");
        }

        if (!readerSnapshot.CanUseBrewSchema)
        {
            throw new InvalidOperationException("Reader lacks USAGE permission on schema brew.");
        }

        if (readerSnapshot.IsSuperuser)
        {
            throw new InvalidOperationException(
                "Reader role is superuser, violating least privilege."
            );
        }

        if (readerSnapshot.CanCreateDatabase)
        {
            throw new InvalidOperationException("Reader role has CREATE DATABASE permission.");
        }

        if (readerSnapshot.CanCreateRole)
        {
            throw new InvalidOperationException("Reader role has CREATE ROLE permission.");
        }

        if (readerSnapshot.CanInherit)
        {
            throw new InvalidOperationException("Reader role has INHERIT permission.");
        }

        if (readerSnapshot.CanReplicate)
        {
            throw new InvalidOperationException("Reader role has REPLICATION permission.");
        }

        if (readerSnapshot.CanBypassRls)
        {
            throw new InvalidOperationException("Reader role has BYPASS RLS permission.");
        }

        if (!readerSnapshot.CanLogin)
        {
            throw new InvalidOperationException("Reader role cannot login.");
        }

        if (readerSnapshot.HasMemberships)
        {
            throw new InvalidOperationException("Reader role has unexpected role memberships.");
        }

        if (readerSnapshot.OwnsDatabase)
        {
            throw new InvalidOperationException("Reader role owns database.");
        }

        if (readerSnapshot.HasUnsafeSchemaPrivileges)
        {
            throw new InvalidOperationException(
                "Reader role has unsafe schema privileges (CREATE or ownership)."
            );
        }

        if (readerSnapshot.HasMutationPrivileges)
        {
            throw new InvalidOperationException(
                "Reader role has mutation privileges or table ownership."
            );
        }

        if (readerSnapshot.HasSequencePrivileges)
        {
            throw new InvalidOperationException("Reader role has sequence privileges.");
        }

        if (readerSnapshot.HasRoutinePrivileges)
        {
            throw new InvalidOperationException(
                "Reader role has application routine execute privileges."
            );
        }

        if (
            readerSnapshot.SelectableTables.Contains("equipment")
            || readerSnapshot.SelectableTables.Contains("equipment_power")
            || readerSnapshot.SelectableTables.Contains("measurement_device")
        )
        {
            throw new InvalidOperationException(
                "Reader role can select equipment tables during rollback."
            );
        }

        if (
            readerSnapshot.TableRowCounts.ContainsKey("equipment")
            || readerSnapshot.TableRowCounts.ContainsKey("equipment_power")
            || readerSnapshot.TableRowCounts.ContainsKey("measurement_device")
        )
        {
            throw new InvalidOperationException(
                "Equipment tables were queried during rollback check."
            );
        }

        if (predecessor.Tables.Count != 13)
        {
            throw new InvalidOperationException(
                $"Predecessor manifest must have 13 tables, but found {predecessor.Tables.Count}."
            );
        }

        if (readerSnapshot.SelectableTables.Count != predecessor.Tables.Count)
        {
            throw new InvalidOperationException(
                $"Selectable table count {readerSnapshot.SelectableTables.Count} does not match predecessor {predecessor.Tables.Count}."
            );
        }

        if (readerSnapshot.TableRowCounts.Count != predecessor.Tables.Count)
        {
            throw new InvalidOperationException(
                $"Table row count dictionary count {readerSnapshot.TableRowCounts.Count} does not match predecessor {predecessor.Tables.Count}."
            );
        }

        foreach (var table in predecessor.Tables)
        {
            if (!readerSnapshot.SelectableTables.Contains(table.TableName))
            {
                throw new InvalidOperationException(
                    $"Table '{table.TableName}' is not selectable by reader."
                );
            }

            if (!readerSnapshot.TableRowCounts.TryGetValue(table.TableName, out var rowCount))
            {
                throw new InvalidOperationException(
                    $"Table '{table.TableName}' is missing from row counts."
                );
            }

            if (rowCount != table.RowCount)
            {
                throw new InvalidOperationException(
                    $"Table '{table.TableName}' row count {rowCount} does not match predecessor expected {table.RowCount}."
                );
            }
        }
    }

    public const string AuthorizedDatabaseName = "bbget_3569b40545ab702eed6149f26a7fb217";
    public const string AuthorizedGeneration = "3569b40545ab702eed6149f26a7fb217";
    public const string AuthorizedReaderRoleName = "bbgetr_3569b40545ab702eed6149f26a7fb217";
    public const string PinnedSchemaSha256 =
        "599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b";
    public const string PinnedBaselineFixtureSha256 =
        "96612d3f949a0a14cc707e4ae3d6b1cb898c38e45008c4c06cc361359c8221c9";
    public const string ArchivedBaselineManifestFileSha256 =
        "84d00211d08670f3b67e01f11c7033a1e2a5a1d8e76c8a89cddf8fbe3ac51b7a";
    public const string PinnedNewFixtureSha256 =
        "13f7248254f9df5d72ed3da0b165aec02c025051985a25760a2c05f5209890b8";

    public static void ValidateTargetIdentity(
        string databaseName,
        string generation,
        string readerRoleName
    )
    {
        if (
            !string.Equals(databaseName, AuthorizedDatabaseName, StringComparison.Ordinal)
            || !string.Equals(generation, AuthorizedGeneration, StringComparison.Ordinal)
            || !string.Equals(readerRoleName, AuthorizedReaderRoleName, StringComparison.Ordinal)
        )
        {
            throw new InvalidOperationException(
                $"Target identity '{databaseName}'/'{generation}'/'{readerRoleName}' does not match authorized target '{AuthorizedDatabaseName}'/'{AuthorizedGeneration}'/'{AuthorizedReaderRoleName}'."
            );
        }
    }

    public static void ValidateOwnershipMarkers(
        string? databaseDescription,
        string? roleDescription,
        string generation,
        string nonce
    )
    {
        var expectedMarker = $"BrewBotAppRead:v1:{generation}:{nonce}";

        if (
            !string.Equals(databaseDescription, expectedMarker, StringComparison.Ordinal)
            || !string.Equals(roleDescription, expectedMarker, StringComparison.Ordinal)
        )
        {
            throw new InvalidOperationException(
                $"Ownership markers mismatch. Database marker: '{databaseDescription}', role marker: '{roleDescription}', expected: '{expectedMarker}'."
            );
        }
    }

    public static void ValidateSettingsAndRegistry(
        ReadTestDatabaseSettings settings,
        ReadDatabaseRegistryEntry? entry,
        uint liveDatabaseOid,
        uint liveReaderRoleOid,
        string liveServerIdentity,
        string liveCatalogSchemaSha256
    )
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (
            !settings.ExpectedDatabaseOid.HasValue
            || !settings.ExpectedReaderRoleOid.HasValue
            || string.IsNullOrWhiteSpace(settings.ExpectedServerIdentity)
            || string.IsNullOrWhiteSpace(settings.ExpectedOwnershipNonce)
        )
        {
            throw new InvalidOperationException(
                "Read settings must provide expected database OID, reader role OID, server identity, and ownership nonce."
            );
        }

        if (entry is null)
        {
            throw new InvalidOperationException(
                "Registry entry for authorized target database was not found."
            );
        }

        if (!string.Equals(entry.Stage, "Ready", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Registry entry for '{entry.DatabaseName}' is in stage '{entry.Stage}', expected 'Ready'."
            );
        }

        if (!string.Equals(entry.Generation, AuthorizedGeneration, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Registry generation '{entry.Generation}' does not match authorized generation '{AuthorizedGeneration}'."
            );
        }

        if (
            !string.Equals(entry.DatabaseName, AuthorizedDatabaseName, StringComparison.Ordinal)
            || !string.Equals(
                entry.ReaderRoleName,
                AuthorizedReaderRoleName,
                StringComparison.Ordinal
            )
        )
        {
            throw new InvalidOperationException(
                "Registry entry database or role name does not match authorized target."
            );
        }

        if (
            entry.DatabaseOid != liveDatabaseOid
            || settings.ExpectedDatabaseOid.Value != liveDatabaseOid
        )
        {
            throw new InvalidOperationException(
                $"Database OID mismatch: live={liveDatabaseOid}, settings={settings.ExpectedDatabaseOid.Value}, registry={entry.DatabaseOid}."
            );
        }

        if (
            entry.ReaderRoleOid != liveReaderRoleOid
            || settings.ExpectedReaderRoleOid.Value != liveReaderRoleOid
        )
        {
            throw new InvalidOperationException(
                $"Reader role OID mismatch: live={liveReaderRoleOid}, settings={settings.ExpectedReaderRoleOid.Value}, registry={entry.ReaderRoleOid}."
            );
        }

        if (
            !string.Equals(entry.ServerIdentity, liveServerIdentity, StringComparison.Ordinal)
            || !string.Equals(
                settings.ExpectedServerIdentity,
                liveServerIdentity,
                StringComparison.Ordinal
            )
        )
        {
            throw new InvalidOperationException(
                $"Server identity mismatch: live='{liveServerIdentity}', settings='{settings.ExpectedServerIdentity}', registry='{entry.ServerIdentity}'."
            );
        }

        if (
            !string.Equals(
                entry.OwnershipNonce,
                settings.ExpectedOwnershipNonce,
                StringComparison.Ordinal
            )
        )
        {
            throw new InvalidOperationException(
                $"Ownership nonce mismatch between registry ('{entry.OwnershipNonce}') and settings ('{settings.ExpectedOwnershipNonce}')."
            );
        }

        if (
            !string.Equals(
                entry.SchemaSha256,
                PinnedSchemaSha256,
                StringComparison.OrdinalIgnoreCase
            )
            || !string.Equals(
                liveCatalogSchemaSha256,
                PinnedSchemaSha256,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            throw new InvalidOperationException(
                $"Catalog schema SHA256 mismatch: registry '{entry.SchemaSha256}', live '{liveCatalogSchemaSha256}', expected '{PinnedSchemaSha256}'."
            );
        }

        if (
            !string.Equals(
                entry.FixtureSha256,
                PinnedBaselineFixtureSha256,
                StringComparison.OrdinalIgnoreCase
            )
            && !string.Equals(
                entry.FixtureSha256,
                PinnedNewFixtureSha256,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            throw new InvalidOperationException(
                $"Registry fixture SHA256 '{entry.FixtureSha256}' does not match authorized baseline ('{PinnedBaselineFixtureSha256}') or authorized new hash ('{PinnedNewFixtureSha256}')."
            );
        }
    }

    public static void ValidateEvidenceDirectory(string evidenceDirectory, string repositoryRoot)
    {
        if (!Path.IsPathRooted(evidenceDirectory) || !Path.IsPathRooted(repositoryRoot))
        {
            throw new InvalidOperationException(
                "Evidence directory and repository root must be absolute rooted paths."
            );
        }

        var fullRepo = Path.GetFullPath(repositoryRoot)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var fullEvidence = Path.GetFullPath(evidenceDirectory)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        var allowedParent = Path.Combine(fullRepo, ".artifacts", "equipment-fixtures-01");
        var baselineFolder = Path.Combine(allowedParent, "baseline");

        if (
            string.Equals(fullEvidence, fullRepo, StringComparison.OrdinalIgnoreCase)
            || string.Equals(
                fullEvidence,
                Path.Combine(fullRepo, ".artifacts"),
                StringComparison.OrdinalIgnoreCase
            )
            || string.Equals(fullEvidence, allowedParent, StringComparison.OrdinalIgnoreCase)
            || string.Equals(fullEvidence, baselineFolder, StringComparison.OrdinalIgnoreCase)
            || !fullEvidence.StartsWith(
                allowedParent + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            throw new InvalidOperationException(
                $"Evidence directory '{evidenceDirectory}' must be a dedicated subdirectory inside '{allowedParent}' and cannot be the baseline folder."
            );
        }

        ValidateNoEvidenceReparsePoints(fullRepo, fullEvidence);
    }

    private static void ValidateNoEvidenceReparsePoints(
        string repositoryRoot,
        string evidenceDirectory
    )
    {
        var relativePath = Path.GetRelativePath(repositoryRoot, evidenceDirectory);
        var cursor = repositoryRoot;
        foreach (
            var segment in relativePath.Split(
                Path.DirectorySeparatorChar,
                Path.AltDirectorySeparatorChar
            )
        )
        {
            if (segment is "" or ".")
            {
                continue;
            }

            cursor = Path.Combine(cursor, segment);
            if (!TryGetAttributes(cursor, out var attributes))
            {
                return;
            }

            if ((attributes & FileAttributes.ReparsePoint) != 0)
            {
                throw new InvalidOperationException(
                    $"Evidence path '{cursor}' cannot be a reparse point."
                );
            }

            if (string.Equals(cursor, evidenceDirectory, StringComparison.OrdinalIgnoreCase))
            {
                if ((attributes & FileAttributes.Directory) == 0)
                {
                    throw new InvalidOperationException(
                        $"Evidence path '{evidenceDirectory}' must be a directory."
                    );
                }

                ValidateEvidenceTree(cursor);
            }
        }
    }

    private static void ValidateEvidenceTree(string directoryPath)
    {
        foreach (var childPath in Directory.EnumerateFileSystemEntries(directoryPath))
        {
            var attributes = File.GetAttributes(childPath);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
            {
                throw new InvalidOperationException(
                    $"Evidence tree entry '{childPath}' cannot be a reparse point."
                );
            }

            if ((attributes & FileAttributes.Directory) != 0)
            {
                ValidateEvidenceTree(childPath);
            }
        }
    }

    private static bool TryGetAttributes(string path, out FileAttributes attributes)
    {
        try
        {
            attributes = File.GetAttributes(path);
            return true;
        }
        catch (FileNotFoundException)
        {
            attributes = default;
            return false;
        }
        catch (DirectoryNotFoundException)
        {
            attributes = default;
            return false;
        }
    }

    public static void ValidatePreviousManifest(
        ReadDatabaseManifest previousManifest,
        ReadDatabaseManifest newExpectedManifest
    )
    {
        if (previousManifest is null)
        {
            throw new InvalidOperationException("Previous baseline manifest is required.");
        }

        if (newExpectedManifest is null)
        {
            throw new InvalidOperationException("New expected manifest is required.");
        }

        if (previousManifest.ManifestVersion != 1 || newExpectedManifest.ManifestVersion != 1)
        {
            throw new InvalidOperationException(
                $"Manifest versions must be 1, found prev={previousManifest.ManifestVersion}, new={newExpectedManifest.ManifestVersion}."
            );
        }

        if (previousManifest.Tables.Count != 13)
        {
            throw new InvalidOperationException(
                $"Previous manifest must contain exactly 13 tables, but found {previousManifest.Tables.Count}."
            );
        }

        if (newExpectedManifest.Tables.Count != 16)
        {
            throw new InvalidOperationException(
                $"New expected manifest must contain exactly 16 tables, but found {newExpectedManifest.Tables.Count}."
            );
        }

        if (
            !string.Equals(
                previousManifest.FixtureSha256,
                PinnedBaselineFixtureSha256,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            throw new InvalidOperationException(
                $"Previous manifest fixture SHA256 '{previousManifest.FixtureSha256}' does not match authorized baseline '{PinnedBaselineFixtureSha256}'."
            );
        }

        if (
            !string.Equals(
                newExpectedManifest.FixtureSha256,
                PinnedNewFixtureSha256,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            throw new InvalidOperationException(
                $"New expected manifest fixture SHA256 '{newExpectedManifest.FixtureSha256}' does not match authorized target '{PinnedNewFixtureSha256}'."
            );
        }

        if (
            !string.Equals(
                previousManifest.SchemaSha256,
                PinnedSchemaSha256,
                StringComparison.OrdinalIgnoreCase
            )
            || !string.Equals(
                newExpectedManifest.SchemaSha256,
                PinnedSchemaSha256,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            throw new InvalidOperationException(
                $"Manifest schema SHA256 does not match pinned schema '{PinnedSchemaSha256}'."
            );
        }

        // Migrations check: exactly 1 migration
        if (
            previousManifest.Migrations.Count != 1
            || !string.Equals(
                previousManifest.Migrations[0],
                "20261007192548_InitialFullSchema",
                StringComparison.Ordinal
            )
            || newExpectedManifest.Migrations.Count != 1
            || !string.Equals(
                newExpectedManifest.Migrations[0],
                "20261007192548_InitialFullSchema",
                StringComparison.Ordinal
            )
        )
        {
            throw new InvalidOperationException(
                "Manifests must contain exactly the pinned '20261007192548_InitialFullSchema' migration."
            );
        }

        // Table set check: predecessor must be exact subset, exactly 3 added equipment tables
        var prevNames = previousManifest
            .Tables.Select(t => t.TableName)
            .ToHashSet(StringComparer.Ordinal);
        var newNames = newExpectedManifest
            .Tables.Select(t => t.TableName)
            .ToHashSet(StringComparer.Ordinal);

        if (!prevNames.IsSubsetOf(newNames))
        {
            throw new InvalidOperationException(
                "Previous manifest table set is not a strict subset of the new manifest."
            );
        }

        var added = newNames.Except(prevNames).OrderBy(n => n, StringComparer.Ordinal).ToList();
        if (
            added.Count != 3
            || added[0] != "equipment"
            || added[1] != "equipment_power"
            || added[2] != "measurement_device"
        )
        {
            throw new InvalidOperationException(
                $"New manifest must add exactly equipment, equipment_power, and measurement_device, but added: {string.Join(", ", added)}."
            );
        }

        var expectedDict = newExpectedManifest.Tables.ToDictionary(
            t => t.TableName,
            StringComparer.Ordinal
        );

        foreach (var prevTable in previousManifest.Tables)
        {
            var expectedTable = expectedDict[prevTable.TableName];
            if (prevTable.RowCount != expectedTable.RowCount)
            {
                throw new InvalidOperationException(
                    $"Previous manifest table '{prevTable.TableName}' row count {prevTable.RowCount} differs from expected {expectedTable.RowCount}."
                );
            }

            if (
                !string.Equals(
                    prevTable.ContentSha256,
                    expectedTable.ContentSha256,
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                throw new InvalidOperationException(
                    $"Previous manifest table '{prevTable.TableName}' content hash mismatch with expected manifest."
                );
            }
        }

        // Internal aggregate consistency checks
        var recomputedPrev = ReadDatabaseManifest.ComputeFixtureSha256(previousManifest.Tables);
        if (
            !string.Equals(
                recomputedPrev,
                previousManifest.FixtureSha256,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            throw new InvalidOperationException(
                $"Previous manifest aggregate calculation mismatch: recomputed '{recomputedPrev}' != declared '{previousManifest.FixtureSha256}'."
            );
        }

        var recomputedNew = ReadDatabaseManifest.ComputeFixtureSha256(newExpectedManifest.Tables);
        if (
            !string.Equals(
                recomputedNew,
                newExpectedManifest.FixtureSha256,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            throw new InvalidOperationException(
                $"New expected manifest aggregate calculation mismatch: recomputed '{recomputedNew}' != declared '{newExpectedManifest.FixtureSha256}'."
            );
        }
    }

    public static EquipmentDataState ValidateTableDataState(
        IReadOnlyDictionary<string, ReadTableManifest> liveTables,
        ReadDatabaseManifest expectedNewManifest
    )
    {
        if (expectedNewManifest.Tables.Count != 16)
        {
            throw new InvalidOperationException(
                $"Expected manifest must contain exactly 16 tables, but found {expectedNewManifest.Tables.Count}."
            );
        }

        var expectedDict = expectedNewManifest.Tables.ToDictionary(
            t => t.TableName,
            StringComparer.Ordinal
        );

        // Verify all 13 original tables match expected
        foreach (var (name, expected) in expectedDict)
        {
            if (name is "equipment" or "equipment_power" or "measurement_device")
            {
                continue;
            }

            if (!liveTables.TryGetValue(name, out var live))
            {
                throw new InvalidOperationException(
                    $"Required table '{name}' is missing in live database."
                );
            }

            if (
                live.RowCount != expected.RowCount
                || !string.Equals(
                    live.ContentSha256,
                    expected.ContentSha256,
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                throw new InvalidOperationException(
                    $"Original table '{name}' live content or count has drifted from expected manifest."
                );
            }
        }

        // Check equipment tables
        var equipmentNames = new[] { "equipment", "equipment_power", "measurement_device" };
        var allEmpty = true;
        var allExpected = true;

        foreach (var eqName in equipmentNames)
        {
            if (!liveTables.TryGetValue(eqName, out var live))
            {
                throw new InvalidOperationException(
                    $"Equipment table '{eqName}' is missing in live database."
                );
            }

            var exp = expectedDict[eqName];

            if (live.RowCount != 0)
            {
                allEmpty = false;
            }

            if (
                live.RowCount != exp.RowCount
                || !string.Equals(
                    live.ContentSha256,
                    exp.ContentSha256,
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                allExpected = false;
            }
        }

        if (allEmpty)
        {
            return EquipmentDataState.InitialEmpty;
        }

        if (allExpected)
        {
            return EquipmentDataState.AlreadyPopulated;
        }

        throw new InvalidOperationException(
            "Equipment tables contain unexpected or partial data; refusing mutation without overwrite."
        );
    }

    public static ReadDatabaseRegistryEntry ValidateMetadataTransition(
        ReadDatabaseRegistryEntry currentEntry,
        string newFixtureSha256
    )
    {
        ArgumentNullException.ThrowIfNull(currentEntry);

        if (!string.Equals(currentEntry.Stage, "Ready", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Registry entry is in stage '{currentEntry.Stage}', expected 'Ready' for fixture maintenance."
            );
        }

        if (
            !string.Equals(
                newFixtureSha256,
                PinnedNewFixtureSha256,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            throw new InvalidOperationException(
                $"Target fixture SHA256 '{newFixtureSha256}' does not match authorized hash '{PinnedNewFixtureSha256}'."
            );
        }

        if (
            !string.Equals(
                currentEntry.FixtureSha256,
                PinnedBaselineFixtureSha256,
                StringComparison.OrdinalIgnoreCase
            )
            && !string.Equals(
                currentEntry.FixtureSha256,
                PinnedNewFixtureSha256,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            throw new InvalidOperationException(
                $"Registry entry fixture SHA256 '{currentEntry.FixtureSha256}' is not an authorized transition state."
            );
        }

        return currentEntry with
        {
            FixtureSha256 = newFixtureSha256,
        };
    }

    public static void ValidateRecoveryRecord(
        EquipmentFixtureRecoveryRecord record,
        ReadTestDatabaseSettings settings,
        ReadDatabaseRegistryEntry candidateEntry,
        uint liveDatabaseOid,
        uint liveReaderRoleOid,
        string liveServerIdentity,
        string liveCatalogSchemaSha256
    )
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(candidateEntry);

        ValidateTargetIdentity(record.DatabaseName, record.Generation, record.ReaderRoleName);

        if (!record.OriginalReaderCanLogin)
        {
            throw new InvalidOperationException(
                "Recovery requires OriginalReaderCanLogin to be true."
            );
        }

        var allowedPhases = new[]
        {
            "MarkerCreated",
            "BeforeLoginGate",
            "DbCommitted",
            "MetadataPrepared",
        };
        if (!allowedPhases.Contains(record.Stage, StringComparer.Ordinal))
        {
            throw new InvalidOperationException(
                $"Recovery record phase '{record.Stage}' is not an allowable recovery phase."
            );
        }

        if (
            record.DatabaseOid != candidateEntry.DatabaseOid
            || record.DatabaseOid != settings.ExpectedDatabaseOid
            || record.DatabaseOid != liveDatabaseOid
        )
        {
            throw new InvalidOperationException(
                $"Recovery record database OID mismatch: record={record.DatabaseOid}, settings={settings.ExpectedDatabaseOid}, candidate={candidateEntry.DatabaseOid}, live={liveDatabaseOid}."
            );
        }

        if (
            record.ReaderRoleOid != candidateEntry.ReaderRoleOid
            || record.ReaderRoleOid != settings.ExpectedReaderRoleOid
            || record.ReaderRoleOid != liveReaderRoleOid
        )
        {
            throw new InvalidOperationException(
                $"Recovery record reader role OID mismatch: record={record.ReaderRoleOid}, settings={settings.ExpectedReaderRoleOid}, candidate={candidateEntry.ReaderRoleOid}, live={liveReaderRoleOid}."
            );
        }

        if (
            !string.Equals(
                record.ServerIdentity,
                candidateEntry.ServerIdentity,
                StringComparison.Ordinal
            )
            || !string.Equals(
                record.ServerIdentity,
                settings.ExpectedServerIdentity,
                StringComparison.Ordinal
            )
            || !string.Equals(record.ServerIdentity, liveServerIdentity, StringComparison.Ordinal)
        )
        {
            throw new InvalidOperationException("Recovery record server identity mismatch.");
        }

        if (
            !string.Equals(
                record.OwnershipNonce,
                candidateEntry.OwnershipNonce,
                StringComparison.Ordinal
            )
            || !string.Equals(
                record.OwnershipNonce,
                settings.ExpectedOwnershipNonce,
                StringComparison.Ordinal
            )
        )
        {
            throw new InvalidOperationException("Recovery record ownership nonce mismatch.");
        }

        if (
            !string.Equals(
                record.PreviousFixtureSha256,
                PinnedBaselineFixtureSha256,
                StringComparison.OrdinalIgnoreCase
            )
            || !string.Equals(
                record.NewFixtureSha256,
                PinnedNewFixtureSha256,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            throw new InvalidOperationException(
                "Recovery record baseline or target fixture hashes do not match authorized values."
            );
        }

        if (
            !string.Equals(
                liveCatalogSchemaSha256,
                PinnedSchemaSha256,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            throw new InvalidOperationException(
                $"Recovery target live schema hash '{liveCatalogSchemaSha256}' does not match pinned schema '{PinnedSchemaSha256}'."
            );
        }
    }

    public static void ValidateRecoveryCandidateEntries(
        ReadDatabaseRegistryEntry stageEntry,
        ReadDatabaseRegistryEntry registryEntry,
        ReadTestDatabaseSettings settings,
        uint liveDatabaseOid,
        uint liveReaderRoleOid,
        string liveServerIdentity,
        string liveCatalogSchemaSha256
    )
    {
        ArgumentNullException.ThrowIfNull(stageEntry);
        ArgumentNullException.ThrowIfNull(registryEntry);
        ArgumentNullException.ThrowIfNull(settings);

        ValidateTargetIdentity(
            stageEntry.DatabaseName,
            stageEntry.Generation,
            stageEntry.ReaderRoleName
        );
        ValidateTargetIdentity(
            registryEntry.DatabaseName,
            registryEntry.Generation,
            registryEntry.ReaderRoleName
        );

        if (
            !string.Equals(stageEntry.Stage, "Ready", StringComparison.OrdinalIgnoreCase)
            || !string.Equals(registryEntry.Stage, "Ready", StringComparison.OrdinalIgnoreCase)
        )
        {
            throw new InvalidOperationException(
                "Recovery candidate entries must both be in 'Ready' stage."
            );
        }

        if (
            stageEntry.DatabaseOid != liveDatabaseOid
            || registryEntry.DatabaseOid != liveDatabaseOid
            || settings.ExpectedDatabaseOid != liveDatabaseOid
        )
        {
            throw new InvalidOperationException(
                $"Database OID mismatch in recovery candidates: live={liveDatabaseOid}, settings={settings.ExpectedDatabaseOid}, stage={stageEntry.DatabaseOid}, registry={registryEntry.DatabaseOid}."
            );
        }

        if (
            stageEntry.ReaderRoleOid != liveReaderRoleOid
            || registryEntry.ReaderRoleOid != liveReaderRoleOid
            || settings.ExpectedReaderRoleOid != liveReaderRoleOid
        )
        {
            throw new InvalidOperationException(
                $"Reader role OID mismatch in recovery candidates: live={liveReaderRoleOid}, settings={settings.ExpectedReaderRoleOid}, stage={stageEntry.ReaderRoleOid}, registry={registryEntry.ReaderRoleOid}."
            );
        }

        if (
            !string.Equals(stageEntry.ServerIdentity, liveServerIdentity, StringComparison.Ordinal)
            || !string.Equals(
                registryEntry.ServerIdentity,
                liveServerIdentity,
                StringComparison.Ordinal
            )
            || !string.Equals(
                settings.ExpectedServerIdentity,
                liveServerIdentity,
                StringComparison.Ordinal
            )
        )
        {
            throw new InvalidOperationException("Server identity mismatch in recovery candidates.");
        }

        if (
            !string.Equals(
                stageEntry.OwnershipNonce,
                settings.ExpectedOwnershipNonce,
                StringComparison.Ordinal
            )
            || !string.Equals(
                registryEntry.OwnershipNonce,
                settings.ExpectedOwnershipNonce,
                StringComparison.Ordinal
            )
        )
        {
            throw new InvalidOperationException("Ownership nonce mismatch in recovery candidates.");
        }

        if (
            !string.Equals(
                stageEntry.SchemaSha256,
                PinnedSchemaSha256,
                StringComparison.OrdinalIgnoreCase
            )
            || !string.Equals(
                registryEntry.SchemaSha256,
                PinnedSchemaSha256,
                StringComparison.OrdinalIgnoreCase
            )
            || !string.Equals(
                liveCatalogSchemaSha256,
                PinnedSchemaSha256,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            throw new InvalidOperationException("Schema SHA256 mismatch in recovery candidates.");
        }

        if (stageEntry.CreatedAtUtc != registryEntry.CreatedAtUtc)
        {
            throw new InvalidOperationException(
                $"Created at UTC mismatch between stage ({stageEntry.CreatedAtUtc}) and registry ({registryEntry.CreatedAtUtc})."
            );
        }

        if (
            stageEntry.CleanedUpAtUtc != registryEntry.CleanedUpAtUtc
            || stageEntry.CleanedUpAtUtc is not null
        )
        {
            throw new InvalidOperationException(
                "CleanedUpAtUtc must be null for active recovery candidates."
            );
        }

        var stageIsOld = string.Equals(
            stageEntry.FixtureSha256,
            PinnedBaselineFixtureSha256,
            StringComparison.OrdinalIgnoreCase
        );
        var stageIsNew = string.Equals(
            stageEntry.FixtureSha256,
            PinnedNewFixtureSha256,
            StringComparison.OrdinalIgnoreCase
        );
        var regIsOld = string.Equals(
            registryEntry.FixtureSha256,
            PinnedBaselineFixtureSha256,
            StringComparison.OrdinalIgnoreCase
        );
        var regIsNew = string.Equals(
            registryEntry.FixtureSha256,
            PinnedNewFixtureSha256,
            StringComparison.OrdinalIgnoreCase
        );

        if ((!stageIsOld && !stageIsNew) || (!regIsOld && !regIsNew))
        {
            throw new InvalidOperationException(
                $"Recovery candidate fixture hashes must be either baseline '{PinnedBaselineFixtureSha256}' or new '{PinnedNewFixtureSha256}'."
            );
        }

        if (stageIsOld && regIsNew)
        {
            throw new InvalidOperationException(
                "Illegal recovery state: stage has baseline hash but registry has new hash."
            );
        }
    }

    public static void ValidateStopCondition(string repositoryRoot)
    {
        var stopPath = Path.Combine(repositoryRoot, ".agent-exchange", "STOP");
        if (File.Exists(stopPath))
        {
            throw new InvalidOperationException(
                "STOP file detected in .agent-exchange; stopping execution."
            );
        }
    }
}
