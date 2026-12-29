using System.Text;
using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class EquipmentResourcesGetMaintenanceTests : IDisposable
{
    private const string genA = "10000000000000000000000000000001";
    private const string nonceA = "200000000000000000000000000000000000000000000001";
    private const string genB = "10000000000000000000000000000002";
    private const string nonceB = "200000000000000000000000000000000000000000000002";
    private const string genC = "10000000000000000000000000000003";
    private const string nonceC = "200000000000000000000000000000000000000000000003";

    private static readonly Lazy<ReadDatabaseManifest> cachedManifestA = new(
        EquipmentResourcesGetGuard.LoadAndVerifyPredecessorManifestA
    );
    private static readonly Lazy<ReadDatabaseManifest> cachedManifestB = new(
        EquipmentResourcesGetGuard.LoadAndVerifyPredecessorManifestB
    );
    private static readonly Lazy<ReadDatabaseManifest> cachedManifestC = new(
        EquipmentResourcesGetGuard.LoadAndVerifyTargetManifest
    );

    private readonly string tempRoot;
    private readonly EquipmentResourcesGetPaths paths;
    private readonly ReadDatabaseManifest manifestA;
    private readonly ReadDatabaseManifest manifestB;
    private readonly ReadDatabaseManifest manifestC;

    public EquipmentResourcesGetMaintenanceTests()
    {
        this.tempRoot = Path.Combine(
            Path.GetTempPath(),
            "bb-get-c-" + Guid.NewGuid().ToString("N")[..12]
        );
        Directory.CreateDirectory(Path.Combine(this.tempRoot, ".git"));
        Directory.CreateDirectory(Path.Combine(this.tempRoot, "server"));
        File.WriteAllText(Path.Combine(this.tempRoot, "server", "BrewBotApp.slnx"), "<Solution />");
        this.paths = EquipmentResourcesGetPaths.ForRepositoryRoot(this.tempRoot);
        Directory.CreateDirectory(this.paths.RegistryDirectory);
        File.WriteAllText(
            this.paths.AdminEnvFilePath,
            "BREWBOT_TEST_ADMIN_CONNECTION=\"Host=127.0.0.1;Port=5432;Database=postgres;Username=admin;Password=secret\"\n",
            new UTF8Encoding(false)
        );

        this.manifestA = cachedManifestA.Value;
        this.manifestB = cachedManifestB.Value;
        this.manifestC = cachedManifestC.Value;
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(this.tempRoot))
            {
                Directory.Delete(this.tempRoot, recursive: true);
            }
        }
        catch
        {
            // Best-effort temp cleanup.
        }
    }

    [Fact]
    public async Task Successful_create_provisions_C_preserves_A_and_B_and_clears_recovery_marker()
    {
        var (entryA, idA) = this.SeedReadyGeneration(
            this.paths.ActiveSettingsPathA,
            this.manifestA,
            EquipmentResourcesGetGuard.PredecessorProfileIdA,
            genA,
            101,
            102,
            nonceA
        );
        var (entryB, idB) = this.SeedReadyGeneration(
            this.paths.PredecessorSettingsPathB,
            this.manifestB,
            EquipmentResourcesGetGuard.PredecessorProfileIdB,
            genB,
            201,
            202,
            nonceB
        );
        var aBytesBefore = await File.ReadAllBytesAsync(this.paths.ActiveSettingsPathA);
        var bBytesBefore = await File.ReadAllBytesAsync(this.paths.PredecessorSettingsPathB);

        var entryC = NewReadyEntry(this.manifestC, genC, 301, 302, nonceC);
        var idC = ToIdentity(entryC);
        var reader = new FakeReader(idA, idB, idC);

        EquipmentResourcesProvisionRequest? capturedRequest = null;
        var result = await EquipmentResourcesGetMaintenance.PrepareAsync(
            this.paths,
            "./.env",
            reader,
            new EquipmentResourcesGetSeed(),
            (request, _) =>
            {
                capturedRequest = request;
                ReadDatabaseRegistry.SaveEntry(this.paths.RegistryDirectory, entryC);
                request.OnReadyBeforePublish(entryC);
                Assert.True(File.Exists(this.paths.RecoveryStatePath));
                WriteSettings(
                    this.paths.TargetSettingsPathC,
                    entryC,
                    EquipmentResourcesGetGuard.TargetProfileId
                );
                return Task.FromResult(idC);
            },
            getEnvVar: (_, _) => null,
            validateGitIgnoredAndUntracked: (_, _) => { },
            loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
            getAssemblyMigrations: () => EquipmentResourcesGetGuard.TargetMigrations
        );

        Assert.NotNull(capturedRequest);
        Assert.Equal(EquipmentResourcesGetGuard.TargetProfileId, capturedRequest.FixtureProfileId);
        Assert.Equal(entryA.ServerIdentity, capturedRequest.ExpectedServerIdentity);
        Assert.True(capturedRequest.SkipBroadRecovery);
        Assert.False(capturedRequest.AcquireLifecycleLock);
        Assert.True(capturedRequest.Refresh);

        Assert.False(result.ReusedExisting);
        Assert.Equal(idC.DatabaseName, result.DatabaseName);
        Assert.Equal(idC.Generation, result.Generation);
        Assert.Equal(this.manifestC.SchemaSha256, result.SchemaSha256);
        Assert.Equal(this.manifestC.FixtureSha256, result.FixtureSha256);

        Assert.Equal(aBytesBefore, await File.ReadAllBytesAsync(this.paths.ActiveSettingsPathA));
        Assert.Equal(
            bBytesBefore,
            await File.ReadAllBytesAsync(this.paths.PredecessorSettingsPathB)
        );
        Assert.True(File.Exists(this.paths.TargetSettingsPathC));
        Assert.False(File.Exists(this.paths.RecoveryStatePath));
        Assert.Equal(2, reader.CallsFor(entryA.Generation));
        Assert.Equal(2, reader.CallsFor(entryB.Generation));
        Assert.Equal(1, reader.CallsFor(entryC.Generation));
    }

    [Fact]
    public async Task Successful_reuse_returns_existing_validated_C_without_provisioning()
    {
        var (_, idA) = this.SeedReadyGeneration(
            this.paths.ActiveSettingsPathA,
            this.manifestA,
            EquipmentResourcesGetGuard.PredecessorProfileIdA,
            genA,
            101,
            102,
            nonceA
        );
        var (_, idB) = this.SeedReadyGeneration(
            this.paths.PredecessorSettingsPathB,
            this.manifestB,
            EquipmentResourcesGetGuard.PredecessorProfileIdB,
            genB,
            201,
            202,
            nonceB
        );
        var (_, idC) = this.SeedReadyGeneration(
            this.paths.TargetSettingsPathC,
            this.manifestC,
            EquipmentResourcesGetGuard.TargetProfileId,
            genC,
            301,
            302,
            nonceC
        );
        var reader = new FakeReader(idA, idB, idC);

        var provisionCalled = false;
        var result = await EquipmentResourcesGetMaintenance.PrepareAsync(
            this.paths,
            "./.env",
            reader,
            new EquipmentResourcesGetSeed(),
            (_, _) =>
            {
                provisionCalled = true;
                throw new InvalidOperationException("Should not provision");
            },
            getEnvVar: (_, _) => null,
            validateGitIgnoredAndUntracked: (_, _) => { },
            loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
            getAssemblyMigrations: () => EquipmentResourcesGetGuard.TargetMigrations
        );

        Assert.False(provisionCalled);
        Assert.True(result.ReusedExisting);
        Assert.Equal(idC.DatabaseName, result.DatabaseName);
        Assert.Equal(idC.Generation, result.Generation);
    }

    [Fact]
    public async Task Rejects_conflicting_environment_override_before_callbacks()
    {
        var reader = new FakeReader();
        var provisionCalled = false;

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            EquipmentResourcesGetMaintenance.PrepareAsync(
                this.paths,
                "./.env",
                reader,
                new EquipmentResourcesGetSeed(),
                (_, _) =>
                {
                    provisionCalled = true;
                    throw new InvalidOperationException("Should not provision");
                },
                getEnvVar: (name, target) =>
                    name == "BREWBOT_TEST_READ_ENV_FILE"
                    && target == EnvironmentVariableTarget.Process
                        ? Path.Combine(this.tempRoot, "other.env")
                        : null,
                validateGitIgnoredAndUntracked: (_, _) => { },
                getAssemblyMigrations: () => EquipmentResourcesGetGuard.TargetMigrations
            )
        );

        Assert.Equal("ConflictingEnvironmentOverride", ex.FailureKind);
        Assert.Empty(reader.Calls);
        Assert.False(provisionCalled);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Rejects_pending_predecessor_recovery_marker_for_A_or_B_before_callbacks(
        bool useMarkerA
    )
    {
        var markerPath = useMarkerA
            ? this.paths.PredecessorRecoveryStatePathA
            : this.paths.PredecessorRecoveryStatePathB;
        Directory.CreateDirectory(Path.GetDirectoryName(markerPath)!);
        await File.WriteAllTextAsync(markerPath, "{}");

        var reader = new FakeReader();
        var provisionCalled = false;

        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            EquipmentResourcesGetMaintenance.PrepareAsync(
                this.paths,
                "./.env",
                reader,
                new EquipmentResourcesGetSeed(),
                (_, _) =>
                {
                    provisionCalled = true;
                    throw new InvalidOperationException("Should not provision");
                },
                getEnvVar: (_, _) => null,
                validateGitIgnoredAndUntracked: (_, _) => { },
                getAssemblyMigrations: () => EquipmentResourcesGetGuard.TargetMigrations
            )
        );

        Assert.Equal("PendingPredecessorRecovery", ex.FailureKind);
        Assert.Empty(reader.Calls);
        Assert.False(provisionCalled);
    }

    [Fact]
    public async Task Rejects_wrong_live_identity_on_A_before_provision()
    {
        var (_, idA) = this.SeedReadyGeneration(
            this.paths.ActiveSettingsPathA,
            this.manifestA,
            EquipmentResourcesGetGuard.PredecessorProfileIdA,
            genA,
            101,
            102,
            nonceA
        );
        var wrongLiveA = idA with
        {
            OwnershipNonce = "ffffffffffffffffffffffffffffffffffffffffffffffff",
        };
        var reader = new FakeReader(wrongLiveA);

        var provisionCalled = false;
        var ex = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            EquipmentResourcesGetMaintenance.PrepareAsync(
                this.paths,
                "./.env",
                reader,
                new EquipmentResourcesGetSeed(),
                (_, _) =>
                {
                    provisionCalled = true;
                    throw new InvalidOperationException("Should not provision");
                },
                getEnvVar: (_, _) => null,
                validateGitIgnoredAndUntracked: (_, _) => { },
                loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
                getAssemblyMigrations: () => EquipmentResourcesGetGuard.TargetMigrations
            )
        );

        Assert.Equal("validate-a", ex.Stage);
        Assert.False(provisionCalled);
    }

    [Fact]
    public async Task Interrupted_publication_retains_recovery_marker_and_blocks_duplicate_creation()
    {
        var (_, idA) = this.SeedReadyGeneration(
            this.paths.ActiveSettingsPathA,
            this.manifestA,
            EquipmentResourcesGetGuard.PredecessorProfileIdA,
            genA,
            101,
            102,
            nonceA
        );
        var entryC = NewReadyEntry(this.manifestC, genC, 301, 302, nonceC);
        var reader = new FakeReader(idA);

        var firstEx = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            EquipmentResourcesGetMaintenance.PrepareAsync(
                this.paths,
                "./.env",
                reader,
                new EquipmentResourcesGetSeed(),
                (request, _) =>
                {
                    ReadDatabaseRegistry.SaveEntry(this.paths.RegistryDirectory, entryC);
                    request.OnReadyBeforePublish(entryC);
                    throw new IOException("simulated crash before settings write");
                },
                getEnvVar: (_, _) => null,
                validateGitIgnoredAndUntracked: (_, _) => { },
                loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
                getAssemblyMigrations: () => EquipmentResourcesGetGuard.TargetMigrations
            )
        );

        Assert.Equal("ProvisionFailed", firstEx.FailureKind);
        Assert.True(File.Exists(this.paths.RecoveryStatePath));
        Assert.False(File.Exists(this.paths.TargetSettingsPathC));

        var secondProvisionCalled = false;
        var secondEx = await Assert.ThrowsAsync<ActualResultGetOperationException>(() =>
            EquipmentResourcesGetMaintenance.PrepareAsync(
                this.paths,
                "./.env",
                reader,
                new EquipmentResourcesGetSeed(),
                (_, _) =>
                {
                    secondProvisionCalled = true;
                    throw new InvalidOperationException("Should not provision");
                },
                getEnvVar: (_, _) => null,
                validateGitIgnoredAndUntracked: (_, _) => { },
                loadEffectiveReader: path => ReadTestDatabaseSettings.FromSources(null, null, path),
                getAssemblyMigrations: () => EquipmentResourcesGetGuard.TargetMigrations
            )
        );

        Assert.Equal("UnresolvedRecoveryState", secondEx.FailureKind);
        Assert.False(secondProvisionCalled);
    }

    private (ReadDatabaseRegistryEntry Entry, ReadDatabaseIdentity Identity) SeedReadyGeneration(
        string settingsPath,
        ReadDatabaseManifest manifest,
        string profileId,
        string generation,
        uint dbOid,
        uint roleOid,
        string nonce
    )
    {
        var entry = NewReadyEntry(manifest, generation, dbOid, roleOid, nonce);
        ReadDatabaseRegistry.SaveEntry(this.paths.RegistryDirectory, entry);
        WriteSettings(settingsPath, entry, profileId);
        return (entry, ToIdentity(entry));
    }

    private static ReadDatabaseRegistryEntry NewReadyEntry(
        ReadDatabaseManifest manifest,
        string generation,
        uint dbOid,
        uint roleOid,
        string nonce
    ) =>
        new(
            generation,
            $"bbget_{generation}",
            dbOid,
            $"bbgetr_{generation}",
            roleOid,
            "srv-main",
            nonce,
            "Ready",
            manifest.SchemaSha256,
            manifest.FixtureSha256,
            DateTimeOffset.UtcNow,
            null
        );

    private static ReadDatabaseIdentity ToIdentity(ReadDatabaseRegistryEntry entry) =>
        new(
            entry.Generation,
            entry.DatabaseName,
            entry.DatabaseOid,
            entry.ReaderRoleName,
            entry.ReaderRoleOid,
            entry.ServerIdentity,
            entry.OwnershipNonce,
            entry.SchemaSha256,
            entry.FixtureSha256
        );

    private static void WriteSettings(
        string path,
        ReadDatabaseRegistryEntry entry,
        string profileId
    )
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var bytes = new UTF8Encoding(false).GetBytes(
            $"BREWBOT_TEST_READ_CONNECTION=\"Host=127.0.0.1;Port=5432;Database={entry.DatabaseName};Username={entry.ReaderRoleName};Password=pw\"\n"
                + $"BREWBOT_TEST_READ_GENERATION=\"{entry.Generation}\"\n"
                + $"BREWBOT_TEST_READ_DATABASE_OID=\"{entry.DatabaseOid}\"\n"
                + $"BREWBOT_TEST_READ_ROLE_OID=\"{entry.ReaderRoleOid}\"\n"
                + $"BREWBOT_TEST_READ_SERVER_IDENTITY=\"{entry.ServerIdentity}\"\n"
                + $"BREWBOT_TEST_READ_NONCE=\"{entry.OwnershipNonce}\"\n"
                + $"BREWBOT_TEST_READ_FIXTURE_PROFILE=\"{profileId}\"\n"
        );
        File.WriteAllBytes(path, bytes);
    }

    private sealed class FakeReader : IActualResultGetReader
    {
        private readonly Dictionary<string, ReadDatabaseIdentity> identities = new(
            StringComparer.Ordinal
        );
        private readonly Dictionary<string, int> counts = new(StringComparer.Ordinal);

        public FakeReader(params ReadDatabaseIdentity[] items)
        {
            foreach (var item in items)
            {
                this.identities[item.Generation] = item;
            }
        }

        public List<string> Calls { get; } = [];

        public int CallsFor(string generation) => this.counts.GetValueOrDefault(generation);

        public Task<ReadDatabaseIdentity> ValidateAsync(
            ReadTestDatabaseSettings settings,
            ReadDatabaseManifest expectedManifest,
            CancellationToken cancellationToken = default
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            this.Calls.Add(settings.Generation);
            this.counts[settings.Generation] =
                this.counts.GetValueOrDefault(settings.Generation) + 1;
            if (!this.identities.TryGetValue(settings.Generation, out var identity))
            {
                throw new InvalidOperationException(
                    $"Unexpected generation in fake reader: {settings.Generation}"
                );
            }

            return Task.FromResult(identity);
        }
    }
}
