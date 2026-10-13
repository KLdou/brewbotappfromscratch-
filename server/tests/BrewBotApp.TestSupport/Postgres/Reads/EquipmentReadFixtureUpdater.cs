using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Schema;
using Npgsql;

namespace BrewBotApp.TestSupport.Postgres.Reads;

public sealed class EquipmentReadFixtureUpdater : IEquipmentReadFixtureUpdater
{
    private static readonly JsonSerializerOptions jsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly IEquipmentFixtureMetadataStore metadataStore;

    public EquipmentReadFixtureUpdater(IEquipmentFixtureMetadataStore metadataStore)
    {
        ArgumentNullException.ThrowIfNull(metadataStore);
        this.metadataStore = metadataStore;
    }

    public async Task<EquipmentFixtureUpdateResult> UpdateAsync(
        EquipmentFixtureUpdateOptions options,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(options);

        var repoRoot = FindRepoRoot();

        // 1. Check STOP condition early
        EquipmentFixtureUpdateGuard.ValidateStopCondition(repoRoot);

        // 2. Validate evidence directory inside .artifacts/equipment-fixtures-01/<guid>
        EquipmentFixtureUpdateGuard.ValidateEvidenceDirectory(options.EvidenceDirectory, repoRoot);

        // 3. Cross-process lifecycle lock
        var registryDir = string.IsNullOrWhiteSpace(options.RegistryDirectory)
            ? ReadDatabaseRegistry.DefaultRegistryDirectory
            : Path.GetFullPath(options.RegistryDirectory);
        ReadSettingsPublisher.ValidateRegistryDirectory(registryDir, repoRoot);

        await using var lifecycleLock = await ReadLifecycleLock.AcquireAsync(
            registryDir,
            cancellationToken: cancellationToken
        );

        // 4. Check STOP condition again under lock
        EquipmentFixtureUpdateGuard.ValidateStopCondition(repoRoot);

        // 5. Load configurations
        var adminSettings = TestDatabaseSettings.Load(options.EnvFile);
        var readerSettings = ReadTestDatabaseSettings.Load(options.SettingsFile);

        // 6. Validate target identity
        EquipmentFixtureUpdateGuard.ValidateTargetIdentity(
            readerSettings.DatabaseName,
            readerSettings.Generation,
            readerSettings.ReaderRoleName
        );

        var recoveryMarkerPath = Path.Combine(
            registryDir,
            $"{readerSettings.Generation}.equipment-recovery.marker"
        );

        // 7. Check recovery marker condition
        if (File.Exists(recoveryMarkerPath))
        {
            if (!options.Recover)
            {
                throw new InvalidOperationException(
                    $"Unresolved recovery marker found at '{recoveryMarkerPath}'. Specify --recover to safely resume or inspect evidence."
                );
            }
        }
        else if (options.Recover)
        {
            throw new InvalidOperationException(
                $"No recovery marker found at '{recoveryMarkerPath}' to recover."
            );
        }

        // 8. Load and validate previous manifest against new expected manifest
        if (!File.Exists(options.PreviousManifestPath))
        {
            throw new FileNotFoundException(
                $"Previous manifest file was not found at '{options.PreviousManifestPath}'."
            );
        }

        var prevManifest = ReadDatabaseManifest.FromJson(
            await File.ReadAllTextAsync(options.PreviousManifestPath, cancellationToken)
        );
        var expectedManifest = ReadDatabaseManifest.LoadDefault();
        EquipmentFixtureUpdateGuard.ValidatePreviousManifest(prevManifest, expectedManifest);

        // 9. Admin connection to postgres maintenance database with Pooling = false
        var adminBuilder = new NpgsqlConnectionStringBuilder(adminSettings.AdminConnectionString)
        {
            Database = "postgres",
            Timeout = 10,
            CommandTimeout = 30,
            Pooling = false,
        };

        await using var adminConn = new NpgsqlConnection(adminBuilder.ConnectionString);
        await adminConn.OpenAsync(cancellationToken);

        var liveServerIdentity = await OwnedDatabaseLease.GetServerIdentityAsync(
            adminConn,
            cancellationToken
        );

        var liveDbOid = (uint)
            await ScalarLongAsync(
                adminConn,
                "SELECT oid::bigint FROM pg_database WHERE datname = @name",
                readerSettings.DatabaseName,
                cancellationToken
            );

        var liveRoleOid = (uint)
            await ScalarLongAsync(
                adminConn,
                "SELECT oid::bigint FROM pg_roles WHERE rolname = @name",
                readerSettings.ReaderRoleName,
                cancellationToken
            );

        // 10. Read live ownership markers
        var liveDbComment = await ScalarStringNullableAsync(
            adminConn,
            "SELECT shobj_description(oid, 'pg_database') FROM pg_database WHERE datname = @name",
            readerSettings.DatabaseName,
            cancellationToken
        );

        var liveRoleComment = await ScalarStringNullableAsync(
            adminConn,
            "SELECT shobj_description(oid, 'pg_authid') FROM pg_roles WHERE rolname = @name",
            readerSettings.ReaderRoleName,
            cancellationToken
        );

        EquipmentFixtureUpdateGuard.ValidateOwnershipMarkers(
            liveDbComment,
            liveRoleComment,
            readerSettings.Generation,
            readerSettings.ExpectedOwnershipNonce!
        );

        // 11. Verify live catalog schema SHA256 on target database
        var targetAdminBuilder = new NpgsqlConnectionStringBuilder(
            adminSettings.AdminConnectionString
        )
        {
            Database = readerSettings.DatabaseName,
            Timeout = 10,
            CommandTimeout = 60,
            Pooling = false,
        };

        string liveCatalogSchemaSha256;
        var targetAdminDataSourceBuilder = new NpgsqlDataSourceBuilder(
            targetAdminBuilder.ConnectionString
        );
        await using (var targetAdminDataSource = targetAdminDataSourceBuilder.Build())
        {
            var liveCatalogSnapshot = await PostgresCatalogExporter.ExportAsync(
                targetAdminDataSource,
                "brew",
                cancellationToken
            );
            liveCatalogSchemaSha256 = liveCatalogSnapshot.StructuralSha256;
        }

        // 12. Branch to recovery BEFORE strict reconciler/FindEntry
        if (options.Recover)
        {
            return await this.HandleRecoveryAsync(
                adminConn,
                adminBuilder.ConnectionString,
                targetAdminBuilder.ConnectionString,
                readerSettings,
                registryDir,
                prevManifest,
                expectedManifest,
                options,
                recoveryMarkerPath,
                liveDbOid,
                liveRoleOid,
                liveServerIdentity,
                liveCatalogSchemaSha256,
                cancellationToken
            );
        }

        // 13. Normal update: Validate settings against strict registry
        var registryEntry = ReadDatabaseRegistry.FindEntry(registryDir, readerSettings.Generation);
        EquipmentFixtureUpdateGuard.ValidateSettingsAndRegistry(
            readerSettings,
            registryEntry,
            liveDbOid,
            liveRoleOid,
            liveServerIdentity,
            liveCatalogSchemaSha256
        );

        // 14. Idempotent check: if already fully populated and metadata matches, return read-only
        await using (var checkConn = new NpgsqlConnection(targetAdminBuilder.ConnectionString))
        {
            await checkConn.OpenAsync(cancellationToken);
            var liveManifests = await ReadFixtureData.ComputeLiveTableManifestsAsync(
                checkConn,
                cancellationToken
            );

            var initialDataState = EquipmentFixtureUpdateGuard.ValidateTableDataState(
                liveManifests.ToDictionary(t => t.TableName, StringComparer.Ordinal),
                expectedManifest
            );

            var stageFile = Path.Combine(registryDir, $"{readerSettings.Generation}.stage.json");
            var stageContent = await File.ReadAllTextAsync(stageFile, cancellationToken);
            var stageEntry = JsonSerializer.Deserialize<ReadDatabaseRegistryEntry>(
                stageContent,
                jsonOptions
            );

            if (
                initialDataState == EquipmentDataState.AlreadyPopulated
                && string.Equals(
                    stageEntry?.FixtureSha256,
                    expectedManifest.FixtureSha256,
                    StringComparison.OrdinalIgnoreCase
                )
                && string.Equals(
                    registryEntry?.FixtureSha256,
                    expectedManifest.FixtureSha256,
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                // Already completely up to date: run reader preflight only
                var preflightResult = await this.RunReaderPreflightAsync(
                    readerSettings,
                    expectedManifest,
                    cancellationToken
                );
                return new EquipmentFixtureUpdateResult(
                    DatabaseName: readerSettings.DatabaseName,
                    Generation: readerSettings.Generation,
                    ReaderRoleName: readerSettings.ReaderRoleName,
                    NewFixtureSha256: expectedManifest.FixtureSha256,
                    EquipmentCount: (int)preflightResult.EquipmentCount,
                    PowerCount: (int)preflightResult.PowerCount,
                    DeviceCount: (int)preflightResult.DeviceCount,
                    AlreadyCurrent: true
                );
            }
        }

        // 15. Check reader login and connections
        var canLogin = await ScalarBoolAsync(
            adminConn,
            "SELECT rolcanlogin FROM pg_roles WHERE rolname = @name",
            readerSettings.ReaderRoleName,
            cancellationToken
        );
        if (!canLogin)
        {
            throw new InvalidOperationException(
                $"Reader role '{readerSettings.ReaderRoleName}' cannot login."
            );
        }

        var initialOtherConnections = await ScalarLongAsync(
            adminConn,
            "SELECT count(*)::bigint FROM pg_stat_activity WHERE datname = @name AND pid <> pg_backend_pid()",
            readerSettings.DatabaseName,
            cancellationToken
        );
        if (initialOtherConnections > 0)
        {
            throw new InvalidOperationException(
                $"Target database '{readerSettings.DatabaseName}' has {initialOtherConnections} active connections."
            );
        }

        // 16. Capture durable preimages in dedicated subfolder before SQL mutations
        EquipmentFixtureUpdateGuard.ValidateFreshEvidenceDirectory(options.EvidenceDirectory);
        var preimagesDir = Path.Combine(options.EvidenceDirectory, "preimages");
        Directory.CreateDirectory(preimagesDir);

        var stagePreimagePath = Path.Combine(
            registryDir,
            $"{readerSettings.Generation}.stage.json"
        );
        var registryPreimagePath = Path.Combine(registryDir, "registry.json");

        var stagePreimageText = await File.ReadAllTextAsync(stagePreimagePath, cancellationToken);
        var registryPreimageText = await File.ReadAllTextAsync(
            registryPreimagePath,
            cancellationToken
        );

        await File.WriteAllTextAsync(
            Path.Combine(preimagesDir, $"{readerSettings.Generation}.stage.preimage.json"),
            stagePreimageText,
            cancellationToken
        );
        await File.WriteAllTextAsync(
            Path.Combine(preimagesDir, "registry.preimage.json"),
            registryPreimageText,
            cancellationToken
        );
        File.Copy(
            options.PreviousManifestPath,
            Path.Combine(preimagesDir, "previous.manifest.json"),
            overwrite: false
        );

        var stagePreimageHash = Convert
            .ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(stagePreimageText)))
            .ToLowerInvariant();
        var registryPreimageHash = Convert
            .ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(registryPreimageText)))
            .ToLowerInvariant();

        async Task WriteRecoveryMarkerAsync(string phase)
        {
            var record = new EquipmentFixtureRecoveryRecord(
                Generation: readerSettings.Generation,
                DatabaseName: readerSettings.DatabaseName,
                DatabaseOid: liveDbOid,
                ReaderRoleName: readerSettings.ReaderRoleName,
                ReaderRoleOid: liveRoleOid,
                ServerIdentity: liveServerIdentity,
                OwnershipNonce: readerSettings.ExpectedOwnershipNonce!,
                PreviousFixtureSha256: prevManifest.FixtureSha256,
                NewFixtureSha256: expectedManifest.FixtureSha256,
                OriginalReaderCanLogin: canLogin,
                Stage: phase,
                CreatedAtUtc: DateTimeOffset.UtcNow,
                EvidenceDirectory: options.EvidenceDirectory,
                StagePreimageHash: stagePreimageHash,
                RegistryPreimageHash: registryPreimageHash
            );
            var json = JsonSerializer.Serialize(record, jsonOptions);
            var tempMarker = Path.Combine(registryDir, $"recovery.{Guid.NewGuid():N}.tmp");
            await File.WriteAllTextAsync(tempMarker, json, cancellationToken);
            File.Move(tempMarker, recoveryMarkerPath, overwrite: true);

            var recoveryEvidence = Path.Combine(options.EvidenceDirectory, "recovery.marker.json");
            await File.WriteAllTextAsync(recoveryEvidence, json, cancellationToken);
        }

        await WriteRecoveryMarkerAsync("BeforeLoginGate");

        // 17. Disable reader login, recheck zero connections, and execute transaction under try/finally
        var nologinAttempted = false;

        try
        {
            nologinAttempted = true;
            await ExecuteAsync(
                adminConn,
                $"ALTER ROLE \"{readerSettings.ReaderRoleName}\" NOLOGIN",
                cancellationToken
            );

            var recheckConnections = await ScalarLongAsync(
                adminConn,
                "SELECT count(*)::bigint FROM pg_stat_activity WHERE datname = @name AND pid <> pg_backend_pid()",
                readerSettings.DatabaseName,
                cancellationToken
            );
            if (recheckConnections > 0)
            {
                throw new InvalidOperationException(
                    $"Target database '{readerSettings.DatabaseName}' has active connections after setting NOLOGIN."
                );
            }

            await using var targetAdminConn = new NpgsqlConnection(
                targetAdminBuilder.ConnectionString
            );
            await targetAdminConn.OpenAsync(cancellationToken);

            await using var tx = await targetAdminConn.BeginTransactionAsync(
                IsolationLevel.ReadCommitted,
                cancellationToken
            );

            // Access exclusive locks on equipment tables
            await ExecuteAsync(
                targetAdminConn,
                tx,
                "LOCK TABLE \"brew\".\"equipment\", \"brew\".\"equipment_power\", \"brew\".\"measurement_device\" IN ACCESS EXCLUSIVE MODE",
                cancellationToken
            );

            var liveTableManifests = await ReadFixtureData.ComputeLiveTableManifestsAsync(
                targetAdminConn,
                cancellationToken
            );

            var dataState = EquipmentFixtureUpdateGuard.ValidateTableDataState(
                liveTableManifests.ToDictionary(t => t.TableName, StringComparer.Ordinal),
                expectedManifest
            );

            if (dataState == EquipmentDataState.InitialEmpty)
            {
                await EquipmentReadFixtureData.InsertEquipmentFixturesAsync(
                    targetAdminConn,
                    tx,
                    cancellationToken
                );

                await ExecuteAsync(
                    targetAdminConn,
                    tx,
                    $"GRANT SELECT ON \"brew\".\"equipment\" TO \"{readerSettings.ReaderRoleName}\"",
                    cancellationToken
                );
                await ExecuteAsync(
                    targetAdminConn,
                    tx,
                    $"GRANT SELECT ON \"brew\".\"equipment_power\" TO \"{readerSettings.ReaderRoleName}\"",
                    cancellationToken
                );
                await ExecuteAsync(
                    targetAdminConn,
                    tx,
                    $"GRANT SELECT ON \"brew\".\"measurement_device\" TO \"{readerSettings.ReaderRoleName}\"",
                    cancellationToken
                );

                var postInsertLiveManifests = await ReadFixtureData.ComputeLiveTableManifestsAsync(
                    targetAdminConn,
                    cancellationToken
                );

                var postInsertState = EquipmentFixtureUpdateGuard.ValidateTableDataState(
                    postInsertLiveManifests.ToDictionary(t => t.TableName, StringComparer.Ordinal),
                    expectedManifest
                );
                if (postInsertState != EquipmentDataState.AlreadyPopulated)
                {
                    throw new InvalidOperationException(
                        "Post-insert equipment verification failed; table hashes do not match expected manifest."
                    );
                }

                await tx.CommitAsync(cancellationToken);
            }
            else
            {
                // Already populated: grant SELECT and commit
                await ExecuteAsync(
                    targetAdminConn,
                    tx,
                    $"GRANT SELECT ON \"brew\".\"equipment\" TO \"{readerSettings.ReaderRoleName}\"",
                    cancellationToken
                );
                await ExecuteAsync(
                    targetAdminConn,
                    tx,
                    $"GRANT SELECT ON \"brew\".\"equipment_power\" TO \"{readerSettings.ReaderRoleName}\"",
                    cancellationToken
                );
                await ExecuteAsync(
                    targetAdminConn,
                    tx,
                    $"GRANT SELECT ON \"brew\".\"measurement_device\" TO \"{readerSettings.ReaderRoleName}\"",
                    cancellationToken
                );

                await tx.CommitAsync(cancellationToken);
            }
        }
        finally
        {
            if (nologinAttempted)
            {
                var loginRestored = false;
                var baselineEntry =
                    registryEntry ?? throw new InvalidOperationException("Registry entry missing.");
                try
                {
                    if (adminConn.State == ConnectionState.Open)
                    {
                        var liveOwnership = await SampleOwnershipSnapshotAsync(
                            adminConn,
                            readerSettings.DatabaseName,
                            readerSettings.ReaderRoleName,
                            CancellationToken.None
                        );
                        EquipmentFixtureUpdateGuard.ValidateLoginRestoration(
                            readerSettings,
                            baselineEntry,
                            liveOwnership
                        );
                        await ExecuteAsync(
                            adminConn,
                            $"ALTER ROLE \"{readerSettings.ReaderRoleName}\" LOGIN",
                            CancellationToken.None
                        );
                        loginRestored = true;
                    }
                }
                catch
                {
                    // Fallback to fresh connection
                }

                if (!loginRestored)
                {
                    try
                    {
                        await using var fallbackConn = new NpgsqlConnection(
                            adminBuilder.ConnectionString
                        );
                        await fallbackConn.OpenAsync(CancellationToken.None);
                        var liveOwnership = await SampleOwnershipSnapshotAsync(
                            fallbackConn,
                            readerSettings.DatabaseName,
                            readerSettings.ReaderRoleName,
                            CancellationToken.None
                        );
                        EquipmentFixtureUpdateGuard.ValidateLoginRestoration(
                            readerSettings,
                            baselineEntry,
                            liveOwnership
                        );
                        await ExecuteAsync(
                            fallbackConn,
                            $"ALTER ROLE \"{readerSettings.ReaderRoleName}\" LOGIN",
                            CancellationToken.None
                        );
                        loginRestored = true;
                    }
                    catch (Exception ex)
                    {
                        Console.Error.WriteLine(
                            $"[equipment-update] CRITICAL: Failed to restore reader LOGIN ({ex.GetType().Name}). Recovery marker retained."
                        );
                    }
                }

                if (!loginRestored)
                {
                    throw new InvalidOperationException(
                        $"Failed to restore LOGIN permission on reader role '{readerSettings.ReaderRoleName}'. Recovery marker retained."
                    );
                }
            }
        }

        // 17.5. Record DbCommitted phase
        await WriteRecoveryMarkerAsync("DbCommitted");

        // 18. Reader preflight checks via ReadTestDatabase and row counts
        var preflight = await this.RunReaderPreflightAsync(
            readerSettings,
            expectedManifest,
            cancellationToken
        );

        // 19. Atomic metadata transition via IEquipmentFixtureMetadataStore
        await this.metadataStore.TransitionAsync(
            registryDir,
            registryEntry!,
            expectedManifest.FixtureSha256,
            options.EvidenceDirectory,
            cancellationToken
        );

        // 20. Clean up recovery marker on full success
        if (File.Exists(recoveryMarkerPath))
        {
            File.Delete(recoveryMarkerPath);
        }

        return new EquipmentFixtureUpdateResult(
            DatabaseName: readerSettings.DatabaseName,
            Generation: readerSettings.Generation,
            ReaderRoleName: readerSettings.ReaderRoleName,
            NewFixtureSha256: expectedManifest.FixtureSha256,
            EquipmentCount: (int)preflight.EquipmentCount,
            PowerCount: (int)preflight.PowerCount,
            DeviceCount: (int)preflight.DeviceCount,
            AlreadyCurrent: false
        );
    }

    private async Task<EquipmentFixtureUpdateResult> HandleRecoveryAsync(
        NpgsqlConnection adminConn,
        string adminConnectionString,
        string targetAdminConnectionString,
        ReadTestDatabaseSettings readerSettings,
        string registryDir,
        ReadDatabaseManifest prevManifest,
        ReadDatabaseManifest expectedManifest,
        EquipmentFixtureUpdateOptions options,
        string recoveryMarkerPath,
        uint liveDbOid,
        uint liveRoleOid,
        string liveServerIdentity,
        string liveCatalogSchemaSha256,
        CancellationToken cancellationToken
    )
    {
        // 1. Read validated recovery boundary BEFORE any ALTER / writes
        var validatedRecovery = await this.metadataStore.ReadValidatedRecoveryAsync(
            registryDir,
            options.EvidenceDirectory,
            cancellationToken
        );

        var markerRecord = validatedRecovery.Marker;
        var baselineEntry = validatedRecovery.BaselineEntry;
        var candidateStage = validatedRecovery.StageEntry;
        var candidateRegistry = validatedRecovery.RegistryEntry;

        // 2. Validate recovery record and candidates against LIVE fields BEFORE restoring LOGIN!
        EquipmentFixtureUpdateGuard.ValidateRecoveryRecord(
            markerRecord,
            readerSettings,
            candidateStage,
            liveDbOid,
            liveRoleOid,
            liveServerIdentity,
            liveCatalogSchemaSha256
        );

        EquipmentFixtureUpdateGuard.ValidateRecoveryCandidateEntries(
            candidateStage,
            candidateRegistry,
            readerSettings,
            liveDbOid,
            liveRoleOid,
            liveServerIdentity,
            liveCatalogSchemaSha256
        );

        // Check ownership markers on database and role before restoring LOGIN
        var liveDbComment = await ScalarStringNullableAsync(
            adminConn,
            "SELECT shobj_description(oid, 'pg_database') FROM pg_database WHERE datname = @name",
            readerSettings.DatabaseName,
            cancellationToken
        );
        var liveRoleComment = await ScalarStringNullableAsync(
            adminConn,
            "SELECT shobj_description(oid, 'pg_authid') FROM pg_roles WHERE rolname = @name",
            readerSettings.ReaderRoleName,
            cancellationToken
        );
        EquipmentFixtureUpdateGuard.ValidateOwnershipMarkers(
            liveDbComment,
            liveRoleComment,
            readerSettings.Generation,
            readerSettings.ExpectedOwnershipNonce!
        );

        // 4. Restore reader LOGIN
        var recoveryLoginRestored = false;
        try
        {
            var liveOwnership = await SampleOwnershipSnapshotAsync(
                adminConn,
                readerSettings.DatabaseName,
                readerSettings.ReaderRoleName,
                CancellationToken.None
            );
            EquipmentFixtureUpdateGuard.ValidateLoginRestoration(
                readerSettings,
                baselineEntry,
                liveOwnership
            );
            await ExecuteAsync(
                adminConn,
                $"ALTER ROLE \"{readerSettings.ReaderRoleName}\" LOGIN",
                CancellationToken.None
            );
            recoveryLoginRestored = true;
        }
        catch
        {
            // Fallback to fresh connection
        }

        if (!recoveryLoginRestored)
        {
            await using var fallbackConn = new NpgsqlConnection(adminConnectionString);
            await fallbackConn.OpenAsync(CancellationToken.None);

            var liveOwnership = await SampleOwnershipSnapshotAsync(
                fallbackConn,
                readerSettings.DatabaseName,
                readerSettings.ReaderRoleName,
                CancellationToken.None
            );
            EquipmentFixtureUpdateGuard.ValidateLoginRestoration(
                readerSettings,
                baselineEntry,
                liveOwnership
            );

            await ExecuteAsync(
                fallbackConn,
                $"ALTER ROLE \"{readerSettings.ReaderRoleName}\" LOGIN",
                CancellationToken.None
            );
        }

        // 5. Inspect live table data state with target admin connection
        EquipmentDataState liveState;
        await using (var targetConn = new NpgsqlConnection(targetAdminConnectionString))
        {
            await targetConn.OpenAsync(cancellationToken);
            var liveManifests = await ReadFixtureData.ComputeLiveTableManifestsAsync(
                targetConn,
                cancellationToken
            );
            liveState = EquipmentFixtureUpdateGuard.ValidateTableDataState(
                liveManifests.ToDictionary(t => t.TableName, StringComparer.Ordinal),
                expectedManifest
            );
        }

        if (liveState == EquipmentDataState.InitialEmpty)
        {
            // Case A: Tables are empty (e.g. rolled back before commit).
            // Do NOT call shared 16-table preflight on old 13-table manifest!
            // Run narrow rollback verification for exact original 13 tables permissions and counts:
            await this.VerifyRollbackReaderStateAsync(
                readerSettings,
                baselineEntry,
                candidateStage,
                candidateRegistry,
                prevManifest,
                cancellationToken
            );

            // Revalidate live metadata against the same evidence at completion to detect drift
            var completionRecovery = await this.metadataStore.ReadValidatedRecoveryAsync(
                registryDir,
                options.EvidenceDirectory,
                cancellationToken
            );
            EquipmentFixtureUpdateGuard.ValidateRollbackCompletion(
                validatedRecovery,
                completionRecovery
            );

            if (File.Exists(recoveryMarkerPath))
            {
                File.Delete(recoveryMarkerPath);
            }

            return new EquipmentFixtureUpdateResult(
                DatabaseName: readerSettings.DatabaseName,
                Generation: readerSettings.Generation,
                ReaderRoleName: readerSettings.ReaderRoleName,
                NewFixtureSha256: prevManifest.FixtureSha256,
                EquipmentCount: 0,
                PowerCount: 0,
                DeviceCount: 0,
                AlreadyCurrent: false,
                Recovered: true
            );
        }

        if (liveState == EquipmentDataState.AlreadyPopulated)
        {
            // Case B: Tables committed. Run reader preflight with new manifest FIRST!
            var preflight = await this.RunReaderPreflightAsync(
                readerSettings,
                expectedManifest,
                cancellationToken
            );

            // THEN complete metadata transition using verified baselineEntry!
            await this.metadataStore.RecoverInterruptedTransitionAsync(
                registryDir,
                baselineEntry,
                expectedManifest.FixtureSha256,
                options.EvidenceDirectory,
                cancellationToken
            );

            // Revalidate live metadata against the same evidence at completion to detect drift
            await this.metadataStore.ReadValidatedRecoveryAsync(
                registryDir,
                options.EvidenceDirectory,
                cancellationToken
            );

            // Clean up recovery marker
            if (File.Exists(recoveryMarkerPath))
            {
                File.Delete(recoveryMarkerPath);
            }

            return new EquipmentFixtureUpdateResult(
                DatabaseName: readerSettings.DatabaseName,
                Generation: readerSettings.Generation,
                ReaderRoleName: readerSettings.ReaderRoleName,
                NewFixtureSha256: expectedManifest.FixtureSha256,
                EquipmentCount: (int)preflight.EquipmentCount,
                PowerCount: (int)preflight.PowerCount,
                DeviceCount: (int)preflight.DeviceCount,
                AlreadyCurrent: true,
                Recovered: true
            );
        }

        throw new InvalidOperationException(
            "Live table data is in an invalid or partially populated state during recovery."
        );
    }

    private async Task VerifyRollbackReaderStateAsync(
        ReadTestDatabaseSettings readerSettings,
        ReadDatabaseRegistryEntry baselineEntry,
        ReadDatabaseRegistryEntry stageEntry,
        ReadDatabaseRegistryEntry registryEntry,
        ReadDatabaseManifest prevManifest,
        CancellationToken cancellationToken
    )
    {
        var readerBuilder = new NpgsqlConnectionStringBuilder(readerSettings.ReadConnectionString)
        {
            Timeout = 10,
            CommandTimeout = 30,
            Pooling = false,
        };

        await using var readerConn = new NpgsqlConnection(readerBuilder.ConnectionString);
        await readerConn.OpenAsync(cancellationToken);

        var readerSnapshot = await SampleRollbackReaderSnapshotAsync(
            readerConn,
            prevManifest,
            cancellationToken
        );

        EquipmentFixtureUpdateGuard.ValidateRollbackState(
            readerSettings,
            baselineEntry,
            stageEntry,
            registryEntry,
            prevManifest,
            readerSnapshot
        );
    }

    private static async Task<EquipmentRollbackReaderSnapshot> SampleRollbackReaderSnapshotAsync(
        NpgsqlConnection readerConn,
        ReadDatabaseManifest prevManifest,
        CancellationToken cancellationToken
    )
    {
        var ownership = await SampleReaderOwnershipSnapshotAsync(readerConn, cancellationToken);

        string sessionUser;
        await using (var cmd = new NpgsqlCommand("SELECT session_user", readerConn))
        {
            sessionUser = (string)(await cmd.ExecuteScalarAsync(cancellationToken))!;
        }

        string currentUser;
        await using (var cmd = new NpgsqlCommand("SELECT current_user", readerConn))
        {
            currentUser = (string)(await cmd.ExecuteScalarAsync(cancellationToken))!;
        }

        bool isSuper;
        bool canInherit;
        bool canCreateRole;
        bool canCreateDb;
        bool canLogin;
        bool canReplication;
        bool canBypassRls;

        await using (
            var cmd = new NpgsqlCommand(
                "SELECT rolsuper, rolcreatedb, rolcreaterole, rolinherit, rolreplication, rolbypassrls, rolcanlogin FROM pg_roles WHERE rolname = current_user",
                readerConn
            )
        )
        await using (var reader = await cmd.ExecuteReaderAsync(cancellationToken))
        {
            if (!await reader.ReadAsync(cancellationToken))
            {
                throw new InvalidOperationException("Could not query reader role flags.");
            }
            isSuper = reader.GetBoolean(0);
            canCreateDb = reader.GetBoolean(1);
            canCreateRole = reader.GetBoolean(2);
            canInherit = reader.GetBoolean(3);
            canReplication = reader.GetBoolean(4);
            canBypassRls = reader.GetBoolean(5);
            canLogin = reader.GetBoolean(6);
        }

        bool hasMemberships;
        await using (
            var cmd = new NpgsqlCommand(
                "SELECT r.rolname FROM pg_auth_members m JOIN pg_roles r ON m.roleid = r.oid WHERE m.member = (SELECT oid FROM pg_roles WHERE rolname = current_user) LIMIT 1",
                readerConn
            )
        )
        await using (var reader = await cmd.ExecuteReaderAsync(cancellationToken))
        {
            hasMemberships = await reader.ReadAsync(cancellationToken);
        }

        bool ownsDatabase;
        await using (
            var cmd = new NpgsqlCommand(
                "SELECT r.rolname FROM pg_database d JOIN pg_roles r ON d.datdba = r.oid WHERE d.datname = current_database()",
                readerConn
            )
        )
        {
            var dbOwner = (string)(await cmd.ExecuteScalarAsync(cancellationToken))!;
            ownsDatabase = string.Equals(dbOwner, currentUser, StringComparison.OrdinalIgnoreCase);
        }

        bool canConnect;
        bool canUseBrewSchema;
        bool canCreateInDb;
        bool canTemp;
        bool canCreateInSchema;
        bool canCreateInPublic;

        await using (
            var cmd = new NpgsqlCommand(
                "SELECT has_database_privilege(current_user, current_database(), 'CONNECT'), "
                    + "has_database_privilege(current_user, current_database(), 'CREATE'), "
                    + "has_database_privilege(current_user, current_database(), 'TEMP'), "
                    + "has_schema_privilege(current_user, 'brew', 'USAGE'), "
                    + "has_schema_privilege(current_user, 'brew', 'CREATE'), "
                    + "has_schema_privilege(current_user, 'public', 'CREATE')",
                readerConn
            )
        )
        await using (var reader = await cmd.ExecuteReaderAsync(cancellationToken))
        {
            if (!await reader.ReadAsync(cancellationToken))
            {
                throw new InvalidOperationException(
                    "Failed to check database and schema privileges."
                );
            }

            canConnect = reader.GetBoolean(0);
            canCreateInDb = reader.GetBoolean(1);
            canTemp = reader.GetBoolean(2);
            canUseBrewSchema = reader.GetBoolean(3);
            canCreateInSchema = reader.GetBoolean(4);
            canCreateInPublic = reader.GetBoolean(5);
        }

        var hasUnsafeSchemaPrivileges =
            canCreateInDb || canTemp || canCreateInSchema || canCreateInPublic;
        if (!hasUnsafeSchemaPrivileges)
        {
            await using (
                var cmd = new NpgsqlCommand(
                    "SELECT n.nspname FROM pg_namespace n WHERE n.nspname NOT IN ('information_schema') AND n.nspname NOT LIKE 'pg_%' AND (n.nspowner = (SELECT oid FROM pg_roles WHERE rolname = current_user) OR has_schema_privilege(current_user, n.oid, 'CREATE')) LIMIT 1",
                    readerConn
                )
            )
            {
                var unsafeSchema = await cmd.ExecuteScalarAsync(cancellationToken);
                hasUnsafeSchemaPrivileges = unsafeSchema is not null and not DBNull;
            }
        }

        bool hasMutationPrivileges;
        await using (
            var cmd = new NpgsqlCommand(
                "SELECT n.nspname || '.' || c.relname FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname NOT IN ('information_schema') AND n.nspname NOT LIKE 'pg_%' AND c.relkind IN ('r','p','v','m','f') AND (pg_has_role(current_user, c.relowner, 'MEMBER') OR has_table_privilege(current_user, c.oid, 'INSERT') OR has_table_privilege(current_user, c.oid, 'UPDATE') OR has_table_privilege(current_user, c.oid, 'DELETE') OR has_table_privilege(current_user, c.oid, 'TRUNCATE') OR has_table_privilege(current_user, c.oid, 'REFERENCES') OR has_table_privilege(current_user, c.oid, 'TRIGGER') OR has_table_privilege(current_user, c.oid, 'MAINTAIN') OR has_any_column_privilege(current_user, c.oid, 'INSERT') OR has_any_column_privilege(current_user, c.oid, 'UPDATE') OR has_any_column_privilege(current_user, c.oid, 'REFERENCES')) LIMIT 1",
                readerConn
            )
        )
        await using (var reader = await cmd.ExecuteReaderAsync(cancellationToken))
        {
            hasMutationPrivileges = await reader.ReadAsync(cancellationToken);
        }

        bool hasSequencePrivileges;
        await using (
            var cmd = new NpgsqlCommand(
                "SELECT n.nspname || '.' || c.relname FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname NOT IN ('information_schema') AND n.nspname NOT LIKE 'pg_%' AND c.relkind = 'S' AND (pg_has_role(current_user, c.relowner, 'MEMBER') OR has_sequence_privilege(current_user, c.oid, 'USAGE') OR has_sequence_privilege(current_user, c.oid, 'UPDATE')) LIMIT 1",
                readerConn
            )
        )
        await using (var reader = await cmd.ExecuteReaderAsync(cancellationToken))
        {
            hasSequencePrivileges = await reader.ReadAsync(cancellationToken);
        }

        bool hasRoutinePrivileges;
        await using (
            var cmd = new NpgsqlCommand(
                "SELECT n.nspname || '.' || p.proname FROM pg_proc p JOIN pg_namespace n ON p.pronamespace = n.oid WHERE n.nspname NOT IN ('information_schema') AND n.nspname NOT LIKE 'pg_%' AND has_function_privilege(current_user, p.oid, 'EXECUTE') LIMIT 1",
                readerConn
            )
        )
        await using (var reader = await cmd.ExecuteReaderAsync(cancellationToken))
        {
            hasRoutinePrivileges = await reader.ReadAsync(cancellationToken);
        }

        var selectableTables = new HashSet<string>(StringComparer.Ordinal);
        await using (
            var cmd = new NpgsqlCommand(
                "SELECT c.relname FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'brew' AND c.relkind = 'r' AND has_table_privilege(current_user, c.oid, 'SELECT')",
                readerConn
            )
        )
        await using (var reader = await cmd.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                selectableTables.Add(reader.GetString(0));
            }
        }

        var tableRowCounts = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var table in prevManifest.Tables)
        {
            await using var cmd = new NpgsqlCommand(
                $"SELECT count(*)::bigint FROM \"brew\".\"{table.TableName}\"",
                readerConn
            );
            var count = (long)(await cmd.ExecuteScalarAsync(cancellationToken))!;
            tableRowCounts[table.TableName] = count;
        }

        return new EquipmentRollbackReaderSnapshot(
            ownership,
            sessionUser,
            currentUser,
            isSuper,
            canCreateDb,
            canCreateRole,
            canInherit,
            canReplication,
            canBypassRls,
            canLogin,
            hasMemberships,
            ownsDatabase,
            hasUnsafeSchemaPrivileges,
            hasMutationPrivileges,
            hasSequencePrivileges,
            hasRoutinePrivileges,
            canConnect,
            canUseBrewSchema,
            tableRowCounts,
            selectableTables
        );
    }

    private static async Task<EquipmentFixtureOwnershipSnapshot> SampleOwnershipSnapshotAsync(
        NpgsqlConnection conn,
        string dbName,
        string roleName,
        CancellationToken cancellationToken
    )
    {
        var serverIdentity =
            await ScalarStringNullableAsync(
                conn,
                "SELECT system_identifier::text FROM pg_control_system()",
                cancellationToken
            ) ?? throw new InvalidOperationException("Failed to read server identity.");

        uint dbOid;
        string? dbMarker;
        await using (
            var cmd = new NpgsqlCommand(
                "SELECT oid::bigint, shobj_description(oid, 'pg_database') FROM pg_database WHERE datname = @name",
                conn
            )
        )
        {
            cmd.Parameters.AddWithValue("name", dbName);
            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                throw new InvalidOperationException($"Database '{dbName}' was not found.");
            }
            dbOid = Convert.ToUInt32(reader.GetInt64(0));
            dbMarker = reader.IsDBNull(1) ? null : reader.GetString(1);
        }

        uint roleOid;
        string? roleMarker;
        await using (
            var cmd = new NpgsqlCommand(
                "SELECT oid::bigint, shobj_description(oid, 'pg_authid') FROM pg_roles WHERE rolname = @name",
                conn
            )
        )
        {
            cmd.Parameters.AddWithValue("name", roleName);
            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                throw new InvalidOperationException($"Reader role '{roleName}' was not found.");
            }
            roleOid = Convert.ToUInt32(reader.GetInt64(0));
            roleMarker = reader.IsDBNull(1) ? null : reader.GetString(1);
        }

        return new EquipmentFixtureOwnershipSnapshot(
            dbName,
            dbOid,
            roleName,
            roleOid,
            serverIdentity,
            dbMarker,
            roleMarker
        );
    }

    private static async Task<EquipmentFixtureOwnershipSnapshot> SampleReaderOwnershipSnapshotAsync(
        NpgsqlConnection readerConn,
        CancellationToken cancellationToken
    )
    {
        var serverIdentity =
            await ScalarStringNullableAsync(
                readerConn,
                "SELECT system_identifier::text FROM pg_control_system()",
                cancellationToken
            ) ?? throw new InvalidOperationException("Failed to read server identity.");

        string currentDb;
        uint dbOid;
        string? dbMarker;
        await using (
            var cmd = new NpgsqlCommand(
                "SELECT datname, oid::bigint, shobj_description(oid, 'pg_database') FROM pg_database WHERE datname = current_database()",
                readerConn
            )
        )
        {
            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                throw new InvalidOperationException("Current database was not found.");
            }
            currentDb = reader.GetString(0);
            dbOid = Convert.ToUInt32(reader.GetInt64(1));
            dbMarker = reader.IsDBNull(2) ? null : reader.GetString(2);
        }

        string currentRole;
        uint roleOid;
        string? roleMarker;
        await using (
            var cmd = new NpgsqlCommand(
                "SELECT rolname, oid::bigint, shobj_description(oid, 'pg_authid') FROM pg_roles WHERE rolname = current_user",
                readerConn
            )
        )
        {
            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                throw new InvalidOperationException("Current user role was not found.");
            }
            currentRole = reader.GetString(0);
            roleOid = Convert.ToUInt32(reader.GetInt64(1));
            roleMarker = reader.IsDBNull(2) ? null : reader.GetString(2);
        }

        return new EquipmentFixtureOwnershipSnapshot(
            currentDb,
            dbOid,
            currentRole,
            roleOid,
            serverIdentity,
            dbMarker,
            roleMarker
        );
    }

    private async Task<(
        long EquipmentCount,
        long PowerCount,
        long DeviceCount
    )> RunReaderPreflightAsync(
        ReadTestDatabaseSettings readerSettings,
        ReadDatabaseManifest targetManifest,
        CancellationToken cancellationToken
    )
    {
        var readerBuilder = new NpgsqlConnectionStringBuilder(readerSettings.ReadConnectionString)
        {
            Pooling = false,
        };

        var preflightSettings = ReadTestDatabaseSettings.Create(
            readerBuilder.ConnectionString,
            readerSettings.Generation,
            readerSettings.ExpectedDatabaseOid,
            readerSettings.ExpectedReaderRoleOid,
            readerSettings.ExpectedServerIdentity,
            readerSettings.ExpectedOwnershipNonce
        );

        await using (var readDb = new ReadTestDatabase(preflightSettings, targetManifest))
        {
            await readDb.ValidateAsync(cancellationToken);
        }

        long eqCount = 0;
        long pwrCount = 0;
        long devCount = 0;

        await using (var readerConn = new NpgsqlConnection(readerBuilder.ConnectionString))
        {
            await readerConn.OpenAsync(cancellationToken);

            eqCount = await ScalarLongAsync(
                readerConn,
                "SELECT count(*)::bigint FROM \"brew\".\"equipment\"",
                cancellationToken
            );

            pwrCount = await ScalarLongAsync(
                readerConn,
                "SELECT count(*)::bigint FROM \"brew\".\"equipment_power\"",
                cancellationToken
            );

            devCount = await ScalarLongAsync(
                readerConn,
                "SELECT count(*)::bigint FROM \"brew\".\"measurement_device\"",
                cancellationToken
            );
        }

        return (eqCount, pwrCount, devCount);
    }

    private static async Task ExecuteAsync(
        NpgsqlConnection conn,
        string sql,
        CancellationToken cancellationToken
    )
    {
        await using var cmd = new NpgsqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task ExecuteAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        string sql,
        CancellationToken cancellationToken
    )
    {
        await using var cmd = new NpgsqlCommand(sql, conn, tx);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task<long> ScalarLongAsync(
        NpgsqlConnection conn,
        string sql,
        CancellationToken cancellationToken
    )
    {
        await using var cmd = new NpgsqlCommand(sql, conn);
        var result = await cmd.ExecuteScalarAsync(cancellationToken);
        return Convert.ToInt64(result);
    }

    private static async Task<long> ScalarLongAsync(
        NpgsqlConnection conn,
        string sql,
        string paramValue,
        CancellationToken cancellationToken
    )
    {
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("name", paramValue);
        var result = await cmd.ExecuteScalarAsync(cancellationToken);
        return Convert.ToInt64(result);
    }

    private static async Task<bool> ScalarBoolAsync(
        NpgsqlConnection conn,
        string sql,
        string paramValue,
        CancellationToken cancellationToken
    )
    {
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("name", paramValue);
        var result = await cmd.ExecuteScalarAsync(cancellationToken);
        return Convert.ToBoolean(result);
    }

    private static async Task<string?> ScalarStringNullableAsync(
        NpgsqlConnection conn,
        string sql,
        string paramValue,
        CancellationToken cancellationToken
    )
    {
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("name", paramValue);
        var result = await cmd.ExecuteScalarAsync(cancellationToken);
        return result is null || result is DBNull ? null : result.ToString();
    }

    private static async Task<string?> ScalarStringNullableAsync(
        NpgsqlConnection conn,
        string sql,
        CancellationToken cancellationToken
    )
    {
        await using var cmd = new NpgsqlCommand(sql, conn);
        var result = await cmd.ExecuteScalarAsync(cancellationToken);
        return result is null || result is DBNull ? null : result.ToString();
    }

    private static string FindRepoRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "server", "BrewBotApp.slnx")))
            {
                return current.FullName;
            }
            current = current.Parent;
        }
        current = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "server", "BrewBotApp.slnx")))
            {
                return current.FullName;
            }
            current = current.Parent;
        }
        throw new InvalidOperationException("Could not locate repository root.");
    }
}
